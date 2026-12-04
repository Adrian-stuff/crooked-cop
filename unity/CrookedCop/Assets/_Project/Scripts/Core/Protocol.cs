// C# mirror of shared/types.ts: what the `game` edge function sends and accepts.
// Keep it in step with that file. JSON uses camelCase; CrookedCopJson.Settings handles the mapping.
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace CrookedCop.Core
{
    public static class CrookedCopJson
    {
        public static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            NullValueHandling = NullValueHandling.Ignore,
            Converters = { new StringEnumConverter(new CamelCaseNamingStrategy()) },
        };

        public static string Serialize(object o) => JsonConvert.SerializeObject(o, Settings);
        public static T Deserialize<T>(string json) => JsonConvert.DeserializeObject<T>(json, Settings);
    }

    public enum Role { Heister, Police, Traitor, Spectator, Unknown }
    public enum Phase { Lobby, Setup, Heister, Police, Info, Ended }
    public enum PlayerStatus { Active, Arrested, Escaped, Exposed }

    public class GameSettings
    {
        public int SetupSeconds;
        public int HeisterSeconds;
        public int PoliceSeconds;
        public int InfoSeconds;
        public int MaxRounds;
        public int ArtifactCount;
        public JToken HeisterCount; // "auto", 1 or 2
        public int SearchRange;
        public bool AllowDMs;
        public List<string> CustomExits;
    }

    // Partial<Settings>, for the host's settings action: only the fields set are sent.
    public class SettingsPatch
    {
        public int? SetupSeconds;
        public int? HeisterSeconds;
        public int? PoliceSeconds;
        public int? InfoSeconds;
        public int? MaxRounds;
        public int? ArtifactCount;
        public JToken HeisterCount;
        public int? SearchRange;
        public bool? AllowDMs;
        public List<string> CustomExits;
    }

    public class PublicPlayer
    {
        public string Id;
        public string Name;
        public bool IsHost;
        public bool Connected;
        public bool WantsSpectate;
        public Role Role;
        public string Label; // H1 / H2
        public PlayerStatus Status;
        public string Station;
        public int? Carried;
        public bool Done;
        public bool SkipsPolice;
        public string SkipReason; // "arrest" | "accused" | null
        public bool CannotArrest;
        public bool Moved;
        public string Acted; // "search" | "arrest" | "ultimate" | null
        public bool Cleared;
        public bool ExpressCooldown;
        public bool Afk;
        public bool UltimateUsed;
        public bool StealthUsed;
        public int? StealthUntil;
        public bool SabotageUsed;
        public bool Jammed;
    }

    public class Envelope
    {
        public string Id;
        public string To;
        public int Round;
        public string Kind; // search | traitor | clue | ultimate | sabotage
        public string Title;
        public List<string> Lines;
        public SearchResult Search;
        public List<TipResult> Tip;
        public ScanResult Scan;
    }

    public class SearchResult
    {
        public string Station;
        public List<string> Area;
        public List<string> HeistersNow;
        public List<Track> Tracks;
        public List<string> Hidden;
        public List<Taken> Taken;
        public string Clue;
    }

    public class Track { public string Station; public int Ago; }
    public class Taken { public string Station; public int Round; }

    public class ScanResult
    {
        public string Line;
        public string From;
        public List<string> Stations;
        public bool Found;
        public List<List<string>> Zones;
        public List<string> HeistersNow;
    }

    public class TipResult
    {
        public string Id;
        public string Label;
        public string Station;
        public PlayerStatus Status;
    }

    public class LogEntry
    {
        public int Id;
        public int Round;
        public string Kind; // info | arrest | fail | accuse | expose | announce | win
        public string Text;
    }

    public class Accusation
    {
        public string By;
        public string Target;
        public Dictionary<string, bool> Votes;
    }

    public class Reveal
    {
        public int Id;
        public int Round;
        public string Target;
        public bool Guilty;
    }

    // A jump scare sent from the dev dashboard (the game function's devScare).
    public class Scare
    {
        public string Id;
        public string Sound;  // clip ID, or "jumpscare" for older events
        public string Mode;   // "flash": sound and flash; "sound": sound only
        public bool Loud;     // turn the device's own volume up where the platform allows
    }

    public class Tipoff
    {
        public int Round;
        public Dictionary<string, string> At; // heister id -> station, null when no longer active
    }

    public class RoundAction
    {
        public string By;
        public string Kind; // move | search | arrest | ultimate | pass
        public string Station;
        public bool? Ok;
        public string Line;
    }

    public class TrailPoint { public int Round; public string Station; }

    // One player's view of the game. The server never puts hidden information in it.
    public class View
    {
        public int? Rev;
        public string Code;
        public long? StartedAt;
        public long? EndedAt;
        public string Me;
        public Role MyRole;
        public bool GodView;
        public GameSettings Settings;
        public Phase Phase;
        public int Round;
        public long? Deadline; // ms since epoch, server clock
        public long ServerNow;
        public List<PublicPlayer> Players;
        public Dictionary<string, int> Artifacts; // heisters, facilitator and end of game only
        public int AnnouncedTaken;
        public int ArrestsLeft;
        public List<string> Exits;
        public List<string> ExitMustClear;
        public Dictionary<string, int> ExitStreak;
        public Accusation Accusation;
        public bool AccusationUsed;
        public List<Envelope> Envelopes;
        public List<LogEntry> Log;
        public string Winner; // "heisters" | "police" | null
        public string EndReason;
        public Dictionary<string, List<TrailPoint>> Trails;
        public string PoliceTurn;
        public Reveal Reveal;
        public Tipoff Tipoff;
        public List<RoundAction> RoundActions;
        public int TakenThisRound;
        public bool UltimateUnlocked;

        public View WithEnvelopes(List<Envelope> envelopes)
        {
            var copy = (View)MemberwiseClone();
            copy.Envelopes = envelopes;
            return copy;
        }
    }

    public class ChatMessage
    {
        public string Id;
        public string Channel; // lobby | police | heisters | dm:<a>:<b>
        public string From;
        public string Name;
        public string Text;
        public long Ts;
    }

    // The Action union. Build one with the factory methods; unset fields are not sent.
    public class GameAction
    {
        public string Type;
        public SettingsPatch Settings;
        public bool? On;
        public string Station;
        public List<string> Path;
        public bool? Express;
        public string Line;
        public string Target;
        public bool? Yes;

        public static GameAction ChangeSettings(SettingsPatch s) => new GameAction { Type = "settings", Settings = s };
        public static GameAction Spectate(bool on) => new GameAction { Type = "spectate", On = on };
        public static GameAction Start() => new GameAction { Type = "start" };
        public static GameAction ChooseStart(string station) => new GameAction { Type = "chooseStart", Station = station };
        public static GameAction Move(List<string> path, bool express) => new GameAction { Type = "move", Path = path, Express = express };
        public static GameAction Search(string station) => new GameAction { Type = "search", Station = station };
        public static GameAction Arrest(string station) => new GameAction { Type = "arrest", Station = station };
        public static GameAction Ultimate(string line) => new GameAction { Type = "ultimate", Line = line };
        public static GameAction Stealth() => new GameAction { Type = "stealth" };
        public static GameAction Sabotage(string target) => new GameAction { Type = "sabotage", Target = target };
        public static GameAction EndTurn() => new GameAction { Type = "endTurn" };
        public static GameAction Accuse(string target) => new GameAction { Type = "accuse", Target = target };
        public static GameAction Vote(bool yes) => new GameAction { Type = "vote", Yes = yes };
        public static GameAction Ready() => new GameAction { Type = "ready" };
        public static GameAction Tick() => new GameAction { Type = "tick" };
        public static GameAction Rematch() => new GameAction { Type = "rematch" };
    }

    // Reply to create / join / resume.
    public class Joined
    {
        public string Code;
        public string PlayerId;
        public string Token;
        public View View;
        public List<ChatMessage> Chat;
    }
}
