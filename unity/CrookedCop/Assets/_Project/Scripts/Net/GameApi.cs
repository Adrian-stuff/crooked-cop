// HTTP calls to the existing Supabase `game` edge function, the same ones src/net/useSupabaseGame.ts makes.
// The server stays authoritative: it runs shared/engine.ts and returns only this player's view.
//
// Pushed updates (views, chat) arrive separately on RealtimeTopic; GameSession ties the two together.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CrookedCop.Core;
using Newtonsoft.Json.Linq;

namespace CrookedCop.Net
{
    public class GameApiException : Exception
    {
        public GameApiException(string message) : base(message) { }
    }

    public struct HttpReply
    {
        public bool Ok; // 2xx
        public string Text;
    }

    // How requests are sent: UnityHttp in the game, HttpClient in tests outside Unity.
    public interface IHttpPost
    {
        Task<HttpReply> Post(string url, string json, IDictionary<string, string> headers);
    }

    public class GameApi
    {
        // Public values, also built into the web client (src/net/config.ts). Every table is
        // service-role only, so the publishable key grants nothing beyond calling the function.
        public const string DefaultUrl = "https://hxoubdwmvrecptxzrzzp.supabase.co";
        public const string DefaultKey = "sb_publishable_gC2G4XKMyYm2OvOZiazl1A_6S0U-3_5";

        readonly IHttpPost http;

        public GameApi(IHttpPost http, string url = DefaultUrl, string key = DefaultKey)
        {
            this.http = http;
            Url = url.TrimEnd('/');
            Key = key;
        }

        public string Url { get; }
        public string Key { get; }

        public string Code { get; private set; }
        public string Token { get; private set; }

        public async Task<Joined> Create(string name) => Remember(await Call<Joined>(new JObject { ["op"] = "create", ["name"] = name }));

        public async Task<Joined> Join(string code, string name) =>
            Remember(await Call<Joined>(new JObject { ["op"] = "join", ["code"] = code, ["name"] = name }));

        public async Task<Joined> Resume(string code, string token) =>
            Remember(await Call<Joined>(new JObject { ["op"] = "resume", ["code"] = code, ["token"] = token }));

        public async Task<View> Act(GameAction action)
        {
            var body = Session("action");
            body["action"] = JObject.Parse(CrookedCopJson.Serialize(action));
            var reply = await Call<JObject>(body);
            return reply["view"]?.ToObject<View>(Newtonsoft.Json.JsonSerializer.Create(CrookedCopJson.Settings));
        }

        // Call once the view's deadline has passed; the server ignores repeats.
        public Task Tick() => Call<JObject>(Session("tick"));

        public async Task<ChatMessage> Say(string channel, string text)
        {
            var body = Session("chat");
            body["channel"] = channel;
            body["text"] = text;
            var reply = await Call<JObject>(body);
            return reply["msg"]?.ToObject<ChatMessage>(Newtonsoft.Json.JsonSerializer.Create(CrookedCopJson.Settings));
        }

        public Task Kick(string playerId)
        {
            var body = Session("kick");
            body["playerId"] = playerId;
            return Call<JObject>(body);
        }

        public Task Swap(string seat, string withId)
        {
            var body = Session("swap");
            body["seat"] = seat;
            body["with"] = withId;
            return Call<JObject>(body);
        }

        public async Task Leave()
        {
            if (Token != null) await Call<JObject>(Session("leave"));
            Code = Token = null;
        }

        // Drops the session without telling the server (after being removed from the room).
        public void Forget() => Code = Token = null;

        Joined Remember(Joined j)
        {
            Code = j.Code;
            Token = j.Token;
            return j;
        }

        JObject Session(string op)
        {
            if (Token == null) throw new GameApiException("Not in a room.");
            return new JObject { ["op"] = op, ["code"] = Code, ["token"] = Token };
        }

        async Task<T> Call<T>(JObject body)
        {
            HttpReply reply;
            try
            {
                reply = await http.Post(Url + "/functions/v1/game", body.ToString(Newtonsoft.Json.Formatting.None), new Dictionary<string, string>
                {
                    ["apikey"] = Key,
                    ["Authorization"] = "Bearer " + Key,
                });
            }
            catch (Exception)
            {
                throw new GameApiException("Could not reach the game server.");
            }
            if (!reply.Ok)
            {
                // Game errors come back as HTTP 400 with { error }.
                string message = "Could not reach the game server.";
                try { message = (string)JObject.Parse(reply.Text)["error"] ?? message; } catch { /* not JSON */ }
                throw new GameApiException(message);
            }
            return CrookedCopJson.Deserialize<T>(reply.Text);
        }
    }
}
