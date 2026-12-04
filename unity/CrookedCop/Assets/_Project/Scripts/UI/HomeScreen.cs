using System;
using System.Text;
using System.Threading.Tasks;
using CrookedCop.Core;
using CrookedCop.Net;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CrookedCop.UI
{
    // Uses the scene's home controls and art, laying them out within the Player window's safe area.
    public class HomeScreen : MonoBehaviour
    {
        const string NameKey = "crooked-cop-name";
        RectTransform root, safe, card, logo, tagline, divider;
        TMP_Text heading, nameLabel, codeLabel, status, deviceHelp;
        TMP_InputField nameInput, codeInput;
        Button create, join, device, back;
        Func<Task> createRoom, joinRoom, connectCops;
        bool deviceMode;
        string roomCode = "", deviceCode = "";
        string pending, error;
        Vector2 lastSize;
        Rect lastSafeArea;
        TMP_InputField lastEditing;
        bool lastResuming;
        bool refreshLayout = true;

        public void Initialize(TMP_InputField name, TMP_InputField code, Button createButton, Button joinButton,
            Func<Task> onCreate, Func<Task> onJoin, Func<Task> onCops)
        {
            root = (RectTransform)transform;
            card = (RectTransform)name.transform.parent;
            nameInput = name;
            codeInput = code;
            create = createButton;
            join = joinButton;
            createRoom = onCreate;
            joinRoom = onJoin;
            connectCops = onCops;

            logo = (RectTransform)card.Find("Logo");
            tagline = (RectTransform)card.Find("Tagline");
            var taglineText = tagline.GetComponent<TMP_Text>();
            taglineText.fontStyle = FontStyles.Normal;
            taglineText.color = Palette.InkSoft;
            taglineText.fontSize = 24;
            taglineText.alignment = TextAlignmentOptions.Center;
            nameLabel = card.Find("NameLabel").GetComponent<TMP_Text>();
            codeLabel = card.Find("Or").GetComponent<TMP_Text>();
            StyleLabel(nameLabel, "Player name");
            StyleLabel(codeLabel, "Room code");
            heading = Text("Home heading", code.textComponent.font, 49, Palette.Ink);
            heading.text = "Play online";
            status = Text("Room status", name.textComponent.font, 22, Palette.InkMuted);
            deviceHelp = Text("Cops device instructions", name.textComponent.font, 25, Palette.InkSoft);
            deviceHelp.text = "Enter the six-character device code from the facilitator’s table.";
            device = ModeButton("Cops device", true);
            back = ModeButton("Back", false);

            divider = new GameObject("Brand divider", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            divider.SetParent(card, false);
            var line = divider.GetComponent<Image>();
            line.color = Palette.Line;
            line.raycastTarget = false;
            var backdrop = root.GetComponent<Image>();
            backdrop.color = new Color(0.025f, 0.03f, 0.045f, 0.84f);

            safe = new GameObject("Home safe area", typeof(RectTransform)).GetComponent<RectTransform>();
            safe.SetParent(root, false);
            card.SetParent(safe, false);
            card.localScale = Vector3.one;
            name.characterLimit = 20;
            name.text = PlayerPrefs.GetString(NameKey, "");
            ((TMP_Text)name.placeholder).text = "Player";
            code.characterLimit = 0; // Normalize the entire pasted value before applying the four-letter limit.
            code.keyboardType = TouchScreenKeyboardType.ASCIICapable;
            code.textComponent.characterSpacing = 12;
            ((TMP_Text)code.placeholder).characterSpacing = 12;
            ((TMP_Text)code.placeholder).text = "ABCD";
            code.onValueChanged.AddListener(value =>
            {
                var normalized = deviceMode ? CopsDeviceSession.NormalizeCode(value) : NormalizeCode(value);
                if (value != normalized) code.SetTextWithoutNotify(normalized);
                InputChanged();
            });
            name.onValueChanged.AddListener(_ => InputChanged());
            name.onEndEdit.AddListener(_ => RememberName());

            create.onClick.AddListener(() => _ = Submit(false));
            join.onClick.AddListener(() => _ = Submit(true));
            code.onSubmit.AddListener(value => _ = Submit(true));
            RefreshControls();
        }

        Button ModeButton(string title, bool showDevice)
        {
            var button = Instantiate(join, card);
            button.name = title;
            button.GetComponentInChildren<TMP_Text>(true).text = title;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => SelectMode(showDevice));
            button.gameObject.SetActive(false);
            return button;
        }

        void SelectMode(bool showDevice)
        {
            if (deviceMode) deviceCode = codeInput.text;
            else roomCode = codeInput.text;
            deviceMode = showDevice;
            codeInput.SetTextWithoutNotify(deviceMode ? deviceCode : roomCode);
            heading.text = deviceMode ? "Cops device" : "Play online";
            codeLabel.text = deviceMode ? "Table device code" : "Room code";
            ((TMP_Text)codeInput.placeholder).text = deviceMode ? "ABC234" : "ABCD";
            join.GetComponentInChildren<TMP_Text>(true).text = deviceMode ? "Connect" : "Join";
            refreshLayout = true;
            InputChanged();
        }

        void OnEnable() => refreshLayout = true;

        void LateUpdate()
        {
            if (safe == null) return;
            var area = Screen.safeArea;
            var size = new Vector2(Screen.width, Screen.height);
            var editing = KeyboardField();
            if (editing != null)
            {
                var keyboard = TouchScreenKeyboard.area;
                if (keyboard.height > 0f && keyboard.yMax < area.yMax && keyboard.xMin < area.xMax && keyboard.xMax > area.xMin)
                    area.yMin = Mathf.Max(area.yMin, keyboard.yMax);
            }
            if (refreshLayout || size != lastSize || area != lastSafeArea || editing != lastEditing)
                Layout(size, area, editing);

            var resuming = GameSession.Instance?.Resuming == true;
            if (resuming != lastResuming)
            {
                lastResuming = resuming;
                RefreshControls();
            }
        }

        TMP_InputField KeyboardField()
        {
            if (!Application.isMobilePlatform || !TouchScreenKeyboard.isSupported || !TouchScreenKeyboard.visible) return null;
            return nameInput.isFocused ? nameInput : codeInput.isFocused ? codeInput : null;
        }

        void Layout(Vector2 size, Rect area, TMP_InputField editing)
        {
            if (size.x < 1 || size.y < 1 || area.width < 1 || area.height < 1 || root.rect.width < 1) return;
            refreshLayout = false;
            lastSize = size;
            lastSafeArea = area;
            lastEditing = editing;
            safe.anchorMin = new Vector2(area.xMin / size.x, area.yMin / size.y);
            safe.anchorMax = new Vector2(area.xMax / size.x, area.yMax / size.y);
            safe.offsetMin = safe.offsetMax = Vector2.zero;

            var available = Vector2.Scale(root.rect.size, safe.anchorMax - safe.anchorMin);
            var split = available.x >= 820f && available.x >= 1.2f * available.y;
            var width = Mathf.Min(available.x - 36f, split ? 1210f : 620f);
            var height = Mathf.Min(available.y - 100f, split ? 736f : 820f);
            var inputOnly = editing != null;
            card.anchorMin = card.anchorMax = inputOnly ? new Vector2(0.5f, 1f) : new Vector2(0.5f, 0.5f);
            card.pivot = inputOnly ? new Vector2(0.5f, 1f) : new Vector2(0.5f, 0.5f);
            card.anchoredPosition = new Vector2(0f, inputOnly ? -18f : -20f);
            card.sizeDelta = new Vector2(Mathf.Max(1f, width), inputOnly ? 158f : Mathf.Max(1f, height));

            var normal = !inputOnly;
            var editingName = editing == nameInput;
            logo.gameObject.SetActive(normal);
            tagline.gameObject.SetActive(normal && split);
            divider.gameObject.SetActive(normal && split);
            heading.gameObject.SetActive(normal);
            nameLabel.gameObject.SetActive((normal && !deviceMode) || editingName);
            codeLabel.gameObject.SetActive(normal || !editingName);
            nameInput.gameObject.SetActive((normal && !deviceMode) || editingName);
            codeInput.gameObject.SetActive(normal || !editingName);
            create.gameObject.SetActive(normal && !deviceMode);
            join.gameObject.SetActive(normal);
            status.gameObject.SetActive(normal);
            deviceHelp.gameObject.SetActive(normal && deviceMode);
            device.gameObject.SetActive(normal && !deviceMode);
            back.gameObject.SetActive(normal && deviceMode);

            var padding = Mathf.Clamp(width * 0.042f, 14f, 48f);
            var formLeft = split && normal ? width * 0.46f + padding : padding;
            var formWidth = Mathf.Max(1f, width - formLeft - padding);
            if (inputOnly)
            {
                Place((editingName ? nameLabel : codeLabel).rectTransform, formLeft, 18, formWidth, 28);
                Place((RectTransform)editing.transform, formLeft, 52, formWidth, 88);
                return;
            }

            var heroWidth = split ? width * 0.46f : width;
            var top = split ? 36f : Mathf.Clamp(height * 0.25f, 82f, 186f);
            var logoSize = split ? Mathf.Min(heroWidth - 80f, height * 0.58f, 302f) : Mathf.Min(top - 14f, 150f);
            Place(logo, (heroWidth - logoSize) * 0.5f, split ? (height - logoSize) * 0.40f : 14f, logoSize, logoSize);
            if (split)
            {
                Place(divider, heroWidth, 40f, 1f, Mathf.Max(1f, height - 80f));
                Place(tagline, 22f, (height - logoSize) * 0.40f + logoSize + 20f, heroWidth - 44f, 36f);
            }

            var titleHeight = height < 435f ? 48f : 62f;
            var fieldHeight = Mathf.Clamp((height - top - titleHeight - 200f) / 3f, 42f, 144f);
            heading.fontSize = height < 435f ? 39f : 49f;
            Place(heading.rectTransform, formLeft, top, formWidth, titleHeight);
            var y = top + titleHeight + 8f;
            if (deviceMode)
            {
                Place(deviceHelp.rectTransform, formLeft, y, formWidth, 83f);
                y += 104f;
            }
            else
            {
                Place(nameLabel.rectTransform, formLeft, y, formWidth, 26f);
                y += 30f;
                Place((RectTransform)nameInput.transform, formLeft, y, formWidth, fieldHeight);
                y += fieldHeight + 14f;
                Place((RectTransform)create.transform, formLeft, y, formWidth, fieldHeight);
                y += fieldHeight + 20f;
            }
            Place(codeLabel.rectTransform, formLeft, y, formWidth, 26f);
            y += 30f;
            var joinWidth = Mathf.Min(170f, formWidth * 0.39f);
            Place((RectTransform)codeInput.transform, formLeft, y, Mathf.Max(1f, formWidth - joinWidth - 12f), fieldHeight);
            Place((RectTransform)join.transform, formLeft + formWidth - joinWidth, y, joinWidth, fieldHeight);
            y += fieldHeight + 12f;
            var switchWidth = Mathf.Min(215f, formWidth * 0.48f);
            Place((RectTransform)(deviceMode ? back : device).transform, formLeft, y, switchWidth, 62f);
            Place(status.rectTransform, formLeft + switchWidth + 12f, y, Mathf.Max(1f, formWidth - switchWidth - 12f), 62f);
        }

        async Task Submit(bool joining)
        {
            if (pending != null || GameSession.Instance?.Resuming == true || (joining && !CodeReady)) return;
            RememberName();
            error = null;
            pending = deviceMode ? "Connecting…" : joining ? "Joining room…" : "Creating room…";
            RefreshControls();
            try { await (deviceMode ? connectCops() : joining ? joinRoom() : createRoom()); }
            finally
            {
                pending = null;
                if (this != null) RefreshControls();
            }
        }

        bool CodeReady => codeInput.text.Length == (deviceMode ? 6 : 4);

        public void ShowError(string message)
        {
            error = message;
            RefreshControls();
        }

        void InputChanged()
        {
            error = null;
            RefreshControls();
        }

        void RefreshControls()
        {
            if (status == null) return;
            var enabled = pending == null && !lastResuming;
            create.interactable = enabled;
            join.interactable = enabled && CodeReady;
            device.interactable = back.interactable = enabled;
            nameInput.interactable = codeInput.interactable = enabled;
            status.color = error != null ? Palette.Danger : Palette.InkMuted;
            status.text = error ?? pending ?? (lastResuming ? "Rejoining room…" : "");
        }

        void RememberName()
        {
            var name = nameInput.text.Trim();
            if (PlayerPrefs.GetString(NameKey, "") == name) return;
            PlayerPrefs.SetString(NameKey, name);
            PlayerPrefs.Save();
        }

        static string NormalizeCode(string value)
        {
            var result = new StringBuilder(4);
            foreach (var c in value)
            {
                var upper = char.ToUpperInvariant(c);
                if (upper < 'A' || upper > 'Z') continue;
                result.Append(upper);
                if (result.Length == 4) break;
            }
            return result.ToString();
        }

        TMP_Text Text(string name, TMP_FontAsset font, float size, Color color)
        {
            var label = new GameObject(name, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(card, false);
            label.font = font;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.raycastTarget = false;
            label.richText = false;
            return label;
        }

        static void StyleLabel(TMP_Text label, string text)
        {
            label.text = text;
            label.fontSize = 23f;
            label.characterSpacing = 0f;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.MidlineLeft;
        }

        static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
