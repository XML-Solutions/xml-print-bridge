using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace XmlPrintBridge
{
    /// <summary>Labels that already left the bridge and wait in the Windows spooler.</summary>
    static class WindowsQueue
    {
        // SumatraPDF names each document after its file, which the bridge creates in an xml-print-* folder.
        const string Marker = "xml-print-";
        const uint Delete = 5;

        [StructLayout(LayoutKind.Sequential)]
        struct SystemTime { public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct JobInfo
        {
            public uint Id;
            public string Printer, Machine, User, Document, DataType, StatusText;
            public uint Status, Priority, Position, TotalPages, PagesPrinted;
            public SystemTime Submitted;
        }

        [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool OpenPrinterW(string name, out IntPtr printer, IntPtr defaults);
        [DllImport("winspool.drv", SetLastError = true)]
        static extern bool ClosePrinter(IntPtr printer);
        [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool EnumJobsW(IntPtr printer, uint first, uint count, uint level, IntPtr buffer, uint size, out uint needed, out uint returned);
        [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetJobW(IntPtr printer, uint id, uint level, IntPtr job, uint command);

        /// <summary>Counts our labels and describes the first problem Windows reports for them.</summary>
        public static int Count(string printer, out string problem)
        {
            var found = "";
            var total = 0;
            Visit(printer, (handle, job) =>
            {
                total++;
                if (found.Length == 0) found = Problem(job.Status);
            });
            problem = found;
            return total;
        }

        /// <summary>Removes only labels sent by this program. Documents from other programs stay.</summary>
        public static int Purge(string printer)
        {
            var removed = 0;
            Visit(printer, (handle, job) => { if (SetJobW(handle, job.Id, 0, IntPtr.Zero, Delete)) removed++; });
            return removed;
        }

        static void Visit(string printer, Action<IntPtr, JobInfo> action)
        {
            if (printer.Length == 0 || !OpenPrinterW(printer, out var handle, IntPtr.Zero)) return;
            try
            {
                foreach (var job in Read(handle)) action(handle, job);
            }
            finally { ClosePrinter(handle); }
        }

        static List<JobInfo> Read(IntPtr handle)
        {
            var jobs = new List<JobInfo>();
            EnumJobsW(handle, 0, 1000, 1, IntPtr.Zero, 0, out var size, out _);
            if (size == 0) return jobs;
            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (!EnumJobsW(handle, 0, 1000, 1, buffer, size, out _, out var count)) return jobs;
                for (var i = 0; i < count; i++)
                {
                    var job = Marshal.PtrToStructure<JobInfo>(buffer + i * Marshal.SizeOf<JobInfo>());
                    if (job.Document != null && job.Document.IndexOf(Marker, StringComparison.OrdinalIgnoreCase) >= 0) jobs.Add(job);
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
            return jobs;
        }

        static string Problem(uint status)
        {
            if ((status & 0x40) != 0) return Language.T("out of paper", "sin papel");
            if ((status & 0x20) != 0) return Language.T("printer offline", "impresora sin conexión");
            if ((status & 0x400) != 0) return Language.T("the printer needs attention", "la impresora pide atención");
            if ((status & 0x202) != 0) return Language.T("printing error", "error de impresión");
            if ((status & 0x1) != 0) return Language.T("paused in Windows", "en pausa en Windows");
            return "";
        }
    }
}
