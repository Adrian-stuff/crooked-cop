// The uGUI screens: Home, Lobby, the in-game HUD and the end screen. Built by the scene builder
// (Assets/_Project/Editor/SceneBuilder.cs); this script only fills them in from GameController
// and wires the buttons.
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CrookedCop.Audio;
using CrookedCop.Board;
using CrookedCop.Core;
using CrookedCop.Net;
using TMPro;
using UnityEngine;

namespace CrookedCop.UI
{
    public class GameUI : MonoBehaviour
    {
        [SerializeField] GameController game;
        [SerializeField] BoardInput boardInput;

        [Header("Screens")]
        [SerializeField] GameObject homePanel;
        [SerializeField] GameObject lobbyPanel;
        [SerializeField] GameObject hudPanel;
        [SerializeField] GameObject endPanel;
        [SerializeField] GameObject chatPanel;

        [Header("Home")]
        [SerializeField] TMP_InputField nameInput;
        [SerializeField] TMP_InputField codeInput;
        [SerializeField] UnityEngine.UI.Button createButton;
        [SerializeField] UnityEngine.UI.Button joinButton;

        [Header("Lobby")]
        [SerializeField] TMP_Text lobbyCode;
        [SerializeField] TMP_Text lobbyPlayers;
        [SerializeField] TMP_Text lobbyHint;
        [SerializeField] UnityEngine.UI.Button startButton;
        [SerializeField] UnityEngine.UI.Button lobbyLeaveButton;

        [Header("HUD")]
        [SerializeField] TMP_Text roundText;
        [SerializeField] TMP_Text phaseText;
        [SerializeField] UnityEngine.UI.Image phaseChip;
        [SerializeField] TMP_Text rosterText;
        [SerializeField] TMP_Text timerText;
        [SerializeField] TMP_Text goalText;
        [SerializeField] TMP_Text turnText;
        [SerializeField] TMP_Text envelopesText;
        [SerializeField] TMP_Text logText;
        [SerializeField] TMP_Text hoverText;
        [SerializeField] UnityEngine.UI.Button moveButton;
        [SerializeField] UnityEngine.UI.Button expressButton;
        [SerializeField] UnityEngine.UI.Button searchButton;
        [SerializeField] UnityEngine.UI.Button arrestButton;
        [SerializeField] UnityEngine.UI.Button finishButton;
        [SerializeField] UnityEngine.UI.Button hudLeaveButton;
        [SerializeField] UnityEngine.UI.Button zoomInButton;
        [SerializeField] UnityEngine.UI.Button zoomOutButton;
        [SerializeField] UnityEngine.UI.Button recenterButton;

        [Header("End")]
        [SerializeField] UnityEngine.UI.Image endBand;
        [SerializeField] TMP_Text endTitle;
        [SerializeField] TMP_Text endReason;
        [SerializeField] UnityEngine.UI.Button rematchButton;
        [SerializeField] UnityEngine.UI.Button endLeaveButton;

        [Header("Phase banner")]
        [SerializeField] CanvasGroup banner;
        [SerializeField] UnityEngine.UI.Image bannerBand;
        [SerializeField] TMP_Text bannerKicker;
        [SerializeField] TMP_Text bannerTitle;
        [SerializeField] TMP_Text bannerSub;

        [Header("Role card")]
        [SerializeField] GameObject roleCard;
        [SerializeField] UnityEngine.UI.Image roleImage;
        [SerializeField] TMP_Text roleTitle;
        [SerializeField] TMP_Text roleBody;
        [SerializeField] UnityEngine.UI.Button roleOkButton;
        [SerializeField] Sprite heisterArt;
        [SerializeField] Sprite traitorArt;
        [SerializeField] Sprite policeArt;

        [Header("Toast")]
        [SerializeField] TMP_Text toastText;

        float toastUntil;
        string bannerKey;          // the phase the banner last saw, so joining mid-phase shows none
        float bannerAt = -10f, bannerFor;
        int displayedSeconds = int.MinValue;
        HomeScreen home;
        RoomRulesPanel roomRules;
        TeamPings teamPings;
        CopsDevicePanel copsDevice;
        Vector2 envelopeInset;

