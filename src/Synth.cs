// The sounds of the blind test: beeps and five small instruments, computed on the spot.
using System;
using System.Collections.Generic;

namespace PontSon
{
    /// <summary>Small instruments computed on the spot: nothing sampled, nothing downloaded.</summary>
    static class Synth
    {
        const int Rate = 48000;
        static readonly Random noise = new Random(1); // texture only, not part of the secret

        public static void Silence(List<float> to, double seconds) { to.AddRange(new float[(int)(seconds * Rate)]); }

        public static void Beep(List<float> to)
        {
            int n = (int)(0.18 * Rate);
            for (int i = 0; i < n; i++)
                to.Add((float)(0.5 * Math.Sin(2 * Math.PI * 1000 * i / Rate) * Math.Min(1, Math.Min(i, n - i) / 240.0)));
        }

        public static void Play(List<float> to, string instrument)
        {
            var s = new float[(int)(3.2 * Rate)];
            double[] tune = { 60, 64, 67, 72, 67, 64 };
            switch (instrument)
            {
                case "guitar":
                    // Two strummed chords, then a picked line (Karplus-Strong plucked strings).
                    double[] am = { 45, 52, 57, 60, 64 }, g = { 43, 47, 50, 55, 59, 67 };
                    for (int i = 0; i < am.Length; i++) Pluck(s, 0.018 * i, am[i], 1.3);
                    for (int i = 0; i < g.Length; i++) Pluck(s, 1.1 + 0.018 * i, g[i], 1.2);
                    for (int i = 0; i < 4; i++) Pluck(s, 2.1 + 0.2 * i, new double[] { 64, 60, 57, 52 }[i], 1);
                    break;
                case "drums":
                    for (int i = 0; i < 16; i++)
                    {
                        double t = i * 0.19;
                        Hat(s, t, i % 2 == 0 ? 0.25 : 0.15);
                        if (i % 8 == 0 || i % 8 == 5) Kick(s, t);
                        if (i % 8 == 4) Snare(s, t);
                    }
                    break;
                case "piano":
                    double[][] chords =
                    {
                        new double[] { 36, 48, 60, 64, 67 }, new double[] { 41, 53, 60, 65, 69 },
                        new double[] { 43, 55, 59, 62, 67 }, new double[] { 36, 48, 60, 64, 72 }
                    };
                    for (int i = 0; i < 4; i++)
                        for (int k = 0; k < 5; k++) Piano(s, 0.78 * i + 0.006 * k, chords[i][k]);
                    Room(s, 0.35, 0.8);
                    break;
                case "flute":
                    for (int i = 0; i < 5; i++) Flute(s, 0.6 * i, tune[i] + 12, i == 4 ? 0.75 : 0.58);
                    break;
                case "bells":
                    Bell(s, 0, 262); Bell(s, 1.5, 262);
                    Room(s, 0.6, 1.6);
                    break;
            }
            float peak = Peak.Of(s, s.Length);
            for (int i = 0; i < s.Length; i++) to.Add(s[i] / peak * 0.7f * Math.Min(1, (s.Length - i) / 4800f));
        }

        static double Hz(double midi) { return 440 * Math.Pow(2, (midi - 69) / 12); }

        static float White() { return (float)(noise.NextDouble() * 2 - 1); }

        static void Pluck(float[] s, double at, double midi, double volume)
        {
            double period = Rate / Hz(midi) - 0.5;
            int n = (int)period;
            float a = (float)(period - n); a = (1 - a) / (1 + a); // tuning all-pass
            var plucked = new float[n];
            float low = 0;
            for (int i = 0; i < n; i++)
            {
                low += 0.55f * (White() - low);
                plucked[i] = low;
            }
            int pick = Math.Max(1, n / 6); // where the string is plucked
            var shaped = new float[n];
            for (int i = 0; i < n; i++) shaped[i] = plucked[i] - 0.7f * plucked[(i + n - pick) % n];
            float last = 0, apIn = 0, apOut = 0, body1 = 0, body2 = 0;
            int start = (int)(at * Rate), p = 0;
            for (int i = start; i < s.Length; i++)
            {
                float x = shaped[p];
                float y = 0.996f * 0.5f * (x + last);
                float z = a * y + apIn - a * apOut;
                last = x;
                apIn = y;
                apOut = z;
                shaped[p] = z;
                p = (p + 1) % n;
                body1 += 0.02f * (x - body1);
                body2 += 0.09f * (x - body2);
                s[i] += (float)volume * (x + 1.5f * (body2 - body1)); // a little wooden body
            }
        }

        static void Kick(float[] s, double at)
        {
            double phase = 0;
            for (int i = 0, o = (int)(at * Rate); i < 0.35 * Rate && o + i < s.Length; i++)
            {
                double t = i / (double)Rate;
                phase += 2 * Math.PI * (48 + 130 * Math.Exp(-t * 35)) / Rate;
                s[o + i] += (float)(1.1 * Math.Sin(phase) * Math.Exp(-t * 9) + (t < 0.004 ? 0.3 * (noise.NextDouble() * 2 - 1) : 0));
            }
        }

        static void Snare(float[] s, double at)
        {
            float low = 0;
            for (int i = 0, o = (int)(at * Rate); i < 0.25 * Rate && o + i < s.Length; i++)
            {
                double t = i / (double)Rate;
                float n = White();
                low += 0.15f * (n - low);
                double skin = Math.Sin(2 * Math.PI * 185 * t) + 0.6 * Math.Sin(2 * Math.PI * 330 * t);
                s[o + i] += (float)(0.75 * (n - low) * Math.Exp(-t * 18) + 0.6 * skin * Math.Exp(-t * 25));
            }
        }

