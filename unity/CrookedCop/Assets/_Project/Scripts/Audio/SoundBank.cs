// The web client's music and effects (src/game/sound.ts), rendered with Synth into sample buffers:
// "Stakeout Lounge" for the lobby, "Heist in Motion" for play (and its calm Information Phase take),
// the turn chime, timer ticks, the time's-up alarm, and the three role-reveal stingers.
using System;
using System.Linq;

namespace CrookedCop.Audio
{
    public static class SoundBank
    {
        const float MusicLevel = 0.5f;

        static int[] Ms(params string[] names) => names.Select(Synth.M).ToArray();
        static float Hz(string n) => Synth.Hz(Synth.M(n));

        // ---------- Music ----------

        // A track plays `loops` times through its loop; variations repeat every `loops` loops.
        // It renders twice and keeps the second time round, so notes and reverb ringing past the
        // end of the loop are already sounding at its start.
        static float[] RenderLoop(int rate, float bpm, int stepsPerBeat, int steps, float swing, int loops,
            Action<Synth, Out, int, float, float, int> play)
        {
            var sd = 60f / bpm / stepsPerBeat;
            var loopSeconds = steps * sd * loops;
            var synth = new Synth(rate, loopSeconds * 2f);
            var o = new Out(MusicLevel, 0.2f);
            var at = 0f;
            for (var pass = 0; pass < 2; pass++)
            for (var loop = 0; loop < loops; loop++)
            for (var step = 0; step < steps; step++)
            {
                var t = at + (step % 2 == 1 ? swing * sd : 0f);
                play(synth, o, step, t, sd, loop);
                at += sd;
            }
            var all = synth.Mix(false);
            var half = all.Length / 2;
            var result = new float[half];
            Array.Copy(all, half, result, 0, half);
            return result;
        }

        // "Stakeout Lounge": slow noir jazz for the lobby. Dm9 | G13 | Cmaj9 | A7b9, walking bass, brushes.
        static readonly int[][] LoungeChords = { Ms("F3", "A3", "C4", "E4"), Ms("F3", "B3", "E4", "A4"), Ms("E3", "G3", "B3", "D4"), Ms("C#3", "G3", "Bb3", "E4") };
        static readonly int[][] LoungeWalk = { Ms("D2", "F2", "A2", "Ab2"), Ms("G2", "B2", "D3", "Db3"), Ms("C3", "B2", "A2", "Bb2"), Ms("A2", "C#3", "E3", "Eb3") };
        static readonly (int bar, int eighth, string note, int len)[] LoungeTune =
        {
            (0, 0, "A4", 2), (0, 3, "F4", 1), (0, 4, "E4", 3), (1, 2, "D4", 2), (1, 5, "F4", 3),
            (2, 0, "E4", 3), (2, 4, "G4", 2), (3, 1, "C#5", 2), (3, 4, "Bb4", 2), (3, 6, "A4", 2),
        };

        public static float[] Lounge(int rate) => RenderLoop(rate, 84, 2, 32, 0.33f, 2, (s, o, step, t, sd, loop) =>
        {
            var bar = step / 8;
            var e = step % 8;
            if (e % 2 == 0) s.Bass(o, t, LoungeWalk[bar][e / 2], sd * 2, 0.3f);
            if (e == 0) s.Keys(o, t, LoungeChords[bar], sd * 3);
            if (e == 3) s.Keys(o, t, LoungeChords[bar], sd, 0.045f);
            if (e % 2 == 0) s.Brush(o, t, 0.05f);
            if (e == 2 || e == 6) s.Hat(o, t, 0.05f);
            if (e == 7 || e == 3) s.Hat(o, t, 0.03f);
            if (e == 0 && bar % 2 == 0) s.Kick(o, t, 0.25f, 90, 45, 0.25f);
            if (loop % 2 == 1)
                foreach (var (b, at, n, len) in LoungeTune)
                    if (b == bar && at == e) s.Vibes(o.WithSend(0.5f), t, Synth.M(n), sd * len);
        });

