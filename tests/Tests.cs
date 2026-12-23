// Automatic tests. Run tests\run.cmd. Needs VB-Cable for the sound tests.
// The Windows default microphone is never changed: a text file plays the part of Windows.
// Test sounds are noise at about -60 dB, practically inaudible, found again by correlation.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace PontSon
{
    static class Tests
    {
        [DllImport("ntdll.dll")] static extern int NtSuspendProcess(IntPtr h);

        static int passed, failed;
        static string exe, work, self;

        static void Check(string name, bool ok, string detail)
        {
            if (ok) passed++; else failed++;
            Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name + (detail == "" ? "" : "   [" + detail + "]"));
        }

        static int Main(string[] a)
        {
            self = Process.GetCurrentProcess().MainModule.FileName;
            if (a.Length >= 3 && a[0] == "play") return PlayNoise(int.Parse(a[1]), double.Parse(a[2]), a.Length > 3 ? a[3] : "");
            if (a.Length >= 2 && a[0] == "record-real-mic") return HoldRealMicrophone(int.Parse(a[1]));
            if (a.Length >= 2 && a[0] == "export-instruments") return ExportInstruments(a[1]);
            if (a.Length >= 1 && a[0].StartsWith("--")) return 0; // the engine under test looks for a guard: there is none here
            exe = Path.Combine(Path.GetDirectoryName(self), "PontSon.exe");
            work = Path.Combine(Path.GetDirectoryName(self), "work");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            Log.Folder = work;
            if (a.Length >= 1 && a[0] == "real-microphone") return RealMicrophone();
            string only = a.Length > 0 ? a[0] : "all";
            if (only == "all" || only == "unit") { MeasureTests(); SignalTests(); CableNameTests(); MicrophoneTests(); SecretTests(); }
            if (only == "all" || only == "sound") SoundTests();
            if (only == "all" || only == "kill") KillTests();
            if (only == "all" || only == "change") ChangeTests();
            if (only == "all" || only == "shutdown") ShutdownTests();
            if (only == "all" || only == "blind") BlindTests();
            Console.WriteLine("\n" + passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------ the measuring tools themselves

        static void MeasureTests()
        {
            // What a busy PC does: the sound is played 0.4 % too slowly, and moves by 30 ms after each second.
            float[] noise = Measure.Noise(1, 3), agent = Measure.Noise(2, 7);
            float[] bent = new float[5 * 48000], leak = new float[5 * 48000], holes = new float[5 * 48000];
            for (int i = 0; i < bent.Length - 24000; i++)
            {
                double place = i * 0.996 - i / 48000 * 1440;
                bent[24000 + i] = Measure.At(noise, place);
                leak[24000 + i] = bent[24000 + i] + 0.1f * Measure.At(agent, place + 72000);
                holes[24000 + i] = i % 24000 < 12000 ? bent[24000 + i] : 0;
            }
            Found f = Measure.Find(bent, noise);
            Check("measure: sound that moved is still whole, and is no echo", Whole(f) && f.NextCopy < 0.05,
                f + ", next copy " + f.NextCopy.ToString("0.000"));
            f = Measure.Find(holes, noise);
            Check("measure: sound with holes is not whole", !Whole(f), f.ToString());
            f = Measure.Find(new float[5 * 48000], noise);
            Check("measure: silence is not whole", !Whole(f), f.ToString());

            var echo = new float[bent.Length];
            for (int i = 0; i < echo.Length; i++) echo[i] = bent[i] + (i < 9600 ? 0 : 0.1f * bent[i - 9600]);
            f = Measure.Find(echo, noise);
            Check("measure: an echo at one tenth of the level is seen", f.NextCopy > 0.05, "next copy " + f.NextCopy.ToString("0.000"));

            double clean = Measure.Trace(Measure.Find(bent, noise).Straighten(bent), agent);
            double seen = Measure.Trace(Measure.Find(leak, noise).Straighten(leak), agent);
            Check("measure: a leak at one tenth of the level is seen", clean < 0.05 && seen > 0.05,
                "without " + clean.ToString("0.000") + ", with " + seen.ToString("0.000")
                + ", not straightened " + Measure.Trace(leak, agent).ToString("0.000"));
        }

        // ------------------------------------------------------------ the sound code

        static void SignalTests()
        {
            TwoClocks();
            BusyPc();

            var loud = new float[9600];
            for (int i = 0; i < loud.Length; i++) loud[i] = (float)(1.9 * Math.Sin(i * 0.03));
            new Limiter().Apply(loud, loud.Length);
            float peak = Peak.Of(loud, loud.Length);
            Check("limiter: never over full scale", peak <= 0.981f, peak.ToString("0.00"));

            var gate = new EchoGate();
            bool openWhenQuiet = VoiceAfter(gate, 0, 100) > 0.99f;
            bool shutWhenLoud = VoiceAfter(gate, 0.1f, 30) == 0;
            bool stillShut = VoiceAfter(gate, 0, 200) == 0; // the room still rings
            bool openAgain = VoiceAfter(gate, 0, 400) > 0.99f;
            Check("loudspeaker mode: voice open in silence, shut during sound, back after",
                openWhenQuiet && shutWhenLoud && stillShut && openAgain, "");
        }

        /// <summary>Two clocks 0.1 % apart for 10 minutes: the delay must stay put, with no cut.</summary>
        static void TwoClocks()
        {
            var bridge = new Bridge(20);
            var mix = new float[960];
            double phase = 0, owed = 0;
            float last = 0, jump = 0, worst = 0;
            for (int i = 0; i < 60000; i++)
            {
                owed += 480 * 1.001;
                var block = new float[(int)owed * 2];
                owed -= (int)owed;
                for (int k = 0; k < block.Length; k += 2)
                {
                    block[k] = block[k + 1] = (float)Math.Sin(phase);
                    phase += 2 * Math.PI * 440 / 48000;
                }
                bridge.Write(block, block.Length);
                Array.Clear(mix, 0, mix.Length);
                bridge.AddTo(mix, mix.Length, 1);
                if (i > 200) worst = Math.Max(worst, (float)bridge.DelayMs);
                for (int k = 0; k < mix.Length; k += 2)
                {
                    if (i > 200) jump = Math.Max(jump, Math.Abs(mix[k] - last));
                    last = mix[k];
                }
            }
            Check("clock drift: delay stays bounded", worst < 60 && bridge.Skips == 0,
                "worst " + worst.ToString("0") + " ms, cuts " + bridge.Skips);
            Check("clock drift: no click", jump < 0.065, "largest step " + jump.ToString("0.000") + ", pure tone 0.058");
        }

        /// <summary>Once a second the recorder is 50 ms late. The bridge must learn from the first holes and stop making them.</summary>
        static void BusyPc()
        {
            var bridge = new Bridge(20);
            float[] block = new float[960], mix = new float[960];
            int early = 0;
            for (int i = 0; i < 6000; i++)
            {
                int place = i % 100;
                int blocks = place < 95 ? 1 : place == 99 ? 5 : 0;
                for (int k = 0; k < blocks; k++) bridge.Write(block, block.Length);
                bridge.AddTo(mix, mix.Length, 1);
                if (i == 999) early = bridge.Gaps;
            }
            Check("busy PC: the delay adapts, no more holes after 10 s", bridge.Gaps == early && bridge.DelayMs < 100,
                "holes " + early + " then " + (bridge.Gaps - early) + ", delay " + bridge.DelayMs.ToString("0") + " ms");
        }

        /// <summary>How open the voice is after the loudspeakers played at this level for this long.</summary>
        static float VoiceAfter(EchoGate gate, float loudspeakers, int milliseconds)
        {
            var voice = new float[960]; // 10 ms
            for (int t = 0; t < milliseconds; t += 10)
            {
                for (int i = 0; i < voice.Length; i++) voice[i] = 1;
                gate.Heard(loudspeakers, voice.Length / 2);
                gate.Apply(voice, voice.Length);
            }
            return voice[voice.Length - 2];
        }

        // ------------------------------------------------------------ finding the cable on somebody else's PC

        static void CableNameTests()
        {
            Device speakers = Named("Speakers (Some Audio)", "Some Audio"), wide = Named("CABLE In 16ch", Cable.Driver);
            Func<string, Device> driver = name => Named(name + " (VB-Audio Virtual Cable)", Cable.Driver);
            Func<Device[], string> pick = all =>
            {
                Device found = Cable.Pick(new List<Device>(all), "CABLE Input");
                return found == null ? "none" : found.Name;
            };
            Device usual = driver("CABLE Input"), french = driver("Haut-parleurs"), english = driver("Speakers");
            Check("cable: found by its name", pick(new[] { speakers, wide, usual }) == usual.Name, "");
            Check("cable not renamed yet, before the restart: found by its driver, in any language",
                pick(new[] { speakers, wide, french }) == french.Name && pick(new[] { speakers, wide, english }) == english.Name
                && french.IsCable && !speakers.IsCable, "");
            Check("no cable: says so, and does not take the speakers", pick(new[] { speakers }) == "none", "");
            Device adapter = Named("Speakers (Cable Matters USB Audio)", "Cable Matters USB Audio");
            Device second = Named("CABLE-A Output (VB-Audio Cable A)", "VB-Audio Cable A");
            Check("a real adapter with \"cable\" in its brand is not a virtual cable",
                !adapter.IsCable && second.IsCable && usual.IsCable, "");
        }

        static Device Named(string name, string adapter) { return new Device { Id = name, Name = name, Adapter = adapter }; }

        // ------------------------------------------------------------ the microphone rules

        static string Fresh(string name, params string[] windows)
        {
            string d = Path.Combine(work, name);
            Directory.CreateDirectory(d);
            SetWindows(d, windows);
            return d;
        }

        /// <summary>The three default microphones, then the active ones.</summary>
        static void SetWindows(string d, params string[] lines) { File.WriteAllLines(Path.Combine(d, "windows.txt"), lines); }
        static string Three(string d) { return string.Join(",", FileDefaults.Read(Path.Combine(d, "windows.txt")), 0, 3); }
        static Microphone Mic(string d)
        {
            return new Microphone(new FileDefaults(Path.Combine(d, "windows.txt")), d, "PontSonTest");
        }

        static void MicrophoneTests()
        {
            string d = Fresh("m1", "A", "A", "B", "A", "B");
            Microphone m = Mic(d);
            m.Borrow();
            bool took = Three(d) == "cable,cable,cable" && m.IsCable;
            bool ok = m.GiveBack(0);
            Check("each of the three Windows roles comes back as it was",
                took && ok && Three(d) == "A,A,B" && !m.Borrowed, Three(d));

            d = Fresh("m2", "A", "A", "A", "A", "B");
            m = Mic(d);
            m.Borrow();
            SetWindows(d, "B", "B", "B", "A", "B");
            ok = m.GiveBack(0);
            Check("a microphone chosen by the user meanwhile is kept", ok && Three(d) == "B,B,B", Three(d));

            d = Fresh("m3", "A", "A", "A", "A", "B");
            m = Mic(d);
            m.Borrow();
            SetWindows(d, "cable", "cable", "cable", "B");
            ok = m.GiveBack(0);
            Check("microphone unplugged meanwhile: another real one, not the cable", ok && Three(d) == "B,B,B", Three(d));

            d = Fresh("m4", "A", "A", "A", "A");
            m = Mic(d);
            m.Borrow();
            m.Borrow();
            ok = m.GiveBack(0);
            Check("starting again after a crash does not forget the real microphone", ok && Three(d) == "A,A,A", Three(d));

            d = Fresh("m5", "A", "A", "A", "A", "B");
            m = Mic(d);
            m.Borrow();
            SetWindows(d, "B", "B", "B", "A", "B");
            m.Borrow();
            ok = m.GiveBack(0);
            Check("an old note does not replace a newer choice", ok && Three(d) == "B,B,B", Three(d));

            d = Fresh("m6", "cable", "cable", "cable");
            m = Mic(d);
            m.Borrow();
            ok = m.GiveBack(0);
            Check("no real microphone at all: nothing to give back, no false alarm", ok && !m.Borrowed, Three(d));

            d = Fresh("m7", "A", "A", "A", "A");
            m = Mic(d);
            m.Borrow();
            SetWindows(d, "cable", "cable", "cable");
            ok = m.GiveBack(0);
            bool kept = m.Borrowed;
            SetWindows(d, "cable", "cable", "cable", "A");
            Check("could not give back: says so, keeps the note, succeeds later",
                !ok && kept && m.GiveBack(0) && Three(d) == "A,A,A", Three(d));
        }

        // ------------------------------------------------------------ the sealed secret

        static void SecretTests()
        {
            const string Form = @"^PontSon secret \| words: (.+) \| beeps: ([2-6]) \| instruments: (\w+), (\w+), (\w+)" +
                @" \| PontSon: on \| random: ([0-9a-f]{32})$";
            HashSet<string> salts = new HashSet<string>(), instruments = new HashSet<string>();
            bool match = true, shape = true, salt = true;
            for (int i = 0; i < 12; i++)
                using (var s = new Secret(false, true))
                {
                    string print = s.Fingerprint, line = s.Reveal();
                    match &= Secret.Sha256(line) == print;
                    Match parts = Regex.Match(line, Form);
                    shape &= parts.Success;
                    instruments.Add(parts.Groups[3].Value);
                    salt &= salts.Add(parts.Groups[6].Value);
                }
            Check("secret: the fingerprint matches the revealed line", match && shape, "");
            Check("secret: every draw differs, with its own 128-bit number", salt && instruments.Count > 1, "");
        }

        // ------------------------------------------------------------ real sound through the real cable

        /// <summary>"louder": about -46 dB, enough to close the voice in loudspeaker mode. "other-output": not the default one.</summary>
        static int PlayNoise(int seed, double seconds, string how)
        {
            float[] noise = Measure.Noise(seed, seconds);
            if (how == "louder") for (int i = 0; i < noise.Length; i++) noise[i] *= 5;
            Device output = Devices.Default(Flow.Render, Role.Multimedia);
            if (how == "other-output") output = Devices.Active(Flow.Render).Find(d => d.Id != output.Id && d.Id != Cable.Input.Id);
            if (output == null) return 3;
            int at = 0;
            Action<float[], int> fill = (mix, n) =>
            {
                for (int i = 0; i < n; i += 2, at++) mix[i] = mix[i + 1] = at < noise.Length ? noise[at] : 0;
            };
            using (new Player(output, false, fill))
                while (at < noise.Length + 4800) Thread.Sleep(20);
            return 0;
        }

        /// <summary>Each instrument in its own WAV file, for a listening model or your own ears.</summary>
        static int ExportInstruments(string folder)
        {
            Directory.CreateDirectory(folder);
            foreach (string name in Secret.Instruments)
            {
                var sound = new List<float>();
                Synth.Play(sound, name);
                SaveWav(Path.Combine(folder, name + ".wav"), sound, 1);
            }
            return 0;
        }

        static void SaveWav(string file, List<float> s, float gain)
        {
            using (var w = new BinaryWriter(File.Create(file)))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + s.Count * 2);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16);
                w.Write((short)1);  // PCM
                w.Write((short)1);  // mono
                w.Write(48000);     // frames per second
                w.Write(96000);     // bytes per second
                w.Write((short)2);  // bytes per frame
                w.Write((short)16); // bits
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(s.Count * 2);
                foreach (float x in s) w.Write((short)(Math.Max(-1, Math.Min(1, x * gain)) * 32767));
            }
        }

        static int HoldRealMicrophone(int seconds)
        {
            Device mic = Devices.Active(Flow.Capture).Find(x => !x.IsCable); // sound is thrown away
            if (mic == null) return 3;
            using (Recorder.FromMicrophone(mic, (d, n, t) => { })) Thread.Sleep(seconds * 1000);
            return 0;
        }

        static Process Run(string file, string arguments, string testDir)
        {
            var i = new ProcessStartInfo(file, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            if (testDir != null) i.EnvironmentVariables["PONTSON_TEST_DIR"] = testDir;
            return Process.Start(i);
        }

        static bool Wait(double seconds, Func<bool> until)
        {
            var c = Stopwatch.StartNew();
            while (c.Elapsed.TotalSeconds < seconds)
            {
                if (until()) return true;
                Thread.Sleep(100);
            }
            return until();
        }

        /// <summary>The sound got through: right level, and at least 8 pieces out of 10 intact.</summary>
        static bool Whole(Found f) { return f.Level > 0.8 && f.Level < 1.2 && f.Share >= 0.8; }

        /// <summary>What one device received during a take: the left channel, and the time of its first frame.</summary>
        class Tape
        {
            readonly List<float> sound = new List<float>();
            long start;

            /// <summary>Time of the first frame, in milliseconds.</summary>
            public double StartMs { get { return start / 10000.0; } }

            public void Add(float[] data, int count, long time)
            {
                lock (sound)
                {
                    if (start == 0) start = time;
                    for (int i = 0; i < count; i += 2) sound.Add(data[i]);
                }
            }

            public float[] ToArray() { lock (sound) return sound.ToArray(); }
        }

        /// <summary>
        /// Records what Skydive would hear while something plays. The noise is so soft that any other sound of the PC
        /// would hide it: then the take is done again.
        /// </summary>
        static float[] Take(Engine engine, Func<Tape> play)
        {
            for (int tries = 0; ; tries++)
            {
                float[] heard = play().ToArray();
                engine.HeardTap = null;
                if (tries == 9 || Peak.Of(heard, heard.Length) <= 0.01f) return heard;
                Console.WriteLine("      (another program made a sound during the test: once more)");
                Thread.Sleep(3000);
            }
        }

        static Tape Listen(Engine engine)
        {
            var tape = new Tape();
            engine.HeardTap = tape.Add;
            return tape;
        }

        static void SoundTests()
        {
            if (Cable.Input == null)
            {
                Console.WriteLine("SKIP  sound tests: VB-Cable is not installed");
                return;
            }
            Environment.SetEnvironmentVariable("PONTSON_TEST_APP", "FakeSkydive.exe");
            string fake = Path.Combine(Path.GetDirectoryName(self), "FakeSkydive.exe");
            string other = Path.Combine(Path.GetDirectoryName(self), "OtherApp.exe");
            File.Copy(self, fake, true);
            File.Copy(self, other, true);
            var engine = new Engine(Mic(Fresh("sound", "A", "A", "A", "A")), true);
            engine.Start();
            try
            {
                Check("the pipe opens on the real cable", Wait(8, () => engine.Flowing), string.Join(",", engine.Problems));
                AnotherAppIsHeard(engine, other);
                SkydiveIsLeftOut(engine, fake, other);
                RealMicrophoneIsNoticed(engine, fake);
                VoiceOpensOnlyWhenAsked(engine);
                VoiceAndMusicTogether(engine, fake, other);
                VoiceWaitsForSilence(engine, fake, other);
                ProblemsOfOtherPcs(engine);
            }
            finally { engine.Stop(); }
            AnyOutputIsHeard(other);
            CableTaken();
            Environment.SetEnvironmentVariable("PONTSON_TEST_APP", null);
        }

        static void AnotherAppIsHeard(Engine engine, string other)
        {
            Tape cable = null, speakers = null;
            float[] heard = Take(engine, () =>
            {
                speakers = new Tape();
                cable = Listen(engine);
                using (Recorder.FromSpeakers(Devices.Default(Flow.Render, Role.Multimedia), speakers.Add))
                {
                    Thread.Sleep(500);
                    Run(other, "play 11 4", null).WaitForExit();
                    Thread.Sleep(500);
                }
                return cable;
            });
            float[] noise = Measure.Noise(11, 4);
            Found cableSide = Measure.Find(heard, noise), speakerSide = Measure.Find(speakers.ToArray(), noise);
            Check("app closed: another app's sound arrives, same level", Whole(cableSide), cableSide + ", holes " + engine.Gaps);
            Check("it arrives once: no echo, no loop", Whole(cableSide) && cableSide.NextCopy < 0.05,
                "next copy " + cableSide.NextCopy.ToString("0.000"));

            double delay = cable.StartMs - speakers.StartMs + (cableSide.Start - speakerSide.Start) / 48.0;
            bool clear = speakerSide.Level > speakerSide.NextCopy * 4 && Whole(cableSide);
            Check("delay behind the speakers under 150 ms", clear && delay > -5 && delay < 150,
                "measured " + delay.ToString("0") + " ms, speakers' own level " + speakerSide.Level.ToString("0.000"));
        }

        static void SkydiveIsLeftOut(Engine engine, string fake, string other)
        {
            bool found = false;
            float[] heard = Take(engine, () =>
            {
                Process agent = Run(fake, "play 22 7", null);
                found = Wait(3, () => engine.AppOpen);
                Thread.Sleep(800);
                Tape tape = Listen(engine);
                Run(other, "play 33 3", null).WaitForExit();
                agent.WaitForExit();
                return tape;
            });
            Found pc = Measure.Find(heard, Measure.Noise(33, 3));
            double itself = Measure.Trace(pc.Straighten(heard), Measure.Noise(22, 7));
            Check("Skydive does not hear itself, but still hears the PC", found && Whole(pc) && itself < 0.05,
                "PC: " + pc + ", itself " + itself.ToString("0.000") + ", holes " + engine.Gaps);
        }

        static void RealMicrophoneIsNoticed(Engine engine, string fake)
        {
            Process leak = Run(fake, "record-real-mic 4", null);
            bool alarm = Wait(4, () => Array.IndexOf(engine.Problems, Problem.DirectMicrophone) >= 0);
            bool sure = engine.VoiceSurelyOff;
            leak.WaitForExit();
            if (leak.ExitCode == 3) Console.WriteLine("SKIP  no real microphone on this PC");
            else Check("app on the real microphone: alarm, and no more promise about the voice", alarm && !sure, "");
            Check("the alarm goes away when it stops", Wait(3, () => engine.VoiceSurelyOff), string.Join(",", engine.Problems));
        }

        static void VoiceOpensOnlyWhenAsked(Engine engine)
        {
            uint me = (uint)Process.GetCurrentProcess().Id;
            Func<bool> open = () => Devices.Active(Flow.Capture).Exists(m => !m.IsCable && m.ActiveProcesses().Contains(me));
            bool shut = !open();
            engine.Voice = Voice.Headphones;
            bool opened = Wait(4, open);
            engine.Voice = Voice.Off;
            Check("voice off: PontSon really has no microphone open; it opens only when asked",
                shut && opened && Wait(4, () => !open()), "");
        }

        /// <summary>A person who talks: a known noise, sent at the pace of a real microphone.</summary>
        class FakeVoice : ISource
        {
            volatile bool stop;
            public bool Failed { get { return false; } }
            public void Dispose() { stop = true; }

            public FakeVoice(float[] speech, Action<float[], int, long> received)
            {
                new Thread(() =>
                {
                    var block = new float[960];
                    var clock = Stopwatch.StartNew();
                    for (int at = 0; !stop; )
                    {
                        for (; at < clock.Elapsed.TotalSeconds * 48000; at += 480)
                        {
                            for (int i = 0; i < 480; i++) block[2 * i] = block[2 * i + 1] = at + i < speech.Length ? speech[at + i] : 0;
                            received(block, block.Length, 0);
                        }
                        Thread.Sleep(5);
                    }
                }) { IsBackground = true, Priority = ThreadPriority.Highest }.Start();
            }
        }

        static void VoiceAndMusicTogether(Engine engine, string fake, string other)
        {
            engine.OpenVoice = (microphone, received) => new FakeVoice(Measure.Noise(44, 4), received);
            float[] heard = Take(engine, () =>
            {
                Process agent = Run(fake, "play 22 7", null);
                Wait(3, () => engine.AppOpen);
                Thread.Sleep(800);
                Tape tape = Listen(engine);
                engine.Voice = Voice.Headphones;
                Run(other, "play 33 4", null).WaitForExit();
                agent.WaitForExit();
                engine.Voice = Voice.Off;
                return tape;
            });
            Found voice = Measure.Find(heard, Measure.Noise(44, 4)), pc = Measure.Find(heard, Measure.Noise(33, 4));
            double itself = Measure.Trace(pc.Straighten(heard), Measure.Noise(22, 7));
            Check("headphones: voice and music arrive together, both whole", Whole(voice) && Whole(pc) && itself < 0.05,
                "voice: " + voice + ", music: " + pc + ", Skydive itself " + itself.ToString("0.000"));
            Thread.Sleep(500);
        }

        /// <summary>Loudspeakers: the voice passes in silence, and is cut while the PC or Skydive makes a sound.</summary>
        static void VoiceWaitsForSilence(Engine engine, string fake, string other)
        {
            engine.OpenVoice = (microphone, received) => new FakeVoice(Measure.Noise(44, 60), received);
            float[] heard = Take(engine, () =>
            {
                Tape tape = Listen(engine);
                engine.Voice = Voice.Speakers;
                Thread.Sleep(3500);
                engine.HeardTap = null;
                return tape;
            });
            Found quiet = Measure.Find(heard, Measure.Noise(44, 2));
            float duringMusic = VoiceDuring(engine, other), between = VoiceDuring(engine, null), duringSkydive = VoiceDuring(engine, fake);
            engine.Voice = Voice.Off;
            Check("loudspeakers: the voice passes in silence, whole", Whole(quiet) && between > 0.0002f, quiet.ToString());
            Check("loudspeakers: the voice is cut while the PC or Skydive makes a sound", duringMusic == 0 && duringSkydive == 0,
                "loudest: music " + Peak.Db(duringMusic).ToString("0") + " dB, Skydive " + Peak.Db(duringSkydive).ToString("0")
                + " dB, between " + Peak.Db(between).ToString("0") + " dB");
        }

        /// <summary>The loudest voice sent during one second, while a program plays (or nothing does).</summary>
        static float VoiceDuring(Engine engine, string player)
        {
            Process p = player == null ? null : Run(player, "play 55 4 louder", null);
            Thread.Sleep(2000);
            engine.TakeVoice();
            Thread.Sleep(1000);
            float loudest = engine.TakeVoice();
            if (p != null) p.WaitForExit();
            Thread.Sleep(500);
            return loudest;
        }

        /// <summary>What we cannot really do to this PC is acted out. Each time: a clear message, then PontSon recovers alone.</summary>
        static void ProblemsOfOtherPcs(Engine engine)
        {
            engine.OpenVoice = Recorder.FromMicrophone;
            Acted(engine, "no-cable", Problem.NoCable, false);
            Acted(engine, "output-is-cable", Problem.OutputIsCable, false);
            Acted(engine, "cable-in-speakers", Problem.CableInSpeakers, false);

            // Windows refuses microphones when they are opened: PontSon must be started again to be refused.
            engine.Stop();
            Environment.SetEnvironmentVariable("PONTSON_TEST_PRETEND", "blocked");
            engine.Voice = Voice.Headphones;
            engine.Start();
            bool said = Wait(5, () => engine.Problems.Length > 0 && Array.TrueForAll(engine.Problems, p => p == Problem.MicrophoneBlocked));
            Environment.SetEnvironmentVariable("PONTSON_TEST_PRETEND", null);
            Check("acted out, microphones blocked by Windows: said, then recovers alone",
                said && Wait(6, () => engine.Flowing && engine.Problems.Length == 0), string.Join(",", engine.Problems));
            engine.Voice = Voice.Off;
        }

        static void Acted(Engine engine, string pretend, Problem expected, bool stillFlows)
        {
            Environment.SetEnvironmentVariable("PONTSON_TEST_PRETEND", pretend);
            bool said = Wait(3, () => Array.IndexOf(engine.Problems, expected) >= 0) && engine.Flowing == stillFlows;
            Environment.SetEnvironmentVariable("PONTSON_TEST_PRETEND", null);
            Check("acted out, " + pretend + ": said, then recovers alone",
                said && Wait(6, () => engine.Flowing && engine.Problems.Length == 0), string.Join(",", engine.Problems));
        }

        /// <summary>The PC sound is taken from the programs, not from one output: choosing other speakers must change nothing.</summary>
        static void AnyOutputIsHeard(string other)
        {
            var tape = new Tape();
            int code;
            using (Recorder.FromPc(4, false, tape.Add))
            {
                Thread.Sleep(500);
                Process p = Run(other, "play 66 3 other-output", null);
                p.WaitForExit();
                code = p.ExitCode;
                Thread.Sleep(300);
            }
            if (code == 3) { Console.WriteLine("SKIP  this PC has only one output"); return; }
            Found found = Measure.Find(tape.ToArray(), Measure.Noise(66, 3));
            Check("sound played on an output that is not the default one is taken too", Whole(found), found.ToString());
        }

        /// <summary>The cable is taken by someone else: say it, touch nothing, then recover.</summary>
        static void CableTaken()
        {
            string d = Fresh("busy", "A", "A", "A", "A");
            var engine = new Engine(Mic(d), false);
            var thief = new Player(Cable.Input, true, (mix, n) => Array.Clear(mix, 0, n));
            engine.Start();
            try
            {
                bool said = Wait(5, () => Array.IndexOf(engine.Problems, Problem.CableBusy) >= 0);
                bool untouched = Three(d) == "A,A,A";
                thief.Dispose();
                bool recovered = Wait(6, () => engine.Flowing && engine.Problems.Length == 0);
                Check("cable busy: clear message, microphone untouched, recovers alone", said && untouched && recovered,
                    "said " + said + ", untouched " + untouched + ", recovered " + recovered);
            }
            finally { engine.Stop(); }
            Check("...and gives the microphone back", Three(d) == "A,A,A", Three(d));
        }

        // ------------------------------------------------------------ killed in the middle of work

        static Process StartPontSon(string d)
        {
            Process p = Run(exe, "--start --english", d);
            if (!Wait(15, () => Three(d) == "cable,cable,cable"))
                Console.WriteLine("      (never borrowed: " + Ask(d, "--status") + ")");
            Thread.Sleep(1500);
            return p;
        }

        static string Ask(string d, string arguments)
        {
            using (Process p = Run(exe, arguments + " --english", d))
            {
                string answer = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                return answer.Trim();
            }
        }

        static string RunOnce()
        {
            const string Key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\RunOnce";
            return (string)Registry.GetValue(Key, "PontSonTest", null);
        }

        static void KillTests()
        {
            string d = Fresh("k1", "A", "A", "B", "A", "B");
            Process p = StartPontSon(d);
            bool took = Three(d) == "cable,cable,cable";
            string status = Ask(d, "--status");
            Check("command line: --status answers in JSON",
                status.StartsWith("{\"running\": true") && status.Contains("\"sound_flows\": true"), status);
            string bye = Ask(d, "--stop");
            Check("normal stop from the command line", took && Three(d) == "A,A,B" && p.WaitForExit(5000), bye);

            d = Fresh("k2", "A", "A", "B", "A", "B");
            p = StartPontSon(d);
            var c = Stopwatch.StartNew();
            p.Kill();
            Check("killed: the guard gives the microphone back", Wait(8, () => Three(d) == "A,A,B"),
                Three(d) + " after " + c.Elapsed.TotalSeconds.ToString("0.0") + " s");

            d = Fresh("k3", "A", "A", "A", "A");
            p = StartPontSon(d);
            Run("taskkill", "/F /T /PID " + p.Id, null).WaitForExit();
            Check("killed with its whole process tree: same", Wait(8, () => Three(d) == "A,A,A"), Three(d));

            d = Fresh("k4", "A", "A", "A", "A");
            p = StartPontSon(d);
            c = Stopwatch.StartNew();
            NtSuspendProcess(p.Handle);
            Check("frozen: the guard ends it and gives back", Wait(30, () => Three(d) == "A,A,A") && p.WaitForExit(2000),
                Three(d) + " after " + c.Elapsed.TotalSeconds.ToString("0") + " s");
            if (!p.HasExited) p.Kill();

            // Worst case, like a power cut: PontSon and its guard die together.
            d = Fresh("k5", "A", "A", "A", "A");
            p = StartPontSon(d);
            foreach (Process guard in Process.GetProcessesByName("PontSon"))
                if (guard.Id != p.Id && SameFile(guard)) guard.Kill();
            p.Kill();
            Thread.Sleep(1500);
            bool stuck = Three(d) == "cable,cable,cable";
            string atSignIn = RunOnce(), back = Ask(d, "--restore");
            Check("power cut: the next sign-in command is registered, and it gives back",
                stuck && atSignIn != null && atSignIn.EndsWith("--restore --wait") && Three(d) == "A,A,A", back);
            Check("no trace left at the end", RunOnce() == null && !File.Exists(Path.Combine(d, "microphone-before.txt")), "");

            d = Fresh("k6", "A", "A", "A", "A");
            p = StartPontSon(d);
            bool none = !Ask(d, "--status").Contains("blind_test");
            string log = File.ReadAllText(Path.Combine(d, "log.txt"));
            Check("log has no secret and no device name", none && !log.Contains("words:") && !log.Contains("CABLE Out"), "");
            Ask(d, "--stop");
            p.WaitForExit(5000);

            d = Fresh("k7", "A", "A", "A", "A");
            p = StartPontSon(d);
            Process draw = Run(exe, "--blind-test", d);
            Thread.Sleep(400);
            bye = Ask(d, "--stop");
            draw.WaitForExit(20000);
            Check("--stop while a secret is being drawn: it waits its turn and stops",
                bye.StartsWith("Stopped") && p.WaitForExit(5000) && Three(d) == "A,A,A", bye);
            if (!p.HasExited) p.Kill();
        }

        // ------------------------------------------------------------ the Windows microphone changes, or was not a real one

        static void ChangeTests()
        {
            // Installing VB-Cable can make it the Windows microphone. A real one is there, but nobody chose it.
            string d = Fresh("c1", "cable", "cable", "cable", "A");
            Process p = Run(exe, "--english", d);
            Wait(10, () => Ask(d, "--status").Contains("\"window\": true"));
            bool warned = Wait(3, () => Ask(d, "--status").Contains("\"cable_was_microphone\": true"));
            Ask(d, "--start");
            Wait(15, () => Ask(d, "--status").Contains("\"sound_flows\": true"));
            string bye = Ask(d, "--stop");
            Check("the cable was already the Windows microphone: said before the start and at the stop, nothing chosen for you",
                warned && bye.StartsWith("Stopped") && bye.Contains("cable") && Three(d) == "cable,cable,cable", bye);
            if (!p.WaitForExit(5000)) p.Kill();

            d = Fresh("c2", "A", "A", "A", "A", "B");
            p = StartPontSon(d);
            string before = Ask(d, "--status");
            var clock = Stopwatch.StartNew();
            SetWindows(d, "B", "B", "B", "A", "B");
            bool taken = Wait(5, () => Three(d) == "cable,cable,cable");
            double seconds = clock.Elapsed.TotalSeconds;
            Thread.Sleep(600);
            string after = Ask(d, "--status");
            Check("Windows changes the microphone while PontSon runs: taken back within a second, no alarm left",
                taken && seconds < 1 && before.Contains("\"voice_surely_off\": true") && after.Contains("\"voice_surely_off\": true"),
                Three(d) + " after " + seconds.ToString("0.00") + " s");
            bye = Ask(d, "--stop");
            Check("...and the newer choice is the one given back", Three(d) == "B,B,B" && bye.StartsWith("Stopped"), Three(d));
            if (!p.WaitForExit(5000)) p.Kill();

            d = Fresh("c3", "A", "A", "A", "A", "B");
            p = StartPontSon(d);
            for (int i = 0; i < 8; i++)
            {
                SetWindows(d, "B", "B", "B", "A", "B");
                Thread.Sleep(500);
            }
            after = Ask(d, "--status");
            Check("another program keeps changing it: PontSon stops fighting and says so",
                after.Contains("MicrophoneChanged") && after.Contains("\"voice_surely_off\": false"), after);
            Ask(d, "--stop");
            Check("...and still gives the microphone back", Three(d) == "B,B,B", Three(d));
            if (!p.WaitForExit(5000)) p.Kill();

            d = Fresh("c4", "A", "A", "A", "A");
            p = StartPontSon(d);
            string odd = Ask(d, "--voice 7"), number = Ask(d, "--voice 1");
            Check("--voice with a number is refused, and the voice stays off",
                odd.StartsWith("ERROR") && number.StartsWith("ERROR") && Ask(d, "--status").Contains("\"voice\": \"off\""), odd);
            Ask(d, "--stop");
            if (!p.WaitForExit(5000)) p.Kill();
            VoiceFollowsNewMicrophone();
        }

        /// <summary>With "Yes, headphones", the voice must come from the microphone chosen last, not from the old one.</summary>
        static void VoiceFollowsNewMicrophone()
        {
            string d = Fresh("c5", "A", "A", "A", "A", "B");
            int opened = 0;
            var engine = new Engine(Mic(d), false) { Voice = Voice.Headphones };
            engine.OpenVoice = (microphone, received) =>
            {
                Interlocked.Increment(ref opened);
                return new FakeVoice(new float[0], received);
            };
            engine.Start();
            try
            {
                bool flows = Wait(10, () => engine.Flowing);
                Thread.Sleep(600);
                int first = opened;
                SetWindows(d, "B", "B", "B", "A", "B");
                bool again = Wait(3, () => opened > first);
                Check("another microphone chosen while talking: the voice is opened again on it", flows && first == 1 && again,
                    "opened " + first + " then " + (opened - first));
            }
            finally { engine.Stop(); }
        }

        delegate bool EachWindow(IntPtr window, IntPtr x);
        [DllImport("user32.dll")] static extern bool EnumWindows(EachWindow each, IntPtr x);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int pid);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr w, IntPtr l, int flags,
            int milliseconds, out IntPtr answer);

        /// <summary>Tells every window of a program what Windows tells it when the PC shuts down.</summary>
        static void SayShutdown(Process p, bool really)
        {
            const int QueryEndSession = 0x11, EndSession = 0x16;
            var windows = new List<IntPtr>();
            EnumWindows((w, x) =>
            {
                int pid;
                GetWindowThreadProcessId(w, out pid);
                if (pid == p.Id) windows.Add(w);
                return true;
            }, IntPtr.Zero);
            IntPtr answer;
            foreach (IntPtr w in windows) SendMessageTimeout(w, QueryEndSession, IntPtr.Zero, IntPtr.Zero, 0, 10000, out answer);
            foreach (IntPtr w in windows) SendMessageTimeout(w, EndSession, new IntPtr(really ? 1 : 0), IntPtr.Zero, 0, 10000, out answer);
        }

        static void ShutdownTests()
        {
            string d = Fresh("s1", "A", "A", "B", "A", "B");
            Process p = StartPontSon(d);
            SayShutdown(p, false);
            bool back = Three(d) == "A,A,B";
            Ask(d, "--start");
            bool again = Wait(10, () => Three(d) == "cable,cable,cable");
            Check("shutdown cancelled by another program: microphone back, and PontSon can start again", back && again, Three(d));
            SayShutdown(p, true);
            Check("Windows shuts down: the microphone is given back before", Three(d) == "A,A,B" && RunOnce() == null, Three(d));
            if (!p.WaitForExit(5000)) p.Kill();
        }

        // ------------------------------------------------------------ the blind test, start to finish

        /// <summary>
        /// The whole blind test with PontSon off, then on. What Skydive would get is recorded from CABLE Output and saved
        /// next to the revealed line, for a speech recognizer or your own ears. The secret is played 60 dB lower than usual.
        /// </summary>
        static void BlindTests()
        {
            Device cable = Cable.Output;
            if (cable == null)
            {
                Console.WriteLine("SKIP  blind test: VB-Cable is not installed");
                return;
            }
            foreach (bool on in new[] { false, true })
            {
                string d = Fresh(on ? "blind-on" : "blind-off", "A", "A", "A", "A");
                Process p = on ? StartPontSon(d) : Run(exe, "--english", d);
                if (!on) Wait(10, () => Ask(d, "--status").Contains("\"window\": true"));
                var heard = new Tape();
                string seal, line, log = Path.Combine(d, "log.txt");
                bool secretKept;
                try
                {
                    using (Recorder.FromMicrophone(cable, heard.Add))
                    {
                        seal = Ask(d, "--blind-test");
                        Wait(60, () => Ask(d, "--status").Contains("\"playing\": false"));
                        Thread.Sleep(500);
                    }
                    secretKept = !(File.Exists(log) && File.ReadAllText(log).Contains("words:")) && !Ask(d, "--status").Contains("words:");
                    line = Ask(d, "--reveal");
                }
                finally { Ask(d, "--stop"); if (!p.WaitForExit(5000)) p.Kill(); }
                float[] all = heard.ToArray();
                float peak = Peak.Of(all, all.Length);
                SaveWav(Path.Combine(d, "heard.wav"), new List<float>(all), peak > 0.0001f ? 0.7f / peak : 1);
                File.WriteAllText(Path.Combine(d, "answer.txt"), line);
                bool sealedBefore = seal.Contains("\"" + Secret.Sha256(line) + "\"") && line.Contains("PontSon: " + (on ? "on" : "off"));
                string name = on ? "ON: the secret arrives" : "OFF: Skydive's microphone stays silent";
                bool asExpected = on ? peak > 0.0002f : peak < 0.00005f;
                Check("blind test, PontSon " + name + ", sealed until the reveal", sealedBefore && secretKept && asExpected,
                    "loudest " + Peak.Db(peak).ToString("0") + " dB");
            }
        }

        // ------------------------------------------------------------ the REAL Windows microphone (only when asked by name)

        static string[] RealNow(Flow flow)
        {
            var ids = new string[3];
            for (int i = 0; i < 3; i++)
            {
                Device device = Devices.Default(flow, (Role)i);
                ids[i] = device == null ? "" : device.Id;
            }
            return ids;
        }

        static bool Same(string[] a, string[] b) { return a[0] == b[0] && a[1] == b[1] && a[2] == b[2]; }

        /// <summary>Kills PontSon in the middle of real work. Whatever happens, puts the microphone back.</summary>
        static int RealMicrophone()
        {
            Action<string> say = Console.WriteLine;
            string[] before = RealNow(Flow.Capture), output = RealNow(Flow.Render);
            Device cable = Cable.Output;
            bool good = false;
            say("Real microphone test, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            if (cable == null || Array.IndexOf(before, cable.Id) >= 0 || Engine.OutputIsCable())
            {
                say("STOP: the cable is missing or already in use as a default device. Nothing was changed.");
                return 2;
            }
            Func<bool> onCable = () => Same(RealNow(Flow.Capture), new[] { cable.Id, cable.Id, cable.Id });
            Func<bool> asBefore = () => Same(RealNow(Flow.Capture), before);
            Process p = null;
            try
            {
                p = Run(exe, "--start --voice off", null);
                bool taken = Wait(15, onCable);
                Thread.Sleep(1500);
                var c = Stopwatch.StartNew();
                p.Kill();
                bool back = Wait(10, asBefore);
                say("killed: " + (!taken ? "never took the microphone"
                    : back ? "microphone back in " + c.Elapsed.TotalSeconds.ToString("0.0") + " s"
                    : "microphone NOT back"));
                Thread.Sleep(1000);
                p = Run(exe, "--start --voice off", null);
                bool again = Wait(15, onCable);
                Thread.Sleep(1000);
                using (Process s = Run(exe, "--stop", null)) s.WaitForExit(20000);
                bool closed = Wait(5, asBefore);
                say("stopped normally: " + (again && closed ? "microphone back" : "PROBLEM (taken " + again + ", back " + closed + ")"));
                good = taken && back && again && closed;
            }
            catch (Exception e) { say("error: " + e.Message); }
            finally
            {
                try { if (p != null && !p.HasExited) p.Kill(); } catch { }
                Wait(3, asBefore);
                if (!asBefore())
                {
                    PutBack(before);
                    say("safety net of the test used");
                    good = false;
                }
                say("microphone at the end: " + (asBefore()
                    ? "exactly as before"
                    : "NOT AS BEFORE: choose it in Settings > System > Sound"));
                bool outputSame = Same(output, RealNow(Flow.Render));
                say("speakers: " + (outputSame ? "never changed" : "CHANGED"));
                say(good && asBefore() && outputSame ? "RESULT: PASS" : "RESULT: FAIL");
            }
            return good ? 0 : 1;
        }

        static void PutBack(string[] ids)
        {
            for (int i = 0; i < 3; i++)
                if (ids[i] != "") try { Devices.SetDefault(ids[i], (Role)i); } catch { }
        }

        static bool SameFile(Process p)
        {
            try { return string.Equals(p.MainModule.FileName, exe, StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }
    }
}
