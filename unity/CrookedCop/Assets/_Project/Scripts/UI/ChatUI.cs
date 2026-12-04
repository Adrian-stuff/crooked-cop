// The chat panel, like the web's (src/components/Chat.tsx): an All tab, team tabs once the game
// starts (Police for officers, Heisters for Heisters, both after the game), a tab per direct-message
// conversation, unread counts, and a message box. The server decides who may read and post
// (shared/chat.ts); this only offers the tabs that make sense and shows the server's errors.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CrookedCop.Core;
using CrookedCop.Net;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CrookedCop.UI
{
    public class ChatUI : MonoBehaviour
    {
        [SerializeField] GameController game;
        [SerializeField] RectTransform tabRow;
        [SerializeField] Button tabTemplate;
        [SerializeField] TMP_Dropdown dmPicker;
        [SerializeField] ScrollRect scroll;
        [SerializeField] TMP_Text list;
        [SerializeField] TMP_InputField input;
        [SerializeField] Button sendButton;
        [SerializeField] TMP_Text mutedNote;

        static readonly Regex Ping = new Regex(@"\s*\[ping:[a-z0-9_]+\]");

        string channel = "lobby";
        readonly Dictionary<string, int> seen = new Dictionary<string, int>();
        readonly List<(string id, Button button)> tabs = new List<(string, Button)>();
        string tabKey = "";
        List<string> dmTargets = new List<string>();
        int shownCount = -1;
        string shownChannel;

        void Awake()
        {
            tabTemplate.gameObject.SetActive(false);
            sendButton.onClick.AddListener(Send);
            input.onSubmit.AddListener(_ => Send());
            input.characterLimit = 500;
            dmPicker.onValueChanged.AddListener(i =>
            {
                if (i <= 0 || i > dmTargets.Count) return;
                var v = game.View;
                channel = DmChannel(v.Me, dmTargets[i - 1]);
                dmPicker.SetValueWithoutNotify(0);
                Redraw();
            });
        }

        void OnEnable()
        {
            if (GameSession.Instance != null) GameSession.Instance.ChatChanged += Redraw;
            game.Changed += Redraw;
            Redraw();
        }

        void OnDisable()
        {
            if (GameSession.Instance != null) GameSession.Instance.ChatChanged -= Redraw;
            game.Changed -= Redraw;
        }

        static bool IsOfficer(Role r) => r == Role.Police || r == Role.Traitor;

        static string DmChannel(string a, string b) => string.CompareOrdinal(a, b) < 0 ? $"dm:{a}:{b}" : $"dm:{b}:{a}";

        static string[] DmParticipants(string c)
        {
            if (!c.StartsWith("dm:")) return null;
            var parts = c.Split(':');
            return parts.Length == 3 ? new[] { parts[1], parts[2] } : null;
        }

        void Send()
        {
            var text = input.text;
            if (string.IsNullOrWhiteSpace(text) || GameSession.Instance == null) return;
            _ = GameSession.Instance.Say(channel, text.Trim());
            input.text = "";
            input.ActivateInputField();
        }

        void Redraw()
        {
            var v = game.View;
            var session = GameSession.Instance;
            if (v == null || session == null) return;
            var messages = session.Chat;
            var inGame = v.Phase != Phase.Lobby;
            var ended = v.Phase == Phase.Ended;
            var myRole = v.MyRole;

            // ---- Tabs ----
            var want = new List<(string id, string label)> { ("lobby", "All") };
            if (inGame && (IsOfficer(myRole) || v.GodView || ended)) want.Add(("police", "Police"));
            if (inGame && (myRole == Role.Heister || v.GodView || ended)) want.Add(("heisters", "Heisters"));
            var dms = new HashSet<string>(messages.Select(m => m.Channel).Where(c => c != null && c.StartsWith("dm:")));
            if (channel.StartsWith("dm:")) dms.Add(channel);
            foreach (var c in dms)
            {
                var other = DmParticipants(c)?.FirstOrDefault(id => id != v.Me);
                want.Add((c, "@" + (v.Players.FirstOrDefault(p => p.Id == other)?.Name ?? "Left")));
            }
            if (want.All(t => t.id != channel)) channel = "lobby";

            var key = string.Join("|", want.Select(t => t.id + "=" + t.label));
            if (key != tabKey)
            {
                tabKey = key;
                foreach (var (_, b) in tabs) Destroy(b.gameObject);
                tabs.Clear();
                foreach (var (id, label) in want)
                {
                    var b = Instantiate(tabTemplate, tabRow);
                    b.gameObject.SetActive(true);
                    b.name = "Tab-" + label;
                    b.GetComponentInChildren<TMP_Text>().text = label;
                    var captured = id;
                    b.onClick.AddListener(() => { channel = captured; Redraw(); });
                    tabs.Add((id, b));
                }
                dmPicker.transform.SetAsLastSibling();
            }

            var shown = messages.Where(m => m.Channel == channel).ToList();
            seen[channel] = shown.Count;
            for (var i = 0; i < tabs.Count; i++)
            {
                var (id, b) = tabs[i];
                var active = id == channel;
                var unread = messages.Count(m => m.Channel == id) - (seen.TryGetValue(id, out var n) ? n : 0);
                b.image.color = active ? Palette.ButtonPrimary : Palette.Button;
                var t = b.GetComponentInChildren<TMP_Text>();
                t.color = active ? Palette.InkOnAccent : id == "police" ? Palette.Search : id == "heisters" ? Palette.Heister : Palette.Ink;
                t.text = want[i].label + (!active && unread > 0 ? $" <color=#D4A24C>●{unread}</color>" : "");
            }

            // ---- Direct messages ----
            var me = Moves.Me(v);
            var canDm = v.Settings.AllowDMs && me != null && myRole != Role.Spectator && !me.WantsSpectate;
            dmTargets = canDm ? v.Players.Where(p => p.Id != v.Me && p.Role != Role.Spectator && !p.WantsSpectate).Select(p => p.Id).ToList() : new List<string>();
            dmPicker.gameObject.SetActive(dmTargets.Count > 0);
            var options = new List<string> { "+ DM" };
            options.AddRange(dmTargets.Select(id => v.Players.First(p => p.Id == id).Name));
            if (dmPicker.options.Count != options.Count || dmPicker.options.Select(o => o.text).Where((t, i) => t != options[i]).Any())
            {
                dmPicker.ClearOptions();
                dmPicker.AddOptions(options);
                dmPicker.SetValueWithoutNotify(0);
            }

            // ---- Messages ----
            var sb = new StringBuilder();
            if (shown.Count == 0) sb.Append("<color=#9AA3B2>No messages yet.</color>");
            for (var i = 0; i < shown.Count; i++)
            {
                var m = shown[i];
                var prev = i > 0 ? shown[i - 1] : null;
                var text = $"<noparse>{Ping.Replace(m.Text ?? "", "").Replace("</noparse>", "")}</noparse>";
                if (m.From == "system")
                {
                    sb.Append($"<color=#9AA3B2><i>{text}</i></color>\n");
                    continue;
                }
                // Back-to-back messages from one sender share a single name line.
                var head = prev == null || prev.From != m.From || m.Ts - prev.Ts > 120_000;
                if (head)
                {
                    if (i > 0) sb.Append("<size=40%>\n</size>");
                    var seat = game.Seats.TryGetValue(m.From, out var s) ? s : -1;
                    var who = m.From == v.Me ? "You" : $"<noparse>{m.Name}</noparse>";
                    var time = System.DateTimeOffset.FromUnixTimeMilliseconds(m.Ts).ToLocalTime().ToString("h:mm tt");
                    sb.Append($"<b><color=#{ColorUtility.ToHtmlStringRGB(Palette.Seat(seat))}>{who}</color></b>  <color=#9AA3B2><size=80%>{time}</size></color>\n");
                }
                sb.Append(text).Append('\n');
            }
            list.text = sb.ToString().TrimEnd('\n');

            // Stay at the newest message when one arrives or the tab changes.
            if (shown.Count != shownCount || channel != shownChannel)
            {
                shownCount = shown.Count;
                shownChannel = channel;
                Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition = 0f;
            }

            // ---- Input ----
            // Matches canPost on the server: spectators are silent in play, the facilitator may post to All.
            var muted = myRole == Role.Spectator && inGame && !ended && !(v.GodView && channel == "lobby");
            mutedNote.gameObject.SetActive(muted);
            mutedNote.text = v.GodView ? "As facilitator you can post in All only." : "Spectators can watch but not chat during the game.";
            input.gameObject.SetActive(!muted);
            sendButton.gameObject.SetActive(!muted);
            ((TextMeshProUGUI)input.placeholder).text = channel == "police"
                ? (myRole == Role.Traitor ? "Message the team… (they trust you)" : "Message the Police team…")
                : channel == "heisters" ? "Plan with your partner…"
                : channel.StartsWith("dm:") ? "Private message…" : "Message everyone…";
        }
    }
}
