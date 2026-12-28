using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace XmlPrintBridge
{
    sealed class TrayApp : ApplicationContext
    {
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem status = new ToolStripMenuItem { Enabled = false };
        readonly ToolStripMenuItem test = new ToolStripMenuItem(Language.T("Print test label", "Imprimir etiqueta de prueba"));
        readonly ToolStripMenuItem pause = new ToolStripMenuItem(Language.T("Pause printing", "Pausar impresión"));
        readonly Icon running, idle, failed;
        readonly Bridge bridge;
        readonly Settings settings;
        readonly StatusForm form;
        readonly RegisteredWaitHandle showWait, quitWait;
        bool closing;

        public TrayApp(WaitHandle showSignal, WaitHandle quitSignal, bool background)
        {
            if (SynchronizationContext.Current == null)
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            var ui = SynchronizationContext.Current;
            settings = Settings.Load(out var firstRun);
            if (firstRun) Settings.StartsWithWindows = true;
            bridge = new Bridge(ui);
            using (var stream = typeof(TrayApp).Assembly.GetManifestResourceStream("app.ico"))
            using (var logo = new Icon(stream, 32, 32))
            {
                running = Badge(logo, Theme.Emerald);
                idle = Badge(logo, Theme.Warning);
                failed = Badge(logo, Theme.Danger);
            }
            // The taskbar shows the plain logo at the size Windows asks for. Only the tray icon carries the status dot.
            using (var stream = typeof(TrayApp).Assembly.GetManifestResourceStream("app.ico"))
                form = new StatusForm(settings, bridge, new Icon(stream, SystemInformation.IconSize));
            form.Test += PrintTest;
            form.Switch += SwitchLanguage;

            var open = new ToolStripMenuItem(Language.T("Open", "Abrir"), null, (s, e) => form.Reveal());
            open.Font = new Font(open.Font, FontStyle.Bold);
            test.Click += (s, e) => PrintTest();
            pause.Click += (s, e) =>
            {
                if (bridge.State == BridgeState.Failed) Resume();
                else form.ToggleHold();
            };
            var menu = new ContextMenuStrip();
            menu.Items.AddRange(new ToolStripItem[] { status, new ToolStripSeparator(), open, test, pause,
                new ToolStripMenuItem(Language.T("View log", "Ver registro"), null, (s, e) => OpenLog()), new ToolStripSeparator(),
                new ToolStripMenuItem(Language.T("Quit", "Salir"), null, (s, e) => Quit()) });
            DarkMenu.Apply(menu);
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += (s, e) => form.Reveal();
            bridge.Changed += Refresh;
            Refresh();
            tray.Visible = true;

            showWait = ThreadPool.RegisterWaitForSingleObject(showSignal, (s, t) => ui.Post(_ => form.Reveal(), null), null, -1, false);
            quitWait = ThreadPool.RegisterWaitForSingleObject(quitSignal, (s, t) => ui.Post(_ => Quit(), null), null, -1, true);
            Resume();
            if (!background || !settings.Ready) form.Reveal();
        }

        void Resume()
        {
            if (settings.Ready) bridge.Start(settings);
            else form.Reveal();
        }

        void Refresh()
        {
            var active = bridge.State == BridgeState.Running;
            status.Text = StatusForm.Describe(bridge, settings);
            test.Enabled = active;
            pause.Enabled = active || bridge.State == BridgeState.Failed;
            pause.Text = bridge.State == BridgeState.Failed ? Language.T("Try again", "Reintentar") : settings.Held ? Language.T("Resume printing", "Reanudar impresión") : Language.T("Pause printing", "Pausar impresión");
            tray.Icon = active && !settings.Held ? running : bridge.State == BridgeState.Failed ? failed : idle;
            var tip = "XML Print Bridge: " + status.Text;
            tray.Text = tip.Length > 63 ? tip.Substring(0, 60) + "..." : tip;
            if (bridge.State == BridgeState.Failed && tray.Visible)
                tray.ShowBalloonTip(8000, "XML Print Bridge", bridge.Problem, ToolTipIcon.Warning);
        }

        async void PrintTest()
        {
            var file = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "etiqueta-prueba.pdf");
            await form.Print(file);
        }

        public static void OpenLog()
        {
            if (!File.Exists(Log.FilePath)) Log.Write("Log created.");
            Process.Start("notepad.exe", "\"" + Log.FilePath + "\"")?.Dispose();
        }

        // Texts are set when the window is built, so a new process takes over once this one ends.
        void SwitchLanguage()
        {
            settings.Language = Language.Spanish ? "en" : "es";
            try
            {
                settings.Save();
                Process.Start(Application.ExecutablePath, "--restart")?.Dispose();
                Quit();
            }
            catch (Exception error) { Log.Write("Language not changed: " + error.Message); }
        }

        async void Quit()
        {
            if (closing) return;
            closing = true;
            tray.Visible = false;
            form.Shut();
            await bridge.Stop();
            ExitThread();
        }

        static Icon Badge(Icon logo, Color color)
        {
            using (var image = new Bitmap(32, 32))
            using (var canvas = Graphics.FromImage(image))
            using (var fill = new SolidBrush(color))
            {
                canvas.SmoothingMode = SmoothingMode.AntiAlias;
                canvas.DrawIcon(logo, new Rectangle(0, 0, 32, 32));
                canvas.FillEllipse(Brushes.Black, 17, 17, 15, 15);
                canvas.FillEllipse(fill, 19, 19, 11, 11);
                // Three icons for the life of the process: the handles are released on exit.
                return Icon.FromHandle(image.GetHicon());
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                showWait.Unregister(null);
                quitWait.Unregister(null);
                tray.Dispose();
                form.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
