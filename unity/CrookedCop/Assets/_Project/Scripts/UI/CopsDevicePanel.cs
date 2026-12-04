using System;
using System.Linq;
using System.Text;
using CrookedCop.Core;
using CrookedCop.Net;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CrookedCop.UI
{
    // The shared device covers the board for every handoff, with the same presentation for an
    // empty envelope and a private tip-off. The active officer uses the existing game board.
    public class CopsDevicePanel : MonoBehaviour
    {
        GameController game;
        Button buttonTemplate, leave, pass, scan, sabotage;
        TMP_FontAsset bodyFont, displayFont;
        RectTransform curtain, card, options, content;
        TMP_Text caption, heading, message, countdown, turnLabel, turnStatus;
        ScrollRect scroll;
        string chooser;
        string chooserOfficer;
        int chooserRound;
        string error;
        float errorUntil;
        string bodyText;

        public void Initialize(GameController controller, Transform hud, Button template, TMP_FontAsset font, TMP_Text envelopes)
        {
            game = controller;
            buttonTemplate = template;
            bodyFont = template.GetComponentInChildren<TMP_Text>(true).font;
            displayFont = font;

            var turnNotice = Rect(hud, "Cops device turn");
            Stretch(turnNotice, new Vector2(0.31f, 1f), new Vector2(0.69f, 1f), new Vector2(0, -195), new Vector2(0, -103));
            turnNotice.gameObject.AddComponent<Image>().color = Palette.PanelSolid;
            turnNotice.GetComponent<Image>().raycastTarget = false;
            turnLabel = Label(turnNotice, 29, Palette.Ink, true);
            Stretch(turnLabel.rectTransform, Vector2.zero, Vector2.one, new Vector2(12, 40), new Vector2(-12, -4));
            turnStatus = Label(turnNotice, 21, Palette.InkSoft);
            Stretch(turnStatus.rectTransform, Vector2.zero, Vector2.one, new Vector2(12, 3), new Vector2(-12, -46));

            var envelopePanel = envelopes.transform.parent;
            scan = Button(envelopePanel, "Scan line", () => OpenChoices("scan"));
            sabotage = Button(envelopePanel, "Sabotage", () => OpenChoices("sabotage"));
            BottomButton(scan, 24, 65, 170, 58);
            BottomButton(sabotage, 211, 65, 176, 58);

            curtain = Rect(transform, "Cops device privacy screen");
            Stretch(curtain, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            curtain.gameObject.AddComponent<Image>().color = Palette.Board;
            card = Rect(curtain, "Cops device card");
            Stretch(card, new Vector2(0.14f, 0.10f), new Vector2(0.86f, 0.90f), Vector2.zero, Vector2.zero);
            card.gameObject.AddComponent<Image>().color = Palette.PanelSolid;

            caption = Label(card, 24, Palette.Accent);
            Stretch(caption.rectTransform, new Vector2(0, 1), Vector2.one, new Vector2(36, -68), new Vector2(-36, -24));
            heading = Label(card, 60, Palette.Ink, true);
            heading.enableAutoSizing = true;
            heading.fontSizeMin = 34;
            heading.fontSizeMax = 60;
            Stretch(heading.rectTransform, new Vector2(0, 1), Vector2.one, new Vector2(42, -156), new Vector2(-42, -72));
            var viewport = Rect(card, "Cops device messages");
            Stretch(viewport, Vector2.zero, Vector2.one, new Vector2(54, 150), new Vector2(-54, -170));
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            content = Rect(viewport, "Message content");
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var fit = content.gameObject.AddComponent<VerticalLayoutGroup>();
            fit.spacing = 10;
            fit.childControlWidth = fit.childControlHeight = true;
            fit.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            message = Label(content, 27, Palette.Ink);
            message.alignment = TextAlignmentOptions.TopLeft;
            options = Rect(content, "Cops device choices");
            var optionsLayout = options.gameObject.AddComponent<VerticalLayoutGroup>();
            optionsLayout.spacing = 10;
            optionsLayout.childControlWidth = optionsLayout.childControlHeight = true;
            optionsLayout.childForceExpandHeight = false;

            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 45f;

            countdown = Label(card, 27, Palette.InkMuted);
            Stretch(countdown.rectTransform, Vector2.zero, Vector2.right, new Vector2(32, 98), new Vector2(-32, 147));
            leave = Button(card, "Leave", () =>
            {
                if (chooser != null) CloseChoices();
                else _ = game.Leave();
            });
            BottomButton(leave, 36, 24, 174, 66);
            pass = Button(card, "Pass the device", () => game.CopsDevice?.Pass());
            pass.image.color = Palette.ButtonPrimary;
            pass.GetComponentInChildren<TMP_Text>(true).color = Palette.InkOnAccent;
            var passRect = (RectTransform)pass.transform;
            passRect.anchorMin = passRect.anchorMax = new Vector2(1, 0);
            passRect.pivot = new Vector2(1, 0);
            passRect.anchoredPosition = new Vector2(-36, 24);
            passRect.sizeDelta = new Vector2(240, 66);
            turnNotice.gameObject.SetActive(false);
            scan.gameObject.SetActive(false);
            sabotage.gameObject.SetActive(false);
            curtain.gameObject.SetActive(false);
        }

        public void Refresh()
        {
            var device = game.CopsDevice;
            var turn = device?.Stage == CopsStage.Turn && device.TurnView != null;
            if (chooser != null && (!turn || device.OfficerName != chooserOfficer || device.TurnView.Round != chooserRound || !device.CanAct))
                ClearChoices();
            scan.gameObject.SetActive(turn && game.View.UltimateUnlocked && !game.Me.UltimateUsed && game.Me.Station != null);
            sabotage.gameObject.SetActive(turn && game.View.UltimateUnlocked && game.Me.Role == Role.Traitor &&
                !game.Me.SabotageUsed && OtherOfficers().Any());
            scan.interactable = sabotage.interactable = turn && device.CanAct;
            turnLabel.transform.parent.gameObject.SetActive(turn && chooser == null);
            var showCurtain = device != null && (!turn || chooser != null);
            if (curtain.gameObject.activeSelf != showCurtain)
            {
                curtain.gameObject.SetActive(showCurtain);
                if (showCurtain) curtain.SetAsLastSibling();
            }
            if (device == null)
            {
                error = null;
                return;
            }

            turnLabel.text = $"Cops device  ·  {device.OfficerName}";
            if (chooser != null)
            {
                caption.text = $"Private · only {device.OfficerName} looks";
                heading.text = chooser == "scan" ? "Scan a rail line" : "Sabotage an officer";
                SetBody(chooser == "scan" ? "Choose a line through your station. You still take your turn after scanning."
                    : "Choose an officer whose searches and scans to jam.");
            }
            else if (device.Stage == CopsStage.Reveal)
            {
                caption.text = $"Private · only {device.OfficerName} looks";
                heading.text = $"{device.OfficerName}’s envelopes";
                SetBody(device.HandoffSeconds.HasValue ? DescribeEnvelopes(device) : "The facilitator is sealing your envelopes…");
            }
            else if (!turn)
            {
                caption.text = $"Cops device  ·  {device.Code}";
                heading.text = PhaseTitle(device.Display?.Phase);
                SetBody(DescribeWaiting(device.Display));
            }
            pass.gameObject.SetActive(device.Stage == CopsStage.Reveal && device.HandoffSeconds.HasValue && chooser == null);
            leave.GetComponentInChildren<TMP_Text>(true).text = chooser == null ? "Leave" : "Back";
            DrawStatus();
        }

        public void ShowError(string problem)
        {
            error = problem;
            errorUntil = Time.unscaledTime + 5f;
            DrawStatus();
        }

        void Update()
        {
            if (game == null || !game.IsCopsDevice) return;
            if (error != null && Time.unscaledTime >= errorUntil) error = null;
            DrawStatus();
        }

        void DrawStatus()
        {
            var device = game.CopsDevice;
            if (device == null) return;
            var issue = error ?? ConnectionNote(device);
            var waiting = device.HandoffSeconds is int seconds ? $"Hiding in {seconds}s" : Timer(device);
            SetText(countdown, issue ?? waiting);
            SetText(turnStatus, issue ?? (device.Busy ? "Waiting for the facilitator…" : device.Paused.HasValue ? "Timer paused" : "Private · only this officer looks"));
        }

        static void SetText(TMP_Text label, string text)
        {
            if (label.text != text) label.text = text;
        }

        static string ConnectionNote(CopsDeviceSession device) => device.Connection != RealtimeState.Joined
            ? "Connecting to the table…"
            : !device.FacilitatorOnline ? "Waiting for the facilitator’s device…" : null;

        static string Timer(CopsDeviceSession device)
        {
            if (!device.SecondsLeft.HasValue) return "";
            var seconds = Mathf.CeilToInt(device.SecondsLeft.Value);
            return $"{seconds / 60}:{seconds % 60:00}" + (device.Paused.HasValue ? " · paused" : "");
        }

        void OpenChoices(string kind)
        {
            var device = game.CopsDevice;
            if (device?.CanAct != true) return;
            chooser = kind;
            chooserOfficer = device.OfficerName;
            chooserRound = device.TurnView.Round;
            if (kind == "scan")
            {
                var lines = game.Map.LinesAt(game.Me.Station);
                foreach (var line in game.Map.Lines.Where(line => lines.Contains(line.Id)))
                    Choice("Scan " + line.Name, GameAction.Ultimate(line.Id));
            }
            else
            {
                foreach (var officer in OtherOfficers())
                    Choice("Jam " + officer.Name, GameAction.Sabotage(officer.Id));
            }
            Refresh();
        }

        System.Collections.Generic.IEnumerable<PublicPlayer> OtherOfficers() => game.View.Players
            .Where(player => player.Id != game.View.Me && Moves.IsOfficer(player.Role) && player.Status == PlayerStatus.Active);

        void Choice(string text, GameAction action)
        {
            var option = Button(options, text, () =>
            {
                CloseChoices();
                game.SendCopsSpecialAction(action);
            });
            option.gameObject.AddComponent<LayoutElement>().minHeight = 66;
        }

        void CloseChoices()
        {
            ClearChoices();
            Refresh();
        }

        void ClearChoices()
        {
            chooser = null;
            foreach (Transform choice in options)
            {
                choice.gameObject.SetActive(false);
                Destroy(choice.gameObject);
            }
        }

        void SetBody(string text)
        {
            if (text == bodyText) return;
            bodyText = text;
            message.text = text;
            Canvas.ForceUpdateCanvases();
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1;
        }

        static string DescribeEnvelopes(CopsDeviceSession device)
        {
            var envelopes = device.NewEnvelopes;
            if (envelopes.Count == 0) return "No new envelope this turn.";
            var text = new StringBuilder();
            foreach (var envelope in envelopes)
            {
                text.AppendLine(envelope.Title);
                if (envelope.Lines != null)
                    foreach (var line in envelope.Lines) text.AppendLine(line);
                text.AppendLine();
            }
            return text.ToString().TrimEnd();
        }

        static string PhaseTitle(Phase? phase) => phase switch
        {
            Phase.Lobby => "Getting ready",
            Phase.Setup => "Setup",
            Phase.Heister => "Heister phase",
            Phase.Police => "Police phase",
            Phase.Info => "Information phase",
            Phase.Ended => "Case closed",
            _ => "Link to the table",
        };

        static string DescribeWaiting(View view)
        {
            if (view == null) return "Keep this screen open while the facilitator links their table.";
            return view.Phase switch
            {
                Phase.Lobby => "The facilitator is seating players.",
                Phase.Setup => "Choose starting stations with the facilitator.",
                Phase.Heister => $"Round {view.Round} of {view.Settings.MaxRounds}\nThe Heisters are moving. Officers go next.",
                Phase.Police => "Officers take their turns one at a time.",
                Phase.Info => "Compare notes out loud. Ask the facilitator to record any votes.\n\n" +
                    string.Join("\n", (view.Log ?? new System.Collections.Generic.List<LogEntry>()).Where(entry => entry.Round == view.Round).Select(entry => entry.Text)),
                Phase.Ended => view.EndReason ?? "The facilitator has ended the game.",
                _ => "",
            };
        }

        Button Button(Transform parent, string text, Action click)
        {
            var button = Instantiate(buttonTemplate, parent);
            button.name = text;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => click());
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.text = text;
            label.richText = false;
            label.fontSize = 23;
            return button;
        }

        TMP_Text Label(Transform parent, float size, Color color, bool title = false)
        {
            var label = Rect(parent, "Text").gameObject.AddComponent<TextMeshProUGUI>();
            label.font = title ? displayFont : bodyFont;
            label.fontSize = size;
            label.color = color;
            label.richText = false;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            return label;
        }

        static RectTransform Rect(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        static void Stretch(RectTransform rect, Vector2 min, Vector2 max, Vector2 bottomLeft, Vector2 topRight)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = bottomLeft;
            rect.offsetMax = topRight;
        }

        static void BottomButton(Button button, float x, float y, float width, float height)
        {
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
