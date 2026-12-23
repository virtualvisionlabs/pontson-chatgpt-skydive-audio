// The window: what Skydive hears, what is ready, what is missing and what to do about it.
// The blind test page is in MainWindow.Blind.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace PontSon
{
    partial class MainWindow : Form
    {
        const int DarkTitleBar = 20; // DWMWA_USE_IMMERSIVE_DARK_MODE
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);

        // During the automatic tests the window stays out of the way: off screen and without taking the focus.
        static readonly bool Hidden = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PONTSON_TEST_DIR"));

        readonly Engine engine;
        readonly float scale;
        readonly Timer timer = new Timer { Interval = 50 };
        readonly ToolTip tips = new ToolTip();

        Panel main;
        Dot stateDot;
        Label state, stateMore, voiceText, warning;
        Meter heard, pc, voice;
        Slider pcVolume, voiceVolume;
        Choice voiceMode;
        CheckRow cable, mic, sky;
        Button go;

        bool busy, closing, scrolls;
        int ticks, looking;
        float lastHeard;
        volatile Ready ready = new Ready();

        /// <summary>False when Windows refused to take the microphone back.</summary>
        public bool GaveBack = true;

        /// <summary>What the checklist found on this PC.</summary>
        class Ready
        {
            public bool Looked, Cable, OutputIsCable, OldWindows, App;
            public string Mic;
            public Usual Usual;
        }

        static string T(string english, string french) { return Program.T(english, french); }

        public MainWindow(Engine soundEngine, bool startNow)
        {
            engine = soundEngine;
            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
            Text = T("PontSon: let Skydive hear your PC", "PontSon : Skydive entend enfin ton PC");
            BackColor = Theme.Back;
            ForeColor = Theme.Ink;
            Font = new Font("Segoe UI", 9.75f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Scaled(480), Scaled(566));
            DoubleBuffered = true;
            FitScreen();
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (Hidden)
            {
                StartPosition = FormStartPosition.Manual;
                Location = new Point(-4000, 0);
                ShowInTaskbar = false;
            }
            BuildMain();
            BuildBlind();
            timer.Tick += (s, e) => Tick();
            Shown += (s, e) =>
            {
                timer.Start();
                LookIfReady();
                if (startNow) StartOrStop(true);
            };
            FormClosing += (s, e) =>
            {
                if (e.CloseReason != CloseReason.WindowsShutDown) CloseDown();
                else if (engine.Running) GaveBack = engine.Stop(); // another program may still cancel the shutdown
            };
            ShowState();
        }

        protected override bool ShowWithoutActivation { get { return Hidden; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int on = 1;
            DwmSetWindowAttribute(Handle, DarkTitleBar, ref on, 4);
        }

        /// <summary>On a small screen with a large scale, a shorter window that scrolls: the buttons must stay within reach.</summary>
        void FitScreen()
        {
            int room = Screen.PrimaryScreen.WorkingArea.Height - (Height - ClientSize.Height);
            if (Pretend.Is("small-screen")) room = Scaled(420);
            if (ClientSize.Height <= room) return;
            ClientSize = new Size(ClientSize.Width + SystemInformation.VerticalScrollBarWidth, room);
            scrolls = true;
        }

        // ---------------------------------------------------------------- layout, in pixels at 100 %

        int Scaled(int pixels) { return (int)Math.Round(pixels * (double)scale); }

        TControl Put<TControl>(Control parent, TControl control, int x, int y, int width, int height, string name = null)
            where TControl : Control
        {
            control.Location = new Point(Scaled(x), Scaled(y));
            control.Size = new Size(Scaled(width), Scaled(height));
            if (name != null) control.AccessibleName = name;
            parent.Controls.Add(control);
            return control;
        }

        Label PutText(Control parent, string text, int x, int y, int width, int height, float size, Color color,
            FontStyle style = FontStyle.Regular)
        {
            var label = new Label
            {
                Text = text,
                ForeColor = color,
                BackColor = Color.Transparent,
                Font = new Font(size >= 13 ? "Segoe UI Semibold" : "Segoe UI", size, style),
                UseMnemonic = false
            };
            return Put(parent, label, x, y, width, height);
        }

        Button PutButton(Control parent, string text, int x, int y, int width, int height, bool strong, Action click)
        {
            var button = new ClearButton
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                BackColor = strong ? Theme.Blue : Theme.Card,
                ForeColor = strong ? Color.White : Theme.Ink,
                Cursor = Cursors.Hand,
                UseMnemonic = false,
                Font = new Font("Segoe UI Semibold", strong ? 11.5f : 9.75f)
            };
            button.FlatAppearance.BorderSize = strong ? 0 : 1;
            button.FlatAppearance.BorderColor = Theme.Border;
            button.Click += (s, e) => click();
            return Put(parent, button, x, y, width, height);
        }

        Panel PutCard(Control parent, int y, int height)
        {
            return Put(parent, new Panel { BackColor = Theme.Card }, 16, y, 448, height);
        }

        void BuildMain()
        {
            main = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Back, AutoScroll = scrolls };
            Controls.Add(main);
            stateDot = Put(main, new Dot(), 18, 22, 18, 18);
            state = PutText(main, "", 44, 12, 424, 34, 16, Theme.Ink);
            stateMore = PutText(main, "", 45, 46, 420, 22, 9.75f, Theme.Soft);

            string hears = T("What Skydive hears", "Ce que Skydive entend");
            Panel card = PutCard(main, 78, 68);
            PutText(card, hears, 14, 9, 400, 22, 10, Theme.Ink, FontStyle.Bold);
            heard = Put(card, new Meter(), 14, 38, 420, 16, hears);

            BuildSources(PutCard(main, 154, 142));

            cable = new CheckRow(this, 304, T("Get it", "L'obtenir"), "https://vb-audio.com/Cable/");
            mic = new CheckRow(this, 350, T("Sound settings", "Réglages du son"), "ms-settings:sound");
            sky = new CheckRow(this, 396, null, null);

            warning = PutText(main, "", 18, 443, 446, 56, 9.75f, Theme.Yellow);
            go = PutButton(main, "", 16, 504, 290, 46, true, () => StartOrStop(!engine.Running));
            PutButton(main, T("Blind test", "Essai à l'aveugle"), 318, 504, 146, 46, false, ShowBlind);
            AcceptButton = go;
        }

        /// <summary>The two sources: the sound of the PC, and the voice when it is sent.</summary>
        void BuildSources(Panel card)
        {
            PutText(card, T("PC sound", "Son du PC"), 14, 11, 110, 22, 9.75f, Theme.Ink);
            pc = Put(card, new Meter(), 130, 17, 170, 9, T("PC sound level", "Niveau du son du PC"));
            pcVolume = Put(card, new Slider(), 314, 10, 120, 22, T("PC sound volume", "Volume du son du PC"));
            pcVolume.Changed += volume => engine.PcVolume = volume;
            tips.SetToolTip(pcVolume, T(
                "How loud Skydive gets it. Your own speakers do not change.",
                "La force pour Skydive. Tes haut-parleurs ne changent pas."));

            PutText(card, T("Your voice", "Ta voix"), 14, 45, 110, 22, 9.75f, Theme.Ink);
            voice = Put(card, new Meter(), 130, 51, 170, 9, T("Your voice level", "Niveau de ta voix"));
            voiceVolume = Put(card, new Slider(), 314, 44, 120, 22, T("Your voice volume", "Volume de ta voix"));
            voiceVolume.Changed += volume => engine.VoiceVolume = volume;
            voiceText = PutText(card, "", 130, 45, 304, 22, 9.75f, Theme.Soft);

            string question = T("Talk to Skydive at the same time?", "Parler à Skydive en même temps?");
            PutText(card, question, 14, 76, 420, 22, 9.75f, Theme.Ink, FontStyle.Bold);
            var modes = new Choice( // same order as the Voice enum
                T("No, PC only", "Non, juste le PC"),
                T("Yes, headphones", "Oui, écouteurs"),
                T("Yes, loudspeakers", "Oui, haut-parleurs"));
            voiceMode = Put(card, modes, 14, 100, 420, 30, question);
            voiceMode.Changed += index =>
            {
                engine.Voice = (Voice)index;
                ShowState();
            };
        }

        /// <summary>What the chosen voice mode means, in simple words.</summary>
        static string Explain(Voice mode)
        {
            switch (mode)
            {
                case Voice.Headphones:
                    return T(
                        "Skydive hears you and the PC together. Keep your headphones on: " +
                        "with loudspeakers, your microphone would send the PC sound a second time.",
                        "Skydive t'entend en même temps que le PC. Garde tes écouteurs : " +
                        "avec des haut-parleurs, ton micro enverrait le son du PC une deuxième fois.");
                case Voice.Speakers:
                    return T(
                        "Skydive hears you only while the PC and Skydive are quiet, because your microphone also hears " +
                        "the loudspeakers. To talk over the music, use headphones.",
                        "Skydive t'entend seulement quand le PC et lui se taisent, parce que ton micro entend aussi " +
                        "les haut-parleurs. Pour parler par-dessus la musique, prends des écouteurs.");
                default:
                    return T(
                        "Skydive hears ONLY the PC. Your voice is cut: it will not hear you talk. " +
                        "To talk to it too, choose headphones or loudspeakers above.",
                        "Skydive entend SEULEMENT le PC. Ta voix est coupée : il ne t'entend pas parler. " +
                        "Pour lui parler aussi, choisis écouteurs ou haut-parleurs plus haut.");
            }
        }

        /// <summary>One line of the checklist: a light, a title, a detail and sometimes a button that opens a link.</summary>
        class CheckRow
        {
            readonly Dot dot;
            readonly Label title, detail;
            readonly Button action;

            public CheckRow(MainWindow window, int y, string button, string link)
            {
                Panel card = window.PutCard(window.main, y, 42);
                dot = window.Put(card, new Dot(), 14, 14, 14, 14);
                title = window.PutText(card, "", 38, 2, 280, 20, 9.75f, Theme.Ink, FontStyle.Bold);
                detail = window.PutText(card, "", 38, 21, 400, 20, 9f, Theme.Soft);
                if (button == null) return;
                action = window.PutButton(card, button, 316, 6, 120, 30, false, () => Open(link));
                action.BringToFront();
            }

            public void Set(Color color, string titleText, string detailText, bool offerAction = false)
            {
                dot.Color = color;
                Say(title, titleText);
                Say(detail, detailText);
                if (action != null && action.Visible != offerAction) action.Visible = offerAction;
            }
        }

        static void Say(Control control, string text) { if (control.Text != text) control.Text = text; }
        static void Open(string link) { try { Process.Start(link); } catch { } }

        // ---------------------------------------------------------------- life

        void StartOrStop(bool on)
        {
            if (busy || on == engine.Running) return;
            if (on)
            {
                GaveBack = true;
                engine.Start();
                ShowState();
                return;
            }
            busy = true;
            go.Enabled = false;
            ThreadPool.QueueUserWorkItem(o =>
            {
                bool ok = engine.Stop();
                try { BeginInvoke(new Action(() => Stopped(ok))); }
                catch (InvalidOperationException) { } // the window was closed meanwhile
            });
        }

        void Stopped(bool gaveBack)
        {
            GaveBack = gaveBack;
            busy = false;
            go.Enabled = true;
            ShowState();
        }

        void CloseDown()
        {
            if (closing) return;
            closing = true;
            timer.Stop();
            if (engine.Running) GaveBack = engine.Stop();
            if (secret != null) secret.Dispose();
        }

        void Tick()
        {
            ticks++;
            lastHeard = Math.Max(engine.TakeHeard(), lastHeard * 0.8f);
            heard.Level = lastHeard;
            pc.Level = engine.TakePc();
            voice.Level = engine.TakeVoice();
            if (ticks % 5 == 0) ShowState();
            if (ticks % 20 == 0) LookIfReady();
        }

        /// <summary>The checklist, looked up in the background so the window never hangs on a slow sound driver.</summary>
        void LookIfReady()
        {
            if (Interlocked.Exchange(ref looking, 1) == 1) return;
            ThreadPool.QueueUserWorkItem(o =>
            {
                try { ready = Look(); }
                catch (Exception e) { Log.Write("checklist: " + e.Message); }
                finally { looking = 0; }
            });
        }

        Ready Look()
        {
            Device microphone = Devices.Default(Flow.Capture, Role.Communications);
            return new Ready
            {
                Looked = true,
                OldWindows = Engine.OldWindows,
                Cable = Cable.Input != null && Cable.Output != null,
                OutputIsCable = Engine.OutputIsCable(),
                Mic = microphone == null ? null : microphone.Name,
                Usual = engine.UsualMicrophone,
                App = ProcessTree.Root(ProcessTree.Snapshot(), Engine.App, Engine.Agent) != 0
            };
        }

        // ---------------------------------------------------------------- what the window says

        void ShowState()
        {
            Problem[] problems = engine.Running ? engine.Problems : new Problem[0];
            Problem? worst = problems.Length > 0 ? problems[0] : (Problem?)null;
            ShowHeadline(worst);
            ShowVoice(worst);
            if (ready.Looked) ShowChecklist(ready, problems);
            ShowWarning(worst);
            Say(go, engine.Running
                ? T("Stop and put everything back", "Arrêter et tout remettre")
                : T("Let Skydive hear this PC", "Faire entendre ce PC à Skydive"));
            go.BackColor = engine.Running ? Color.FromArgb(58, 64, 82) : Theme.Blue;
            if (blind.Visible) ShowSecret();
        }

        void Headline(Color color, string title, string detail)
        {
            stateDot.Color = color;
            Say(state, title);
            Say(stateMore, detail);
        }

        void ShowHeadline(Problem? worst)
        {
            string seeBelow = T("See below what to do.", "Regarde plus bas quoi faire.");
            if (!GaveBack)
                Headline(Theme.Red, T("Microphone not given back", "Micro pas remis"),
                    T("Choose it in Settings > System > Sound.", "Choisis-le dans Paramètres > Système > Son."));
            else if (!engine.Running)
                Headline(Theme.Gray, T("PontSon is off", "PontSon est arrêté"),
                    T("Nothing on this PC has been changed.", "Rien n'est changé sur ce PC."));
            else if (!engine.Flowing && worst == null)
                Headline(Theme.Yellow, T("Starting...", "Départ..."), "");
            else if (!engine.Flowing)
                Headline(Theme.Red, T("Skydive hears nothing", "Skydive n'entend rien"), seeBelow);
            else if (worst != null)
                Headline(Theme.Red, T("Something needs your attention", "Quelque chose à régler"), seeBelow);
            else if (engine.AgentListening)
                Headline(Theme.Green, engine.Voice == Voice.Off
                        ? T("Skydive hears this PC, not you", "Skydive entend ce PC, pas toi")
                        : T("Skydive hears this PC and you", "Skydive entend ce PC et toi"),
                    T("Close this window and everything goes back to how it was.",
                      "Ferme cette fenêtre et tout redevient comme avant."));
            else
                Headline(Theme.Green, T("Ready: start Skydive", "Prêt : pars Skydive"),
                    T("It will hear this PC. Close this window to put everything back.",
                      "Il entendra ce PC. Ferme cette fenêtre pour tout remettre."));
        }

        void ShowVoice(Problem? worst)
        {
            bool sending = engine.Voice != Voice.Off;
            if (voiceText.Visible == sending) voiceText.Visible = !sending;
            if (voice.Visible != sending)
            {
                voice.Visible = sending;
                voiceVolume.Visible = sending;
            }
            voiceMode.Selected = (int)engine.Voice;

            if (engine.VoiceSurelyOff)
                SayVoice(Theme.Green, T("not sent: the microphone is closed", "pas envoyée : le micro est fermé"));
            else if (!engine.Running)
                SayVoice(Theme.Soft, T("will not be sent", "ne sera pas envoyée"));
            else if (worst == null)
                SayVoice(Theme.Soft, T("checking...", "vérification..."));
            else
                SayVoice(Theme.Red, T("CANNOT be guaranteed, see below", "PAS garanti, regarde plus bas"));
        }

        void SayVoice(Color color, string text)
        {
            voiceText.ForeColor = color;
            Say(voiceText, text);
        }

        void ShowChecklist(Ready r, Problem[] problems)
        {
            bool on = engine.Running, flows = engine.Flowing;

            if (r.OldWindows)
                cable.Set(Theme.Red, "Windows", Advice.For(Problem.OldWindows));
            else if (r.Cable)
                cable.Set(Theme.Green, "VB-Cable", T("installed", "installé"));
            else
                cable.Set(Theme.Red, "VB-Cable",
                    T("missing: install it, then restart the PC", "manque : installe-le, puis redémarre le PC"), true);

            string title = T("Windows microphone", "Micro de Windows");
            bool taken = on && flows && Array.IndexOf(problems, Problem.MicrophoneChanged) < 0;
            if (taken && r.Usual == Usual.Cable)
                mic.Set(Theme.Green, title, T("PontSon (it was already the cable before)", "PontSon (c'était déjà le câble avant)"));
            else if (taken && engine.ChangedMeanwhile)
                mic.Set(Theme.Green, title,
                    T("PontSon took it back (your new choice returns when you stop)",
                      "PontSon l'a repris (ton nouveau choix revient à l'arrêt)"));
            else if (taken)
                mic.Set(Theme.Green, title,
                    T("PontSon (your own microphone comes back when you stop)", "PontSon (ton micro revient à l'arrêt)"));
            else if (!on && r.Usual == Usual.Cable)
                mic.Set(Theme.Yellow, title, T("the cable, not your own", "le câble, pas le tien"), true);
            else if (r.Mic == null || r.Usual == Usual.None)
                mic.Set(Theme.Yellow, title,
                    T("none, that is fine: PontSon will be the microphone", "aucun, ce n'est pas grave : PontSon sera le micro"),
                    on && flows);
            else
                mic.Set(on && flows ? Theme.Yellow : Theme.Green, title,
                    on ? Short(r.Mic) : T("yours, untouched until you start", "le tien, pas touché avant le départ"), on && flows);

            if (Array.IndexOf(problems, Problem.DirectMicrophone) >= 0)
                sky.Set(Theme.Red, "Skydive", T("listening to your real microphone!", "écoute ton vrai micro!"));
            else if (on && engine.AgentListening)
                sky.Set(Theme.Green, "Skydive", T("ChatGPT is listening through PontSon", "ChatGPT écoute par PontSon"));
            else if (r.App)
                sky.Set(Theme.Yellow, "Skydive",
                    T("ChatGPT is open: start Skydive after PontSon", "ChatGPT est ouvert : pars Skydive après PontSon"));
            else
                sky.Set(Theme.Gray, "Skydive",
                    T("ChatGPT is closed: open it, then start Skydive", "ChatGPT est fermé : ouvre-le, puis pars Skydive"));
        }

        void ShowWarning(Problem? worst)
        {
            string text = "";
            if (worst != null)
                text = Advice.For(worst.Value);
            else if (!engine.Running && ready.OutputIsCable)
                text = Advice.For(Problem.OutputIsCable);
            else if (!engine.Running && ready.Usual == Usual.Cable)
                text = Advice.CableIsMicrophone;
            else
                text = Explain(engine.Voice);
            warning.ForeColor = worst != null ? Theme.Red : Theme.Yellow;
            Say(warning, text);
        }

        static string Short(string s) { return s.Length > 48 ? s.Substring(0, 47) + "..." : s; }

        // ---------------------------------------------------------------- commands from outside (scripts, agents)

        public string Command(string line)
        {
            string[] words = line.Trim().Split(' ');
            switch (words[0])
            {
                case "status":
                    return Status();
                case "show":
                    WindowState = FormWindowState.Normal;
                    Activate();
                    return Status();
                case "start":
                    StartOrStop(true);
                    return Status();
                case "voice":
                    Voice mode;
                    if (words.Length < 2 || !Program.ParseVoice(words[1], out mode)) return Program.BadVoice;
                    engine.Voice = mode;
                    ShowState();
                    return Status();
                case "stop":
                    timer.Stop();
                    if (engine.Running) GaveBack = engine.Stop();
                    BeginInvoke(new Action(Close));
                    return GaveBack
                        ? "Stopped. " + Program.GivenBack(engine.UsualMicrophone)
                        : "ERROR stopped, but the microphone could not be given back.";
                case "blind-test":
                    return CommandBlindTest();
                case "reveal":
                    return CommandReveal();
                default:
                    return "ERROR unknown command";
            }
        }

        static string Json(bool b) { return b ? "true" : "false"; }

        string Status()
        {
            var problems = new List<string>();
            if (engine.Running)
                foreach (Problem p in engine.Problems) problems.Add("\"" + p + "\"");

            var s = new StringBuilder("{");
            s.Append("\"running\": " + Json(engine.Running));
            s.Append(", \"version\": \"" + Program.Version + "\"");
            s.Append(", \"window\": true");
            s.Append(", \"sound_flows\": " + Json(engine.Flowing));
            s.Append(", \"chatgpt_open\": " + Json(engine.Running ? engine.AppOpen : ready.App));
            s.Append(", \"chatgpt_listening\": " + Json(engine.AgentListening));
            s.Append(", \"voice\": \"" + engine.Voice.ToString().ToLowerInvariant() + "\"");
            s.Append(", \"voice_surely_off\": " + Json(engine.VoiceSurelyOff));
            s.Append(", \"heard_db\": " + (int)Peak.Db(lastHeard));
            s.Append(", \"cable_installed\": " + Json(ready.Cable));
            s.Append(", \"cable_was_microphone\": " + Json(ready.Usual == Usual.Cable));
            s.Append(", \"microphone_changed\": " + Json(engine.ChangedMeanwhile));
            s.Append(", \"problems\": [" + string.Join(", ", problems) + "]");
            if (secret != null)
                s.Append(", \"blind_test\": {\"sha256\": \"" + secret.Fingerprint + "\", \"playing\": " + Json(secret.Playing)
                    + ", \"revealed\": " + Json(secret.Revealed) + "}");
            return s.Append("}").ToString();
        }
    }
}
