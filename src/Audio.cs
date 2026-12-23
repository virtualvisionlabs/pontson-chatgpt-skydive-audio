// Windows audio plumbing (Core Audio COM interfaces). No external library.
// Written in C# 5 on purpose: the compiler that ships inside Windows can build it (see build.cmd).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace PontSon
{
    enum Flow { Render = 0, Capture = 1 }
    enum Role { Console = 0, Multimedia = 1, Communications = 2 }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint Rate, BytesPerSec;
        public ushort BlockAlign, Bits, ExtraSize;
        // WAVEFORMATEXTENSIBLE part
        public ushort ValidBits;
        public uint ChannelMask;
        public Guid SubFormat;

        static readonly Guid Pcm = new Guid("00000001-0000-0010-8000-00aa00389b71");
        static readonly Guid Float = new Guid("00000003-0000-0010-8000-00aa00389b71");

        public static WaveFormat Stereo48(int container, int valid, bool isFloat)
        {
            var f = new WaveFormat();
            f.Tag = 0xFFFE; f.Channels = 2; f.Rate = 48000; f.Bits = (ushort)container;
            f.BlockAlign = (ushort)(2 * container / 8); f.BytesPerSec = f.Rate * f.BlockAlign;
            f.ExtraSize = 22; f.ValidBits = (ushort)valid; f.ChannelMask = 3; f.SubFormat = isFloat ? Float : Pcm;
            return f;
        }

        public static WaveFormat PlainFloat48()
        {
            var f = Stereo48(32, 32, true);
            f.Tag = 3; f.ExtraSize = 0;
            return f;
        }

        public IntPtr ToMemory()
        {
            IntPtr p = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WaveFormat)));
            Marshal.StructureToPtr(this, p, false);
            return p;
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid Id; public int Pid; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumeratorClass { }
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfigClass { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(Flow flow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(Flow flow, Role role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, IntPtr variant);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int mode, uint flags, long duration, long period, IntPtr format, IntPtr session);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int mode, IntPtr format, IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long normal, out long minimum);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong position, out ulong clock);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioRenderClient
    {
        [PreserveSig] int GetBuffer(uint frames, out IntPtr data);
        [PreserveSig] int ReleaseBuffer(uint frames, uint flags);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr a, int b, out IntPtr c);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr a, int b, out IntPtr c);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr a);
        [PreserveSig] int SetDisplayName(IntPtr a, IntPtr b);
        [PreserveSig] int GetIconPath(out IntPtr a);
        [PreserveSig] int SetIconPath(IntPtr a, IntPtr b);
        [PreserveSig] int GetGroupingParam(out Guid a);
        [PreserveSig] int SetGroupingParam(IntPtr a, IntPtr b);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr a);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr a);
        [PreserveSig] int GetSessionIdentifier(out IntPtr a);
        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr a);
        [PreserveSig] int GetProcessId(out uint pid);
    }

    // The interface SoundSwitch and similar tools use to choose the default device.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int U1(IntPtr a, IntPtr b);
        [PreserveSig] int U2(IntPtr a, int b, IntPtr c);
        [PreserveSig] int U3(IntPtr a);
        [PreserveSig] int U4(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int U5(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int U6(IntPtr a, IntPtr b);
        [PreserveSig] int U7(IntPtr a, IntPtr b);
        [PreserveSig] int U8(IntPtr a, IntPtr b);
        [PreserveSig] int U9(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int U10(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, Role role);
        [PreserveSig] int U12(IntPtr a, int b);
    }

    [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAgileObject { }

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateHandler { void ActivateCompleted(IActivateOperation operation); }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateOperation { void GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object activated); }

    class AudioError : Exception
    {
        public readonly int Code;
        public AudioError(int code, string where) : base(where + " (0x" + code.ToString("X8") + ")") { Code = code; }
        public static void Check(int hr, string where) { if (hr < 0) throw new AudioError(hr, where); }

        public const int DeviceInUse = unchecked((int)0x8889000A);
        public const int ExclusiveNotAllowed = unchecked((int)0x8889000E);
        public const int BufferNotAligned = unchecked((int)0x88890019);
        public const int AccessDenied = unchecked((int)0x80070005);
    }

    class Device
    {
        /// <summary>Adapter is the name of the driver: unlike Name, it is the same in every language.</summary>
        public string Id, Name, Adapter;
        internal IMMDevice Raw;

        /// <summary>
        /// Any virtual cable of VB-Audio, renamed or not. The word "cable" alone is not enough: real adapters have it in their brand.
        /// </summary>
        public bool IsCable
        {
            get
            {
                return Has(Adapter, "VB-Audio") && Has(Adapter, "Cable") || Has(Name, "VB-Audio") && Has(Name, "Cable")
                    || Name.StartsWith("CABLE Input", StringComparison.OrdinalIgnoreCase)
                    || Name.StartsWith("CABLE Output", StringComparison.OrdinalIgnoreCase);
            }
        }

        static bool Has(string text, string part) { return text != null && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0; }

        public T Open<T>() where T : class
        {
            Guid iid = typeof(T).GUID;
            object o;
            AudioError.Check(Raw.Activate(ref iid, 23, IntPtr.Zero, out o), "Activate");
            return (T)o;
        }

        /// <summary>True when Windows' "Listen to this device" is on: this microphone is being played in the speakers.</summary>
        public bool ListenedTo { get { return Devices.ReadBool(Raw, new Guid("24dbb0fc-9311-4b3d-9cf0-18ff155639d4"), 1); } }

        /// <summary>Process ids that are recording from (or playing to) this device right now.</summary>
        public List<uint> ActiveProcesses()
        {
            var found = new List<uint>();
            object manager = null;
            IAudioSessionEnumerator sessions = null;
            try
            {
                manager = Open<IAudioSessionManager2>();
                if (((IAudioSessionManager2)manager).GetSessionEnumerator(out sessions) < 0) return found;
                int n; sessions.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    object s;
                    if (sessions.GetSession(i, out s) < 0) continue;
                    try
                    {
                        var c = s as IAudioSessionControl2;
                        int state; uint pid;
                        if (c != null && c.GetState(out state) >= 0 && state == 1 && c.GetProcessId(out pid) >= 0) found.Add(pid);
                    }
                    finally { Marshal.ReleaseComObject(s); }
                }
            }
            catch (AudioError) { }
            finally
            {
                if (sessions != null) Marshal.ReleaseComObject(sessions);
                if (manager != null) Marshal.ReleaseComObject(manager);
            }
            return found;
        }
    }

    static class Devices
    {
        [DllImport("ole32.dll")] static extern int PropVariantClear(IntPtr v);

        static IMMDeviceEnumerator New() { return (IMMDeviceEnumerator)new DeviceEnumeratorClass(); }

        public static List<Device> Active(Flow flow)
        {
            var list = new List<Device>();
            IMMDeviceCollection all;
            if (New().EnumAudioEndpoints(flow, 1, out all) < 0) return list;
            int n; all.GetCount(out n);
            for (int i = 0; i < n; i++)
            {
                IMMDevice d;
                if (all.Item(i, out d) < 0) continue;
                Device x = Wrap(d);
                if (x != null) list.Add(x);
            }
            return list;
        }

        public static Device Default(Flow flow, Role role)
        {
            IMMDevice d;
            return New().GetDefaultAudioEndpoint(flow, role, out d) < 0 ? null : Wrap(d);
        }

        public static void SetDefault(string id, Role role)
        {
            var policy = (IPolicyConfig)new PolicyConfigClass();
            try { AudioError.Check(policy.SetDefaultEndpoint(id, role), "SetDefaultEndpoint"); }
            finally { Marshal.ReleaseComObject(policy); }
        }

        static Device Wrap(IMMDevice d)
        {
            var x = new Device { Raw = d };
            if (d.GetId(out x.Id) < 0) return null;
            x.Name = ReadString(d, new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14) ?? "?";
            x.Adapter = ReadString(d, new Guid("026e516e-b814-414b-83cd-856d6fef4822"), 2) ?? "";
            return x;
        }

        static T Read<T>(IMMDevice d, Guid id, int pid, Func<IntPtr, T> convert)
        {
            IPropertyStore store;
            if (d.OpenPropertyStore(0, out store) < 0) return default(T);
            IntPtr v = Marshal.AllocHGlobal(24);
            try
            {
                for (int i = 0; i < 24; i++) Marshal.WriteByte(v, i, 0);
                var key = new PropertyKey { Id = id, Pid = pid };
                if (store.GetValue(ref key, v) < 0) return default(T);
                T value = convert(v);
                PropVariantClear(v);
                return value;
            }
            finally { Marshal.FreeHGlobal(v); Marshal.ReleaseComObject(store); }
        }

        static string ReadString(IMMDevice d, Guid id, int pid)
        {
            return Read<string>(d, id, pid, v => Marshal.ReadInt16(v) == 31 ? Marshal.PtrToStringUni(Marshal.ReadIntPtr(v, 8)) : null);
        }

        internal static bool ReadBool(IMMDevice d, Guid id, int pid)
        {
            return Read<bool>(d, id, pid, v => Marshal.ReadInt16(v) == 11 && Marshal.ReadInt16(v, 8) != 0);
        }
    }

    /// <summary>The two ends of VB-Cable.</summary>
    static class Cable
    {
        public const string Driver = "VB-Audio Virtual Cable";

        public static Device Input { get { return Pick(Devices.Active(Flow.Render), "CABLE Input"); } }
        public static Device Output { get { return Pick(Devices.Active(Flow.Capture), "CABLE Output"); } }

        /// <summary>
        /// By name first. Until the PC is restarted after the installation, Windows calls the cable "Speakers", or the same
        /// word in its own language: then the driver tells. The driver also makes a 16-channel input, which is not the one we want.
        /// </summary>
        public static Device Pick(List<Device> all, string name)
        {
            if (Pretend.Is("no-cable")) return null;
            return all.Find(d => d.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                ?? all.Find(d => d.Adapter == Driver && d.Name.IndexOf("16", StringComparison.Ordinal) < 0);
        }
    }

    /// <summary>Lets the tests act out a problem of somebody else's PC. Never set in normal use.</summary>
    static class Pretend
    {
        public static bool Is(string problem) { return Environment.GetEnvironmentVariable("PONTSON_TEST_PRETEND") == problem; }
    }

    /// <summary>Something that records until it is disposed of.</summary>
    interface ISource : IDisposable { bool Failed { get; } }

    /// <summary>A thread that receives 48 kHz stereo float sound and hands it to a callback.</summary>
    class Recorder : ISource
    {
        [DllImport("Mmdevapi.dll", ExactSpelling = true)]
        static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid iid, IntPtr parameters,
            IActivateHandler handler, out IActivateOperation operation);

        const uint Loopback = 0x00020000, Event = 0x00040000, AutoConvert = 0x80000000, GoodQuality = 0x08000000;

        readonly IAudioClient client;
        readonly IAudioCaptureClient capture;
        readonly AutoResetEvent signal = new AutoResetEvent(false);
        readonly Action<float[], int, long> received;
        readonly Thread thread;
        volatile bool stop;
        volatile bool failed;

        public bool Failed { get { return failed; } }

        /// <summary>Records a microphone (or CABLE Output, to check what comes out of it).</summary>
        public static Recorder FromMicrophone(Device mic, Action<float[], int, long> received)
        {
            if (Pretend.Is("blocked")) throw new AudioError(AudioError.AccessDenied, "Initialize");
            return new Recorder(mic.Open<IAudioClient>(), 0, received);
        }

        /// <summary>Records what a playback device plays. Used by the tests only.</summary>
        public static Recorder FromSpeakers(Device speakers, Action<float[], int, long> received)
        {
            return new Recorder(speakers.Open<IAudioClient>(), Loopback, received);
        }

        /// <summary>Records the sound of the PC: everything except one process tree, or only that tree. Windows 10 2004 or later.</summary>
        public static Recorder FromPc(uint pid, bool onlyThatTree, Action<float[], int, long> received)
        {
            return new Recorder(ActivateProcessLoopback(pid, onlyThatTree), Loopback, received);
        }

        Recorder(IAudioClient c, uint extraFlags, Action<float[], int, long> callback)
        {
            client = c; received = callback;
            IntPtr format = WaveFormat.PlainFloat48().ToMemory();
            try
            {
                uint flags = extraFlags | Event | AutoConvert | GoodQuality;
                AudioError.Check(client.Initialize(0, flags, 200000, 0, format, IntPtr.Zero), "Initialize");
                AudioError.Check(client.SetEventHandle(signal.SafeWaitHandle.DangerousGetHandle()), "SetEventHandle");
                Guid iid = typeof(IAudioCaptureClient).GUID;
                object o;
                AudioError.Check(client.GetService(ref iid, out o), "GetService");
                capture = (IAudioCaptureClient)o;
                AudioError.Check(client.Start(), "Start");
            }
            catch { Marshal.ReleaseComObject(client); throw; }
            finally { Marshal.FreeHGlobal(format); }
            thread = new Thread(Run) { IsBackground = true, Name = "Recorder" };
            thread.Start();
        }

        void Run()
        {
            Realtime.Enter();
            var buffer = new float[9600];
            while (!stop)
            {
                signal.WaitOne(100);
                while (!stop)
                {
                    uint next, frames, flags; IntPtr data; ulong position, clock;
                    int hr = capture.GetNextPacketSize(out next);
                    if (hr < 0) { failed = true; return; }
                    if (next == 0) break;
                    hr = capture.GetBuffer(out data, out frames, out flags, out position, out clock);
                    if (hr < 0) { failed = true; return; }
                    int n = (int)frames * 2;
                    if (buffer.Length < n) buffer = new float[n];
                    if ((flags & 2) != 0) Array.Clear(buffer, 0, n); else Marshal.Copy(data, buffer, 0, n);
                    capture.ReleaseBuffer(frames);
                    try { received(buffer, n, (long)clock); } catch { failed = true; return; }
                }
            }
        }

        public void Dispose()
        {
            stop = true; signal.Set();
            if (Thread.CurrentThread != thread) thread.Join(1000);
            client.Stop();
            Marshal.ReleaseComObject(capture);
            Marshal.ReleaseComObject(client);
        }

        static IAudioClient ActivateProcessLoopback(uint pid, bool onlyThatTree)
        {
            // AUDIOCLIENT_ACTIVATION_PARAMS { PROCESS_LOOPBACK, pid, INCLUDE (0) or EXCLUDE (1) the process tree }
            IntPtr parameters = Marshal.AllocHGlobal(12), variant = Marshal.AllocHGlobal(24);
            try
            {
                Marshal.WriteInt32(parameters, 0, 1);
                Marshal.WriteInt32(parameters, 4, unchecked((int)pid));
                Marshal.WriteInt32(parameters, 8, onlyThatTree ? 0 : 1);
                for (int i = 0; i < 24; i++) Marshal.WriteByte(variant, i, 0);
                Marshal.WriteInt16(variant, 0, 65); // VT_BLOB
                Marshal.WriteInt32(variant, 8, 12);
                Marshal.WriteIntPtr(variant, 16, parameters);
                var done = new Handler();
                Guid iid = typeof(IAudioClient).GUID;
                IActivateOperation operation;
                AudioError.Check(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, variant, done, out operation),
                    "ActivateAudioInterfaceAsync");
                if (!done.Finished.WaitOne(5000)) throw new AudioError(unchecked((int)0x800705B4), "Activation timeout");
                int hr; object o;
                operation.GetActivateResult(out hr, out o);
                AudioError.Check(hr, "Process loopback");
                return (IAudioClient)o;
            }
            finally { Marshal.FreeHGlobal(variant); Marshal.FreeHGlobal(parameters); }
        }

        class Handler : IActivateHandler, IAgileObject
        {
            public readonly ManualResetEvent Finished = new ManualResetEvent(false);
            public void ActivateCompleted(IActivateOperation operation) { Finished.Set(); }
        }
    }

    /// <summary>
    /// Plays 48 kHz stereo sound. Exclusive mode is what keeps the cable out of the PC sound we record:
    /// a shared stream would come back in, and Skydive would hear everything again and again.
    /// </summary>
    class Player : IDisposable
    {
        readonly IAudioClient client;
        readonly IAudioRenderClient render;
        readonly AutoResetEvent signal = new AutoResetEvent(false);
        readonly Action<float[], int> fill;
        readonly Thread thread;
        readonly uint bufferFrames;
        readonly WaveFormat format;
        readonly bool isFloat, exclusive;
        volatile bool stop, failed;

        public bool Failed { get { return failed; } }

        public Player(Device device, bool exclusiveMode, Action<float[], int> fillCallback)
        {
            fill = fillCallback; exclusive = exclusiveMode;
            client = device.Open<IAudioClient>();
            IntPtr f = IntPtr.Zero;
            try
            {
                if (exclusive)
                {
                    var tries = new[]
                    {
                        WaveFormat.Stereo48(32, 32, true), WaveFormat.Stereo48(32, 24, false), WaveFormat.Stereo48(32, 32, false),
                        WaveFormat.Stereo48(24, 24, false), WaveFormat.Stereo48(16, 16, false)
                    };
                    int last = 0;
                    for (int i = 0; i < tries.Length && f == IntPtr.Zero; i++)
                    {
                        IntPtr t = tries[i].ToMemory();
                        last = client.IsFormatSupported(1, t, IntPtr.Zero);
                        if (last == 0) { f = t; format = tries[i]; isFloat = i == 0; } else Marshal.FreeHGlobal(t);
                    }
                    if (f == IntPtr.Zero) throw new AudioError(last < 0 ? last : -1, "No supported format");
                    long period = 100000; // 10 ms
                    int hr = client.Initialize(1, 0x00040000, period, period, f, IntPtr.Zero);
                    if (hr == AudioError.BufferNotAligned)
                    {
                        uint n; client.GetBufferSize(out n);
                        period = (long)(10000000.0 * n / 48000 + 0.5);
                        Marshal.ReleaseComObject(client);
                        client = device.Open<IAudioClient>();
                        hr = client.Initialize(1, 0x00040000, period, period, f, IntPtr.Zero);
                    }
                    AudioError.Check(hr, "Initialize");
                }
                else
                {
                    format = WaveFormat.PlainFloat48(); isFloat = true; f = format.ToMemory();
                    AudioError.Check(client.Initialize(0, 0x00040000 | 0x80000000 | 0x08000000, 300000, 0, f, IntPtr.Zero), "Initialize");
                }
                AudioError.Check(client.GetBufferSize(out bufferFrames), "GetBufferSize");
                AudioError.Check(client.SetEventHandle(signal.SafeWaitHandle.DangerousGetHandle()), "SetEventHandle");
                Guid iid = typeof(IAudioRenderClient).GUID;
                object o;
                AudioError.Check(client.GetService(ref iid, out o), "GetService");
                render = (IAudioRenderClient)o;
                IntPtr first;
                if (render.GetBuffer(bufferFrames, out first) >= 0) render.ReleaseBuffer(bufferFrames, 2); // start with silence
                AudioError.Check(client.Start(), "Start");
            }
            catch { Marshal.ReleaseComObject(client); throw; }
            finally { if (f != IntPtr.Zero) Marshal.FreeHGlobal(f); }
            thread = new Thread(Run) { IsBackground = true, Name = "Player" };
            thread.Start();
        }

        void Run()
        {
            Realtime.Enter();
            var mix = new float[bufferFrames * 2];
            var bytes = new byte[bufferFrames * format.BlockAlign];
            int silentWaits = 0;
            while (!stop)
            {
                // A device that disappears stops signalling: 1 s without a signal is a failure.
                if (!signal.WaitOne(100))
                {
                    if (++silentWaits < 10) continue;
                    failed = true;
                    return;
                }
                silentWaits = 0;
                if (stop) return;
                uint frames = bufferFrames;
                if (!exclusive)
                {
                    uint padding;
                    if (client.GetCurrentPadding(out padding) < 0) { failed = true; return; }
                    frames -= padding;
                    if (frames == 0) continue;
                }
                int n = (int)frames * 2;
                try { fill(mix, n); } catch { failed = true; return; }
                IntPtr data;
                if (render.GetBuffer(frames, out data) < 0) { failed = true; return; }
                if (isFloat) Marshal.Copy(mix, 0, data, n);
                else { ToPcm(mix, n, bytes); Marshal.Copy(bytes, 0, data, (int)frames * format.BlockAlign); }
                if (render.ReleaseBuffer(frames, 0) < 0) { failed = true; return; }
            }
        }

        void ToPcm(float[] mix, int n, byte[] to)
        {
            int size = format.Bits / 8;
            for (int i = 0, p = 0; i < n; i++, p += size)
            {
                double v = Math.Max(-1.0, Math.Min(1.0, mix[i]));
                int x = (int)(v * int.MaxValue);
                int lowest = 32 - format.Bits; // the bytes that fit, lowest first
                for (int k = 0; k < size; k++) to[p + k] = (byte)(x >> (lowest + 8 * k));
                if (size == 4) to[p] = 0; // 24 useful bits at most
            }
        }

        public void Dispose()
        {
            stop = true; signal.Set();
            if (Thread.CurrentThread != thread) thread.Join(1000);
            client.Stop();
            Marshal.ReleaseComObject(render);
            Marshal.ReleaseComObject(client);
        }
    }

    static class Realtime
    {
        [DllImport("avrt.dll", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristicsW(string task, ref uint index);
        public static void Enter() { uint i = 0; try { AvSetMmThreadCharacteristicsW("Pro Audio", ref i); } catch { } }
    }

    /// <summary>
    /// Finds the process tree of an app: the topmost ChatGPT.exe above Skydive.
    /// </summary>
    static class ProcessTree
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Entry
        {
            public uint Size, Usage, Pid;
            public IntPtr Heap;
            public uint Module, Threads, Parent;
            public int Priority;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe;
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr h, ref Entry e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr h, ref Entry e);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        public class Info { public uint Parent; public string Exe; }

        public static Dictionary<uint, Info> Snapshot()
        {
            var all = new Dictionary<uint, Info>();
            IntPtr h = CreateToolhelp32Snapshot(2, 0);
            if (h == IntPtr.Zero || h == new IntPtr(-1)) return all;
            try
            {
                var e = new Entry { Size = (uint)Marshal.SizeOf(typeof(Entry)) };
                if (Process32FirstW(h, ref e))
                    do { all[e.Pid] = new Info { Parent = e.Parent, Exe = e.Exe }; } while (Process32NextW(h, ref e));
            }
            finally { CloseHandle(h); }
            return all;
        }

        /// <summary>The root process to leave out of the PC sound, or 0 when the app is closed.</summary>
        public static uint Root(Dictionary<uint, Info> all, string app, string agent)
        {
            uint start = 0;
            foreach (var p in all) if (Same(p.Value.Exe, agent)) { start = p.Key; break; }
            if (start == 0) foreach (var p in all) if (Same(p.Value.Exe, app)) { start = p.Key; break; }
            uint pid = start;
            for (int i = 0; i < 32 && pid != 0; i++)
            {
                Info parent;
                uint up = all[pid].Parent;
                if (up == pid || !all.TryGetValue(up, out parent) || !(Same(parent.Exe, app) || Same(parent.Exe, agent))) break;
                pid = up;
            }
            return pid;
        }

        public static bool Belongs(Dictionary<uint, Info> all, uint pid, string app, string agent)
        {
            for (int i = 0; i < 32; i++)
            {
                Info p;
                if (!all.TryGetValue(pid, out p)) return false;
                if (Same(p.Exe, app) || Same(p.Exe, agent)) return true;
                if (p.Parent == pid) return false;
                pid = p.Parent;
            }
            return false;
        }

        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }
}
