using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace XmlPrintBridge
{
    enum BridgeState { Stopped, Starting, Running, Failed }

    sealed class JobRow
    {
        public DateTime Time;
        public string Owner, Status;
        public int Copies;
    }

    /// <summary>Runs the bundled Node bridge and talks to it. Every event is raised on the UI thread.</summary>
    sealed class Bridge
    {
        const int Port = 17892;
        const int MaxPdf = 2 * 1024 * 1024;
        readonly SynchronizationContext ui;
        readonly System.Windows.Forms.Timer retry = new System.Windows.Forms.Timer();
        Process process;
        string token;
        string problemCode;
        int failures;
        Settings settings;

        public event Action Changed;
        public event Action<string> CodeIssued;
        public BridgeState State { get; private set; }
        public string Problem { get; private set; } = "";

        public Bridge(SynchronizationContext context)
        {
            ui = context;
            retry.Tick += (s, e) => { retry.Stop(); Launch(); };
        }

        public void Start(Settings value)
        {
            settings = value;
            failures = 0;
            Launch();
        }

        void Launch()
        {
            if (process != null) return;
            problemCode = null;
            var root = Path.GetDirectoryName(Application.ExecutablePath);
            var random = new byte[32];
            using (var source = RandomNumberGenerator.Create()) source.GetBytes(random);
            token = Convert.ToBase64String(random).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var start = new ProcessStartInfo(Path.Combine(root, "node", "node.exe"),
                "\"" + Path.Combine(root, "bridge", "src", "main.mjs") + "\" --managed")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            var env = start.EnvironmentVariables;
            foreach (var name in new List<string>(Keys(env)))
                if (name.StartsWith("XML_PRINT_", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("NODE_", StringComparison.OrdinalIgnoreCase)) env.Remove(name);
            env["XML_PRINT_MODE"] = settings.CaptureOnly ? "capture" : "windows";
            env["XML_PRINT_PORT"] = Port.ToString();
            env["XML_PRINT_TOKEN"] = token;
            env["XML_PRINT_STATE_DIR"] = Settings.StateFolder;
            env["XML_PRINT_CAPTURE_DIR"] = Settings.CaptureFolder;
            env["XML_PRINT_SUMATRA"] = Path.Combine(root, "sumatra", "SumatraPDF.exe");
            env["XML_PRINT_PRINTER"] = settings.Printer;
            if (settings.Rotate) env["XML_PRINT_ROTATE"] = "1";
            if (settings.Origin.Length > 0) env["XML_PRINT_ORIGIN"] = settings.Origin;

            var child = new Process { StartInfo = start, EnableRaisingEvents = true };
            child.OutputDataReceived += (s, e) => { if (e.Data != null) ui.Post(_ => Receive(child, e.Data), null); };
            child.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log.Write("bridge: " + e.Data); };
            child.Exited += (s, e) => ui.Post(_ => Exited(child), null);
            process = child;
            Set(BridgeState.Starting, "");
            try
            {
                child.Start();
                child.StandardInput.AutoFlush = true;
                child.BeginOutputReadLine();
                child.BeginErrorReadLine();
            }
            catch (Exception error)
            {
                process = null;
                Log.Write("No arrancó: " + error.Message);
                Set(BridgeState.Failed, "No se pudo iniciar el servicio. Vuelve a instalar el programa.");
            }
        }

        static IEnumerable<string> Keys(System.Collections.Specialized.StringDictionary env)
        {
            foreach (string key in env.Keys) yield return key;
        }

        void Receive(Process sender, string line)
        {
            if (sender != process) return;
            Dictionary<string, object> message;
            try { message = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(line); }
            catch (ArgumentException) { return; }
            if (message == null || !message.TryGetValue("event", out var name)) return;
            if ((string)name == "ready")
            {
                Log.Write("Activo. Destino: " + settings.Destination);
                Set(BridgeState.Running, "");
            }
            else if ((string)name == "code") CodeIssued?.Invoke((string)message["code"]);
            else if ((string)name == "error")
            {
                problemCode = Convert.ToString(message["code"]);
                Log.Write("Error " + problemCode + ": " + message["message"]);
            }
        }

        void Exited(Process sender)
        {
            if (sender != process) return;
            process = null;
            if (problemCode == "EADDRINUSE")
                Set(BridgeState.Failed, "Otro programa usa el puerto " + Port + ". Ciérralo y pulsa Guardar.");
            else if (problemCode == "destination_pending")
                Set(BridgeState.Failed, "Quedan trabajos pendientes en el destino anterior. Vuelve a elegirlo para terminarlos.");
            else if (++failures <= 5)
            {
                Set(BridgeState.Starting, "");
                retry.Interval = 2000 * failures;
                retry.Start();
            }
            else Set(BridgeState.Failed, "El servicio se detuvo varias veces. Revisa el registro.");
        }

        void Set(BridgeState state, string problem)
        {
            State = state;
            Problem = problem;
            Changed?.Invoke();
        }

        public void RequestCode() => Send("pair");

        void Send(string command)
        {
            try { process?.StandardInput.WriteLine(command); }
            catch (IOException) { }
            catch (InvalidOperationException) { }
        }

        /// <summary>Lets the label in progress finish. Queued jobs stay on disk for the next start.</summary>
        public async Task Stop()
        {
            retry.Stop();
            var child = process;
            if (child != null)
            {
                Send("quit");
                process = null;
                await Task.Run(() =>
                {
                    if (child.WaitForExit(35000)) return;
                    Log.Write("El servicio no respondió y se cerró.");
                    try { child.Kill(); child.WaitForExit(5000); } catch (InvalidOperationException) { }
                });
                child.Dispose();
            }
            Set(BridgeState.Stopped, "");
        }

        public Task<string> Print(string path) => Task.Run(() =>
        {
            var pdf = File.ReadAllBytes(path);
            if (pdf.Length > MaxPdf) throw new InvalidOperationException("El PDF supera los 2 MB.");
            var request = Request("POST", "/v1/jobs");
            request.ContentType = "application/pdf";
            request.ContentLength = pdf.Length;
            request.Headers["Idempotency-Key"] = Guid.NewGuid().ToString();
            request.Timeout = 45000;
            using (var body = request.GetRequestStream()) body.Write(pdf, 0, pdf.Length);
            return (string)Read(request)["status"];
        });

        public Task<List<JobRow>> Jobs() => Task.Run(() =>
        {
            var rows = new List<JobRow>();
            foreach (Dictionary<string, object> job in (System.Collections.IEnumerable)Read(Request("GET", "/v1/jobs"))["jobs"])
                rows.Add(new JobRow
                {
                    Time = DateTimeOffset.FromUnixTimeMilliseconds(Convert.ToInt64(job["created"])).LocalDateTime,
                    Owner = (string)job["owner"], Status = (string)job["status"], Copies = Convert.ToInt32(job["copies"])
                });
            return rows;
        });

        HttpWebRequest Request(string method, string path)
        {
            var request = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + Port + path);
            request.Method = method;
            request.Proxy = null;
            request.Timeout = 5000;
            request.ServicePoint.Expect100Continue = false;
            request.Headers["Authorization"] = "Bearer " + token;
            return request;
        }

        static Dictionary<string, object> Read(HttpWebRequest request)
        {
            using (var response = request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream()))
                return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
        }
    }
}
