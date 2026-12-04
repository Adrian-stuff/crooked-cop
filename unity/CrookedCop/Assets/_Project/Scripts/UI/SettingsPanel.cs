// The settings window, opened from the Settings button at the top right on every screen: sound
// (volume, music, effects), camera (follow your position, angle, smoothing) and, on computers,
// fullscreen. Every change applies at once and is kept for next time.
using CrookedCop.Audio;
using CrookedCop.Board;
using CrookedCop.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CrookedCop.UI
{
    public class SettingsPanel : MonoBehaviour
    {
        [SerializeField] BoardInput boardInput;
        [SerializeField] GameObject window;
        [SerializeField] Button openButton;
        [SerializeField] Button closeButton;
        [SerializeField] Button resetButton;

        [Header("Sound")]
        [SerializeField] Slider volumeSlider;
        [SerializeField] TMP_Text volumeValue;
        [SerializeField] Button musicSwitch;
        [SerializeField] Button effectsSwitch;

        [Header("Camera")]
        [SerializeField] Button followSwitch;
        [SerializeField] Slider angleSlider;
        [SerializeField] TMP_Text angleValue;
        [SerializeField] Slider smoothSlider;
        [SerializeField] TMP_Text smoothValue;

        [Header("Display")]
        [SerializeField] GameObject displaySection;
        [SerializeField] Button fullscreenSwitch;

        bool drawing; // while Draw sets the sliders, their change events aren't the player's
        Vector2 buttonPosition;
        RectTransform buttonRect;
        Canvas rootCanvas;

        void Awake()
        {
            buttonRect = (RectTransform)openButton.transform;
            buttonPosition = buttonRect.anchoredPosition;
            rootCanvas = openButton.GetComponentInParent<Canvas>().rootCanvas;
            window.SetActive(false);
            openButton.onClick.AddListener(() => { window.SetActive(true); Draw(); });
            closeButton.onClick.AddListener(() => window.SetActive(false));
            resetButton.onClick.AddListener(ResetAll);

            volumeSlider.minValue = 0f; volumeSlider.maxValue = 1f;
            angleSlider.minValue = BoardInput.MinAngle; angleSlider.maxValue = BoardInput.MaxAngle;
            angleSlider.wholeNumbers = true;
            smoothSlider.minValue = BoardInput.MinSmoothing; smoothSlider.maxValue = BoardInput.MaxSmoothing;

            volumeSlider.onValueChanged.AddListener(v => { if (!drawing && Sound != null) Sound.SetVolume(v); });
            musicSwitch.onClick.AddListener(() => { if (Sound != null) Sound.SetMusic(!Sound.Music); });
            effectsSwitch.onClick.AddListener(() => { if (Sound != null) Sound.SetEffects(!Sound.Effects); });
            followSwitch.onClick.AddListener(() => boardInput.SetFollow(!boardInput.FollowEnabled));
            angleSlider.onValueChanged.AddListener(v => { if (!drawing) boardInput.SetAngle(v); });
            smoothSlider.onValueChanged.AddListener(v => { if (!drawing) boardInput.SetSmoothing(v); });
            fullscreenSwitch.onClick.AddListener(() =>
            {
                Screen.fullScreenMode = Screen.fullScreen ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;
                Invoke(nameof(Draw), 0.1f); // the mode changes on the next frame
            });

            // Phones are always full screen.
            displaySection.SetActive(!Application.isMobilePlatform);
        }

        void Start()
        {
            if (Sound != null) Sound.Changed += Draw;
            boardInput.SettingsChanged += Draw;
            Draw();
        }

        void OnDestroy()
        {
            if (Sound != null) Sound.Changed -= Draw;
            if (boardInput != null) boardInput.SettingsChanged -= Draw;
        }

        void Update()
        {
            if (window.activeSelf && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                window.SetActive(false);
        }

        void LateUpdate()
        {
            var area = Screen.safeArea;
            if (area.width <= 0 || area.height <= 0 || rootCanvas.scaleFactor <= 0) return;
            var desired = buttonPosition + new Vector2(area.xMax - Screen.width, area.yMax - Screen.height) / rootCanvas.scaleFactor;
            if (buttonRect.anchoredPosition != desired) buttonRect.anchoredPosition = desired;
        }

        static SoundDirector Sound => SoundDirector.Instance;

        void ResetAll()
        {
            if (Sound != null) { Sound.SetVolume(0.7f); Sound.SetMusic(true); Sound.SetEffects(true); }
            boardInput.ResetSettings();
        }

        void Draw()
        {
            if (!window.activeSelf) return;
            drawing = true;
            var s = Sound;
            volumeSlider.SetValueWithoutNotify(s != null ? s.Volume : 0.7f);
            volumeValue.text = Mathf.RoundToInt(volumeSlider.value * 100f) + "%";
            SetSwitch(musicSwitch, s == null || s.Music);
            SetSwitch(effectsSwitch, s == null || s.Effects);

            SetSwitch(followSwitch, boardInput.FollowEnabled);
            angleSlider.SetValueWithoutNotify(boardInput.Angle);
            angleValue.text = boardInput.Angle >= BoardInput.MaxAngle - 0.5f ? "Top-down" : Mathf.RoundToInt(boardInput.Angle) + "°";
            smoothSlider.SetValueWithoutNotify(boardInput.Smoothing);
            smoothValue.text = boardInput.Smoothing < 0.25f ? "Snappy" : boardInput.Smoothing < 0.6f ? "Smooth" : "Floaty";

            SetSwitch(fullscreenSwitch, Screen.fullScreen);
            drawing = false;
        }

        // An on/off pill: gold with dark text when on, plain when off.
        static void SetSwitch(Button b, bool on)
        {
            var img = (Image)b.targetGraphic;
            img.color = on ? Palette.Accent : Palette.Button;
            var t = b.GetComponentInChildren<TMP_Text>();
            t.text = on ? "On" : "Off";
            t.color = on ? Palette.InkOnAccent : Palette.InkSoft;
        }
    }
}