        // "Heist in Motion": tense minor groove for play. Dm | Bb | Gm | A, pulsing bass, stabs, tight drums.
        static readonly int[] HeistRoots = Ms("D2", "Bb1", "G1", "A1");
        static readonly int[][] HeistChords = { Ms("D4", "F4", "A4"), Ms("D4", "F4", "Bb4"), Ms("D4", "G4", "Bb4"), Ms("C#4", "E4", "A4") };
        static readonly int[] HeistBass = { 0, 3, 6, 8, 10, 11, 14 };
        static readonly int[] HeistArp = Ms("A3", "C#4", "E4", "G4");

        public static float[] Heist(int rate, bool calm) => RenderLoop(rate, 112, 4, 64, 0.08f, calm ? 1 : 4, (s, o, step, t, sd, loop) =>
        {
            var bar = step / 16;
            var st = step % 16;
            var root = HeistRoots[bar];
            if (calm)
            {
                // Information Phase: drums out, sparse bass, long chords.
                if (st == 0 || st == 8) s.Bass(o, t, root + 12, sd * 6, 0.22f);
                if (st == 0) s.Stab(o.WithSend(0.4f), t, HeistChords[bar], sd * 15, 0.022f, 900);
                if (st % 4 == 2) s.Hat(o, t, 0.025f);
                return;
            }
            if (HeistBass.Contains(st)) s.Bass(o, t, root + (st == 6 || st == 14 ? 24 : 12), sd * 1.6f, 0.3f);
            if (st == 0 || st == 8 || (st == 10 && bar % 2 == 1)) s.Kick(o, t, 0.7f);
            if (st == 4 || st == 12) s.Snare(o.WithSend(0.15f), t, 0.22f);
            if (st % 2 == 0) s.Hat(o, t, st % 4 == 2 ? 0.07f : 0.04f, st == 14);
            if (st == 0 || st == 6) s.Stab(o.WithSend(0.25f), t, HeistChords[bar], sd * 1.5f, 0.035f);
            if (bar == 3 && loop % 2 == 1 && st >= 8)
                s.Tone(o.WithSend(0.3f), t, Synth.Hz(HeistArp[st % 4] + 12), Wave.Square, 0.025f, release: sd * 1.2f, cutoff: 2400);
            if (bar == 3 && st == 3 && loop % 4 == 3)
                s.Burst(o.WithSend(0.4f), t, FilterKind.Bandpass, 400, 0.05f, 0.05f, 2f, sd * 11, 6000);
        });

        // ---------- Effects ----------

        static float[] Fx(int rate, float seconds, Action<Synth, Out> play)
        {
            var s = new Synth(rate, seconds);
            play(s, new Out(1f));
            return s.Mix(false);
        }

        // The jump scare's stand-in until Resources/Audio/jumpscare exists: a noise burst under a
        // screech sliding down, about a second (the web's JumpScare.tsx shriek).
        public static float[] Shriek(int rate) => Fx(rate, 1.3f, (s, o) =>
        {
            s.Burst(o, 0.01f, FilterKind.Highpass, 400, 0.6f, 0.9f, 0.5f);
            foreach (var det in new[] { -30f, 30f })
                s.Tone(o, 0.01f, 1400, Wave.Sawtooth, 0.3f, 0.002f, 0f, 1.1f, det, glideTo: 180);
        });

        public static float[] Chime(int rate) => Fx(rate, 0.6f, (s, o) =>
        {
            s.Tone(o, 0.01f, 660, gain: 0.18f, attack: 0.02f, release: 0.2f);
            s.Tone(o, 0.15f, 880, gain: 0.18f, attack: 0.02f, release: 0.2f);
        });

        public static float[] TeamPing(int rate) => Fx(rate, 0.46f, (s, o) =>
        {
            for (var i = 0; i < 4; i++)
                s.Tone(o, i * 0.09f, i % 2 == 0 ? 988 : 1319, Wave.Triangle, gain: 0.25f, attack: 0.01f, release: 0.07f);
        });

        public static float[] Tick(int rate, bool urgent) => Fx(rate, 0.3f, (s, o) =>
        {
            s.Tone(o, 0.01f, urgent ? 1760 : 1320, Wave.Square, urgent ? 0.07f : 0.045f, release: 0.035f, cutoff: 5000);
            s.Tone(o, 0.01f, urgent ? 880 : 660, gain: urgent ? 0.22f : 0.14f, release: 0.07f);
            if (urgent) s.Kick(o, 0.01f, 0.25f, 110, 50, 0.12f);
        });

