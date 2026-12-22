// The sealed secret: a blind hearing test anyone can run and check.
//
// PontSon draws words, a number of beeps and some instruments, and shows the SHA-256 of the secret BEFORE
// playing it. You ask Skydive what it heard, then you reveal. If the revealed line has the same SHA-256,
// nobody changed the answer afterwards. A random 128-bit number is part of the line: without it, the
// short word list could simply be tried until the fingerprint matched.
//
// Skydive sees the screen, so until the reveal the secret exists only in this object: never in a window,
// a file, the log or the command line.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Text;
using System.Threading;

namespace PontSon
{
    class Secret : IDisposable
    {
        static readonly string[] English =
        {
            "apple", "window", "river", "candle", "monkey", "garden", "pencil", "thunder",
            "pocket", "island", "butter", "castle", "dragon", "hammer", "jacket", "ladder",
            "mirror", "orange", "pillow", "rocket", "saddle", "tiger", "violet", "wagon",
            "banana", "carpet", "dolphin", "feather", "helmet", "lemon", "magnet", "potato"
        };
        static readonly string[] French =
        {
            "pomme", "rideau", "bouteille", "cheval", "montagne", "jardin", "crayon", "tonnerre",
            "valise", "cuisine", "beurre", "dragon", "marteau", "jacinthe", "miroir", "orange",
            "oreiller", "tortue", "tigre", "violette", "wagon", "banane", "tapis", "dauphin",
            "casque", "citron", "patate", "requin", "soleil", "tambourin", "fourchette", "escalier"
        };
        public static readonly string[] Instruments = { "guitar", "drums", "piano", "flute", "bells" };

        readonly string line, words, beeps, instruments;
        readonly float[] sound;
        Thread playing;
        volatile bool stop;

        public readonly string Fingerprint;
        public readonly bool WordsInEnglish;
        public string Words { get { return Revealed ? words : null; } }
        public string Beeps { get { return Revealed ? beeps : null; } }
        public string Played { get { return Revealed ? instruments : null; } }
        public bool Revealed { get; private set; }
        public bool Playing { get { return playing != null && playing.IsAlive; } }
        public bool Failed { get; private set; }

        public Secret(bool french, bool bridgeOn)
        {
            using (var random = new RNGCryptoServiceProvider())
            using (var speaker = new SpeechSynthesizer())
            {
                bool inFrench = french && ChooseVoice(speaker, "fr");
                bool voice = inFrench || ChooseVoice(speaker, "en");
                List<string> drawn = voice ? Draw(random, inFrench ? French : English, 3) : new List<string>();
                int count = 2 + Next(random, 5);
                List<string> players = Draw(random, Instruments, 3);
                var salt = new byte[16];
                random.GetBytes(salt);

                WordsInEnglish = voice && !inFrench;
                words = voice ? string.Join(", ", drawn) : "none (no voice installed)";
                beeps = count.ToString();
                instruments = string.Join(", ", players);
                line = "PontSon secret | words: " + words + " | beeps: " + beeps + " | instruments: " + instruments
                    + " | PontSon: " + (bridgeOn ? "on" : "off") + " | random: " + Hex(salt);
                Fingerprint = Sha256(line);
                sound = Record(speaker, drawn, count, players);
            }
        }

        static float[] Record(SpeechSynthesizer speaker, List<string> words, int beeps, List<string> instruments)
        {
            var all = new List<float>();
            Synth.Silence(all, 0.3);
            foreach (string word in words)
            {
                all.AddRange(Speak(speaker, word));
                Synth.Silence(all, 0.45);
            }
            Synth.Silence(all, 0.4);
            for (int i = 0; i < beeps; i++)
            {
                Synth.Beep(all);
                Synth.Silence(all, 0.35);
            }
            Synth.Silence(all, 0.5);
            foreach (string instrument in instruments)
            {
                Synth.Play(all, instrument);
                Synth.Silence(all, 0.6);
            }
            return all.ToArray();
        }

        public double Seconds { get { return sound.Length / 48000.0; } }

        /// <summary>The secret, to be shown from now on. Anyone can hash this exact line.</summary>
        public string Reveal()
        {
            Revealed = true;
            return line;
        }

        public static string Sha256(string text)
        {
            using (var h = SHA256.Create()) return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(text)));
        }

        static string Hex(byte[] bytes) { return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant(); }

        /// <summary>Plays it like any other app would: through the normal output of the PC.</summary>
        public void Play(float volume)
        {
            if (Playing) return;
            stop = false;
            Failed = false;
            playing = new Thread(() =>
            {
                try { Failed = !PlayAll(volume); }
                catch (AudioError) { Failed = true; }
            }) { IsBackground = true, Name = "Secret" };
            playing.Start();
        }

        /// <summary>False when it did not play to the end, unless it was asked to stop.</summary>
        bool PlayAll(float volume)
        {
            Device output = Devices.Default(Flow.Render, Role.Multimedia);
            if (output == null || output.IsCable) return false;
            int at = 0;
            Action<float[], int> fill = (mix, n) =>
            {
                for (int i = 0; i < n; i += 2, at++)
                    mix[i] = mix[i + 1] = at < sound.Length ? sound[at] * volume : 0;
            };
            using (var player = new Player(output, false, fill))
                while (!stop && !player.Failed && at < sound.Length + 9600) Thread.Sleep(20);
            return stop || at >= sound.Length;
        }

        public void Dispose()
        {
            stop = true;
            if (playing != null) playing.Join(1000);
        }

        static bool ChooseVoice(SpeechSynthesizer s, string language)
        {
            try
            {
                foreach (InstalledVoice v in s.GetInstalledVoices())
                {
                    if (!v.Enabled || !v.VoiceInfo.Culture.Name.StartsWith(language, StringComparison.OrdinalIgnoreCase)) continue;
                    s.SelectVoice(v.VoiceInfo.Name);
                    return true;
                }
            }
            catch { } // a broken voice is the same as no voice
            return false;
        }

        static float[] Speak(SpeechSynthesizer s, string word)
        {
            using (var memory = new MemoryStream())
            {
                s.Rate = -2;
                s.SetOutputToAudioStream(memory, new SpeechAudioFormatInfo(48000, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
                s.Speak(word);
                s.SetOutputToNull();
                byte[] b = memory.ToArray();
                var f = new float[b.Length / 2];
                for (int i = 0; i < f.Length; i++) f[i] = BitConverter.ToInt16(b, i * 2) / 32768f * 0.9f;
                return f;
            }
        }

        static int Next(RandomNumberGenerator r, int below)
        {
            var b = new byte[4];
            uint limit = uint.MaxValue - uint.MaxValue % (uint)below, x;
            do { r.GetBytes(b); x = BitConverter.ToUInt32(b, 0); } while (x >= limit); // no bias
            return (int)(x % (uint)below);
        }

        static List<string> Draw(RandomNumberGenerator r, string[] from, int count)
        {
            var left = new List<string>(from);
            var drawn = new List<string>();
            while (drawn.Count < count)
            {
                int i = Next(r, left.Count);
                drawn.Add(left[i]);
                left.RemoveAt(i);
            }
            return drawn;
        }
    }
}
