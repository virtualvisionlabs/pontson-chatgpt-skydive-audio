// Measuring tools for the tests: a known noise is played, then looked for in what was recorded.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace PontSon
{
    /// <summary>What became of a known noise in a recording.</summary>
    class Found
    {
        /// <summary>Loudness of the noise, 1 = unchanged. Measured piece by piece, then averaged.</summary>
        public double Level;
        /// <summary>Part of the pieces that arrived whole, from 0 to 1.</summary>
        public double Share;
        /// <summary>Where the noise starts in the recording, in frames.</summary>
        public int Start;
        /// <summary>Loudness of its next copy within one second: an echo or a loop.</summary>
        public double NextCopy;
        /// <summary>Where each piece starts in the recording, and how fast it was played (1 = as is).</summary>
        public int[] Places;
        public double[] Speeds;

        public override string ToString()
        {
            return "level " + Level.ToString("0.00") + ", whole pieces " + (Share * 100).ToString("0") + " %";
        }

        /// <summary>The recording put back on the noise's own time: moves and speed changes undone.</summary>
        public float[] Straighten(float[] recording)
        {
            var straight = new float[Places.Length * Measure.Piece];
            for (int i = 0; i < straight.Length; i++)
            {
                int piece = i / Measure.Piece;
                straight[i] = Measure.At(recording, Places[piece] + i % Measure.Piece / Speeds[piece]);
            }
            return straight;
        }
    }

    static class Measure
    {
        const int Rate = 48000;
        public const int Piece = Rate / 4; // 0.25 s
        const int Around = Rate;      // each piece is looked for 1 s before and after its expected place
        const int SamePlace = 480;    // 10 ms: closer than this is the same copy
        const int SpeedSteps = 5;     // PontSon may play up to 0.5 % faster or slower: each 0.1 % is tried

        /// <summary>Soft noise, about -60 dB. The same seed always gives the same noise.</summary>
        public static float[] Noise(int seed, double seconds)
        {
            var random = new Random(seed);
            var noise = new float[(int)(seconds * Rate)];
            float low = 0, lower = 0;
            for (int i = 0; i < noise.Length; i++)
            {
                low += 0.4f * ((float)(random.NextDouble() * 2 - 1) - low);
                lower += 0.4f * (low - lower);
                noise[i] = lower * 0.0025f;
            }
            return noise;
        }

        /// <summary>
        /// Looks for each piece of the noise on its own. On a busy PC, PontSon lengthens its delay and plays a little
        /// faster or slower to get there: one alignment for the whole noise would call that a loss.
        /// </summary>
        public static Found Find(float[] recording, float[] noise)
        {
            int pieces = noise.Length / Piece;
            var found = new Found { Places = new int[pieces], Speeds = new double[pieces] };
            int start = 0;
            double loudest = 0;
            for (int p = 0; p < pieces; p++) // the clearest piece tells where the noise is
            {
                double[] match = Correlate(recording, 0, recording.Length, Part(noise, p * Piece, Piece, 1));
                int best = Highest(match);
                if (match[best] > loudest) { loudest = match[best]; start = best - p * Piece; }
            }
            // The whole pieces' correlations, each centred on its own best place. A piece cut in two by a move
            // is found twice, and would pass for an echo.
            var sum = new double[2 * Around + 1];
            int whole = 0;
            for (int p = 0; p < pieces; p++)
            {
                int from = start + p * Piece - Around, best = 0;
                double[] match = null;
                for (int step = -SpeedSteps; step <= SpeedSteps; step++)
                {
                    double speed = 1 + step * 0.001;
                    double[] tried = Correlate(recording, from, 2 * Around, Part(noise, p * Piece, Piece, speed));
                    int highest = Highest(tried);
                    if (match != null && tried[highest] <= match[best]) continue;
                    match = tried;
                    best = highest;
                    found.Speeds[p] = speed;
                }
                found.Places[p] = from + best;
                found.Level += match[best] / pieces;
                if (match[best] < 0.8 || match[best] > 1.2) continue;
                whole++;
                for (int i = 0; i < sum.Length; i++)
                {
                    int at = best + i - Around;
                    if (at >= 0 && at < match.Length) sum[i] += match[at];
                }
            }
            found.Start = found.Places[0];
            found.Share = (double)whole / pieces;
            for (int i = 0; i < sum.Length; i++)
                if (Math.Abs(i - Around) > SamePlace) found.NextCopy = Math.Max(found.NextCopy, Math.Abs(sum[i]) / Math.Max(1, whole));
            return found;
        }

        /// <summary>
        /// The loudest trace of a noise that should NOT be there, over every window of 2 s. Shorter windows would
        /// find chance resemblances with the other sounds. Straighten the recording first.
        /// </summary>
        public static double Trace(float[] recording, float[] noise)
        {
            double worst = 0;
            for (int from = 0; from + 2 * Rate <= noise.Length; from += Rate / 2)
            {
                double[] match = Correlate(recording, 0, recording.Length, Part(noise, from, 2 * Rate, 1));
                worst = Math.Max(worst, match[Highest(match)]);
            }
            return worst;
        }

        /// <summary>The sound between two frames, on a straight line.</summary>
        public static float At(float[] sound, double place)
        {
            int whole = (int)Math.Floor(place);
            if (whole < 0 || whole + 1 >= sound.Length) return 0;
            float t = (float)(place - whole);
            return sound[whole] * (1 - t) + sound[whole + 1] * t;
        }

        static float[] Part(float[] noise, int from, int length, double speed)
        {
            var part = new float[length];
            for (int i = 0; i < length; i++) part[i] = At(noise, from + i * speed);
            return part;
        }

        static int Highest(double[] values)
        {
            int best = 0;
            for (int i = 1; i < values.Length; i++) if (values[i] > values[best]) best = i;
            return best;
        }

        /// <summary>How loud a sound is at each place of the recording, starting at <paramref name="from"/>.</summary>
        static double[] Correlate(float[] recording, int from, int places, float[] sound)
        {
            int size = 1;
            while (size < places + sound.Length) size <<= 1;
            var x = new Complex[size];
            var y = new Complex[size];
            double energy = 0;
            for (int i = Math.Max(0, -from); i < places + sound.Length && from + i < recording.Length; i++) x[i] = recording[from + i];
            for (int i = 0; i < sound.Length; i++)
            {
                y[i] = sound[i];
                energy += sound[i] * sound[i];
            }
            Fourier(x, false);
            Fourier(y, false);
            for (int i = 0; i < size; i++) x[i] *= Complex.Conjugate(y[i]);
            Fourier(x, true);
            var match = new double[places];
            for (int i = 0; i < places; i++) match[i] = x[i].Real / energy;
            return match;
        }

        static void Fourier(Complex[] a, bool back)
        {
            int n = a.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { Complex t = a[i]; a[i] = a[j]; a[j] = t; }
            }
            for (int length = 2; length <= n; length <<= 1)
            {
                int half = length / 2;
                var turn = new Complex[half];
                for (int k = 0; k < half; k++) turn[k] = Complex.FromPolarCoordinates(1, (back ? 2 : -2) * Math.PI * k / length);
                for (int i = 0; i < n; i += length)
                    for (int k = 0; k < half; k++)
                    {
                        Complex u = a[i + k], v = a[i + k + half] * turn[k];
                        a[i + k] = u + v;
                        a[i + k + half] = u - v;
                    }
            }
            if (back) for (int i = 0; i < n; i++) a[i] /= n;
        }
    }
}