        static void Hat(float[] s, double at, double volume)
        {
            float a = 0, b = 0;
            for (int i = 0, o = (int)(at * Rate); i < 0.08 * Rate && o + i < s.Length; i++)
            {
                float n = White(), once = n - a, twice = once - b; // two high-pass filters in a row
                a = n;
                b = once;
                s[o + i] += (float)(volume * twice * 0.5 * Math.Exp(-i / (double)Rate * 60));
            }
        }

        static void Piano(float[] s, double at, double midi)
        {
            double f = Hz(midi), low = Math.Pow(2, (60 - midi) / 24); // low strings ring longer
            int start = (int)(at * Rate);
            for (int h = 1; h <= 20; h++)
            {
                double partial = f * h * Math.Sqrt(1 + 0.0004 * h * h); // stiff strings
                if (partial > 12000) break;
                double level = Math.Exp(-0.45 * (h - 1)) * Math.Abs(Math.Sin(Math.PI * h / 8)) + 0.001; // hammer at 1/8 of the string
                for (int k = -1; k <= 1; k++) // three slightly detuned strings per note
                {
                    Ring(s, start, partial * (1 + k * 0.00035), 0.75 * level / 3, (2.5 + 0.35 * h) / low, k);
                    Ring(s, start, partial * (1 + k * 0.00035), 0.25 * level / 3, (0.5 + 0.12 * h) / low, k);
                }
            }
            float soft = 0;
            for (int i = 0; i < 0.06 * Rate && start + i < s.Length; i++) // the hammer
            {
                soft += 0.08f * (White() - soft);
                s[start + i] += (float)(0.25 * soft * Math.Exp(-i / (double)Rate * 70));
            }
        }

        /// <summary>A sine that dies away.</summary>
        static void Ring(float[] s, int start, double hz, double level, double fall, double phase)
        {
            double w = 2 * Math.PI * hz / Rate, step = 2 * Math.Cos(w), keep = Math.Exp(-fall / Rate);
            double now = Math.Sin(phase), before = Math.Sin(phase - w), e = level;
            for (int i = start; i < s.Length; i++)
            {
                s[i] += (float)(e * Math.Min(1, (i - start) / 96.0) * now);
                double next = step * now - before;
                before = now;
                now = next;
                e *= keep;
            }
        }

        /// <summary>The echo of a room. A dry computed sound is taken for a synthesizer.</summary>
        static void Room(float[] s, double wet, double seconds)
        {
            var dry = (float[])s.Clone();
            double sum = 0;
            var delays = new List<int>();
            var levels = new List<double>();
            for (double t = 0.003; t < 1.5 * seconds; t += (0.5 + noise.NextDouble()) / 1500)
            {
                double x = Math.Exp(-6.9 * t / seconds) * (noise.Next(2) * 2 - 1);
                delays.Add((int)(t * Rate));
                levels.Add(x);
                sum += x * x;
            }
            for (int k = 0; k < delays.Count; k++)
            {
                float x = (float)(wet * levels[k] / Math.Sqrt(sum));
                int d = delays[k];
                for (int i = d; i < s.Length; i++) s[i] += x * dry[i - d];
            }
        }

        static void Flute(float[] s, double at, double midi, double length)
        {
            double f = Hz(midi), phase = 0;
            float breath = 0, breath2 = 0;
            for (int i = 0, o = (int)(at * Rate); i < length * Rate && o + i < s.Length; i++)
            {
                double t = i / (double)Rate, e = Math.Min(1, t / 0.07) * Math.Min(1, (length - t) / 0.06);
                double vibrato = Math.Sin(2 * Math.PI * 5.2 * t) * Math.Min(1, t / 0.25);
                phase += 2 * Math.PI * f * (1 + 0.004 * vibrato) / Rate;
                breath += 0.25f * (White() - breath);
                breath2 += 0.05f * (breath - breath2);
                double tone = Math.Sin(phase) + 0.28 * Math.Sin(2 * phase) + 0.1 * Math.Sin(3 * phase) + 0.03 * Math.Sin(4 * phase);
                s[o + i] += (float)(e * (1 + 0.15 * vibrato) * tone
                    + e * 0.22 * (breath - breath2) * (1 + 2 * Math.Exp(-t * 25)));
            }
        }

        static void Bell(float[] s, double at, double hz)
        {
            // Partials of a church bell: hum, prime, tierce, quint, nominal and above.
            double[] ratio = { 0.5, 1, 1.183, 1.506, 2, 2.514, 2.662, 3.011, 4.166, 5.433, 6.8, 8.2 };
            double[] level = { 0.35, 0.45, 0.8, 0.25, 1, 0.45, 0.35, 0.5, 0.4, 0.3, 0.2, 0.15 };
            double[] fall = { 0.25, 0.5, 0.7, 1, 1.1, 1.8, 2, 2.2, 3.5, 5, 7, 9 };
            int start = (int)(at * Rate);
            for (int k = 0; k < ratio.Length; k++)
                for (int side = -1; side <= 1; side += 2) // a cast bell is never quite round: each partial beats
                    Ring(s, start, ratio[k] * (hz + side * 0.6), level[k] / 2, fall[k] / 1.5, side);
            for (int i = 0; i < 960 && start + i < s.Length; i++) // the clapper
                s[start + i] += (float)(0.5 * (noise.NextDouble() * 2 - 1) * Math.Exp(-i / 200.0));
        }
    }
}
