using System;
using System.Collections.Generic;
using System.Linq;
using CrookedCop.Core;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CrookedCop.UI
{
    public class RoomRulesPanel : MonoBehaviour
    {
        enum Page { Rules, Timers, Exits, Stations }

        readonly struct Preset
        {
            public readonly string Name;
            public readonly int Rounds, Artifacts, Range, Heisters, Police, Information, Setup;

            public Preset(string name, int rounds, int artifacts, int range, int heisters, int police, int information, int setup)
            {
                Name = name;
                Rounds = rounds;
                Artifacts = artifacts;
                Range = range;
                Heisters = heisters;
                Police = police;
                Information = information;
                Setup = setup;
            }

            public bool Matches(GameSettings settings) => settings.MaxRounds == Rounds && settings.ArtifactCount == Artifacts &&
                settings.SearchRange == Range && settings.HeisterSeconds == Heisters && settings.PoliceSeconds == Police &&
                settings.InfoSeconds == Information && settings.SetupSeconds == Setup;
        }

        // Keep in step with RULE_PRESETS in src/components/RulesSettings.tsx.
        static readonly Preset[] Presets =
        {
            new Preset("Standard", 15, 10, 3, 60, 45, 60, 60),
            new Preset("Blitz", 10, 8, 2, 45, 30, 30, 45),
            new Preset("Relaxed", 20, 12, 3, 90, 60, 90, 90),
        };

        static readonly string[] PopularStations =
        {
            "central_terminal", "clark_airport", "sjdm", "fpj",
            "e_valenzuela", "cainta", "pitx", "tutuban",
        };

        GameController game;
        Button buttonTemplate;
        TMP_InputField inputTemplate;
        TMP_FontAsset titleFont;
        TMP_FontAsset textFont;
        RectTransform overlay;
        RectTransform rows;
        ScrollRect scroll;
        TMP_Text status;
        Button save;
        Button close;
        readonly Button[] tabs = new Button[3];
        readonly List<Action> refreshValues = new List<Action>();

        View openedRoom;
        GameSettings original;
        GameSettings draft;
        Page page;
        bool editable;
        bool saving;
        bool customExits;
        bool Opened => overlay.gameObject.activeSelf;
        MapData Map => game.Map;

        public void Initialize(GameController controller, Button start, Button leave, TMP_FontAsset headingFont, TMP_InputField nameInput)
        {
            game = controller;
            buttonTemplate = leave;
            inputTemplate = nameInput;
            titleFont = headingFont;
            textFont = leave.GetComponentInChildren<TMP_Text>().font;

            // Keep the lobby actions on the same row as the existing Start and Leave buttons.
            var lobbyCard = start.transform.parent;
            var rules = MakeButton(lobbyCard, "Game rules", Open);
            MoveLobbyButton(start, -228);
            MoveLobbyButton(rules, 0);
            MoveLobbyButton(leave, 228);

            overlay = Rect("Room rules", transform);
            Stretch(overlay, Vector2.zero, Vector2.one);
            overlay.gameObject.AddComponent<Image>().color = new Color(0.025f, 0.03f, 0.04f, 0.92f);
            var card = Rect("Rules card", overlay);
            Stretch(card, new Vector2(0.13f, 0.06f), new Vector2(0.87f, 0.94f));
            card.gameObject.AddComponent<Image>().color = Palette.Panel;

            var title = Label(card, "Game rules", 52, Palette.Ink);
            title.font = titleFont;
            Place(title.rectTransform, new Vector2(0, 1), new Vector2(40, -18), new Vector2(460, 60));
            var nav = Flow(card, "Tabs", false, 12);
            nav.anchorMin = new Vector2(0, 1);
            nav.anchorMax = Vector2.one;
            nav.pivot = new Vector2(0, 1);
            nav.offsetMin = new Vector2(40, -144);
            nav.offsetMax = new Vector2(-40, -82);
            tabs[0] = Choice(nav, "Game options", () => Draw(Page.Rules), 200);
            tabs[1] = Choice(nav, "Timers", () => Draw(Page.Timers), 150);
            tabs[2] = Choice(nav, "Escape exits", () => Draw(Page.Exits), 190);

            var viewport = Rect("Rules viewport", card);
            Stretch(viewport, Vector2.zero, Vector2.one);
            viewport.offsetMin = new Vector2(40, 106);
            viewport.offsetMax = new Vector2(-40, -160);
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 48;
            rows = Flow(viewport, "Rules fields", true, 10);
            rows.anchorMin = new Vector2(0, 1);
            rows.anchorMax = Vector2.one;
            rows.pivot = new Vector2(0.5f, 1);
            rows.anchoredPosition = Vector2.zero;
            rows.sizeDelta = Vector2.zero;
            rows.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = rows;

            status = Label(card, "", 24, Palette.InkMuted);
            var statusRect = status.rectTransform;
            statusRect.anchorMin = Vector2.zero;
            statusRect.anchorMax = Vector2.right;
            statusRect.offsetMin = new Vector2(40, 18);
            statusRect.offsetMax = new Vector2(-436, 94);
            close = MakeButton(card, "Close", Close);
            Place((RectTransform)close.transform, Vector2.right, new Vector2(-408, 24), new Vector2(146, 62));
            save = MakeButton(card, "Save rules", Save);
            SetSelected(save, true);
            Place((RectTransform)save.transform, Vector2.right, new Vector2(-246, 24), new Vector2(206, 62));
            overlay.gameObject.SetActive(false);
        }

        public void Open()
        {
            if (Opened || game.State != RunState.Lobby || game.View?.Settings == null) return;
            openedRoom = game.View;
            original = openedRoom.Settings;
            draft = Copy(original);
            editable = game.IsHost;
            customExits = draft.CustomExits.Count > 0 &&
                !(draft.CustomExits.Count == 1 && draft.CustomExits.Contains(Map.ExitStation)) &&
                !(draft.CustomExits.Count == 2 && draft.CustomExits.Contains(Map.ExitStation) && draft.CustomExits.Contains(Map.SecondExit));
            status.text = editable ? "" : "Only the host can change the game rules.";
            status.color = Palette.InkMuted;
            save.gameObject.SetActive(editable);
            close.GetComponentInChildren<TMP_Text>().text = editable ? "Cancel" : "Close";
            Place((RectTransform)close.transform, Vector2.right, new Vector2(editable ? -408 : -186, 24), new Vector2(146, 62));
            overlay.SetAsLastSibling();
            overlay.gameObject.SetActive(true);
            Draw(Page.Rules);
        }

        public void RoomChanged()
        {
            if (!Opened) return;
            var view = game.View;
            if (game.State != RunState.Lobby || view?.Code != openedRoom.Code ||
                view.Me != openedRoom.Me || editable != game.IsHost)
            {
                Close();
                return;
            }
            if (editable || ReferenceEquals(view.Settings, original)) return;
            var patch = Difference(original, view.Settings);
            if (CrookedCopJson.Serialize(patch) == "{}") return;
            original = view.Settings;
            draft = Copy(original);
            Draw(page);
        }

        void Update()
        {
            if (Opened && Keyboard.current?.escapeKey.wasPressedThisFrame == true) Close();
        }

        void Close() => overlay.gameObject.SetActive(false);

        async void Save()
        {
            if (saving || !editable || !game.IsHost || game.State != RunState.Lobby) return;
            var patch = Difference(original, draft);
            if (CrookedCopJson.Serialize(patch) == "{}") { Close(); return; }
            var room = openedRoom;
            saving = true;
            save.interactable = false;
            close.interactable = false;
            status.color = Palette.InkMuted;
            status.text = "Saving game rules…";
            try
            {
                var error = await game.UpdateRoomSettings(patch);
                if (!Opened || openedRoom != room) return;
                if (error == null) Close();
                else
                {
                    status.color = Palette.Danger;
                    status.text = error;
                }
            }
            finally
            {
                saving = false;
                if (save != null) save.interactable = true;
                if (close != null) close.interactable = true;
            }
        }

        void Draw(Page next, bool resetScroll = true)
        {
            var position = scroll.verticalNormalizedPosition;
            page = next;
            refreshValues.Clear();
            Clear(rows);
            for (int i = 0; i < tabs.Length; i++) SetSelected(tabs[i], i == (int)page || (i == 2 && page == Page.Stations));
            switch (page)
            {
                case Page.Rules: Rules(); break;
                case Page.Timers: Timers(); break;
                case Page.Exits: Exits(); break;
                case Page.Stations: Stations(); break;
            }
            foreach (var refresh in refreshValues) refresh();
            Canvas.ForceUpdateCanvases();
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = resetScroll ? 1 : position;
        }

        void Rules()
        {
            if (editable)
            {
                var presets = Row(rows, "Rule presets");
                foreach (var preset in Presets)
                {
                    var button = Choice(presets, preset.Name, () => ApplyPreset(preset), 148);
                    refreshValues.Add(() => SetSelected(button, preset.Matches(draft)));
                }
                Choice(presets, "Reset defaults", () =>
                {
                    draft.AllowDMs = true;
                    ApplyPreset(Presets[0]);
                }, 196);
            }
            Number("Rounds", () => draft.MaxRounds, value => draft.MaxRounds = value, 1, 50);
            var artifacts = Number("Artifacts on the board", () => draft.ArtifactCount, value => draft.ArtifactCount = value, 1, 30);
            var target = Label(artifacts, "", 24, Palette.InkMuted);
            Size(target.gameObject, 192, 52);
            refreshValues.Add(() => target.text = $"Escape needs {Moves.EscapeTarget(draft)}");
            Number("Police search range (stops)", () => draft.SearchRange, value => draft.SearchRange = value, 0, 3);
            Toggle("Heisters (6–7 players)", () => draft.HeisterCount?.ToString() != "1",
                on => draft.HeisterCount = on ? new JValue("auto") : new JValue(1), "2 Heisters", "1 Heister");
            Toggle("Secret direct messages", () => draft.AllowDMs, on => draft.AllowDMs = on, "On", "Off");
        }

        void ApplyPreset(Preset preset)
        {
            draft.MaxRounds = preset.Rounds;
            draft.ArtifactCount = preset.Artifacts;
            draft.SearchRange = preset.Range;
            draft.HeisterSeconds = preset.Heisters;
            draft.PoliceSeconds = preset.Police;
            draft.InfoSeconds = preset.Information;
            draft.SetupSeconds = preset.Setup;
            draft.HeisterCount = new JValue("auto");
            draft.CustomExits.Clear();
            customExits = false;
            Refresh();
        }

        void Timers()
        {
            Timer("Heisters", () => draft.HeisterSeconds, value => draft.HeisterSeconds = value);
            Timer("Each officer", () => draft.PoliceSeconds, value => draft.PoliceSeconds = value);
            Timer("Information", () => draft.InfoSeconds, value => draft.InfoSeconds = value);
            Timer("Setup", () => draft.SetupSeconds, value => draft.SetupSeconds = value);
        }

        void Timer(string label, Func<int> get, Action<int> set)
        {
            var row = Number($"{label} (seconds)", get, set, 10, 600, 5);
            if (!editable) return;
            foreach (var seconds in new[] { 30, 45, 60, 90 })
            {
                var button = Choice(row, $"{seconds}s", () => { set(seconds); Refresh(); }, 82);
                refreshValues.Add(() => SetSelected(button, get() == seconds));
            }
        }

        RectTransform Number(string label, Func<int> get, Action<int> set, int min, int max, int step = 1)
        {
            var row = Row(rows, label);
            if (!editable)
            {
                Size(Label(row, get().ToString(), 26, Palette.Ink).gameObject, 122, 52);
                return row;
            }
            var lower = Choice(row, "−", () => { set(Mathf.Clamp(get() - step, min, max)); Refresh(); }, 64);
            var input = Field(row, label, "", 106);
            input.contentType = TMP_InputField.ContentType.IntegerNumber;
            input.characterLimit = 3;
            input.textComponent.alignment = TextAlignmentOptions.Center;
            input.onEndEdit.AddListener(text =>
            {
                if (!saving && int.TryParse(text, out var number)) set(Mathf.Clamp(number, min, max));
                Refresh();
            });
            var higher = Choice(row, "+", () => { set(Mathf.Clamp(get() + step, min, max)); Refresh(); }, 64);
            refreshValues.Add(() =>
            {
                input.SetTextWithoutNotify(get().ToString());
                lower.interactable = get() > min;
                higher.interactable = get() < max;
            });
            return row;
        }

        void Toggle(string label, Func<bool> get, Action<bool> set, string on, string off)
        {
            var row = Row(rows, label);
            if (!editable)
            {
                Size(Label(row, get() ? on : off, 26, Palette.Ink).gameObject, 190, 52);
                return;
            }
            var first = Choice(row, on, () => { set(true); Refresh(); }, 154);
            var second = Choice(row, off, () => { set(false); Refresh(); }, 154);
            refreshValues.Add(() =>
            {
                SetSelected(first, get());
                SetSelected(second, !get());
            });
        }

        void Exits()
        {
            var exits = draft.CustomExits;
            if (editable)
            {
                var choices = Row(rows, "Exit stations");
                SetSelected(Choice(choices, "Auto", () => SetExits(false), 108), exits.Count == 0 && !customExits);
                SetSelected(Choice(choices, "Central Terminal", () => SetExits(false, Map.ExitStation), 218), exits.Count == 1 && !customExits);
                SetSelected(Choice(choices, "Two exits", () => SetExits(false, Map.ExitStation, Map.SecondExit), 146), exits.Count == 2 && !customExits);
                SetSelected(Choice(choices, "Custom", () => SetExits(true, exits.Count == 0
                    ? new[] { Map.ExitStation, Map.SecondExit } : exits.ToArray()), 138), customExits);
            }
            if (exits.Count == 0) Row(rows, "Automatic · one exit, or two with 7–8 players");
            var shown = exits.Count == 0 ? Map.ExitsFor(game.View.Players.Count(player => !player.WantsSpectate)) : exits;
            foreach (var station in shown)
            {
                var row = Row(rows, Moves.StationLabel(Map, station));
                if (editable && customExits && exits.Count > 1)
                    Choice(row, "Remove", () => { exits.Remove(station); Draw(Page.Exits, false); }, 132);
            }
            if (editable && customExits)
            {
                var row = Row(rows, $"{exits.Count} of 5 exits selected");
                var add = Choice(row, "Add a station", () => Draw(Page.Stations), 214);
                add.interactable = exits.Count < 5;
            }
        }

        void SetExits(bool custom, params string[] stations)
        {
            customExits = custom;
            draft.CustomExits = stations.ToList();
            Draw(Page.Exits, false);
        }

        void Stations()
        {
            var searchRow = Row(rows, "Find an exit station");
            var search = Field(searchRow, "Station search", "Search by station name", 360);
            search.characterLimit = 48;
            Choice(searchRow, "Back to exits", () => Draw(Page.Exits), 198);
            var results = Flow(rows, "Matching stations", true, 6);

            void Filter(string query)
            {
                Clear(results);
                var matches = Map.Stations
                    .Where(station => !draft.CustomExits.Contains(station.Id))
                    .Select(station => (station.Id, Label: Moves.StationLabel(Map, station.Id)))
                    .Where(station => station.Label.IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderBy(station => !PopularStations.Contains(station.Id))
                    .ThenBy(station => station.Label, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                if (matches.Length == 0) Row(results, "No matching stations.");
                foreach (var station in matches)
                {
                    var row = Row(results, station.Label);
                    Choice(row, "Add", () =>
                    {
                        draft.CustomExits.Add(station.Id);
                        Draw(Page.Exits);
                    }, 102);
                }
                Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition = 1;
            }

            search.onValueChanged.AddListener(Filter);
            Filter("");
        }

        TMP_InputField Field(Transform parent, string name, string placeholder, float width)
        {
            var field = Instantiate(inputTemplate, parent);
            field.name = name;
            field.onValueChanged.RemoveAllListeners();
            field.onEndEdit.RemoveAllListeners();
            field.onValidateInput = null;
            field.SetTextWithoutNotify("");
            ((TMP_Text)field.placeholder).text = placeholder;
            Size(field.gameObject, width, 58);
            return field;
        }

        void Refresh()
        {
            foreach (var refresh in refreshValues) refresh();
        }

        static GameSettings Copy(GameSettings source) => new GameSettings
        {
            MaxRounds = source.MaxRounds,
            ArtifactCount = source.ArtifactCount,
            SearchRange = source.SearchRange,
            SetupSeconds = source.SetupSeconds,
            HeisterSeconds = source.HeisterSeconds,
            PoliceSeconds = source.PoliceSeconds,
            InfoSeconds = source.InfoSeconds,
            HeisterCount = source.HeisterCount?.DeepClone() ?? new JValue("auto"),
            AllowDMs = source.AllowDMs,
            CustomExits = source.CustomExits?.ToList() ?? new List<string>(),
        };

        static SettingsPatch Difference(GameSettings before, GameSettings after) => new SettingsPatch
        {
            MaxRounds = Changed(before.MaxRounds, after.MaxRounds),
            ArtifactCount = Changed(before.ArtifactCount, after.ArtifactCount),
            SearchRange = Changed(before.SearchRange, after.SearchRange),
            SetupSeconds = Changed(before.SetupSeconds, after.SetupSeconds),
            HeisterSeconds = Changed(before.HeisterSeconds, after.HeisterSeconds),
            PoliceSeconds = Changed(before.PoliceSeconds, after.PoliceSeconds),
            InfoSeconds = Changed(before.InfoSeconds, after.InfoSeconds),
            HeisterCount = JToken.DeepEquals(before.HeisterCount, after.HeisterCount) ? null : after.HeisterCount,
            AllowDMs = before.AllowDMs == after.AllowDMs ? null : after.AllowDMs,
            CustomExits = (before.CustomExits ?? Enumerable.Empty<string>()).SequenceEqual(after.CustomExits ?? Enumerable.Empty<string>())
                ? null : after.CustomExits,
        };

        static int? Changed(int before, int after) => before == after ? null : after;

        Button MakeButton(Transform parent, string label, Action action)
        {
            var button = Instantiate(buttonTemplate, parent);
            button.name = label;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => action());
            var text = button.GetComponentInChildren<TMP_Text>();
            text.text = label;
            text.fontSize = 24;
            return button;
        }

        Button Choice(Transform parent, string label, Action action, float width)
        {
            var button = MakeButton(parent, label, () =>
            {
                if (!saving) action();
            });
            Size(button.gameObject, width, 56);
            return button;
        }

        static void SetSelected(Button button, bool selected)
        {
            button.targetGraphic.color = selected ? Palette.Accent : Palette.Button;
            button.GetComponentInChildren<TMP_Text>().color = selected ? Palette.InkOnAccent : Palette.Ink;
        }

        RectTransform Row(Transform parent, string title)
        {
            var row = Flow(parent, title, false, 10);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 5, 5);
            var label = Label(row, title, 26, Palette.Ink);
            var size = label.gameObject.AddComponent<LayoutElement>();
            size.flexibleWidth = 1;
            size.minHeight = 62;
            return row;
        }

        TMP_Text Label(Transform parent, string content, float size, Color color)
        {
            var label = Rect("Label", parent).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = textFont;
            label.text = content;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.raycastTarget = false;
            return label;
        }

        static RectTransform Flow(Transform parent, string name, bool vertical, float spacing)
        {
            var rect = Rect(name, parent);
            HorizontalOrVerticalLayoutGroup layout = vertical
                ? rect.gameObject.AddComponent<VerticalLayoutGroup>()
                : rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = vertical;
            layout.childForceExpandHeight = false;
            layout.childAlignment = vertical ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
            layout.spacing = spacing;
            return rect;
        }

        static void Size(GameObject element, float width, float height)
        {
            var size = element.AddComponent<LayoutElement>();
            size.minWidth = width;
            size.minHeight = height;
        }

        static void Clear(Transform parent)
        {
            foreach (Transform child in parent)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        }

        static RectTransform Rect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        static void Place(RectTransform rect, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0, anchor.y);
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
        }

        static void MoveLobbyButton(Button button, float x)
        {
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(x, 74);
            rect.sizeDelta = new Vector2(218, 76);
        }
    }
}
