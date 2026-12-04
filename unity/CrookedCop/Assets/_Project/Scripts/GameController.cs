// The one owner of run state on this device: which screen we're on, what the player is picking,
// and what a tap on the board means. It turns taps and buttons into server actions through
// GameSession; the server decides everything else. UI and board subscribe to its events.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CrookedCop.Board;
using CrookedCop.Core;
using CrookedCop.Net;
using UnityEngine;

namespace CrookedCop
{
    public enum RunState { Home, Lobby, Playing, Ended, CopsWaiting }

    public class GameController : MonoBehaviour
    {
        [SerializeField] BoardView board;
        [SerializeField] BoardInput input;

        public RunState State { get; private set; } = RunState.Home;
        public PickMode Mode { get; private set; } = PickMode.None;
        public bool PickingPing { get; private set; }
        public CopsDeviceSession CopsDevice { get; private set; }
        public bool IsCopsDevice => CopsDevice != null;
        public View View => IsCopsDevice ? CopsDevice.TurnView : session?.View;
        public float? SecondsLeft => IsCopsDevice ? CopsDevice.SecondsLeft : session?.SecondsLeft;
        public IReadOnlyList<string> CopsRoute => copsRoute;
        public PublicPlayer Me => View == null ? null : Moves.Me(View);
        public MapData Map => board.Map;
        public string HoveredStation { get; private set; }
        public Dictionary<string, int> Seats { get; } = new Dictionary<string, int>();

        public event Action<RunState> StateChanged;
        public event Action Changed;                 // view, mode or hover changed: redraw
        public event Action<string> Message;         // errors and notices for the toast
        public event Action TurnStarted;             // the game is now waiting on you
        public event Action<Role> RoleDealt;         // a new game started and dealt you this role

        GameSession session;
        readonly List<string> copsRoute = new List<string>();
        View shownCopsView;
        int previousSleepTimeout;
        Phase? lastPhase;
        int lastRound = -1;
        string lastTurn;
        string lastMyStation;
        bool wasMyTurn;
        Role? dealt;

        void Start()
        {
            session = GameSession.Instance;
            if (session == null)
            {
                Debug.LogError("GameController needs a GameSession in the scene.");
                return;
            }
            session.ViewChanged += OnView;
            session.Left += OnLeft;
            session.Error += e => Message?.Invoke(e);
            input.StationTapped += PickStation;
            input.StationHovered += id => { HoveredStation = id; Changed?.Invoke(); };
            if (session.View != null) OnView(session.View);
            else SetState(RunState.Home);
        }

        void OnDestroy()
        {
            DisconnectCopsDevice();
            if (session == null) return;
            session.ViewChanged -= OnView;
            session.Left -= OnLeft;
        }

        // ---------- Screens ----------

        public Task CreateRoom(string name) => session.Create(CleanName(name));
        public Task JoinRoom(string code, string name) => session.Join(code, CleanName(name));
        public Task StartGame() => session.Act(GameAction.Start());
        public Task<string> UpdateRoomSettings(SettingsPatch settings) => session.UpdateSettings(settings);
        public Task Rematch() => session.Act(GameAction.Rematch());
        public Task Leave()
        {
            if (!IsCopsDevice) return session.Leave();
            DisconnectCopsDevice();
            OnLeft();
            return Task.CompletedTask;
        }

        public Task ConnectCopsDevice(string code)
        {
            if (State != RunState.Home || session.Resuming || session.InRoom) return Task.CompletedTask;
            var normalized = CopsDeviceSession.NormalizeCode(code);
            if (normalized.Length != 6) return Task.CompletedTask;
            CopsDevice = new CopsDeviceSession(normalized);
            CopsDevice.Changed += OnCopsChanged;
            CopsDevice.Error += ShowDeviceError;
            previousSleepTimeout = Screen.sleepTimeout;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            SetState(RunState.CopsWaiting);
            CopsDevice.Start();
            return Task.CompletedTask;
        }

        void Update() => CopsDevice?.Poll();

