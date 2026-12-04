// Plays the game's sound the way the web client does (src/game/sound.ts, turnAlert.ts): lounge music
// on the home and lobby screens and after a game, the heist groove during play (thinned out in the
// Information Phase), a chime when the game starts waiting on you, clock ticks for the last 10
// seconds of a timed phase, an alarm when it runs out, and a stinger when your role is dealt.
// Everything is synthesized at startup (SoundBank); music, effects and volume are saved per device.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using CrookedCop.Core;
using CrookedCop.Net;
using UnityEngine;

namespace CrookedCop.Audio
{
    public class SoundDirector : MonoBehaviour
    {
        const string MusicKey = "cc-music", EffectsKey = "cc-sound", VolumeKey = "cc-volume";
        const float FadeIn = 1.5f, FadeOut = 0.4f;

        [SerializeField] GameController game;

        public static SoundDirector Instance { get; private set; }
        public bool Music { get; private set; }
        public bool Effects { get; private set; }
        public float Volume { get; private set; }
        public event Action Changed;

        enum Track { None, Lounge, Heist, Calm }

        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        Task<Dictionary<string, float[]>> rendering;
        int rate;
        AudioSource fx;
        AudioSource scare;       // its own source: a scare plays even with effects turned off
        string lastScare;
        Coroutine scarePlayback;
        DeviceVolume.Saved savedDeviceVolume;
        float savedListenerVolume;
        bool raisedVolume;
        AudioSource[] music;     // two sources, so one track can fade out while the next fades in
        int current;
        Track playing = Track.None;
        int lastSecond = -1;
        Phase? lastPhase;

        void Awake()
        {
            Instance = this;
            Music = PlayerPrefs.GetString(MusicKey, "on") != "off";
            Effects = PlayerPrefs.GetString(EffectsKey, "on") != "off";
            Volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 0.7f));

            fx = gameObject.AddComponent<AudioSource>();
            fx.playOnAwake = false;
            scare = gameObject.AddComponent<AudioSource>();
            scare.playOnAwake = false;
            music = new[] { gameObject.AddComponent<AudioSource>(), gameObject.AddComponent<AudioSource>() };
            foreach (var m in music) { m.loop = true; m.playOnAwake = false; m.volume = 0f; }

