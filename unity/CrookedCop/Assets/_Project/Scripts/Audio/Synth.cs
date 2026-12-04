// An offline port of the web client's synthesizer (src/game/sound.ts). The web builds its music and
// effects live with the Web Audio API; here the same recipes render into sample buffers once, which
// SoundDirector turns into AudioClips. Pure C#, so it can render off the main thread.
using System;
using System.Collections.Generic;

namespace CrookedCop.Audio
{
    public enum Wave { Sine, Triangle, Square, Sawtooth }
    public enum FilterKind { Lowpass, Highpass, Bandpass }

    // Where a voice plays: its level into the mix, and how much goes to the reverb.
    public struct Out
    {
        public float Gain, Send;
        public Out(float gain, float send = 0f) { Gain = gain; Send = send; }
        public Out WithSend(float send) => new Out(Gain, send);
    }

    public class Synth
    {
        public readonly int Rate;
        readonly float[] dry, wet;
        readonly Random rng;

        public Synth(int rate, float seconds, int seed = 7)
        {
            Rate = rate;
            dry = new float[(int)(rate * seconds)];
            wet = new float[dry.Length];
            rng = new Random(seed);
        }

        public float Seconds => dry.Length / (float)Rate;

        public static float Hz(int midi) => 440f * (float)Math.Pow(2, (midi - 69) / 12.0);

        static readonly Dictionary<string, int> Notes = new Dictionary<string, int>
        {
            ["C"] = 0, ["C#"] = 1, ["Db"] = 1, ["D"] = 2, ["D#"] = 3, ["Eb"] = 3, ["E"] = 4, ["F"] = 5, ["F#"] = 6,
            ["Gb"] = 6, ["G"] = 7, ["G#"] = 8, ["Ab"] = 8, ["A"] = 9, ["A#"] = 10, ["Bb"] = 10, ["B"] = 11,
        };

        // 'D2', 'Bb3', 'C#4' -> midi
        public static int M(string name)
        {
            var octaveAt = name.Length - 1;
            while (octaveAt > 0 && (char.IsDigit(name[octaveAt - 1]) || name[octaveAt - 1] == '-')) octaveAt--;
            return Notes[name.Substring(0, octaveAt)] + (int.Parse(name.Substring(octaveAt)) + 1) * 12;
        }

        // ---------- Mixing ----------

        void Write(int i, float v, Out o)
        {
            if (i < 0 || i >= dry.Length) return;
            dry[i] += v * o.Gain;
            if (o.Send > 0f) wet[i] += v * o.Gain * o.Send;
        }

        // The web's exponential envelope: 0.0001 -> peak over attack, hold, then back to 0.0001.
        static float Env(float t, float peak, float attack, float hold, float release)
        {
            const float floor = 0.0001f;
            if (t < 0f) return 0f;
            if (t < attack) return floor * (float)Math.Pow(peak / floor, t / attack);
            if (t < attack + hold) return peak;
            var r = t - attack - hold;
            if (r >= release) return 0f;
            return peak * (float)Math.Pow(floor / peak, r / release);
        }

        // RBJ biquad, the shape of Web Audio's BiquadFilterNode.
        struct Biquad
        {
            float b0, b1, b2, a1, a2, x1, x2, y1, y2;

            public void Set(FilterKind kind, float freq, float q, int rate)
            {
                freq = Math.Min(freq, rate * 0.45f);
                var w = 2 * Math.PI * freq / rate;
                var cos = Math.Cos(w);
                var alpha = Math.Sin(w) / (2 * Math.Max(q, 0.0001));
                double nb0, nb1, nb2;
                switch (kind)
                {
                    case FilterKind.Highpass: nb0 = (1 + cos) / 2; nb1 = -(1 + cos); nb2 = (1 + cos) / 2; break;
                    case FilterKind.Bandpass: nb0 = alpha; nb1 = 0; nb2 = -alpha; break;
                    default: nb0 = (1 - cos) / 2; nb1 = 1 - cos; nb2 = (1 - cos) / 2; break;
                }
                var a0 = 1 + alpha;
                b0 = (float)(nb0 / a0); b1 = (float)(nb1 / a0); b2 = (float)(nb2 / a0);
                a1 = (float)(-2 * cos / a0); a2 = (float)((1 - alpha) / a0);
            }

