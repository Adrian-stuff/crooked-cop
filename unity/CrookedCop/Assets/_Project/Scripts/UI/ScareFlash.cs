// The jump scare's flash: red and black over everything for 1.5 seconds, then fades out. The same
// steps as the web's .jump-scare (index.css), which keep it under three flashes a second. "Sound only"
// scares skip it; SoundDirector plays the sound either way.
using CrookedCop.Net;
using UnityEngine;
using UnityEngine.UI;

namespace CrookedCop.UI
{
    [RequireComponent(typeof(Image))]
    public class ScareFlash : MonoBehaviour
    {
        const float Length = 1.5f;
        static readonly Color Red = new Color(1f, 0.1f, 0.1f), DarkRed = new Color(0.7f, 0f, 0f);

        Image image;
        float startedAt = -10f;
        string lastId;

        void Awake()
        {
            image = GetComponent<Image>();
            image.raycastTarget = false;
            image.enabled = false;
        }

        // Start, not OnEnable: the session's Awake has run by then.
        void Start() { if (GameSession.Instance != null) GameSession.Instance.Scared += OnScare; }
        void OnDestroy() { if (GameSession.Instance != null) GameSession.Instance.Scared -= OnScare; }

        void OnScare(Core.Scare s)
        {
            if (s == null || s.Id == lastId || s.Mode == "sound") return;
            lastId = s.Id;
            startedAt = Time.unscaledTime;
        }

        void Update()
        {
            var t = (Time.unscaledTime - startedAt) / Length;
            var on = t >= 0f && t < 1f;
            if (image.enabled != on) image.enabled = on;
            if (!on) return;
            if (Core.MotionPreferences.Reduced)
            {
                image.color = new Color(0f, 0f, 0f, 0.42f * (1f - t));
                return;
            }
            image.color = t < 0.25f ? Red
                : t < 0.45f ? Color.black
                : t < 0.70f ? DarkRed
                : new Color(0f, 0f, 0f, Mathf.Lerp(0.85f, 0f, (t - 0.7f) / 0.3f));
        }
    }
}