        void DisconnectCopsDevice()
        {
            if (!IsCopsDevice) return;
            CopsDevice.Changed -= OnCopsChanged;
            CopsDevice.Error -= ShowDeviceError;
            CopsDevice.Dispose();
            CopsDevice = null;
            shownCopsView = null;
            copsRoute.Clear();
            Screen.sleepTimeout = previousSleepTimeout;
        }

        void ShowDeviceError(string error) => Message?.Invoke(error);

        void OnCopsChanged()
        {
            var view = CopsDevice.TurnView;
            if (view == null)
            {
                Mode = PickMode.None;
                copsRoute.Clear();
                if (shownCopsView != null) ClearBoard();
                shownCopsView = null;
                lastPhase = null;
                wasMyTurn = false;
                SetState(RunState.CopsWaiting);
            }
            else if (shownCopsView != view)
            {
                shownCopsView = view;
                OnView(view);
            }
            else
            {
                RefreshMarks();
                Changed?.Invoke();
            }
        }

        void ClearBoard()
        {
            board.SetMarks(null);
            board.ShowView(new View { Players = new List<PublicPlayer>(), Exits = new List<string>(), Phase = Phase.Lobby }, Seats);
            input.SetFollowTarget(null, false);
        }

        static string CleanName(string n) => string.IsNullOrWhiteSpace(n) ? "Player" : n.Trim();

        void OnLeft()
        {
            Mode = PickMode.None;
            ClearBoard();
            SetState(RunState.Home);
        }

        void SetState(RunState s)
        {
            if (s != RunState.Playing) PickingPing = false;
            if (State == s) { Changed?.Invoke(); return; }
            State = s;
            if (s == RunState.Home) input.SetFollowTarget(null, false);
            StateChanged?.Invoke(s);
            Changed?.Invoke();
        }

        void OnView(View v)
        {
            Seats.Clear();
            var seat = 0;
            foreach (var p in v.Players.Where(p => p.Role != Role.Spectator)) Seats[p.Id] = seat++;

            // A new phase, round or turn starts a fresh pick.
            if (v.Phase != lastPhase || v.Round != lastRound || v.PoliceTurn != lastTurn)
            {
                copsRoute.Clear();
                PickingPing = false;
                lastPhase = v.Phase;
                lastRound = v.Round;
                lastTurn = v.PoliceTurn;
                Mode = DefaultMode(v);
            }
            else if (!ModeAllowed(v, Mode)) Mode = PickMode.None;
            if (!CanPing) PickingPing = false;

            board.ShowView(v, Seats);
            RefreshMarks();
            FollowMe();

            // A freshly dealt role (once per game) and the start of each of your turns.
            var me = Me;
            if (v.Phase == Phase.Lobby) dealt = null;
            else if (dealt == null && me != null && me.Role != Role.Unknown)
            {
                // Only while roles are fresh: resuming into a game under way doesn't replay the reveal.
                dealt = me.Role;
                if (v.Phase == Phase.Setup) RoleDealt?.Invoke(me.Role);
            }
            var mine = IsMyTurn || (v.Phase == Phase.Info && me != null && Moves.IsOfficer(me.Role) && !me.Done);
            if (mine && !wasMyTurn) TurnStarted?.Invoke();
            wasMyTurn = mine;
            SetState(v.Phase == Phase.Lobby ? RunState.Lobby : v.Phase == Phase.Ended ? RunState.Ended : RunState.Playing);
        }

        // The camera follows your token; it picks it up again when you move or your turn starts.
        void FollowMe()
        {
            var me = Me;
            Vector3? at = me != null && board.Pawns.TryGetValue(me.Id, out var pawn) ? pawn.Target : (Vector3?)null;
            var moved = me?.Station != lastMyStation;
            lastMyStation = me?.Station;
            input.SetFollowTarget(at, moved || (IsMyTurn && !wasMyTurn));
        }

        // ---------- What the player can do now ----------