            public float Run(float x)
            {
                var y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }

        static float Osc(Wave w, double phase)
        {
            var p = phase - Math.Floor(phase);
            switch (w)
            {
                case Wave.Triangle: return (float)(p < 0.5 ? 4 * p - 1 : 3 - 4 * p);
                case Wave.Square: return p < 0.5 ? 0.8f : -0.8f;
                case Wave.Sawtooth: return (float)(2 * p - 1) * 0.8f;
                default: return (float)Math.Sin(2 * Math.PI * p);
            }
        }

        // ---------- Instruments (sound.ts) ----------

        public void Tone(Out o, float t, float freq, Wave type = Wave.Sine, float gain = 0.2f, float attack = 0.005f,
            float hold = 0f, float release = 0.3f, float detune = 0f, float cutoff = 0f, float q = 0.7f, float glideTo = 0f)
        {
            var dur = attack + hold + release;
            var start = (int)(t * Rate);
            var n = (int)(dur * Rate) + 1;
            var f0 = freq * (float)Math.Pow(2, detune / 1200.0);
            var lp = new Biquad();
            if (cutoff > 0f) lp.Set(FilterKind.Lowpass, cutoff, q, Rate);
            double phase = 0;
            for (var k = 0; k < n; k++)
            {
                var tt = k / (float)Rate;
                var f = glideTo > 0f ? f0 * (float)Math.Pow(glideTo / freq, tt / dur) : f0;
                phase += f / Rate;
                var v = Osc(type, phase);
                if (cutoff > 0f) v = lp.Run(v);
                Write(start + k, v * Env(tt, gain, attack, hold, release), o);
            }
        }

        public void Burst(Out o, float t, FilterKind type, float freq, float gain, float release, float q = 0.8f,
            float attack = 0.002f, float sweepTo = 0f)
        {
            var dur = attack + release;
            var start = (int)(t * Rate);
            var n = (int)(dur * Rate) + 1;
            var f = new Biquad();
            for (var k = 0; k < n; k++)
            {
                var tt = k / (float)Rate;
                if (k % 16 == 0) f.Set(type, sweepTo > 0f ? freq * (float)Math.Pow(sweepTo / freq, tt / dur) : freq, q, Rate);
                var v = f.Run((float)(rng.NextDouble() * 2 - 1));
                Write(start + k, v * Env(tt, gain, attack, 0f, release), o);
            }
        }

        public void Kick(Out o, float t, float gain = 0.8f, float from = 140f, float to = 42f, float len = 0.32f)
        {
            var start = (int)(t * Rate);
            var n = (int)((len + 0.003f) * Rate) + 1;
            double phase = 0;
            for (var k = 0; k < n; k++)
            {
                var tt = k / (float)Rate;
                var f = tt < len * 0.6f ? from * (float)Math.Pow(to / from, tt / (len * 0.6f)) : to;
                phase += f / Rate;
                Write(start + k, (float)Math.Sin(2 * Math.PI * phase) * Env(tt, gain, 0.003f, 0f, len), o);
            }
        }

        public void Snare(Out o, float t, float gain = 0.3f)
        {
            Burst(o, t, FilterKind.Bandpass, 1800, gain, 0.16f, 0.6f);
            Tone(o, t, 190, Wave.Triangle, gain * 0.6f, release: 0.08f);
        }

        public void Hat(Out o, float t, float gain = 0.08f, bool open = false) =>
            Burst(o, t, FilterKind.Highpass, 7500, gain, open ? 0.22f : 0.04f);

        public void Brush(Out o, float t, float gain = 0.06f) =>
            Burst(o, t, FilterKind.Bandpass, 3200, gain, 0.18f, 0.4f, 0.03f);