        void Awake()
        {
            roomRules = gameObject.AddComponent<RoomRulesPanel>();
            roomRules.Initialize(game, startButton, lobbyLeaveButton, lobbyCode.font, nameInput);
            teamPings = gameObject.AddComponent<TeamPings>();
            teamPings.Initialize(game, moveButton, hoverText);
            home = homePanel.AddComponent<HomeScreen>();
            home.Initialize(nameInput, codeInput, createButton, joinButton, CreateRoom,
                () => game.JoinRoom(codeInput.text, nameInput.text), () => game.ConnectCopsDevice(codeInput.text));
            envelopeInset = envelopesText.rectTransform.offsetMin;
            copsDevice = gameObject.AddComponent<CopsDevicePanel>();
            copsDevice.Initialize(game, hudPanel.transform, hudLeaveButton, lobbyCode.font, envelopesText);
            ConfigurePhaseNotice();
            MotionPreferences.Refresh();
            startButton.onClick.AddListener(() => _ = game.StartGame());
            lobbyLeaveButton.onClick.AddListener(() => _ = game.Leave());
            moveButton.onClick.AddListener(() => game.ChooseMode(PickMode.Move));
            expressButton.onClick.AddListener(() => game.ChooseMode(PickMode.Express));
            searchButton.onClick.AddListener(() => game.ChooseMode(PickMode.Search));
            arrestButton.onClick.AddListener(() => game.ChooseMode(PickMode.Arrest));
            finishButton.onClick.AddListener(() => _ = game.FinishTurn());
            hudLeaveButton.onClick.AddListener(() => _ = game.Leave());
            zoomInButton.onClick.AddListener(() => boardInput.ZoomBy(0.85f));
            zoomOutButton.onClick.AddListener(() => boardInput.ZoomBy(1.18f));
            recenterButton.onClick.AddListener(boardInput.Recenter);
            rematchButton.onClick.AddListener(() => _ = game.Rematch());
            endLeaveButton.onClick.AddListener(() => _ = game.Leave());

            roleOkButton.onClick.AddListener(() => roleCard.SetActive(false));
        }

        void OnApplicationFocus(bool focused)
        {
            if (focused) MotionPreferences.Refresh();
        }

        void Start()
        {
            game.Changed += Redraw;
            game.Message += ShowGameMessage;
            game.RoleDealt += ShowRole;
            Redraw();
        }

        async Task CreateRoom()
        {
            await game.CreateRoom(nameInput.text);
            if (this != null && game.State == RunState.Lobby && game.IsHost) roomRules.Open();
        }

        void ShowGameMessage(string message)
        {
            if (game.IsCopsDevice) copsDevice.ShowError(message);
            else if (game.State == RunState.Home) home.ShowError(message);
            else ShowToast(message);
        }

        // The role card when roles are dealt (the web's RoleReveal).
        void ShowRole(Role role)
        {
            var v = game.View;
            switch (role)
            {
                case Role.Heister:
                    roleImage.sprite = heisterArt;
                    roleTitle.text = "You are a Heister";
                    roleBody.text = "Everyone knows who you are, but not where you are. Grab at least half of the Artifacts and escape through an Exit Station before time runs out.";
                    var partner = v?.Players.FirstOrDefault(p => p.Role == Role.Heister && p.Id != v.Me);
                    if (partner != null) roleBody.text += $"\nYour partner is <b>{partner.Name}</b> ({partner.Label}). Use the Heisters chat.";
                    break;
                case Role.Traitor:
                    roleImage.sprite = traitorArt;
                    roleTitle.text = "You are the Crooked Cop";
                    roleBody.text = "Act like a loyal officer. After each turn you'll get a tip-off with the Heisters' exact locations. Feed the team believable lies and don't get voted out.";
                    break;
                case Role.Police:
                    roleImage.sprite = policeArt;
                    roleTitle.text = "You are a Cop";
                    roleBody.text = "Track the Heisters with searches and clues, arrest both of them, and watch out: one of your fellow officers is lying to you.";
                    break;
                default:
                    return;
            }
            roleCard.SetActive(true);
        }

        public void ShowToast(string msg)
        {
            toastText.text = msg;
            toastText.transform.parent.gameObject.SetActive(true);
            toastUntil = Time.unscaledTime + 3.5f;
        }

