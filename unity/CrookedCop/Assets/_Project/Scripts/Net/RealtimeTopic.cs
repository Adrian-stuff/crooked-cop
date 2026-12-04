// Minimal Supabase Realtime client (Phoenix channels, vsn 1.0.0) for one broadcast topic.
// The game function pushes each player's views and chat to `cc-<token>`; this listens there.
//
// Plain .NET (System.Net.WebSockets), so it runs in the Editor and on desktop and mobile builds,
// but not in WebGL, which needs a JavaScript WebSocket bridge instead.
// Events are raised on a background thread: GameSession queues them onto Unity's main thread.
using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace CrookedCop.Net
{
    public enum RealtimeState { Closed, Connecting, Joined }

    public class RealtimeTopic : IDisposable
    {
        const int HeartbeatSeconds = 25;
        const int MaxBackoffSeconds = 10;

        readonly string socketUrl;
        readonly string topic;
        readonly string presenceKey;
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);
        ClientWebSocket ws;
        int nextRef;
        string joinRef;

        // (event, payload) for each broadcast on the topic, e.g. ("view", {...}).
        public event Action<string, JToken> Broadcast;
        public event Action<string, JToken> Presence;
        public event Action<RealtimeState> StateChanged;
        public RealtimeState State { get; private set; } = RealtimeState.Closed;

        public RealtimeTopic(string supabaseUrl, string key, string topicName, string presenceKey = "")
        {
            var host = supabaseUrl.TrimEnd('/').Replace("https://", "wss://").Replace("http://", "ws://");
            socketUrl = $"{host}/realtime/v1/websocket?apikey={Uri.EscapeDataString(key)}&vsn=1.0.0";
            topic = "realtime:" + topicName;
            this.presenceKey = presenceKey;
        }

        public Task Publish(string name, JObject payload) => SendOnChannel("broadcast", new JObject
        {
            ["type"] = "broadcast", ["event"] = name, ["payload"] = payload,
        });

        public Task Track(JObject payload) => SendOnChannel("presence", new JObject
        {
            ["type"] = "presence", ["event"] = "track", ["payload"] = payload,
        });

        Task SendOnChannel(string name, JObject payload) => State == RealtimeState.Joined
            ? Send(topic, name, payload)
            : Task.FromException(new InvalidOperationException("The realtime channel is not connected."));

        // Connects and keeps reconnecting until Dispose.
        public void Start() => _ = Task.Run(RunLoop);

        public void Dispose()
        {
            stop.Cancel();
            try { ws?.Abort(); } catch { /* already closed */ }
            SetState(RealtimeState.Closed);
        }

        async Task RunLoop()
        {
            var backoff = 1;
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    SetState(RealtimeState.Connecting);
                    ws = new ClientWebSocket();
                    await ws.ConnectAsync(new Uri(socketUrl), stop.Token);
                    await Send(topic, "phx_join", new JObject
                    {
                        ["config"] = new JObject
                        {
                            ["broadcast"] = new JObject { ["ack"] = false, ["self"] = false },
                        ["presence"] = new JObject { ["key"] = presenceKey, ["enabled"] = presenceKey.Length > 0 },
                            ["postgres_changes"] = new JArray(),
                            ["private"] = false,
                        },
                    });
                    using var beat = new CancellationTokenSource();
                    _ = Task.Run(() => Heartbeat(beat.Token));
                    try { await Receive(); }
                    finally { beat.Cancel(); }
                    backoff = 1;
                }
                catch (Exception) when (stop.IsCancellationRequested) { break; }
                catch (Exception) when (!stop.IsCancellationRequested)
                {
                    // Dropped or refused: fall through to a retry.
                }
                finally
                {
                    ws?.Dispose();
                    ws = null;
                }
                if (stop.IsCancellationRequested) break;
                SetState(RealtimeState.Closed);
                try { await Task.Delay(TimeSpan.FromSeconds(backoff), stop.Token); } catch (OperationCanceledException) { break; }
                backoff = Math.Min(backoff * 2, MaxBackoffSeconds);
            }
        }

        async Task Heartbeat(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(HeartbeatSeconds), token);
                    await Send("phoenix", "heartbeat", new JObject());
                }
                catch { return; }
            }
        }

        async Task Receive()
        {
            var buffer = new byte[16 * 1024];
            using var message = new MemoryStream();
            while (ws.State == WebSocketState.Open && !stop.IsCancellationRequested)
            {
                var r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), stop.Token);
                if (r.MessageType == WebSocketMessageType.Close) return;
                message.Write(buffer, 0, r.Count);
                if (!r.EndOfMessage) continue;
                var text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                message.SetLength(0);
                Handle(JObject.Parse(text));
            }
        }

        void Handle(JObject msg)
        {
            if ((string)msg["topic"] != topic) return;
            switch ((string)msg["event"])
            {
                case "phx_reply":
                    if ((string)msg["ref"] != joinRef) break;
                    if ((string)msg["payload"]?["status"] == "ok") SetState(RealtimeState.Joined);
                    else ws.Abort();
                    break;
                case "broadcast":
                    var p = msg["payload"];
                    Broadcast?.Invoke((string)p?["event"], p?["payload"]);
                    break;
                case "presence_state":
                case "presence_diff":
                    Presence?.Invoke((string)msg["event"], msg["payload"]);
                    break;
                case "phx_error":
                case "phx_close":
                    ws.Abort();
                    break;
            }
        }

        async Task Send(string t, string ev, JObject payload)
        {
            var socket = ws;
            var reference = Interlocked.Increment(ref nextRef).ToString();
            if (ev == "phx_join") joinRef = reference;
            var bytes = Encoding.UTF8.GetBytes(new JObject
            {
                ["topic"] = t,
                ["event"] = ev,
                ["payload"] = payload,
                ["ref"] = reference,
                ["join_ref"] = t == topic ? joinRef : null,
            }.ToString(Newtonsoft.Json.Formatting.None));
            await sendLock.WaitAsync(stop.Token);
            try
            {
                if (socket == null || socket != ws || socket.State != WebSocketState.Open)
                    throw new InvalidOperationException("The realtime connection closed.");
                await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, stop.Token);
            }
            finally { sendLock.Release(); }
        }

        void SetState(RealtimeState s)
        {
            if (State == s) return;
            State = s;
            StateChanged?.Invoke(s);
        }
    }
}