        public static float[] TimeUp(int rate) => Fx(rate, 1.6f, (s, o) =>
        {
            var w = o.WithSend(0.2f);
            for (var i = 0; i < 3; i++)
            {
                s.Tone(w, 0.01f + i * 0.22f, 880, Wave.Sawtooth, 0.06f, hold: 0.08f, release: 0.03f, cutoff: 3000);
                s.Tone(w, 0.01f + i * 0.22f + 0.11f, 660, Wave.Sawtooth, 0.06f, hold: 0.08f, release: 0.03f, cutoff: 3000);
            }
            s.Kick(o, 0.67f, 0.5f, 120, 40, 0.4f);
        });

        // Role reveal stingers, played at 0.6 with a 0.3 reverb send.
        public static float[] HeisterSting(int rate) => Fx(rate, 3.4f, (s, _) =>
        {
            var o = new Out(0.6f, 0.3f);
            var t = 0.01f;
            var creep = new[] { "D4", "F4", "F#4", "G4", "G#4", "A4" };
            for (var i = 0; i < creep.Length; i++) s.Tone(o, t + i * 0.13f, Hz(creep[i]), Wave.Triangle, 0.16f, release: 0.12f, cutoff: 2500);
            s.Burst(o, t + 0.55f, FilterKind.Bandpass, 300, 0.12f, 0.15f, 3f, 0.3f, 5000);
            var hit = t + 0.95f;
            s.Kick(o, hit, 0.9f, 120, 38, 0.6f);
            s.Bass(o, hit, Synth.M("D2"), 1.4f, 0.4f);
            s.Stab(o, hit, Ms("D4", "F4", "A4", "C5"), 1.2f, 0.045f, 2200);
            s.Tone(o, hit + 0.5f, Hz("A5"), Wave.Triangle, 0.08f, release: 0.9f);
        });

        public static float[] TraitorSting(int rate) => Fx(rate, 4.4f, (s, _) =>
        {
            var o = new Out(0.6f, 0.3f);
            var t = 0.01f;
            s.Kick(o, t, 1f, 160, 28, 1.4f);
            s.Burst(o, t, FilterKind.Lowpass, 600, 0.25f, 1.2f, sweepTo: 80);
            s.Stab(o, t + 0.02f, Ms("D3", "G#3", "C#4", "D#4"), 1.6f, 0.05f, 1400);
            foreach (var det in new[] { -12f, 12f })
                s.Tone(o, t + 0.05f, 620, Wave.Sawtooth, 0.05f, hold: 0.2f, release: 1.5f, detune: det, cutoff: 2000, glideTo: 70);
            s.Tone(o, t, Hz("D1"), gain: 0.35f, attack: 0.02f, hold: 0.6f, release: 1.2f);
            foreach (var at in new[] { 2.0f, 2.28f, 3.0f, 3.28f })
                s.Kick(o, t + at, at % 1 < 0.1f ? 0.55f : 0.4f, 70, 35, 0.22f);
        });

        public static float[] PoliceSting(int rate) => Fx(rate, 3.0f, (s, _) =>
        {
            var o = new Out(0.6f, 0.3f);
            var t = 0.01f;
            for (var i = 0; i < 12; i++) s.Snare(o, t + i * 0.055f, 0.04f + i * 0.012f);
            void Brass(float at, string[] notes, float dur, float gain = 0.045f) => s.Stab(o, at, Ms(notes), dur, gain, 2600);
            Brass(t + 0.2f, new[] { "G3", "D4" }, 0.14f);
            Brass(t + 0.38f, new[] { "C4", "G4" }, 0.14f);
            Brass(t + 0.56f, new[] { "E4", "C5" }, 0.14f);
            Brass(t + 0.74f, new[] { "C4", "E4", "G4", "C5" }, 1.5f, 0.05f);
            s.Kick(o, t + 0.74f, 0.8f, 120, 45, 0.5f);
            s.Burst(o, t + 0.74f, FilterKind.Highpass, 6000, 0.08f, 1.4f);
            s.Bass(o, t + 0.74f, Synth.M("C2"), 1.6f, 0.35f);
        });
    }
}
