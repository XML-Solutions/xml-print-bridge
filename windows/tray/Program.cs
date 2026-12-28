using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace XmlPrintBridge
{
    static class Program
    {
        const string Id = "Local\\XmlPrintBridge.Tray";

        [STAThread]
        static int Main(string[] args)
        {
            var quit = args.Length == 1 && args[0] == "--quit";
            using (var mutex = new Mutex(false, Id))
            using (var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Id + ".Show"))
            using (var quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Id + ".Quit"))
            {
                if (!Acquire(mutex, args.Length == 1 && args[0] == "--restart" ? 45000 : 0))
                {
                    (quit ? quitSignal : showSignal).Set();
                    if (!quit) return 0;
                    // The installer waits here so files are free and a label in progress can finish.
                    if (!Acquire(mutex, 45000)) return 1;
                }
                try
                {
                    if (quit) return OthersExited() ? 0 : 1;
                    quitSignal.Reset();
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Language.Use(Settings.Load(out _).Language);
                    Theme.Load();
                    using (var app = new TrayApp(showSignal, quitSignal, args.Length == 1 && args[0] == "--background"))
                        Application.Run(app);
                    return 0;
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

        // The mutex is released slightly before the process ends, and a live process locks its own file.
        static bool OthersExited()
        {
            using (var self = Process.GetCurrentProcess())
                foreach (var other in Process.GetProcessesByName(self.ProcessName))
                    using (other)
                        if (other.Id != self.Id && other.SessionId == self.SessionId && !other.WaitForExit(10000)) return false;
            return true;
        }

        static bool Acquire(Mutex mutex, int milliseconds)
        {
            try { return mutex.WaitOne(milliseconds); }
            catch (AbandonedMutexException) { return true; }
        }
    }
}
