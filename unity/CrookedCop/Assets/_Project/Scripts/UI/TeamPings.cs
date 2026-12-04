using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CrookedCop.Audio;
using CrookedCop.Core;
using CrookedCop.Net;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CrookedCop.UI
{
    // The web game's Team Ping travels in Police chat as a [ping:station_id] marker.
    public class TeamPings : MonoBehaviour
    {
        const long LifetimeMs = 12_000;
        static readonly Regex PingMarker = new Regex(@"\[ping:([a-z0-9_]+)\]");

        readonly HashSet<string> seen = new HashSet<string>();
        readonly List<(long expires, string text)> banners = new List<(long, string)>();
        GameController game;
        GameSession session;
        Button button;
        TMP_Text buttonText;
        TMP_Text banner;
        string roomCode;

        public void Initialize(GameController controller, Button buttonTemplate, TMP_Text hoverText)
        {
            game = controller;
            var hover = (RectTransform)hoverText.transform.parent;
            button = Instantiate(buttonTemplate, hover.parent);
            button.name = "Team ping";
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(game.TogglePing);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = hover.anchorMin;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = hover.anchoredPosition + new Vector2(-276, 0);
            rect.sizeDelta = new Vector2(156, 52);
            buttonText = button.GetComponentInChildren<TMP_Text>(true);
            buttonText.fontSize = 23;
            buttonText.text = "Team ping";
            button.gameObject.SetActive(false);

            var notice = Instantiate(hover, hover.parent);
            notice.name = "Team ping notice";
            notice.anchoredPosition += new Vector2(0, -70);
            notice.sizeDelta = new Vector2(600, 74);
            foreach (var graphic in notice.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            banner = notice.GetComponentInChildren<TMP_Text>(true);
            banner.richText = false;
            banner.enableAutoSizing = true;
            banner.fontSizeMin = 17;
            banner.fontSizeMax = 25;
            notice.gameObject.SetActive(false);
        }

        void Start()
        {
            session = GameSession.Instance;
            if (session != null) session.ChatChanged += ShowNewPings;
            game.Changed += Refresh;
            Refresh();
            if (session != null) ShowNewPings();
        }

        void OnDestroy()
        {
            if (session != null) session.ChatChanged -= ShowNewPings;
            if (game != null) game.Changed -= Refresh;
        }

        void Refresh()
        {
            button.gameObject.SetActive(game.CanPing);
            buttonText.text = game.PickingPing ? "Cancel ping" : "Team ping";
            buttonText.color = game.PickingPing ? Palette.InkOnAccent : Palette.Ink;
            button.image.color = game.PickingPing ? Palette.ButtonPrimary : Palette.Button;

            var current = game.State == RunState.Playing ? game.View?.Code : null;
            if (roomCode == current) return;
            roomCode = current;
            seen.Clear();
            banners.Clear();
            game.ClearPingHighlights();
            DrawBanner();
        }

        void ShowNewPings()
        {
            var view = game.View;
            if (game.IsCopsDevice || game.State != RunState.Playing || view == null || (!Moves.IsOfficer(view.MyRole) && !view.GodView)) return;
            var now = session.ServerNowMs;
            var playSound = false;
            foreach (var message in session.Chat)
            {
                var expires = message.Ts + LifetimeMs;
                if (message.Channel != "police" || expires <= now || string.IsNullOrEmpty(message.Id) || seen.Contains(message.Id)) continue;
                var match = PingMarker.Match(message.Text ?? "");
                if (!match.Success) continue;
                var station = match.Groups[1].Value;
                if (game.Map.StationById(station) == null) continue;
                seen.Add(message.Id);
                var mine = message.From == view.Me;
                var name = mine ? "You" : message.Name;
                var stationName = Moves.StationLabel(game.Map, station);
                var seat = game.Seats.TryGetValue(message.From, out var index) ? index : -1;
                game.HighlightPing(station, Palette.Seat(seat), Mathf.Min(LifetimeMs, expires - now) / 1000f);
                banners.Add((expires, $"{name} {(mine ? "are" : "is")} pointing at {stationName}"));
                playSound |= !mine;
            }
            if (playSound) SoundDirector.Instance?.PlayTeamPing();
            DrawBanner();
        }

        void Update()
        {
            if (session != null && banners.RemoveAll(ping => ping.expires <= session.ServerNowMs) > 0) DrawBanner();
        }

        void DrawBanner()
        {
            banner.transform.parent.gameObject.SetActive(banners.Count > 0);
            banner.text = string.Join("\n", banners.Skip(Mathf.Max(0, banners.Count - 2)).Select(ping => ping.text));
        }
    }
}
