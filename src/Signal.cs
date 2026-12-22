// The sound itself: joining two clocks without clicks, keeping the voice out of the loudspeakers' echo, never clipping.
using System;

namespace PontSon
{
    /// <summary>
    /// Holds sound between the thread that records it and the thread that plays it.
    /// The two devices have different clocks, so the reader speeds up or slows down by at most 0.5 %
    /// to keep the delay near the target instead of letting it grow. On a busy PC the recorder is sometimes
    /// late: each hole this makes raises the target by 10 ms, so the holes stop after a few seconds.
    /// </summary>
    class Bridge
    {
        const int Capacity = 48000; // 1 s, in frames
        const int Step = 480, MostDelay = 80 * 48, ShortHole = 9600; // 10 ms, 80 ms, 200 ms
        readonly float[] ring = new float[Capacity * 2];
        readonly object gate = new object();
        int target, dry;
        long written;
        double read;
        double averageFill;
        bool flowing, hole;
        public int Gaps;  // times it ran dry: a hole in the sound
        public int Skips; // times the delay had to be cut because it got too long

        public Bridge(int targetMs) { target = targetMs * 48; averageFill = target; }

        /// <summary>Sound waiting, in milliseconds: the delay added by this buffer.</summary>
        public double DelayMs { get { lock (gate) return flowing ? (written - read) / 48.0 : 0; } }

        public void Write(float[] data, int count)
        {
            lock (gate)
            {
                for (int i = 0; i < count; i += 2)
                {
                    int p = (int)(written % Capacity) * 2;
                    ring[p] = data[i]; ring[p + 1] = data[i + 1];
                    written++;
                }
            }
        }

        /// <summary>Adds the waiting sound into <paramref name="mix"/>.</summary>
        public void AddTo(float[] mix, int count, float gain)
        {
            lock (gate)
            {
                double fill = written - read;
                if (!flowing)
                {
                    dry += count / 2;
                    if (fill < target) return;
                    // A long silence means the source was replaced, not that it was late.
                    if (hole && dry < ShortHole) { Gaps++; target = Math.Min(MostDelay, target + Step); }
                    hole = false;
                    if (fill < target) return;
                    flowing = true;
                    read = written - target;
                    averageFill = target;
                    fill = target;
                }
                if (fill > target + 4800) // more than 100 ms late: come back at once
                {
                    read = written - target;
                    averageFill = target;
                    fill = target;
                    Skips++;
                }
                averageFill += (fill - averageFill) * 0.02;
                double speed = 1 + Math.Max(-0.005, Math.Min(0.005, (averageFill - target) / target * 0.01));
                for (int i = 0; i < count; i += 2)
                {
                    long whole = (long)read;
                    if (whole + 2 >= written) { flowing = false; hole = true; dry = 0; return; } // ran dry: wait for the target again
                    float t = (float)(read - whole);
                    mix[i] += gain * Curve(whole, 0, t);
                    mix[i + 1] += gain * Curve(whole, 1, t);
                    read += speed;
                }
            }
        }

        float At(long frame, int channel) { return frame < 0 ? 0 : ring[(int)(frame % Capacity) * 2 + channel]; }

        // Cubic Hermite between frame and frame + 1.
        float Curve(long f, int c, float t)
        {
            float a = At(f - 1, c), b = At(f, c), d = At(f + 1, c), e = At(f + 2, c);
            float m1 = (d - a) * 0.5f, m2 = (e - b) * 0.5f;
            float t2 = t * t, t3 = t2 * t;
            return (2 * t3 - 3 * t2 + 1) * b + (t3 - 2 * t2 + t) * m1 + (-2 * t3 + 3 * t2) * d + (t3 - t2) * m2;
        }
    }

    /// <summary>
    /// Loudspeaker mode for the voice: the microphone is closed while the PC or Skydive makes sound,
    /// and for a moment after. Otherwise the microphone would pick up the loudspeakers and send them twice.
    /// </summary>
    class EchoGate
    {
        const float Threshold = 0.003f; // about -50 dB
        const int HoldFrames = 48000 * 4 / 10;
        int hold;
        float open;

        public bool Open { get { return hold == 0; } }

        public void Heard(float peak, int frames)
        {
            if (peak > Threshold) hold = HoldFrames;
            else hold = Math.Max(0, hold - frames);
        }

        /// <summary>Fades the voice in or out over about 5 ms, so opening and closing make no click.</summary>
        public void Apply(float[] voice, int count)
        {
            float goal = Open ? 1 : 0;
            for (int i = 0; i < count; i += 2)
            {
                open += Math.Max(-0.004f, Math.Min(0.004f, goal - open));
                voice[i] *= open; voice[i + 1] *= open;
            }
        }
    }

    /// <summary>Turns the level down when the sum would go over full scale.</summary>
    class Limiter
    {
        const float Ceiling = 0.98f;
        float gain = 1;

        public void Apply(float[] mix, int count)
        {
            for (int i = 0; i < count; i += 2)
            {
                float peak = Math.Max(Math.Abs(mix[i]), Math.Abs(mix[i + 1]));
                gain += (1 - gain) * 0.0002f;
                if (peak * gain > Ceiling) gain = Ceiling / peak;
                mix[i] *= gain; mix[i + 1] *= gain;
            }
        }
    }

    /// <summary>The loudest moment since the last look.</summary>
    class Peak
    {
        float max;
        readonly object gate = new object();
        public void Add(float[] data, int count) { Add(Of(data, count)); }
        public void Add(float p) { lock (gate) if (p > max) max = p; }
        public float Take() { lock (gate) { float m = max; max = 0; return m; } }
        public static float Of(float[] data, int count)
        {
            float m = 0;
            for (int i = 0; i < count; i++) { float a = Math.Abs(data[i]); if (a > m) m = a; }
            return m;
        }
        public static double Db(float p) { return p < 0.00001f ? -100 : 20 * Math.Log10(p); }
    }
}