        void Update()
        {
            if (toastText.transform.parent.gameObject.activeSelf && Time.unscaledTime > toastUntil)
                toastText.transform.parent.gameObject.SetActive(false);

            var left = game.SecondsLeft;
            var seconds = left.HasValue ? Mathf.CeilToInt(left.Value) : -1;
            if (seconds != displayedSeconds)
            {
                displayedSeconds = seconds;
                timerText.text = seconds < 0 ? "" : $"{seconds / 60}:{seconds % 60:00}";
                timerText.color = seconds >= 0 && seconds <= 10 ? Palette.Danger : Palette.Ink;
            }

            AnimateBanner();
        }

        // ---------- Phase banner ----------

        void ConfigurePhaseNotice()
        {
            var rect = (RectTransform)banner.transform;
            rect.anchorMin = new Vector2(0.29f, 0.68f);
            rect.anchorMax = new Vector2(0.71f, 0.68f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(0f, 128f);
            banner.blocksRaycasts = false;
            FitNoticeText(bannerKicker, 43f, 24f, 19f);
            FitNoticeText(bannerTitle, 6f, 52f, 45f);
            FitNoticeText(bannerSub, -39f, 32f, 22f);
        }

        static void FitNoticeText(TMP_Text text, float y, float height, float fontSize)
        {
            var rect = text.rectTransform;
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, y);
            rect.sizeDelta = new Vector2(-36f, height);
            text.enableAutoSizing = true;
            text.fontSizeMin = fontSize * 0.7f;
            text.fontSizeMax = fontSize;
            text.overflowMode = TextOverflowModes.Ellipsis;
        }

        // A band across the screen when a new phase starts, or your Police turn comes up (Panels.tsx PhaseBanner).
        void CheckBanner(View v)
        {
            var myPoliceTurn = v.Phase == Phase.Police && v.PoliceTurn == v.Me;
            var key = $"{v.Phase}:{v.Round}{(myPoliceTurn ? ":me" : "")}";
            if (bannerKey == null || game.State == RunState.Lobby) { bannerKey = key; bannerFor = 0f; return; }
            if (key == bannerKey) return;
            bannerKey = key;
            if (v.Phase == Phase.Setup || v.Phase == Phase.Lobby) return; // the role card covers setup

            var ended = v.Phase == Phase.Ended;
            bannerBand.color = ended ? (v.Winner == "heisters" ? Palette.BandHeister : Palette.BandPolice) : PhaseColor(v.Phase);
            bannerKicker.text = ended ? "FINAL VERDICT" : $"ROUND {v.Round} OF {v.Settings.MaxRounds}";
            bannerTitle.text = ended ? (v.Winner == "heisters" ? "The Heisters got away" : "Case closed")
                : myPoliceTurn ? "Your turn, Officer" : PhaseName(v.Phase);
            bannerSub.text = BannerSub(v);
            bannerAt = Time.unscaledTime;
            bannerFor = ended ? 2.8f : 1.65f;
        }

        void AnimateBanner()
        {
            var t = Time.unscaledTime - bannerAt;
            var on = t < bannerFor;
            if (banner.gameObject.activeSelf != on) banner.gameObject.SetActive(on);
            if (!on) return;
            var appear = Mathf.Clamp01(t / 0.16f);
            var fade = Mathf.Clamp01((bannerFor - t) / 0.18f);
            banner.alpha = MotionPreferences.Reduced ? 1f : Mathf.Min(appear, fade);
        }

        string BannerSub(View v)
        {
            var role = v.MyRole;
            var officer = role == Role.Police || role == Role.Traitor;
            switch (v.Phase)
            {
                case Phase.Heister: return role == Role.Heister ? "Your move. Slip through the network." : "The Heisters are on the move…";
                case Phase.Police: return v.PoliceTurn == v.Me ? "Move, then search or arrest." : officer ? "Officers take turns. Watch the board." : "The Police are closing in…";
                case Phase.Info: return role == Role.Heister ? "The Police compare notes…" : "Share what you found. Someone is lying.";
                case Phase.Ended: return v.EndReason ?? "";
                default: return "";
            }
        }

        static Color PhaseColor(Phase p) => p == Phase.Heister ? Palette.BandHeister : p == Phase.Police ? Palette.BandPolice
            : p == Phase.Info ? Palette.BandInfo : p == Phase.Ended ? Palette.BandEnded : Palette.BandSetup;

