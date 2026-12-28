using System;
using System.Drawing.Printing;

namespace XmlPrintBridge
{
    /// <summary>Paper configured in the Windows driver. Label printers do not report the roll that is loaded.</summary>
    sealed class Paper
    {
        const double Tolerance = 1.5;
        public double Width, Height;

        public static Paper Read(string printer)
        {
            var settings = new PrinterSettings { PrinterName = printer };
            if (!settings.IsValid) return null;
            var page = settings.DefaultPageSettings;
            // Hundredths of an inch, always as stored in the driver before applying its orientation.
            double width = page.PaperSize.Width * 0.254, height = page.PaperSize.Height * 0.254;
            return page.Landscape ? new Paper { Width = height, Height = width } : new Paper { Width = width, Height = height };
        }

        public bool Fits(double width, double height) => Math.Abs(Width - width) <= Tolerance && Math.Abs(Height - height) <= Tolerance;
        public static string Size(double width, double height) => width.ToString("0.#") + " × " + height.ToString("0.#") + " mm";
        public override string ToString() => Size(Width, Height);
    }
}