        public bool IsMyTurn
        {
            get
            {
                var v = View; var me = Me;
                if ((IsCopsDevice && !CopsDevice.CanAct) || v == null || me == null || me.Done || !Moves.ActsThisPhase(v.Phase, me)) return false;
                if (v.Phase == Phase.Police) return v.PoliceTurn == me.Id && !me.Moved && me.Acted == null;
                return v.Phase == Phase.Heister || v.Phase == Phase.Setup || v.Phase == Phase.Info;
            }
        }

        public bool IsHost => Me?.IsHost == true;

        public bool CanPing => !IsCopsDevice && State == RunState.Playing && Me is PublicPlayer player &&
            Moves.IsOfficer(player.Role) && player.Status != PlayerStatus.Exposed;

        public void TogglePing()
        {
            if (!CanPing) return;
            PickingPing = !PickingPing;
            RefreshMarks();
            Changed?.Invoke();
        }

        public void HighlightPing(string station, Color color, float seconds)
        {
            if (board.Stations.TryGetValue(station, out var marker)) marker.ShowPing(color, seconds);
        }

        public void ClearPingHighlights()
        {
            foreach (var marker in board.Stations.Values) marker.ClearPing();
        }

        public bool CanUseExpress
        {
            get
            {
                var me = Me;
                if (me == null || !me.ExpressCooldown) return true;
                return View.Phase == Phase.Police && View.UltimateUnlocked; // Pursuit lifts the officers' recharge
            }
        }

        PickMode DefaultMode(View v)
        {
            if (IsCopsDevice) return PickMode.None;
            var me = Moves.Me(v);
            if (me == null || me.Done || !Moves.ActsThisPhase(v.Phase, me)) return PickMode.None;
            if (v.Phase == Phase.Setup) return PickMode.Start;
            if (v.Phase == Phase.Heister) return PickMode.Move;
            if (v.Phase == Phase.Police && v.PoliceTurn == me.Id) return PickMode.Move;
            return PickMode.None;
        }

        bool ModeAllowed(View v, PickMode m)
        {
            if (m == PickMode.None) return true;
            if (!IsMyTurn) return false;
            switch (m)
            {
                case PickMode.Start: return v.Phase == Phase.Setup;
                case PickMode.Move: return v.Phase == Phase.Heister || v.Phase == Phase.Police;
                case PickMode.Express: return (v.Phase == Phase.Heister || v.Phase == Phase.Police) && CanUseExpress;
                case PickMode.Search: return v.Phase == Phase.Police;
                case PickMode.Arrest: return v.Phase == Phase.Police && !(Me?.CannotArrest ?? true) && v.ArrestsLeft > 0;
                default: return false;
            }
        }

        public bool CanChoose(PickMode m) => View != null && ModeAllowed(View, m) && m != PickMode.None;

        public void ChooseMode(PickMode m)
        {
            if (!CanChoose(m)) return;
            Mode = Mode == m && !PickingPing ? PickMode.None : m;
            copsRoute.Clear();
            PickingPing = false;
            RefreshMarks();
            Changed?.Invoke();
        }

        // Every station the current mode can reach in one action.
        public HashSet<string> Targets()
        {
            var v = View;
            var result = new HashSet<string>();
            if (v == null || Mode == PickMode.None || PickingPing || (IsCopsDevice && !CopsDevice.CanAct)) return result;
            if (IsCopsDevice)
            {
                result.UnionWith(Moves.Candidates(Map, v, Mode, copsRoute));
                return result;
            }
            if (Mode == PickMode.Move || Mode == PickMode.Express)
            {
                void Walk(List<string> path)
                {
                    foreach (var st in Moves.Candidates(Map, v, Mode, path))
                    {
                        result.Add(st);
                        Walk(new List<string>(path) { st });
                    }
                }
                Walk(new List<string>());
                return result;
            }
            foreach (var st in Moves.Candidates(Map, v, Mode, new List<string>())) result.Add(st);
            return result;
        }

        void RefreshMarks()
        {
            var color = Mode == PickMode.Search ? Palette.Search : Mode == PickMode.Arrest ? Palette.Arrest : Palette.Candidate;
            var marks = Targets().ToDictionary(id => id, _ => color);
            foreach (var station in copsRoute) marks[station] = Palette.Ink;
            board.SetMarks(marks, Mode == PickMode.Start);
        }

