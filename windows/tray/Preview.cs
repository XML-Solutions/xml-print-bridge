using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace XmlPrintBridge
{
    sealed class LabelImage
    {
        public Image Image;
        public int Pages;
        public double Width, Height;

        /// <summary>Renders the first page in a separate process, so a damaged PDF cannot stop the tray.</summary>
        public static Task<LabelImage> Render(byte[] pdf) => Task.Run(() =>
        {
            var root = Path.GetDirectoryName(Application.ExecutablePath);
            var start = new ProcessStartInfo(Path.Combine(root, "node", "node.exe"), "\"" + Path.Combine(root, "preview", "render.mjs") + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            start.EnvironmentVariables.Remove("NODE_OPTIONS");
            using (var process = Process.Start(start))
            using (var output = new MemoryStream())
            {
                var limit = Task.Run(() => { if (!process.WaitForExit(15000)) process.Kill(); });
                process.ErrorDataReceived += (s, e) => { };
                process.BeginErrorReadLine();
                try
                {
                    process.StandardInput.BaseStream.Write(pdf, 0, pdf.Length);
                    process.StandardInput.Close();
                }
                catch (IOException) { }
                process.StandardOutput.BaseStream.CopyTo(output);
                limit.Wait();
                if (process.ExitCode != 0) throw new InvalidDataException("PDF ilegible");
                var bytes = output.ToArray();
                var end = Array.IndexOf(bytes, (byte)'\n');
                var info = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Encoding.ASCII.GetString(bytes, 0, end));
                using (var png = new MemoryStream(bytes, end + 1, bytes.Length - end - 1))
                using (var image = Image.FromStream(png))
                    return new LabelImage
                    {
                        Image = new Bitmap(image), Pages = Convert.ToInt32(info["pages"]),
                        Width = Convert.ToDouble(info["width"]), Height = Convert.ToDouble(info["height"])
                    };
            }
        });
    }

    sealed class PreviewPane : Control
    {
        LabelImage label;
        bool turned;

        public PreviewPane()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = SystemColors.ControlDark;
        }

        public void Show(LabelImage value)
        {
            if (label != value) label?.Image.Dispose();
            label = value;
            Invalidate();
        }

        /// <summary>Shows the 90 degree turn the way the printer cuts it: from the top left corner of the label.</summary>
        public bool Turned { set { turned = value; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (label == null) return;
            var scale = Math.Min((Width - 16) / label.Width, (Height - 16) / label.Height);
            if (scale <= 0) return;
            var paper = new RectangleF(0, 0, (float)(label.Width * scale), (float)(label.Height * scale));
            paper.Offset((Width - paper.Width) / 2, (Height - paper.Height) / 2);
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.FillRectangle(Brushes.White, paper);
            e.Graphics.SetClip(paper);
            if (turned && label.Width > label.Height)
            {
                e.Graphics.TranslateTransform(paper.X, paper.Y + paper.Width);
                e.Graphics.RotateTransform(-90);
                e.Graphics.DrawImage(label.Image, 0, 0, paper.Width, paper.Height);
            }
            else e.Graphics.DrawImage(label.Image, paper);
        }
    }
}