        void Redraw()
        {
            var s = game.State;
            homePanel.SetActive(s == RunState.Home);
            lobbyPanel.SetActive(s == RunState.Lobby);
            roomRules.RoomChanged();
            hudPanel.SetActive(s == RunState.Playing || s == RunState.Ended);
            endPanel.SetActive(s == RunState.Ended);
            chatPanel.SetActive(!game.IsCopsDevice && s != RunState.Home);
            if (s == RunState.Home || s == RunState.Lobby || game.IsCopsDevice) roleCard.SetActive(false);
            copsDevice.Refresh();

            var v = game.View;
            if (v == null) { bannerKey = null; bannerFor = 0f; return; }
            if (game.IsCopsDevice) { bannerKey = null; bannerFor = 0f; }
            else CheckBanner(v);
            if (s == RunState.Lobby) DrawLobby(v);
            if (s == RunState.Playing || s == RunState.Ended) DrawHud(v);
            if (s == RunState.Ended) DrawEnd(v);
        }

        void DrawLobby(View v)
        {
            lobbyCode.text = v.Code;
            var sb = new StringBuilder();
            foreach (var p in v.Players)
            {
                var seat = game.Seats.TryGetValue(p.Id, out var n) ? n : -1;
                sb.Append($"<color=#{ColorUtility.ToHtmlStringRGB(Palette.Seat(seat))}>●</color>  <noparse>{p.Name}</noparse>");
                if (p.Id == v.Me) sb.Append(" <color=#9AA3B2>(you)</color>");
                if (p.IsHost) sb.Append(" <color=#D4A24C>★ host</color>");
                if (p.WantsSpectate) sb.Append(" <color=#9AA3B2>· watching</color>");
                if (!p.Connected) sb.Append(" <color=#9AA3B2>· offline</color>");
                sb.AppendLine();
            }
            lobbyPlayers.text = sb.ToString();
            var seated = v.Players.Count(p => !p.WantsSpectate);
            lobbyHint.text = seated < 4
                ? $"Need {4 - seated} more to start (4 to 8 players). Share the code, or fill seats with bots:\n<color=#D4A24C>npm run bots:online -- {v.Code} {4 - seated}</color>"
                : game.IsHost ? "Everyone's here. Start when ready." : "Waiting for the host to start.";
            startButton.gameObject.SetActive(game.IsHost);
            startButton.interactable = seated >= 4;
        }

        void DrawHud(View v)
        {
            var me = game.Me;
            roundText.text = $"ROUND {Mathf.Max(v.Round, 1)} / {v.Settings.MaxRounds}";
            phaseText.text = PhaseName(v.Phase).ToUpperInvariant();
            phaseChip.color = PhaseColor(v.Phase);
            goalText.text = Goal(v, me);
            turnText.text = TurnLine(v, me);
            turnText.transform.parent.gameObject.SetActive(v.Phase != Phase.Ended);

            SetModeButton(moveButton, PickMode.Move);
            SetModeButton(expressButton, PickMode.Express);
            SetModeButton(searchButton, PickMode.Search);
            SetModeButton(arrestButton, PickMode.Arrest);
            finishButton.gameObject.SetActive(game.CanFinishTurn);
            finishButton.GetComponentInChildren<TMP_Text>().text = game.FinishTurnLabel;
            FitDock();

            // Envelopes: what this player has been told, newest first.
            var env = new StringBuilder();
            foreach (var e in (v.Envelopes ?? new System.Collections.Generic.List<Envelope>()).OrderByDescending(e => e.Round).Take(4))
            {
                env.AppendLine($"<b><color=#D4A24C>{e.Title}</color></b> <color=#9AA3B2>· round {e.Round}</color>");
                foreach (var line in e.Lines ?? new System.Collections.Generic.List<string>()) env.AppendLine(line);
                env.AppendLine();
            }
            envelopesText.text = env.Length > 0 ? env.ToString().TrimEnd() : "<color=#9AA3B2>No envelopes yet.</color>";
            envelopesText.rectTransform.offsetMin = game.IsCopsDevice ? envelopeInset + new Vector2(0, 117) : envelopeInset;

            var log = new StringBuilder();
            foreach (var l in (v.Log ?? new System.Collections.Generic.List<LogEntry>()).Skip(Mathf.Max(0, (v.Log?.Count ?? 0) - 12)))
                log.AppendLine($"<color={LogColor(l.Kind)}>{LogGlyph(l.Kind)}</color> <color=#9AA3B2>R{l.Round}</color>  {ColorNames(v, l.Text)}");
            logText.text = log.ToString().TrimEnd();

            rosterText.text = Roster(v);

            hoverText.text = game.HoveredStation != null ? Moves.StationLabel(game.Map, game.HoveredStation) : "";
            hoverText.transform.parent.gameObject.SetActive(hoverText.text.Length > 0);
        }

