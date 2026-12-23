// PontSon: lets Skydive, the voice agent of the ChatGPT app for Windows, hear the sound of your PC.
// Independent tool, not affiliated with OpenAI. MIT license.
using System;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("PontSon")]
[assembly: AssemblyDescription("Lets Skydive hear your PC. Independent tool, not affiliated with OpenAI.")]
[assembly: AssemblyCompany("VirtualVision Labs")]
[assembly: AssemblyProduct("PontSon")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion("1.0.1.0")]

namespace PontSon
{
    static class Program
    {
        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll")] static extern ushort GetUserDefaultUILanguage();
        [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int n);
        [DllImport("kernel32.dll")] static extern int GetFileType(IntPtr h);

        public static bool French;
        public static string T(string english, string french) { return French ? french : english; }

        public static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

        public const string BadVoice = "ERROR --voice off, speakers or headphones";

        /// <summary>Only the three names: Enum.TryParse alone also takes numbers and lists.</summary>
        public static bool ParseVoice(string text, out Voice mode)
        {
            return Enum.TryParse(text, true, out mode) && Enum.IsDefined(typeof(Voice), mode)
                && string.Equals(text, mode.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        static readonly string Help = "PontSon " + Version + @" lets Skydive hear the sound of this PC.

  PontSon.exe                 open the window
  PontSon.exe --start         open the window and start
      --voice off|headphones|speakers   also send your own voice (default: off)
  PontSon.exe --status        print the state as JSON
  PontSon.exe --voice MODE    change the voice while it runs
  PontSon.exe --blind-test    draw and play a sealed secret, print its fingerprint
  PontSon.exe --reveal        print the secret
  PontSon.exe --stop          stop, give the microphone back, close the window
  PontSon.exe --restore       give the microphone back after a crash
  Add --english or --french to choose the language.

Exit code: 0 = done, 1 = not open or refused, 5 = the microphone could not be given back.
--status and --stop also return 0 when PontSon is not open.";

        [STAThread]
        static int Main(string[] args)
        {
            French = (GetUserDefaultUILanguage() & 0x3ff) == 0x0C;
            if (Has(args, "--french")) French = true;
            if (Has(args, "--english")) French = false;

            Microphone microphone = Microphone.Create();
            Log.Folder = microphone.Folder;

            int pid;
            if (args.Length == 2 && args[0] == "--start-guard" && int.TryParse(args[1], out pid))
            {
                Guard.Launch("--guard " + pid);
                return 0;
            }
            if (args.Length == 2 && args[0] == "--guard" && int.TryParse(args[1], out pid)) return Guard.Watch(pid, microphone);

            if (Has(args, "--help") || Has(args, "/?"))
            {
                Print(Help);
                return 0;
            }

            string pipe = PipeName();
            foreach (string command in new[] { "status", "stop", "blind-test", "reveal" })
                if (Has(args, "--" + command)) return Send(pipe, command);

            using (var one = new Mutex(false, pipe + "-one"))
            {
                bool alone;
                try { alone = one.WaitOne(0); } catch (AbandonedMutexException) { alone = true; }

                if (Has(args, "--restore")) return Restore(microphone, alone, Has(args, "--wait"));

                string voice = Value(args, "--voice");
                bool start = Has(args, "--start");
                if (!alone) return SendToWindow(pipe, voice, start);

                Voice mode = Voice.Off;
                if (voice != null && !ParseVoice(voice, out mode))
                {
                    Print(BadVoice);
                    return 1;
                }
                return OpenWindow(pipe, microphone, mode, start);
            }
        }

        /// <summary>Gives one command to the open window and prints its answer.</summary>
        static int Send(string pipe, string command)
        {
            string answer = Ask(pipe, command, 20000);
            if (answer != null)
            {
                Print(answer);
                return answer.StartsWith("ERROR") ? 1 : 0;
            }
            if (Open(pipe))
            {
                Print("ERROR PontSon is open but does not answer.");
                return 1;
            }
            Print(command == "status" ? "{\"running\": false, \"window\": false}" : "PontSon is not open.");
            return command == "status" || command == "stop" ? 0 : 1;
        }

        /// <summary>PontSon was opened a second time: the window that is already there does the work.</summary>
        static int SendToWindow(string pipe, string voice, bool start)
        {
            string answer = voice != null ? Ask(pipe, "voice " + voice, 5000) : "";
            if (answer != null && !answer.StartsWith("ERROR")) answer = Ask(pipe, start ? "start" : "show", 20000);
            Print(answer ?? "ERROR PontSon does not answer.");
            return answer == null || answer.StartsWith("ERROR") ? 1 : 0;
        }

        static int Restore(Microphone microphone, bool alone, bool wait)
        {
            if (!alone)
            {
                Print("PontSon is running: use --stop.");
                return 1;
            }
            bool ok = false;
            for (int i = 0; i < (wait ? 60 : 1) && !ok; i++)
            {
                if (i > 0) Thread.Sleep(1000); // at sign-in, Windows audio may not be ready yet
                try { ok = microphone.GiveBack(0); } catch { }
            }
            Print(ok ? GivenBack(microphone.Usual) : "The microphone could not be given back. Choose it in Settings > System > Sound.");
            return ok ? 0 : 5;
        }

        public static string GivenBack(Usual usual)
        {
            return usual == Usual.Cable
                ? "Microphone as before: Windows uses the cable. Choose your own in Settings > System > Sound."
                : "Microphone as before.";
        }

        static int OpenWindow(string pipe, Microphone microphone, Voice voice, bool start)
        {
            // An earlier PontSon was killed together with its guard: repair before anything else.
            try { if (microphone.Borrowed) microphone.GiveBack(0); }
            catch (Exception e) { Log.Write("repair: " + e.Message); }

            var engine = new Engine(microphone, false) { Voice = voice };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                Log.Write("FAILURE " + e.ExceptionObject);
                try { microphone.GiveBack(0); } catch { }
            };
            AppDomain.CurrentDomain.ProcessExit += (s, e) => { if (engine.Running) engine.Stop(); };
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            using (var window = new MainWindow(engine, start))
            {
                var server = new Thread(() => Serve(pipe, window)) { IsBackground = true, Name = "Commands" };
                window.Shown += (s, e) => server.Start();
                Application.Run(window);
                return window.GaveBack ? 0 : 5;
            }
        }

        static string PipeName()
        {
            string test = Environment.GetEnvironmentVariable("PONTSON_TEST_DIR");
            return "PontSon-" + Environment.UserName + (string.IsNullOrEmpty(test) ? "" : "-" + Path.GetFileName(test));
        }

        static bool Has(string[] args, string name) { return Array.IndexOf(args, name) >= 0; }

        /// <summary>What follows an option: null without the option, "" when nothing follows it.</summary>
        static string Value(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            if (i < 0) return null;
            return i + 1 < args.Length ? args[i + 1] : "";
        }

        static void Print(string text)
        {
            int kind = GetFileType(GetStdHandle(-11));
            if (kind == 0) AttachConsole(-1); // started by hand from a console window
            var o = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            o.WriteLine(text);
        }

        /// <summary>True while a PontSon window exists, even too busy to answer.</summary>
        static bool Open(string pipe)
        {
            Mutex m;
            if (!Mutex.TryOpenExisting(pipe + "-one", out m)) return false;
            using (m)
            {
                try { if (!m.WaitOne(0)) return true; }
                catch (AbandonedMutexException) { } // it crashed: the mutex is ours now
                m.ReleaseMutex();
                return false;
            }
        }

        static string Ask(string pipe, string command, int answerMs)
        {
            try
            {
                using (var c = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous))
                {
                    c.Connect(Open(pipe) ? 15000 : 1500); // drawing a secret keeps the window busy for a moment
                    byte[] q = Encoding.UTF8.GetBytes(command + "\n");
                    c.Write(q, 0, q.Length);
                    var r = new StreamReader(c, Encoding.UTF8).ReadToEndAsync();
                    return r.Wait(answerMs) ? r.Result.TrimEnd() : null;
                }
            }
            catch (Exception) { return null; }
        }

        static void Serve(string pipe, MainWindow window)
        {
            var security = new PipeSecurity(); // only this Windows user may give commands
            SecurityIdentifier user = WindowsIdentity.GetCurrent().User;
            security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
            while (true)
            {
                try
                {
                    using (var s = new NamedPipeServerStream(pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                        PipeOptions.None, 0, 0, security))
                    {
                        s.WaitForConnection();
                        var line = new StringBuilder();
                        for (int b; (b = s.ReadByte()) > 0 && b != '\n' && line.Length < 200; ) line.Append((char)b);
                        string answer = (string)window.Invoke(new Func<string>(() => window.Command(line.ToString())));
                        byte[] a = Encoding.UTF8.GetBytes(answer + "\r\n");
                        s.Write(a, 0, a.Length);
                        s.WaitForPipeDrain();
                    }
                }
                catch (IOException) { }
                catch (InvalidOperationException) { return; } // the window is gone
            }
        }
    }
}
