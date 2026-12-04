// The uGUI screens: Home, Lobby, the in-game HUD and the end screen. Built by the scene builder
// (Assets/_Project/Editor/SceneBuilder.cs); this script only fills them in from GameController
// and wires the buttons.
using System.Linq;
using System.Text;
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
        [SerializeField] TMP_Text phaseText;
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
        [SerializeField] TMP_Text endTitle;
        [SerializeField] TMP_Text endReason;
        [SerializeField] UnityEngine.UI.Button rematchButton;
        [SerializeField] UnityEngine.UI.Button endLeaveButton;

        [Header("Sound")]
        [SerializeField] UnityEngine.UI.Button musicButton;
        [SerializeField] UnityEngine.UI.Button effectsButton;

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

        const string NameKey = "crooked-cop-name";
        float toastUntil;

        void Awake()
        {
            createButton.onClick.AddListener(() => _ = game.CreateRoom(nameInput.text));
            joinButton.onClick.AddListener(() =>
            {
                if (string.IsNullOrWhiteSpace(codeInput.text)) { ShowToast("Type the 4-letter room code first."); return; }
                _ = game.JoinRoom(codeInput.text, nameInput.text);
            });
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
            musicButton.onClick.AddListener(() => { var s = SoundDirector.Instance; if (s != null) s.SetMusic(!s.Music); });
            effectsButton.onClick.AddListener(() => { var s = SoundDirector.Instance; if (s != null) s.SetEffects(!s.Effects); });

            nameInput.text = PlayerPrefs.GetString(NameKey, "");
            nameInput.onEndEdit.AddListener(n => { PlayerPrefs.SetString(NameKey, n); PlayerPrefs.Save(); });
            codeInput.onValidateInput = (text, index, c) => char.IsLetter(c) && text.Length < 4 ? char.ToUpperInvariant(c) : '\0';
        }

        void Start()
        {
            game.StateChanged += _ => Redraw();
            game.Changed += Redraw;
            game.Message += ShowToast;
            game.RoleDealt += ShowRole;
            if (SoundDirector.Instance != null) SoundDirector.Instance.Changed += DrawSound;
            DrawSound();
            Redraw();
        }

        void DrawSound()
        {
            var s = SoundDirector.Instance;
            musicButton.GetComponentInChildren<TMP_Text>().text = s == null || s.Music ? "♪ On" : "♪ Off";
            effectsButton.GetComponentInChildren<TMP_Text>().text = s == null || s.Effects ? "FX On" : "FX Off";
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

            var left = GameSession.Instance != null ? GameSession.Instance.SecondsLeft : null;
            timerText.text = left.HasValue ? $"{Mathf.FloorToInt(left.Value / 60f)}:{Mathf.FloorToInt(left.Value % 60f):00}" : "";
            timerText.color = left.HasValue && left.Value <= 10f ? Palette.Danger : Palette.Ink;
        }

        void Redraw()
        {
            var s = game.State;
            homePanel.SetActive(s == RunState.Home);
            lobbyPanel.SetActive(s == RunState.Lobby);
            hudPanel.SetActive(s == RunState.Playing || s == RunState.Ended);
            endPanel.SetActive(s == RunState.Ended);
            chatPanel.SetActive(s != RunState.Home);
            if (s == RunState.Home || s == RunState.Lobby) roleCard.SetActive(false);

            var v = game.View;
            if (v == null) return;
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
                sb.Append($"<color=#{ColorUtility.ToHtmlStringRGB(Palette.Seat(seat))}>●</color> {p.Name}");
                if (p.IsHost) sb.Append(" <color=#9AA3B2>(host)</color>");
                if (p.Id == v.Me) sb.Append(" <color=#9AA3B2>(you)</color>");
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
            phaseText.text = $"Round {Mathf.Max(v.Round, 1)} of {v.Settings.MaxRounds} · {PhaseName(v.Phase)}";
            goalText.text = Goal(v, me);
            turnText.text = TurnLine(v, me);
            turnText.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(turnText.text));

            SetModeButton(moveButton, PickMode.Move);
            SetModeButton(expressButton, PickMode.Express);
            SetModeButton(searchButton, PickMode.Search);
            SetModeButton(arrestButton, PickMode.Arrest);
            finishButton.gameObject.SetActive(game.CanFinishTurn);
            finishButton.GetComponentInChildren<TMP_Text>().text = game.FinishTurnLabel;

            // Envelopes: what this player has been told, newest first.
            var env = new StringBuilder();
            foreach (var e in (v.Envelopes ?? new System.Collections.Generic.List<Envelope>()).OrderByDescending(e => e.Round).Take(4))
            {
                env.AppendLine($"<b><color=#D4A24C>{e.Title}</color></b> <color=#9AA3B2>· round {e.Round}</color>");
                foreach (var line in e.Lines ?? new System.Collections.Generic.List<string>()) env.AppendLine(line);
                env.AppendLine();
            }
            envelopesText.text = env.Length > 0 ? env.ToString().TrimEnd() : "<color=#9AA3B2>No envelopes yet.</color>";

            var log = new StringBuilder();
            foreach (var l in (v.Log ?? new System.Collections.Generic.List<LogEntry>()).Skip(Mathf.Max(0, (v.Log?.Count ?? 0) - 7)))
                log.AppendLine($"<color=#9AA3B2>R{l.Round}</color> {l.Text}");
            logText.text = log.ToString().TrimEnd();

            hoverText.text = game.HoveredStation != null ? Moves.StationLabel(game.Map, game.HoveredStation) : "";
        }

        void SetModeButton(UnityEngine.UI.Button b, PickMode m)
        {
            var can = game.CanChoose(m);
            b.gameObject.SetActive(can);
            var selected = game.Mode == m;
            // Card buttons (Express, Search, Arrest) show their art and a gold frame when chosen.
            var frame = b.GetComponent<UnityEngine.UI.Outline>();
            if (frame != null)
            {
                frame.enabled = selected;
                b.transform.localScale = Vector3.one * (selected ? 1.06f : 1f);
                return;
            }
            b.image.color = selected ? Palette.ButtonPrimary : Palette.Button;
            b.GetComponentInChildren<TMP_Text>().color = selected ? Palette.InkOnAccent : Palette.Ink;
        }

        void DrawEnd(View v)
        {
            var mine = game.Me;
            var heisterSide = mine != null && (mine.Role == Role.Heister || mine.Role == Role.Traitor);
            var won = v.Winner == "heisters" ? heisterSide : v.Winner == "police" && mine != null && mine.Role == Role.Police;
            endTitle.text = v.Winner == "heisters" ? "The Heisters got away" : "The Police win";
            endTitle.color = won ? Palette.Accent : Palette.Ink;
            endReason.text = (v.EndReason ?? "") + (mine != null && mine.Role != Role.Spectator ? (won ? "\n\n<b>You won.</b>" : "\n\n<b>You lost.</b>") : "");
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
                    return $"<b>Crooked Cop</b>  Pose as an officer and help the Heisters escape. Taken so far: {v.AnnouncedTaken}.";
                case Role.Police:
                    return $"<b>Officer</b>  Arrest every Heister before round {v.Settings.MaxRounds} ends. Artifacts taken: {v.AnnouncedTaken}. Arrests left this round: {v.ArrestsLeft}.";
                default:
                    return "<b>Spectating</b>";
            }
        }

        string TurnLine(View v, PublicPlayer me)
        {
            if (v.Phase == Phase.Ended) return "";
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