        // The verb: one tap on a station does what the chosen mode says.
        public void PickStation(string id)
        {
            if (PickingPing)
            {
                if (!CanPing || Map.StationById(id) == null) return;
                TogglePing();
                _ = session.Say("police", $"Pointing at {Moves.StationLabel(Map, id)} [ping:{id}]");
                return;
            }
            var v = View;
            if (v == null || Mode == PickMode.None) return;
            if (IsCopsDevice && !CopsDevice.CanAct) return;
            if (IsCopsDevice && copsRoute.Count > 0 && copsRoute[copsRoute.Count - 1] == id)
            {
                copsRoute.RemoveAt(copsRoute.Count - 1);
                RefreshMarks();
                Changed?.Invoke();
                return;
            }
            if (!Targets().Contains(id))
            {
                Message?.Invoke($"{Moves.StationLabel(Map, id)} is out of reach for that.");
                return;
            }
            switch (Mode)
            {
                case PickMode.Start:
                    _ = session.Act(GameAction.ChooseStart(id));
                    break;
                case PickMode.Move:
                case PickMode.Express:
                {
                    if (IsCopsDevice) { copsRoute.Add(id); break; }
                    var path = Moves.PathTo(Map, v, Mode, id);
                    if (path == null) return;
                    _ = session.Act(GameAction.Move(path, Mode == PickMode.Express));
                    Mode = PickMode.None;
                    break;
                }
                case PickMode.Search:
                    SendTurnAction(GameAction.Search(id));
                    Mode = PickMode.None;
                    break;
                case PickMode.Arrest:
                    SendTurnAction(GameAction.Arrest(id));
                    Mode = PickMode.None;
                    break;
            }
            RefreshMarks();
            Changed?.Invoke();
        }

        void SendTurnAction(GameAction action)
        {
            if (IsCopsDevice) CopsDevice.Send(action);
            else _ = session.Act(action);
        }

        public void SendCopsSpecialAction(GameAction action)
        {
            if (!IsCopsDevice || !IsMyTurn) return;
            Mode = PickMode.None;
            copsRoute.Clear();
            RefreshMarks();
            CopsDevice.Send(action);
        }

        // Lock in a start (setup), stay put / pass (Heister and Police turns), or done (Information Phase).
        public Task FinishTurn()
        {
            var v = View;
            if (v == null) return Task.CompletedTask;
            if (IsCopsDevice)
            {
                if (!IsMyTurn) return Task.CompletedTask;
                var action = copsRoute.Count > 0
                    ? GameAction.Move(new List<string>(copsRoute), Mode == PickMode.Express)
                    : GameAction.EndTurn();
                Mode = PickMode.None;
                copsRoute.Clear();
                RefreshMarks();
                CopsDevice.Send(action);
                return Task.CompletedTask;
            }
            PickingPing = false;
            Mode = PickMode.None;
            RefreshMarks();
            return v.Phase == Phase.Setup || v.Phase == Phase.Info ? session.Act(GameAction.Ready()) : session.Act(GameAction.EndTurn());
        }

        public string FinishTurnLabel
        {
            get
            {
                if (IsCopsDevice && copsRoute.Count > 0) return "Confirm route";
                switch (View?.Phase)
                {
                    case Phase.Setup: return "Lock in";
                    case Phase.Heister: return "Stay put";
                    case Phase.Police: return "Pass";
                    case Phase.Info: return "Done";
                    default: return "End turn";
                }
            }
        }

        public bool CanFinishTurn
        {
            get
            {
                if (IsCopsDevice) return IsMyTurn;
                var v = View; var me = Me;
                if (v == null || me == null || me.Done || !Moves.ActsThisPhase(v.Phase, me)) return false;
                if (v.Phase == Phase.Setup) return me.Station != null;
                if (v.Phase == Phase.Police) return v.PoliceTurn == me.Id;
                return v.Phase == Phase.Heister || v.Phase == Phase.Info;
            }
        }
    }
}
