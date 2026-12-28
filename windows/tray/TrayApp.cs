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
        readonly ToolStripMenuItem test = new ToolStripMenuItem("Imprimir etiqueta de prueba");
        readonly ToolStripMenuItem pause = new ToolStripMenuItem("Pausar");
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
            using (var logo = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
            {
                running = Badge(logo, Color.FromArgb(5, 150, 105));
                idle = Badge(logo, Color.FromArgb(113, 113, 122));
                failed = Badge(logo, Color.FromArgb(220, 38, 38));
            }
            form = new StatusForm(settings, bridge, running);
            form.Test += PrintTest;

            var open = new ToolStripMenuItem("Abrir", null, (s, e) => form.Reveal());
            open.Font = new Font(open.Font, FontStyle.Bold);
            test.Click += (s, e) => PrintTest();
            pause.Click += async (s, e) =>
            {
                pause.Enabled = false;
                if (bridge.State == BridgeState.Stopped || bridge.State == BridgeState.Failed) Resume();
                else await bridge.Stop();
                pause.Enabled = true;
            };
            var menu = new ContextMenuStrip();
            menu.Items.AddRange(new ToolStripItem[] { status, new ToolStripSeparator(), open, test, pause,
                new ToolStripMenuItem("Ver registro", null, (s, e) => OpenLog()), new ToolStripSeparator(),
                new ToolStripMenuItem("Salir", null, (s, e) => Quit()) });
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
            pause.Text = bridge.State == BridgeState.Failed ? "Reintentar" : bridge.State == BridgeState.Stopped ? "Reanudar" : "Pausar";
            tray.Icon = active ? running : bridge.State == BridgeState.Failed ? failed : idle;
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
            if (!File.Exists(Log.FilePath)) Log.Write("Registro creado.");
            Process.Start("notepad.exe", "\"" + Log.FilePath + "\"")?.Dispose();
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
                canvas.FillEllipse(Brushes.White, 16, 16, 16, 16);
                canvas.FillEllipse(fill, 18, 18, 12, 12);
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