        // The dock hugs what it holds: as wide as its line or its buttons, and short when there are no buttons.
        void FitDock()
        {
            var dock = (RectTransform)turnText.transform.parent;
            var actions = (RectTransform)moveButton.transform.parent;
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(actions);
            var shown = actions.Cast<Transform>().Where(t => t.gameObject.activeSelf).ToList();
            var buttonsW = shown.Sum(t => ((RectTransform)t).sizeDelta.x) + Mathf.Max(0, shown.Count - 1) * 14f;
            var buttonsH = shown.Count == 0 ? 0f : shown.Max(t => ((RectTransform)t).sizeDelta.y);
            var textW = turnText.GetPreferredValues(turnText.text, 2000f, 60f).x;
            var w = Mathf.Clamp(Mathf.Max(textW, buttonsW) + 64f, 480f, 1000f);
            var h = buttonsH > 0f ? 20f + 40f + 12f + buttonsH + 18f : 76f;
            dock.sizeDelta = new Vector2(w, h);
            ((RectTransform)turnText.transform).anchoredPosition = new Vector2(0, buttonsH > 0f ? -38f : -h / 2f);
            ((RectTransform)turnText.transform).sizeDelta = new Vector2(w - 40f, 40f);
            actions.anchoredPosition = new Vector2(0, 18f);
            actions.sizeDelta = new Vector2(w - 40f, Mathf.Max(buttonsH, 1f));
        }

        // ---------- Players ----------

        // One entry per player, Heisters first (Panels.tsx PlayerList): seat colour, name, role where you
        // know it, then where they are and how they stand, and a tick once they're done this phase.
        string Roster(View v)
        {
            int Order(Role r) => r == Role.Heister ? 0 : r == Role.Police || r == Role.Traitor ? 1 : r == Role.Unknown ? 2 : 3;
            var sb = new StringBuilder();
            foreach (var p in v.Players.OrderBy(p => Order(p.Role)))
            {
                var seat = game.Seats.TryGetValue(p.Id, out var n) ? n : -1;
                var dim = p.Status != PlayerStatus.Active || !p.Connected;
                if (dim) sb.Append("<alpha=#88>");
                sb.Append($"<color=#{ColorUtility.ToHtmlStringRGB(Palette.Seat(seat))}>●</color> <b><noparse>{Short(p.Name, 14)}</noparse></b>");
                if (p.Id == v.Me) sb.Append("<color=#9AA3B2> (you)</color>");
                if (p.IsHost) sb.Append("<color=#D4A24C> ★</color>");
                sb.Append("  ").Append(RoleTag(p));
                if (ActsNow(v, p)) sb.Append(p.Done ? "<pos=92%><color=#6FD08C>✓</color>" : "<pos=92%><color=#9AA3B2>…</color>");
                sb.Append("\n<size=80%><color=#9AA3B2>    ").Append(Meta(v, p)).Append("</color></size>");
                if (dim) sb.Append("<alpha=#FF>");
                sb.Append("\n");
            }
            return sb.ToString().TrimEnd();
        }

        static Color Hex(string h) => ColorUtility.TryParseHtmlString(h, out var c) ? c : Color.magenta;

        static string Short(string s, int n) => s == null ? "" : s.Length > n ? s.Substring(0, n - 1) + "…" : s;

