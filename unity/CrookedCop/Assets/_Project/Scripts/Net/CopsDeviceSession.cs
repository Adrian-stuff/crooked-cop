using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CrookedCop.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CrookedCop.Net
{
    public enum CopsStage { Waiting, Turn, Reveal }

    // The browser facilitator owns the game and validates every action. This device only presents
    // the current officer's view and the new envelopes they received before passing the device.
    public sealed class CopsDeviceSession : IDisposable
    {
        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        const long HandoffMilliseconds = 10_000;
        const long ReplyMilliseconds = 8_000;
        readonly RealtimeTopic channel;
        readonly ConcurrentQueue<Action> incoming = new ConcurrentQueue<Action>();
        readonly HashSet<string> facilitatorRefs = new HashSet<string>();
        readonly HashSet<string> sealedEnvelopes = new HashSet<string>();
        Dictionary<string, View> cops;
        long revision;
        long clockOffset;
        long nextHello;
        long? hideAt;
        string officer;
        int officerRound;
        string request;
        long replyBy;
        bool requestedTurnEnd;
        bool needsSync = true;
        bool disposed;

        public string Code { get; }
        public View Display { get; private set; }
        public View TurnView { get; private set; }
        public CopsStage Stage { get; private set; }
        public RealtimeState Connection { get; private set; }
        public long? Paused { get; private set; }
        public bool FacilitatorOnline => facilitatorRefs.Count > 0;
        public bool Busy => request != null;
        public bool CanAct => Stage == CopsStage.Turn && TurnView != null && Connection == RealtimeState.Joined &&
            FacilitatorOnline && !needsSync && !Busy;
        public float? SecondsLeft => Paused is long paused ? Math.Max(0, paused) / 1000f
            : Display?.Deadline is long deadline ? Math.Max(0, deadline - UtcNow - clockOffset) / 1000f : (float?)null;
        public int? HandoffSeconds => hideAt is long end ? (int)Math.Ceiling(Math.Max(0, end - UtcNow) / 1000.0) : (int?)null;
        public string OfficerName => OfficerView?.Players?.FirstOrDefault(player => player.Id == officer)?.Name ?? "Officer";
        public IReadOnlyList<Envelope> NewEnvelopes => OfficerView?.Envelopes?
            .Where(envelope => !sealedEnvelopes.Contains(envelope.Id)).ToList() ?? new List<Envelope>();
        View OfficerView => officer != null && cops != null && cops.TryGetValue(officer, out var view) ? view : null;

        public event Action Changed;
        public event Action<string> Error;

        static long UtcNow => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public static string NormalizeCode(string code) => new string((code ?? "").ToUpperInvariant()
            .Where(character => Alphabet.IndexOf(character) >= 0).Take(6).ToArray());

        public CopsDeviceSession(string code, string url = GameApi.DefaultUrl, string key = GameApi.DefaultKey)
        {
            Code = code;
            channel = new RealtimeTopic(url, key, "cc-table-" + code, "cops-" + Guid.NewGuid().ToString("N"));
            channel.StateChanged += state => incoming.Enqueue(() => OnConnection(state));
            channel.Presence += (name, payload) => incoming.Enqueue(() => OnPresence(name, payload));
            channel.Broadcast += (name, payload) => incoming.Enqueue(() => OnBroadcast(name, payload));
        }

        public void Start() => channel.Start();

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            channel.Dispose();
        }

        // Called only from Unity's main thread, including every Changed and Error callback.
        public void Poll()
        {
            while (!disposed && incoming.TryDequeue(out var action)) action();
            if (disposed) return;
            var now = UtcNow;
            if (Busy && now >= replyBy)
            {
                request = null;
                Error?.Invoke("The facilitator didn't answer. Check the table before trying again.");
                AskForSync();
                Changed?.Invoke();
            }
            if (hideAt.HasValue && now >= hideAt.Value) Pass();
            if (Connection == RealtimeState.Joined && (needsSync || !FacilitatorOnline) && now >= nextHello) AskForSync();
        }

        public void Send(GameAction action)
        {
            if (!CanAct) return;
            var id = Guid.NewGuid().ToString("N");
            request = id;
            requestedTurnEnd = action.Type != "ultimate" && action.Type != "sabotage";
            replyBy = UtcNow + ReplyMilliseconds;
            Changed?.Invoke();
            _ = PublishAction(id, officer, action);
        }

        async Task PublishAction(string id, string asOfficer, GameAction action)
        {
            try
            {
                await channel.Publish("act", new JObject
                {
                    ["id"] = id, ["as"] = asOfficer, ["action"] = JObject.Parse(CrookedCopJson.Serialize(action)),
                });
            }
            catch (Exception)
            {
                incoming.Enqueue(() =>
                {
                    if (request != id) return;
                    request = null;
                    Error?.Invoke("Could not send the action. Check the connection to the facilitator.");
                    Changed?.Invoke();
                });
            }
        }

        public void Pass()
        {
            if (Stage != CopsStage.Reveal || !hideAt.HasValue) return;
            OpenCurrentTurn();
            Changed?.Invoke();
        }

        void OnConnection(RealtimeState state)
        {
            Connection = state;
            needsSync = true;
            facilitatorRefs.Clear();
            if (state == RealtimeState.Joined)
            {
                _ = IgnoreFailure(channel.Track(new JObject { ["kind"] = "cops" }));
                AskForSync();
            }
            Changed?.Invoke();
        }

        void OnPresence(string name, JToken payload)
        {
            if (payload is not JObject state) return;
            var wasOnline = FacilitatorOnline;
            if (name == "presence_state")
            {
                facilitatorRefs.Clear();
                ReadPresence(state["facilitator"], true);
            }
            else if (name == "presence_diff")
            {
                ReadPresence((state["leaves"] as JObject)?["facilitator"], false);
                ReadPresence((state["joins"] as JObject)?["facilitator"], true);
            }
            if (wasOnline != FacilitatorOnline)
            {
                if (FacilitatorOnline) AskForSync();
                Changed?.Invoke();
            }
        }

        void ReadPresence(JToken entry, bool joining)
        {
            if (entry is not JObject presence || presence["metas"] is not JArray metas) return;
            foreach (var meta in metas.OfType<JObject>())
            {
                var reference = (string)meta["phx_ref"];
                if (string.IsNullOrEmpty(reference)) continue;
                if (joining) facilitatorRefs.Add(reference);
                else facilitatorRefs.Remove(reference);
            }
        }

        void AskForSync()
        {
            nextHello = UtcNow + 3_000;
            if (Connection == RealtimeState.Joined) _ = IgnoreFailure(channel.Publish("hello", new JObject()));
        }

        static async Task IgnoreFailure(Task send)
        {
            try { await send; } catch (Exception) { /* The channel reconnects and will request another snapshot. */ }
        }

        void OnBroadcast(string name, JToken payload)
        {
            if (payload is not JObject obj) return;
            if (name == "result")
            {
                if (request == null || obj["id"]?.Type != JTokenType.String || (string)obj["id"] != request) return;
                request = null;
                var problem = obj["error"]?.Type == JTokenType.String ? (string)obj["error"] : null;
                if (problem != null) Error?.Invoke(problem);
                else if (requestedTurnEnd && Stage == CopsStage.Turn) BeginReveal();
                Changed?.Invoke();
                return;
            }
            if (name != "sync" || obj["rev"]?.Type != JTokenType.Integer || (long)obj["rev"] <= revision) return;
            View display;
            Dictionary<string, View> views;
            long? paused;
            try
            {
                var json = JsonSerializer.Create(CrookedCopJson.Settings);
                display = obj["display"]?.ToObject<View>(json);
                views = obj["cops"]?.ToObject<Dictionary<string, View>>(json);
                paused = obj["paused"]?.Type == JTokenType.Integer ? (long?)obj["paused"] : null;
            }
            catch (JsonException) { return; }
            if (display?.Settings == null || display.Players == null) return;
            revision = (long)obj["rev"];
            needsSync = false;
            Display = display;
            cops = views;
            Paused = paused;
            if (Display.ServerNow > 0) clockOffset = Display.ServerNow - UtcNow;

            if (Stage == CopsStage.Turn && !SameTurn()) BeginReveal();
            else if (Stage == CopsStage.Reveal) SettleReveal();
            else if (Stage == CopsStage.Waiting) OpenCurrentTurn();
            if (Stage == CopsStage.Turn) UpdateTurnView();
            Changed?.Invoke();
        }

        bool SameTurn() => Display?.Phase == Phase.Police && Display.PoliceTurn == officer && Display.Round == officerRound &&
            OfficerView is View view && view.Me == officer && Moves.IsOfficer(view.MyRole) &&
            view.Players?.Any(player => player.Id == officer && !player.Done) == true;

        void OpenCurrentTurn()
        {
            officer = Display?.Phase == Phase.Police ? Display.PoliceTurn : null;
            officerRound = Display?.Round ?? 0;
            hideAt = null;
            request = null;
            sealedEnvelopes.Clear();
            if (!SameTurn())
            {
                Stage = CopsStage.Waiting;
                TurnView = null;
                return;
            }
            Stage = CopsStage.Turn;
            foreach (var envelope in OfficerView.Envelopes ?? Enumerable.Empty<Envelope>()) sealedEnvelopes.Add(envelope.Id);
            UpdateTurnView();
        }

        void UpdateTurnView()
        {
            TurnView = OfficerView?.WithEnvelopes(NewEnvelopes.ToList());
        }

        void BeginReveal()
        {
            request = null;
            Stage = CopsStage.Reveal;
            TurnView = null;
            SettleReveal();
        }

        void SettleReveal()
        {
            if (!hideAt.HasValue && !SameTurn()) hideAt = UtcNow + HandoffMilliseconds;
        }

    }
}