        // Rhodes-like keys: sine with a quiet octave and a soft bell on top.
        public void Keys(Out o, float t, int[] notes, float dur, float gain = 0.07f)
        {
            foreach (var n in notes)
            {
                Tone(o, t, Hz(n), gain: gain, attack: 0.01f, hold: dur * 0.3f, release: dur * 0.9f);
                Tone(o, t, Hz(n + 12), gain: gain * 0.25f, attack: 0.005f, release: 0.4f);
            }
        }

        public void Bass(Out o, float t, int note, float dur, float gain = 0.32f) =>
            Tone(o, t, Hz(note), Wave.Triangle, gain, 0.008f, dur * 0.35f, dur * 0.6f, cutoff: 900);

        // String/brass stab: detuned saws through a lowpass.
        public void Stab(Out o, float t, int[] notes, float dur, float gain = 0.05f, float cutoff = 1800f)
        {
            foreach (var n in notes)
            foreach (var det in new[] { -9f, 9f })
                Tone(o, t, Hz(n), Wave.Sawtooth, gain, 0.01f, dur * 0.4f, dur * 0.5f, det, cutoff);
        }

        public void Vibes(Out o, float t, int note, float dur)
        {
            Tone(o, t, Hz(note), gain: 0.06f, attack: 0.004f, hold: 0.05f, release: dur + 0.6f);
            Tone(o, t, Hz(note) * 4, gain: 0.012f, attack: 0.002f, release: 0.25f);
        }

        // ---------- Output ----------

        // The mix: dry plus a plate-ish reverb of the sends (the web uses a 2.2 s decaying-noise
        // convolver; this is a Schroeder reverb of similar length), through a soft limiter.
        // wrap: the buffer is a loop, so reverb tails carry round to the start.
        public float[] Mix(bool wrap)
        {
            var verb = Reverb(wet, wrap);
            var outp = new float[dry.Length];
            for (var i = 0; i < outp.Length; i++)
            {
                var v = dry[i] + verb[i] * 0.35f;
                outp[i] = (float)Math.Tanh(v * 1.2) / 1.2f; // a gentle limiter, like the web's compressor
            }
            return outp;
        }

        float[] Reverb(float[] input, bool wrap)
        {
            var n = input.Length;
            var result = new float[n];
            int[] combs = { 1557, 1617, 1491, 1422, 1277, 1356, 1188, 1116 };
            int[] allpasses = { 225, 556, 441, 341 };
            var scale = Rate / 44100f;
            var passes = wrap ? 2 : 1; // a second pass lets the tail wrap around the loop
            var comb = new float[combs.Length][];
            var ci = new int[combs.Length];
            var store = new float[combs.Length];
            for (var c = 0; c < combs.Length; c++) comb[c] = new float[Math.Max(1, (int)(combs[c] * scale))];
            var ap = new float[allpasses.Length][];
            var ai = new int[allpasses.Length];
            for (var a = 0; a < allpasses.Length; a++) ap[a] = new float[Math.Max(1, (int)(allpasses[a] * scale))];

            for (var pass = 0; pass < passes; pass++)
            for (var i = 0; i < n; i++)
            {
                var x = input[i] * 0.03f;
                var sum = 0f;
                for (var c = 0; c < combs.Length; c++)
                {
                    var buf = comb[c];
                    var y = buf[ci[c]];
                    store[c] = y * 0.6f + store[c] * 0.4f; // damping
                    buf[ci[c]] = x + store[c] * 0.86f;     // feedback: about a 2 s tail
                    ci[c] = (ci[c] + 1) % buf.Length;
                    sum += y;
                }
                for (var a = 0; a < allpasses.Length; a++)
                {
                    var buf = ap[a];
                    var bo = buf[ai[a]];
                    buf[ai[a]] = sum + bo * 0.5f;
                    ai[a] = (ai[a] + 1) % buf.Length;
                    sum = bo - sum;
                }
                if (pass == passes - 1) result[i] = sum;
            }
            return result;
        }
    }
}