        static string RoleTag(PublicPlayer p)
        {
            switch (p.Role)
            {
                case Role.Heister: return $"<size=78%><color=#FF6B69>{p.Label} HEISTER</color></size>";
                case Role.Traitor: return "<size=78%><color=#6FD08C>CROOKED COP</color></size>";
                case Role.Police: return "<size=78%><color=#6FA4FF>POLICE</color></size>";
                case Role.Spectator: return "<size=78%><color=#9AA3B2>WATCHING</color></size>";
                default: return "";
            }
        }

        string Meta(View v, PublicPlayer p)
        {
            var parts = new System.Collections.Generic.List<string>();
            if (p.Station != null) parts.Add(Moves.StationLabel(game.Map, p.Station));
            else if (p.Role == Role.Heister && p.Status == PlayerStatus.Active)
            {
                string tip = null;
                if (v.Tipoff?.At != null && v.Tipoff.At.TryGetValue(p.Id, out var at) && at != null) tip = at;
                parts.Add(tip != null ? $"<color=#6FD08C>Tip-off R{v.Tipoff.Round}: {Moves.StationLabel(game.Map, tip)}</color>" : "Location unknown");
            }
            if (p.Role == Role.Heister && p.Carried.HasValue) parts.Add($"{p.Carried} carried");
            if (p.Status != PlayerStatus.Active) parts.Add(p.Status.ToString().ToLowerInvariant());
            if (p.SkipsPolice) parts.Add("sitting out");
            if (p.CannotArrest) parts.Add("no arrests");
            if (p.Cleared) parts.Add("<color=#6FD08C>cleared</color>");
            if (p.Afk) parts.Add("<color=#FF4D4D>AFK</color>");
            if (!p.Connected) parts.Add("offline");
            return parts.Count > 0 ? string.Join(" · ", parts) : "—";
        }

        static bool ActsNow(View v, PublicPlayer p)
        {
            if (p.Status != PlayerStatus.Active || p.Role == Role.Spectator) return false;
            switch (v.Phase)
            {
                case Phase.Setup: return true;
                case Phase.Heister: return p.Role == Role.Heister;
                case Phase.Info: return p.Role != Role.Heister;
                default: return false;
            }
        }

        static string LogGlyph(string kind) => kind switch
        {
            "arrest" => "!", "fail" => "×", "accuse" => "?", "expose" => "★", "announce" => "◆", "win" => "★", _ => "•",
        };

        static string LogColor(string kind) => kind switch
        {
            "arrest" => "#FF4D4D", "fail" => "#9AA3B2", "accuse" => "#D4A24C", "expose" => "#D4A24C", "announce" => "#4AA3FF", "win" => "#D4A24C", _ => "#5B6474",
        };

        // Player names in a line, picked out in their seat colours (Panels.tsx ColoredText).
        string ColorNames(View v, string text)
        {
            text = (text ?? "").Replace("<", "<\u200B");
            foreach (var p in v.Players.Where(p => !string.IsNullOrWhiteSpace(p.Name)).OrderByDescending(p => p.Name.Length))
            {
                var seat = game.Seats.TryGetValue(p.Id, out var n) ? n : -1;
                text = text.Replace(p.Name, $"<color=#{ColorUtility.ToHtmlStringRGB(Palette.Seat(seat))}>{p.Name}</color>");
            }
            return text;
        }

        void SetModeButton(UnityEngine.UI.Button b, PickMode m)
        {
            var can = game.CanChoose(m);
            b.gameObject.SetActive(can);
            var selected = !game.PickingPing && game.Mode == m;
            // Card buttons (Express, Search, Arrest) show their art and a gold frame when chosen.
            var frame = b.GetComponent<UnityEngine.UI.Outline>();
            if (frame != null)
            {
                frame.enabled = selected;
                b.transform.localScale = Vector3.one * (selected ? 1.06f : 1f);
                return;
            }
            // Chosen: a gold edge and gold label, so it can't be mistaken for the gold finish button.
            b.image.color = selected ? Hex("#2A2516") : Palette.Button;
            var line = b.transform.Find("Line");
            if (line != null) line.GetComponent<UnityEngine.UI.Image>().color = selected ? Palette.Accent : Palette.Line;
            b.GetComponentInChildren<TMP_Text>().color = selected ? Palette.Accent : Palette.Ink;
        }

