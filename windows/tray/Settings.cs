using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace XmlPrintBridge
{
    sealed class Settings
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "XML Print Bridge";

        public string Printer { get; set; } = "";
        public bool CaptureOnly { get; set; }
        public bool Held { get; set; }
        public bool Rotate { get; set; }
        public string Origin { get; set; } = "";
        /// <summary>"en", "es", or empty to follow Windows.</summary>
        public string Language { get; set; } = "";

        public static string Folder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XML Print Bridge");
        public static string StateFolder => Path.Combine(Folder, "state");
        public static string CaptureFolder => Path.Combine(Folder, "pdf");
        static string FilePath => Path.Combine(Folder, "config.json");

        [ScriptIgnore] public bool Ready => CaptureOnly || Printer.Length > 0;
        [ScriptIgnore] public string Destination => CaptureOnly ? XmlPrintBridge.Language.T("save PDF without printing", "guardar PDF sin imprimir") : Printer;

        public static Settings Load(out bool firstRun)
        {
            Directory.CreateDirectory(StateFolder);
            Directory.CreateDirectory(CaptureFolder);
            firstRun = !File.Exists(FilePath);
            if (firstRun) return new Settings();
            try
            {
                var loaded = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
                loaded.Printer = loaded.Printer ?? "";
                loaded.Origin = loaded.Origin ?? "";
                return loaded;
            }
            catch (Exception error)
            {
                Log.Write("Unreadable settings: " + error.Message);
                return new Settings();
            }
        }

        public void Save()
        {
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
            if (File.Exists(FilePath)) File.Replace(temp, FilePath, null);
            else File.Move(temp, FilePath);
        }

        /// <summary>Accepts what the bridge accepts: one HTTPS origin, or HTTP on this computer.</summary>
        public static bool TryOrigin(string text, out string origin)
        {
            origin = "";
            text = text.Trim();
            if (text.Length == 0) return true;
            if (!text.Contains("://")) text = "https://" + text;
            if (!Uri.TryCreate(text, UriKind.Absolute, out var url)) return false;
            var local = url.Scheme == "http" && (url.Host == "localhost" || url.Host == "127.0.0.1");
            if ((url.Scheme != "https" && !local) || url.UserInfo.Length > 0) return false;
            origin = url.Scheme + "://" + url.IdnHost + (url.IsDefaultPort ? "" : ":" + url.Port);
            return true;
        }

        public static bool StartsWithWindows
        {
            get { using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) return key?.GetValue(RunValue) != null; }
            set
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) key.SetValue(RunValue, "\"" + System.Windows.Forms.Application.ExecutablePath + "\" --background");
                    else key.DeleteValue(RunValue, false);
                }
            }
        }
    }

    static class Log
    {
        public static string FilePath => Path.Combine(Settings.Folder, "bridge.log");

        // Never pass tokens, pairing codes or document contents.
        public static void Write(string message)
        {
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 1000000)
                {
                    File.Delete(FilePath + ".1");
                    File.Move(FilePath, FilePath + ".1");
                }
                File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + message + Environment.NewLine);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
