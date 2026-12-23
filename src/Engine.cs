// The engine:
//
//   PC sound (without ChatGPT/Skydive) --+
//                                        +--> CABLE Input ==> CABLE Output = the microphone Skydive uses
//   your microphone (only if you ask) ---+
//
// A supervisor checks everything four times a second, repairs what stopped, and says what it cannot repair.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace PontSon
{
    enum Voice { Off, Headphones, Speakers }

    enum Problem
    {
        NoCable, OldWindows, OutputIsCable, CableInSpeakers, CableBusy, ExclusiveOff, CableError, PcSoundLost, MicrophoneBlocked,
        NotComingOut, MicrophoneChanged, DirectMicrophone, MicrophoneInSpeakers, NoVoiceMicrophone
    }

    class Engine
    {
        public const string App = "ChatGPT.exe", Agent = "Skydive.exe";
        readonly string app = Environment.GetEnvironmentVariable("PONTSON_TEST_APP") ?? App;
        readonly string agent = Environment.GetEnvironmentVariable("PONTSON_TEST_APP") ?? Agent;

        readonly Microphone microphone;
        readonly bool keepMicrophone;
        readonly object life = new object();
        Thread supervisor;
        volatile bool stopping;

        Player player;
        Recorder pc, agentSound, ear;
        ISource voiceMic;
        Bridge pcBridge = new Bridge(40), voiceBridge = new Bridge(20);
        readonly EchoGate gate = new EchoGate();
        readonly Limiter limiter = new Limiter();
        readonly Peak pcPeak = new Peak(), voicePeak = new Peak(), heardPeak = new Peak(), sentPeak = new Peak();
        readonly Peak gatePeak = new Peak();
        float[] voiceBuffer = new float[0];
        uint excluded;
        double sentLately, heardLately;
        int silentTicks;

        // Windows or another program may change the microphone while PontSon runs. PontSon takes it back, but does not fight forever.
        const int MostTakenBack = 5;
        const double TakenBackSeconds = 60;
        readonly Queue<DateTime> takenBack = new Queue<DateTime>();
        volatile bool changedMeanwhile, fighting;

        Problem lastCable = Problem.CableError;
        volatile Problem[] problems = new Problem[0];
        volatile bool borrowed, appOpen, agentListening;

        public volatile Voice Voice = Voice.Off;
        public volatile float PcVolume = 1, VoiceVolume = 1;

        /// <summary>Also receives what comes out of CABLE Output, i.e. exactly what Skydive hears.</summary>
        public volatile Action<float[], int, long> HeardTap = null;

        /// <summary>How the voice is recorded. The tests put a known sound here instead of somebody's voice.</summary>
        public Func<Device, Action<float[], int, long>, ISource> OpenVoice = Recorder.FromMicrophone;

        public Engine(Microphone m, bool keepDefaultMicrophone) { microphone = m; keepMicrophone = keepDefaultMicrophone; }

        public bool Running { get { return supervisor != null; } }
        public bool Flowing { get { return Running && player != null && !player.Failed && (borrowed || keepMicrophone); } }
        public bool AppOpen { get { return appOpen; } }
        public bool AgentListening { get { return agentListening; } }
        public Problem[] Problems { get { return problems; } }

        /// <summary>The microphone was changed since the start, and PontSon took it back.</summary>
        public bool ChangedMeanwhile { get { return changedMeanwhile; } }

        /// <summary>What the Windows microphone is without PontSon.</summary>
        public Usual UsualMicrophone { get { return microphone.Usual; } }
        public float TakePc() { return pcPeak.Take(); }
        public float TakeVoice() { return voicePeak.Take(); }
        public float TakeHeard() { return heardPeak.Take(); }
        public int Gaps { get { return pcBridge.Gaps; } }

        /// <summary>The capture of the PC sound without one program needs Windows 10 version 2004.</summary>
        public static bool OldWindows { get { return Environment.OSVersion.Version.Build < 19041; } }

        /// <summary>
        /// The privacy promise of "voice off". PontSon does not open the microphone at all in that mode;
        /// this also checks the ways the room could still get through without us.
        /// </summary>
        public bool VoiceSurelyOff
        {
            get
            {
                if (!Flowing || Voice != Voice.Off) return false;
                return !Array.Exists(problems, p =>
                    p == Problem.MicrophoneChanged || p == Problem.DirectMicrophone || p == Problem.MicrophoneInSpeakers);
            }
        }

        public void Start()
        {
            lock (life)
            {
                if (supervisor != null) return;
                stopping = false; borrowed = false; problems = new Problem[0];
                changedMeanwhile = false; fighting = false; takenBack.Clear();
                if (!keepMicrophone) Guard.Start();
                supervisor = new Thread(Supervise) { IsBackground = true, Name = "Supervisor" };
                supervisor.Start();
            }
        }

        /// <summary>Stops everything and gives the microphone back. False when Windows refused.</summary>
        public bool Stop()
        {
            lock (life)
            {
                if (supervisor == null) return true;
                // The microphone first: whatever happens below, it is already back.
                stopping = true;
                supervisor.Join(8000);
                bool ok = keepMicrophone || GiveBackSafely();
                Drop(ref player); Drop(ref pc); Drop(ref agentSound); Drop(ref voiceMic); Drop(ref ear);
                supervisor = null; borrowed = false; agentListening = false; problems = new Problem[0];
                Log.Write(ok ? "stopped, microphone given back" : "stopped, MICROPHONE NOT GIVEN BACK");
                return ok;
            }
        }

        bool GiveBackSafely()
        {
            try { return microphone.GiveBack(0); }
            catch (Exception e)
            {
                Log.Write("give back: " + e.Message);
                return false;
            }
        }

        static void Drop<T>(ref T part) where T : class, IDisposable
        {
            T old = part; part = null;
            if (old != null) try { old.Dispose(); } catch { }
        }

        void Supervise()
        {
            for (int tick = 0; !stopping; tick++)
            {
                // First, whatever else is wrong: until it is back, Skydive may hear the room.
                if (borrowed) try { KeepTheMicrophone(); } catch (Exception e) { Log.Write("take back: " + e.Message); }
                try { Look(tick); } catch (Exception e) { Log.Write("supervisor: " + e.Message); }
                if (!keepMicrophone)
                {
                    Guard.Alive();
                    if (tick % 20 == 19 && !Guard.Present()) { Log.Write("guard missing, started again"); Guard.Start(); }
                }
                for (int i = 0; i < 5 && !stopping; i++) Thread.Sleep(50);
            }
        }

        void KeepTheMicrophone()
        {
            DateTime now = DateTime.UtcNow;
            while (takenBack.Count > 0 && (now - takenBack.Peek()).TotalSeconds > TakenBackSeconds) takenBack.Dequeue();
            fighting = takenBack.Count >= MostTakenBack;
            if (fighting || microphone.IsCable) return;
            takenBack.Enqueue(now);
            if (!microphone.Borrow()) return;
            changedMeanwhile = true;
            Drop(ref voiceMic); // the voice comes from the microphone chosen last
            Log.Write("microphone changed, taken back");
        }

        void Look(int tick)
        {
            var found = new List<Problem>();
            Device cableIn = Cable.Input, cableOut = Cable.Output;
            var processes = ProcessTree.Snapshot();
            uint root = ProcessTree.Root(processes, app, agent);
            appOpen = root != 0;

            if (cableIn == null || cableOut == null)
            {
                Drop(ref player); Drop(ref ear);
                found.Add(Problem.NoCable); problems = found.ToArray(); return;
            }

            // Windows itself now plays into the cable (headphones unplugged, for example). Holding the cable
            // would silence the whole PC, so let go of it at once and wait.
            if (OutputIsCable())
            {
                Drop(ref player);
                found.Add(Problem.OutputIsCable); problems = found.ToArray(); return;
            }

            // "Listen to this device" on the cable: what goes in comes back out of the speakers, then goes in again, forever.
            if (cableOut.ListenedTo || Pretend.Is("cable-in-speakers"))
            {
                Drop(ref player);
                found.Add(Problem.CableInSpeakers); problems = found.ToArray(); return;
            }

            // --- the sound of the PC, without the app: Skydive must not hear itself ---
            // App closed: nobody to leave out. Name the System process, which never plays anything.
            uint leaveOut = root != 0 ? root : 4;
            if (pc == null || pc.Failed || leaveOut != excluded)
            {
                Drop(ref pc); Drop(ref agentSound);
                try
                {
                    pc = Recorder.FromPc(leaveOut, false, (d, n, t) =>
                    {
                        float p = Peak.Of(d, n); pcPeak.Add(p); gatePeak.Add(p); pcBridge.Write(d, n);
                    });
                    excluded = leaveOut;
                    Log.Write(root != 0 ? "app found and left out" : "app closed, all PC sound is recorded");
                }
                catch (AudioError e)
                {
                    Log.Write("PC sound: " + e.Message);
                    found.Add(OldWindows ? Problem.OldWindows : Problem.PcSoundLost);
                }
            }

            LookAtVoice(root, found);

            // --- into the cable ---
            if (player != null && player.Failed) { Log.Write("cable stopped"); Drop(ref player); }
            if (player == null && tick % 2 == 0)
            {
                try { player = new Player(cableIn, true, Fill); Log.Write("cable opened"); }
                catch (AudioError e)
                {
                    Log.Write("cable: " + e.Message);
                    lastCable = e.Code == AudioError.DeviceInUse ? Problem.CableBusy
                        : e.Code == AudioError.ExclusiveNotAllowed ? Problem.ExclusiveOff : Problem.CableError;
                }
            }
            if (player == null) found.Add(lastCable);

            // --- what comes out, i.e. what Skydive gets ---
            if (ear == null || ear.Failed)
            {
                Drop(ref ear);
                try
                {
                    ear = Recorder.FromMicrophone(cableOut, (d, n, t) =>
                    {
                        heardPeak.Add(d, n);
                        var tap = HeardTap; if (tap != null) tap(d, n, t);
                        float p = Peak.Of(d, n); if (p > heardLately) heardLately = p;
                    });
                }
                catch (AudioError e)
                {
                    Log.Write("CABLE Output: " + e.Message);
                    if (e.Code == AudioError.AccessDenied) found.Add(Problem.MicrophoneBlocked);
                }
            }
            float sent = sentPeak.Take();
            if (sent > sentLately) sentLately = sent;
            if (tick % 8 == 7)
            {
                bool lost = ear != null && player != null && sentLately > 0.01 && heardLately < sentLately / 30;
                silentTicks = lost ? silentTicks + 1 : 0;
                sentLately = heardLately = 0;
            }
            if (silentTicks >= 1) found.Add(Problem.NotComingOut);

            // --- the default microphone: borrowed only once the sound really flows ---
            if (!keepMicrophone && !borrowed && player != null && pc != null)
            {
                for (int i = 0; i < 40 && !Guard.Present() && !stopping; i++) Thread.Sleep(50);
                if (stopping) return;
                if (!microphone.Borrow()) return; // the cable has just gone: the next look says so
                borrowed = true;
                Log.Write("microphone borrowed" + (Guard.Present() ? ", guard present" : ", NO guard"));
            }
            else if (borrowed && (fighting || !microphone.IsCable)) found.Add(Problem.MicrophoneChanged);

            LookForLeaks(processes, cableOut, found);
            problems = found.ToArray();
        }

        void LookAtVoice(uint root, List<Problem> found)
        {
            if (Voice == Voice.Off)
            {
                Drop(ref voiceMic);
                Drop(ref agentSound);
                return;
            }
            if (voiceMic == null || voiceMic.Failed)
            {
                Drop(ref voiceMic);
                Device mic = VoiceDevice();
                Problem why = Problem.NoVoiceMicrophone;
                if (mic != null)
                    try { voiceMic = OpenVoice(mic, (d, n, t) => voiceBridge.Write(d, n)); }
                    catch (AudioError e)
                    {
                        Log.Write("voice: " + e.Message);
                        if (e.Code == AudioError.AccessDenied) why = Problem.MicrophoneBlocked;
                    }
                if (voiceMic == null) found.Add(why);
            }
            if (Voice != Voice.Speakers || root == 0) Drop(ref agentSound);
            else if (agentSound == null || agentSound.Failed)
            {
                Drop(ref agentSound);
                try { agentSound = Recorder.FromPc(root, true, (d, n, t) => gatePeak.Add(d, n)); }
                catch (AudioError e) { Log.Write("app sound: " + e.Message); }
            }
        }

        Device VoiceDevice()
        {
            string before = microphone.Remembered();
            List<Device> all = Devices.Active(Flow.Capture).FindAll(d => !d.IsCable);
            if (before == null)
            {
                Device now = Devices.Default(Flow.Capture, Role.Communications);
                if (now != null) before = now.Id;
            }
            return all.Find(d => d.Id == before) ?? (all.Count > 0 ? all[0] : null);
        }

        void LookForLeaks(Dictionary<uint, ProcessTree.Info> processes, Device cableOut, List<Problem> found)
        {
            bool direct = false, inSpeakers = false;
            foreach (Device mic in Devices.Active(Flow.Capture))
            {
                bool cable = mic.Id == cableOut.Id;
                bool heard = mic.ActiveProcesses().Exists(p => ProcessTree.Belongs(processes, p, app, agent));
                if (cable) agentListening = heard;
                else { direct |= heard; inSpeakers |= mic.ListenedTo; }
            }
            if (direct) found.Add(Problem.DirectMicrophone);
            if (inSpeakers) found.Add(Problem.MicrophoneInSpeakers);
        }

        public static bool OutputIsCable()
        {
            if (Pretend.Is("output-is-cable")) return true;
            foreach (Role r in new[] { Role.Console, Role.Multimedia, Role.Communications })
            {
                Device d = Devices.Default(Flow.Render, r);
                if (d != null && d.IsCable) return true;
            }
            return false;
        }

        // Called by the cable every 10 ms.
        void Fill(float[] mix, int count)
        {
            Array.Clear(mix, 0, count);
            pcBridge.AddTo(mix, count, PcVolume);
            Voice mode = Voice;
            gate.Heard(gatePeak.Take(), count / 2);
            if (mode != Voice.Off)
            {
                if (voiceBuffer.Length < count) voiceBuffer = new float[count];
                Array.Clear(voiceBuffer, 0, count);
                voiceBridge.AddTo(voiceBuffer, count, VoiceVolume);
                if (mode == Voice.Speakers) gate.Apply(voiceBuffer, count);
                voicePeak.Add(voiceBuffer, count);
                for (int i = 0; i < count; i++) mix[i] += voiceBuffer[i];
            }
            limiter.Apply(mix, count);
            sentPeak.Add(mix, count);
        }
    }

    /// <summary>A short log of events in %LOCALAPPDATA%\PontSon. Never any sound, any device name or the sealed secret.</summary>
    static class Log
    {
        static readonly object gate = new object();
        public static string Folder;
        public static void Write(string line)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(Folder);
                    string file = Path.Combine(Folder, "log.txt");
                    if (File.Exists(file) && new FileInfo(file).Length > 200000) File.Delete(file);
                    File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff ") + line + "\r\n");
                }
            }
            catch { }
        }
    }
}