        void DrawEnd(View v)
        {
            var mine = game.Me;
            var heisterSide = mine != null && (mine.Role == Role.Heister || mine.Role == Role.Traitor);
            var won = v.Winner == "heisters" ? heisterSide : v.Winner == "police" && mine != null && mine.Role == Role.Police;
            endTitle.text = v.Winner == "heisters" ? "The Heisters got away" : "The Police win";
            endBand.color = v.Winner == "heisters" ? Palette.BandHeister : Palette.BandPolice;
            endReason.text = (v.EndReason ?? "") + (mine != null && mine.Role != Role.Spectator
                ? (won ? "\n\n<size=120%><b><color=#D4A24C>You won.</color></b></size>" : "\n\n<size=120%><b><color=#9AA3B2>You lost.</color></b></size>") : "");
            rematchButton.gameObject.SetActive(game.IsHost);
        }

        static string PhaseName(Phase p)
        {
            switch (p)
            {
                case Phase.Setup: return "Setup";
                case Phase.Heister: return "Heister Phase";
                case Phase.Police: return "Police Phase";
                case Phase.Info: return "Information Phase";
                case Phase.Ended: return "Game over";
                default: return "Lobby";
            }
        }

        string Goal(View v, PublicPlayer me)
        {
            if (me == null) return "";
            var target = Moves.EscapeTarget(v.Settings);
            var exits = string.Join(" or ", (v.Exits ?? new System.Collections.Generic.List<string>()).Select(e => Moves.StationLabel(game.Map, e)));
            switch (me.Role)
            {
                case Role.Heister:
                    return $"<b>{me.Label} · Heister</b>  Escape through {exits} carrying {target} Artifacts. You have {me.Carried ?? 0}/{target}.";
                case Role.Traitor:
                    return $"<b>Crooked Cop</b>  Pose as an officer and help the Heisters escape. Taken: {v.AnnouncedTaken}";
                case Role.Police:
                    return $"<b>Officer</b>  Arrest every Heister by round {v.Settings.MaxRounds}. Taken: {v.AnnouncedTaken} · Arrests left: {v.ArrestsLeft}";
                default:
                    return "<b>Spectating</b>";
            }
        }

        string TurnLine(View v, PublicPlayer me)
        {
            if (v.Phase == Phase.Ended) return "";
            if (game.IsCopsDevice)
            {
                if (game.CopsRoute.Count > 0)
                    return "Tap the last stop to undo, or confirm your route.";
                if (game.Mode == PickMode.Move || game.Mode == PickMode.Express) return "Tap each stop, then confirm your route.";
                if (game.Mode == PickMode.Search || game.Mode == PickMode.Arrest) return "Tap a highlighted station.";
                return "Choose an action for this officer.";
            }
            if (game.PickingPing) return "Tap any station to ping the officers.";
            string Name(string id) => v.Players.FirstOrDefault(p => p.Id == id)?.Name ?? "someone";
            var myTurn = game.IsMyTurn;
            switch (v.Phase)
            {
                case Phase.Setup:
                    if (me?.Done == true) return "Locked in. Waiting for everyone else.";
                    return me?.Station == null ? "Tap a lit station to choose where you start." : $"Starting at {Moves.StationLabel(game.Map, me.Station)}. Tap another, or Lock in.";
                case Phase.Heister:
                    if (me?.Role == Role.Heister && myTurn) return Hint("Your move. Tap a lit station, or Stay put.");
                    return "The Heisters are moving…";
                case Phase.Police:
                    if (myTurn) return Hint(game.Mode == PickMode.None ? "Your turn. Pick Move, Express, Search or Arrest." : "Your turn. Tap a lit station.");
                    return v.PoliceTurn != null ? $"{Name(v.PoliceTurn)}'s turn." : "The Police are acting…";
                case Phase.Info:
                    return me != null && Moves.IsOfficer(me.Role) && !me.Done ? "Read your envelopes, then press Done." : "The officers are comparing notes…";
                default:
                    return "";
            }
        }

        string Hint(string s) => game.Mode switch
        {
            PickMode.Express => s + " <color=#D4A24C>Express: up to 5 stops.</color>",
            PickMode.Search => s + " <color=#4AA3FF>Search: sweeps the area around it.</color>",
            PickMode.Arrest => s + " <color=#FF4D4D>Arrest: catches every Heister there.</color>",
            _ => s,
        };
    }
}
