// The Unity counterpart of src/net/useSupabaseGame.ts. Put one on a GameObject in the first scene;
// it survives scene loads. UI and board scripts read View / Chat and listen to the events.
//
// It keeps the latest View (ignoring older revs), the chat, the server clock offset, the
// player's session (so a restart resumes the game) and the phase-timer ticks.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using CrookedCop.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CrookedCop.Net
{
    public class GameSession : MonoBehaviour
    {
        const string SessionKey = "crooked-cop-session";

        public static GameSession Instance { get; private set; }

        public View View { get; private set; }
        public List<ChatMessage> Chat { get; } = new List<ChatMessage>();
        public RealtimeState Connection { get; private set; } = RealtimeState.Closed;
        public long ClockOffsetMs { get; private set; } // server time minus local time
        public bool InRoom => api.Token != null;
        public bool Resuming { get; private set; }

        public long ServerNowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + ClockOffsetMs;

        // Seconds left in the current phase or turn, or null when there's no timer.
        public float? SecondsLeft => View?.Deadline is long d ? Mathf.Max(0, (d - ServerNowMs) / 1000f) : (float?)null;

        public event Action<View> ViewChanged;
        public event Action ChatChanged;
        public event Action<string> Error;
        public event Action<RealtimeState> ConnectionChanged;
        public event Action Left; // removed from the room, or left it
        public event Action<Scare> Scared; // a jump scare from the dev dashboard

        readonly ConcurrentQueue<Action> mainThread = new ConcurrentQueue<Action>();
        readonly System.Random jitter = new System.Random();
        GameApi api;
        RealtimeTopic realtime;
        int rev;
        long? tickDeadline; // the deadline the tick timer is set for
        float nextTickAt = float.MaxValue; // Time.realtimeSinceStartup

        void Awake()
        {
            if (Instance != null) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            api = new GameApi(new UnityHttp());
        }

        async void Start()
        {
            var saved = LoadSession();
            if (saved == null) return;
            Resuming = true;
            try { OnJoined(await api.Resume(saved.Code, saved.Token)); }
            catch (Exception) { ClearSession(); }
            finally { Resuming = false; }
        }

        void OnDestroy()
        {
            realtime?.Dispose();
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            // A script recompile during Play mode drops non-serialized state; stop until Play restarts.
            if (api == null) return;
            while (mainThread.TryDequeue(out var a)) a();
            UpdateTicks();
        }

        // ---------- What the UI calls ----------

        public Task Create(string name) => Run(async () => OnJoined(await api.Create(name)));
        public Task Join(string code, string name) => Run(async () => OnJoined(await api.Join(code.Trim().ToUpperInvariant(), name)));
        public Task Act(GameAction action) => Run(() => PostAction(action));

        public async Task<string> UpdateSettings(SettingsPatch settings)
        {
            try { await PostAction(GameAction.ChangeSettings(settings)); return null; }
            catch (GameApiException e) { return e.Message; }
        }

        async Task PostAction(GameAction action)
        {
            var token = api.Token;
            var view = await api.Act(action);
            if (view != null && token == api.Token) ApplyView(view);
        }
        public Task Kick(string playerId) => Run(() => api.Kick(playerId));
        public Task Swap(string seat, string withId) => Run(() => api.Swap(seat, withId));

        public Task Say(string channel, string text) => Run(async () =>
        {
            var msg = await api.Say(channel, text);
            if (msg != null) AddChat(msg);
        });

        public async Task Leave()
        {
            try { await api.Leave(); } catch (Exception) { /* leaving anyway */ }
            ResetRoom();
        }

        // ---------- Internals ----------

        async Task Run(Func<Task> fn)
        {
            try { await fn(); }
            catch (GameApiException e) { Error?.Invoke(e.Message); }
        }

        void OnJoined(Joined j)
        {
            SaveSession(j.Code, j.Token);
            rev = 0;
            ApplyView(j.View);
            Chat.Clear();
            if (j.Chat != null) Chat.AddRange(j.Chat);
            ChatChanged?.Invoke();
            Subscribe(j.Token);
        }

        void Subscribe(string token)
        {
            realtime?.Dispose();
            realtime = new RealtimeTopic(api.Url, api.Key, "cc-" + token);
            realtime.Broadcast += (ev, payload) => mainThread.Enqueue(() => OnBroadcast(token, ev, payload));
            realtime.StateChanged += s => mainThread.Enqueue(() => OnConnection(token, s));
            realtime.Start();
        }

        void OnConnection(string token, RealtimeState s)
        {
            if (token != api.Token) return; // an old subscription
            Connection = s;
            ConnectionChanged?.Invoke(s);
            // Catch up on anything missed while (re)connecting.
            if (s == RealtimeState.Joined) _ = CatchUp();
        }

        async Task CatchUp()
        {
            try
            {
                var j = await api.Resume(api.Code, api.Token);
                ApplyView(j.View);
                Chat.Clear();
                if (j.Chat != null) Chat.AddRange(j.Chat);
                ChatChanged?.Invoke();
            }
            catch (Exception) { /* the next push will bring us up to date */ }
        }

        void OnBroadcast(string token, string ev, JToken payload)
        {
            if (token != api.Token || payload == null) return;
            var json = JsonSerializer.Create(CrookedCopJson.Settings);
            switch (ev)
            {
                case "view":
                    ApplyView(payload.ToObject<View>(json));
                    break;
                case "chat":
                    AddChat(payload.ToObject<ChatMessage>(json));
                    break;
                case "chatHistory":
                    Chat.Clear();
                    Chat.AddRange(payload["msgs"]?.ToObject<List<ChatMessage>>(json) ?? new List<ChatMessage>());
                    ChatChanged?.Invoke();
                    break;
                case "left":
                    ResetRoom();
                    break;
                case "scare":
                    Scared?.Invoke(payload.ToObject<Scare>(json));
                    break;
            }
        }

        void ApplyView(View v)
        {
            if ((v.Rev ?? 0) < rev) return;
            rev = v.Rev ?? 0;
            View = v;
            ClockOffsetMs = v.ServerNow - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            ViewChanged?.Invoke(v);
        }

        void AddChat(ChatMessage msg)
        {
            if (Chat.Exists(m => m.Id == msg.Id)) return;
            Chat.Add(msg);
            ChatChanged?.Invoke();
        }

        // When a deadline passes, ask the server to advance: after a random 0.3-1.2s so clients
        // don't all call at once, then every 4s until a new view moves the deadline.
        void UpdateTicks()
        {
            var deadline = InRoom ? View?.Deadline : null;
            if (deadline != tickDeadline)
            {
                tickDeadline = deadline;
                nextTickAt = deadline is long d
                    ? Time.realtimeSinceStartup + Mathf.Max(0, (d - ServerNowMs) / 1000f) + 0.3f + (float)jitter.NextDouble() * 0.9f
                    : float.MaxValue;
            }
            if (Time.realtimeSinceStartup < nextTickAt) return;
            nextTickAt = Time.realtimeSinceStartup + 4f;
            _ = api.Tick().ContinueWith(_ => { /* errors ignored; the server ignores repeats */ });
        }

        void ResetRoom()
        {
            realtime?.Dispose();
            realtime = null;
            api.Forget();
            ClearSession();
            View = null;
            rev = 0;
            Chat.Clear();
            Connection = RealtimeState.Closed;
            Left?.Invoke();
        }

        // ---------- Saved session ----------

        class Saved { public string Code; public string Token; }

        static Saved LoadSession()
        {
            var s = PlayerPrefs.GetString(SessionKey, "");
            if (string.IsNullOrEmpty(s)) return null;
            try { return CrookedCopJson.Deserialize<Saved>(s); } catch { return null; }
        }

        static void SaveSession(string code, string token)
        {
            PlayerPrefs.SetString(SessionKey, CrookedCopJson.Serialize(new Saved { Code = code, Token = token }));
            PlayerPrefs.Save();
        }

        static void ClearSession()
        {
            PlayerPrefs.DeleteKey(SessionKey);
            PlayerPrefs.Save();
        }
    }
}
