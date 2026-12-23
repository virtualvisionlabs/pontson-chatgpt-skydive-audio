// The Windows default microphone: borrowed while PontSon runs, always given back.
//
// Three safety nets, because a crashed tool must never leave someone without a microphone:
//   1. PontSon gives it back when it closes or fails;
//   2. a guard process gives it back if PontSon is killed or frozen;
//   3. a RunOnce entry gives it back at the next sign-in after a power cut.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace PontSon
{
    /// <summary>
    /// What we need from Windows. The tests replace it with a text file, to kill PontSon without touching the real microphone.
    /// </summary>
    interface IDefaults
    {
        string Get(Role role);
        void Set(string id, Role role);
        List<string> ActiveMicrophones(); // the cable is not in this list
        string CableId { get; }
    }

    class WindowsDefaults : IDefaults
    {
        public string Get(Role role) { Device d = Devices.Default(Flow.Capture, role); return d == null ? null : d.Id; }
        public void Set(string id, Role role) { Devices.SetDefault(id, role); }
        public string CableId { get { Device d = Cable.Output; return d == null ? null : d.Id; } }
        public List<string> ActiveMicrophones()
        {
            var ids = new List<string>();
            foreach (Device d in Devices.Active(Flow.Capture)) if (!d.IsCable) ids.Add(d.Id);
            return ids;
        }
    }

    /// <summary>Test double: "windows.txt" has the three defaults, then the active microphones.</summary>
    class FileDefaults : IDefaults
    {
        readonly string path;
        public FileDefaults(string file) { path = file; }
        public string CableId { get { return "cable"; } }
        string[] Lines() { return Read(path); }

        /// <summary>Several programs use this file at once: reading it must not stop another one from writing.</summary>
        public static string[] Read(string file)
        {
            for (int i = 0; ; i++)
                try
                {
                    using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        string[] lines = new StreamReader(f).ReadToEnd().Split(new[] { "\r\n" }, StringSplitOptions.None);
                        if (lines.Length >= 3) return lines; // fewer: it is being written
                    }
                    if (i == 50) throw new IOException("incomplete: " + file);
                    Thread.Sleep(10);
                }
                catch (IOException) { if (i >= 50) throw; Thread.Sleep(10); }
        }

        public string Get(Role role) { string s = Lines()[(int)role]; return s == "" ? null : s; }
        public void Set(string id, Role role)
        {
            if (id != CableId && !ActiveMicrophones().Contains(id)) throw new InvalidOperationException("not active");
            string[] l = Lines(); l[(int)role] = id; File.WriteAllLines(path, l);
        }
        public List<string> ActiveMicrophones()
        {
            var l = new List<string>(Lines()); l.RemoveRange(0, 3); l.RemoveAll(id => id == ""); return l;
        }
    }

    /// <summary>What the Windows microphone is without PontSon.</summary>
    enum Usual { Real, Cable, None }

    class Microphone
    {
        static readonly Role[] Roles = { Role.Console, Role.Multimedia, Role.Communications };

        public readonly string Folder;
        readonly IDefaults windows;
        readonly string stateFile, runOnceName;
        readonly Mutex one;

        public static Microphone Create()
        {
            string test = Environment.GetEnvironmentVariable("PONTSON_TEST_DIR");
            if (!string.IsNullOrEmpty(test))
                return new Microphone(new FileDefaults(Path.Combine(test, "windows.txt")), test, "PontSonTest");
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PontSon");
            return new Microphone(new WindowsDefaults(), folder, "PontSon");
        }

        public Microphone(IDefaults defaults, string folder, string name)
        {
            windows = defaults; Folder = folder; runOnceName = name;
            stateFile = Path.Combine(folder, "microphone-before.txt");
            one = new Mutex(false, "Local\\" + name + "-microphone");
        }

        public bool Borrowed { get { return File.Exists(stateFile); } }

        /// <summary>The real microphone we took the place of, or null.</summary>
        public string Remembered()
        {
            string[] saved = ReadState();
            return saved == null || saved[2] == "" || saved[2] == windows.CableId ? null : saved[2];
        }

        /// <summary>
        /// Cable: Windows already used it before PontSon, for at least one use, although a real microphone is there.
        /// The installation of VB-Cable can do that. PontSon says so, but never picks a microphone in somebody's place.
        /// </summary>
        public Usual Usual
        {
            get
            {
                if (windows.ActiveMicrophones().Count == 0) return Usual.None;
                string cable = windows.CableId;
                string[] ids = ReadState() ?? Array.ConvertAll(Roles, r => windows.Get(r));
                return cable != null && Array.IndexOf(ids, cable) >= 0 ? Usual.Cable : Usual.Real;
            }
        }

        /// <summary>True while the cable is the default microphone for every use.</summary>
        public bool IsCable
        {
            get
            {
                string cable = windows.CableId;
                return cable != null && Array.TrueForAll(Roles, r => windows.Get(r) == cable);
            }
        }

        /// <summary>
        /// Remembers the current microphone on disk FIRST, then puts the cable in its place. False without a cable.
        /// Done again while PontSon runs, it takes the microphone back and remembers the newer choice.
        /// </summary>
        public bool Borrow()
        {
            return Locked(() =>
            {
                string cable = windows.CableId;
                if (cable == null) return false;
                string[] saved = ReadState();
                var before = new string[3];
                for (int i = 0; i < 3; i++)
                {
                    before[i] = windows.Get(Roles[i]);
                    // Already the cable: an earlier PontSon never gave it back, so its note is the truth.
                    if (before[i] == cable && saved != null) before[i] = saved[i];
                }
                WriteState(before);
                SetRunOnce(true);
                foreach (Role r in Roles) windows.Set(cable, r);
                return true;
            });
        }

        /// <summary>
        /// Gives the microphone back. True only when Windows confirms it; otherwise the note stays on disk for the next try.
        /// </summary>
        public bool GiveBack(int onlyIfOwner)
        {
            return Locked(() =>
            {
                string[] before = ReadState();
                if (before == null || (onlyIfOwner != 0 && Owner() != onlyIfOwner)) return true;
                string cable = windows.CableId;
                List<string> active = windows.ActiveMicrophones();
                bool ok = true;
                for (int i = 0; i < 3; i++)
                {
                    string now = windows.Get(Roles[i]);
                    if (now != null && now != cable) continue;      // the user chose another one meanwhile: keep their choice
                    if (string.IsNullOrEmpty(before[i]) || before[i] == cable) continue; // it was like this before us
                    string back = active.Contains(before[i]) ? before[i] : (active.Count > 0 ? active[0] : null);
                    try { if (back != null) windows.Set(back, Roles[i]); } catch { }
                    if (back == null || windows.Get(Roles[i]) != back) ok = false;
                }
                if (ok) { File.Delete(stateFile); SetRunOnce(false); }
                return ok;
            });
        }

        T Locked<T>(Func<T> work)
        {
            bool mine = false;
            try
            {
                try { mine = one.WaitOne(5000); } catch (AbandonedMutexException) { mine = true; }
                return work();
            }
            finally { if (mine) one.ReleaseMutex(); }
        }

        string[] ReadState()
        {
            try
            {
                string[] l = File.ReadAllLines(stateFile);
                return l.Length >= 4 ? new[] { l[1], l[2], l[3] } : null;
            }
            catch (IOException) { return null; }
        }

        int Owner() { int pid; return int.TryParse(File.ReadAllLines(stateFile)[0], out pid) ? pid : 0; }

        void WriteState(string[] ids)
        {
            Directory.CreateDirectory(Folder);
            string temp = stateFile + ".new";
            byte[] text = Encoding.UTF8.GetBytes(Process.GetCurrentProcess().Id + "\r\n" + string.Join("\r\n", ids) + "\r\n");
            using (var f = new FileStream(temp, FileMode.Create)) { f.Write(text, 0, text.Length); f.Flush(true); }
            if (File.Exists(stateFile)) File.Replace(temp, stateFile, null); else File.Move(temp, stateFile);
        }

        void SetRunOnce(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\RunOnce"))
                    if (on) k.SetValue(runOnceName, "\"" + Process.GetCurrentProcess().MainModule.FileName + "\" --restore --wait");
                    else k.DeleteValue(runOnceName, false);
            }
            catch { } // the two other nets remain
        }
    }

    /// <summary>
    /// The second safety net: a separate copy of PontSon that only waits. If the main one dies or stops
    /// answering for 15 s, it gives the microphone back.
    /// </summary>
    static class Guard
    {
        static EventWaitHandle Beat(int pid) { return new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\PontSon-beat-" + pid); }
        static EventWaitHandle beat;

        /// <summary>
        /// Starts the guard through a middleman that exits at once, so the guard is not PontSon's child:
        /// "End task" on the whole tree does not take it along.
        /// </summary>
        public static void Start()
        {
            beat = Beat(Process.GetCurrentProcess().Id);
            Launch("--start-guard " + Process.GetCurrentProcess().Id);
        }

        public static void Launch(string arguments)
        {
            var info = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, arguments);
            info.UseShellExecute = false; info.CreateNoWindow = true;
            info.WorkingDirectory = Path.GetTempPath();
            using (Process.Start(info)) { }
        }

        public static void Alive() { if (beat != null) beat.Set(); }

        static Mutex Presence(int pid) { return new Mutex(false, "Local\\PontSon-guard-" + pid); }

        /// <summary>True while a guard is watching us.</summary>
        public static bool Present()
        {
            Mutex m;
            if (!Mutex.TryOpenExisting("Local\\PontSon-guard-" + Process.GetCurrentProcess().Id, out m)) return false;
            m.Dispose();
            return true;
        }

        public static int Watch(int pid, Microphone microphone)
        {
            using (Presence(pid))
            using (EventWaitHandle alive = Beat(pid))
            {
                Process main;
                try { main = Process.GetProcessById(pid); } catch (ArgumentException) { main = null; }
                if (main != null)
                {
                    IntPtr handle = main.Handle; // keeps the pid from being reused
                    int missed = 0;
                    // Counting short waits (not clock time) means a sleeping PC is not mistaken for a freeze.
                    while (!main.WaitForExit(500))
                    {
                        if (alive.WaitOne(0)) missed = 0;
                        else if (++missed >= 30) { try { main.Kill(); main.WaitForExit(3000); } catch { } break; }
                    }
                    GC.KeepAlive(handle);
                }
                for (int i = 0; i < 60; i++)
                {
                    try { if (microphone.GiveBack(pid)) return 0; } catch { }
                    Thread.Sleep(1000);
                }
                return 5; // RunOnce will try again at the next sign-in
            }
        }
    }
}