            // Synthesizing takes a moment; do it off the main thread.
            rate = AudioSettings.outputSampleRate;
            var r = rate;
            rendering = Task.Run(() => new Dictionary<string, float[]>
            {
                ["lounge"] = SoundBank.Lounge(r),
                ["heist"] = SoundBank.Heist(r, false),
                ["calm"] = SoundBank.Heist(r, true),
                ["chime"] = SoundBank.Chime(r),
                ["team-ping"] = SoundBank.TeamPing(r),
                ["tick"] = SoundBank.Tick(r, false),
                ["tick-urgent"] = SoundBank.Tick(r, true),
                ["time-up"] = SoundBank.TimeUp(r),
                ["sting-heister"] = SoundBank.HeisterSting(r),
                ["sting-traitor"] = SoundBank.TraitorSting(r),
                ["sting-police"] = SoundBank.PoliceSting(r),
                ["shriek"] = SoundBank.Shriek(r),
            });
        }

        void Start()
        {
            game.TurnStarted += () => Play("chime");
            game.RoleDealt += role =>
            {
                if (role == Role.Heister) Play("sting-heister");
                else if (role == Role.Traitor) Play("sting-traitor");
                else if (role == Role.Police) Play("sting-police");
            };
            if (GameSession.Instance != null) GameSession.Instance.Scared += OnScare;
        }

        void OnDestroy()
        {
            RestoreScareVolume();
            if (GameSession.Instance != null) GameSession.Instance.Scared -= OnScare;
            if (Instance == this) Instance = null;
        }

        // ---------- Settings ----------

        public void SetMusic(bool on) { Music = on; Save(); }
        public void SetEffects(bool on) { Effects = on; Save(); }
        public void SetVolume(float v) { Volume = Mathf.Clamp01(v); Save(); }

        void Save()
        {
            PlayerPrefs.SetString(MusicKey, Music ? "on" : "off");
            PlayerPrefs.SetString(EffectsKey, Effects ? "on" : "off");
            PlayerPrefs.SetFloat(VolumeKey, Volume);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        // ---------- Playing ----------

        public void PlayTeamPing() => Play("team-ping");

        void Play(string name)
        {
            if (!Effects || Volume <= 0f || !clips.TryGetValue(name, out var clip)) return;
            fx.PlayOneShot(clip, Volume);
        }

        // ---------- Jump scare (dev dashboard) ----------

        // Plays even with sound turned off. Max volume plays at full level and, on Android and Windows,
        // turns the device's volume up for the length of the sound, then back to where it was.
        void OnScare(Scare s)
        {
            if (s == null || s.Id == lastScare) return;
            lastScare = s.Id;
            var resource = s.Sound switch
            {
                "mama-rene-baterbonia" or "loud-asf-enrique" or "moaning-earrape-made-with-voicemod" => s.Sound,
                _ => "jumpscare",
            };
            var clip = Resources.Load<AudioClip>("Audio/" + resource);
            if (clip == null && !clips.TryGetValue("shriek", out clip)) return;
            if (scarePlayback != null)
            {
                StopCoroutine(scarePlayback);
                scare.Stop();
                RestoreScareVolume();
            }
            scarePlayback = StartCoroutine(PlayScare(clip, s.Loud));
        }

        IEnumerator PlayScare(AudioClip clip, bool loud)
        {
            if (loud)
            {
                savedDeviceVolume = DeviceVolume.Raise();
                savedListenerVolume = AudioListener.volume;
                raisedVolume = true;
                AudioListener.volume = 1f;
            }
            scare.PlayOneShot(clip, loud ? 1f : Mathf.Max(0.35f, Volume));
            yield return new WaitForSecondsRealtime(clip.length + 0.3f);
            RestoreScareVolume();
            scarePlayback = null;
        }

        void RestoreScareVolume()
        {
            if (!raisedVolume) return;
            AudioListener.volume = savedListenerVolume;
            DeviceVolume.Restore(savedDeviceVolume);
            raisedVolume = false;
        }

        void Update()
        {
            if (rendering != null && rendering.IsCompleted)
            {
                if (rendering.Status == TaskStatus.RanToCompletion)
                    foreach (var kv in rendering.Result)
                    {
                        var clip = AudioClip.Create(kv.Key, kv.Value.Length, 1, rate, false);
                        clip.SetData(kv.Value, 0);
                        clips[kv.Key] = clip;
                    }
                else Debug.LogWarning("Sound synthesis failed: " + rendering.Exception?.GetBaseException().Message);
                rendering = null;
            }

            UpdateMusic();
            UpdateClock();
        }

        void UpdateMusic()
        {
            var v = game.View;
            var want = game.IsCopsDevice ? Track.None : game.State == RunState.Playing
                ? (v?.Phase == Phase.Info ? Track.Calm : Track.Heist) : Track.Lounge;
            if (want != playing && clips.Count > 0)
            {
                playing = want;
                if (want != Track.None)
                {
                    current = 1 - current;
                    var src = music[current];
                    src.clip = clips[want == Track.Lounge ? "lounge" : want == Track.Calm ? "calm" : "heist"];
                    src.volume = 0f;
                    src.Play();
                }
            }

            var level = Music && want != Track.None ? Volume : 0f;
            for (var i = 0; i < music.Length; i++)
            {
                var src = music[i];
                var target = i == current ? level : 0f;
                var speed = Time.unscaledDeltaTime / (i == current && want != Track.None ? FadeIn : FadeOut);
                src.volume = Mathf.MoveTowards(src.volume, target, speed);
                if ((i != current || want == Track.None) && src.isPlaying && src.volume <= 0f) src.Stop();
            }
        }

        // Ticks for the last 10 seconds of a Heister, Police or Information phase; an alarm at zero,
        // but only for a real run-down (joining a phase already at zero stays quiet).
        void UpdateClock()
        {
            var v = game.IsCopsDevice ? game.CopsDevice.Display : game.View;
            var left = game.SecondsLeft;
            var timed = (game.IsCopsDevice ? !game.CopsDevice.Paused.HasValue : game.State == RunState.Playing) &&
                v != null && (v.Phase == Phase.Heister || v.Phase == Phase.Police || v.Phase == Phase.Info);
            var second = timed && left.HasValue ? Mathf.CeilToInt(left.Value) : -1;
            var samePhase = v != null && v.Phase == lastPhase;
            if (second != lastSecond && second >= 0)
            {
                if (second == 0) { if (samePhase && lastSecond > 0) Play("time-up"); }
                else if (second <= 10 && samePhase) Play(second <= 3 ? "tick-urgent" : "tick");
            }
            lastSecond = second;
            lastPhase = v?.Phase;
        }
    }
}
