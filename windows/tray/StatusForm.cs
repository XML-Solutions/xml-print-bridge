using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace XmlPrintBridge
{
    sealed class StatusForm : Form
    {
        const string CaptureChoice = "Guardar PDF sin imprimir (prueba)";
        readonly Settings settings;
        readonly Bridge bridge;
        readonly Label status = new Label { AutoSize = true, Margin = new Padding(3, 3, 3, 12) };
        readonly ComboBox printers = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        readonly TextBox origin = new TextBox { Dock = DockStyle.Fill };
        readonly Button save = Action("Guardar");
        readonly Button test = Action("Imprimir etiqueta de prueba");
        readonly Button other = Action("Imprimir un PDF...");
        readonly Button code = Action("Mostrar código");
        readonly TextBox codeText = new TextBox { ReadOnly = true, Dock = DockStyle.Fill, Font = new Font("Consolas", 12f) };
        readonly ListView jobs = new ListView { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, HeaderStyle = ColumnHeaderStyle.Nonclickable };
        readonly CheckBox rotate = new CheckBox { Text = "Girar 90°", AutoSize = true, Anchor = AnchorStyles.Left };
        readonly CheckBox startup = new CheckBox { Text = "Iniciar con Windows", AutoSize = true };
        readonly Button hold = Action("Pausar impresión");
        readonly Button cancel = Action("Cancelar trabajo");
        readonly Button purge = Action("Vaciar cola");
        readonly Label queue = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 10, 3, 6) };
        readonly PreviewPane preview = new PreviewPane { Dock = DockStyle.Fill };
        readonly Label previewText = new Label { AutoSize = true, Margin = new Padding(3, 6, 3, 0) };
        readonly Timer clock = new Timer { Interval = 1000 };
        List<JobRow> rows = new List<JobRow>();
        string listed = "", shown, wanted;
        bool filling, pollFailed;
        DateTime codeEnds;
        bool shutting, polling, printing, saving;

        public event Action Test;

        public StatusForm(Settings settings, Bridge bridge, Icon icon)
        {
            this.settings = settings;
            this.bridge = bridge;
            Text = "XML Print Bridge";
            Icon = icon;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(980, 600);
            MinimumSize = new Size(900, 520);
            status.Font = new Font(Font, FontStyle.Bold);
            jobs.Columns.Add("Hora", 160);
            jobs.Columns.Add("Origen", 380);
            jobs.Columns.Add("Copias", 80);
            jobs.Columns.Add("Estado", 220);

            jobs.MultiSelect = false;
            jobs.HideSelection = false;

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Margin = Padding.Empty };
            grid.ColumnStyles.Add(new ColumnStyle());
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle());
            Row(grid, status, 3);
            Row(grid, Caption("Impresora"), 1, printers, rotate);
            Row(grid, Caption("Dirección web"), 1, origin, save);
            Row(grid, Caption("Código"), 1, codeText, code);
            var actions = Bar(test, other);
            Row(grid, new Label { AutoSize = true }, 1, actions);
            grid.SetColumnSpan(actions, 2);
            var log = Action("Ver registro");
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.RowCount++;

            var side = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = new Padding(12, 0, 0, 0) };
            side.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            side.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            side.Controls.Add(preview, 0, side.RowCount++ - 1);
            side.RowStyles.Add(new RowStyle());
            side.Controls.Add(previewText, 0, 1);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle());
            bottom.Controls.Add(startup, 0, 0);
            bottom.Controls.Add(log, 1, 0);

            var page = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 4 };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 14 * Font.Height));
            page.RowStyles.Add(new RowStyle());
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.RowStyles.Add(new RowStyle());
            page.Controls.Add(grid, 0, 0);
            page.Controls.Add(side, 1, 0);
            var tools = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            tools.ColumnStyles.Add(new ColumnStyle());
            tools.Controls.Add(queue, 0, 0);
            tools.Controls.Add(Bar(hold, cancel, purge), 1, 0);
            page.Controls.Add(tools, 0, 1);
            page.SetColumnSpan(tools, 2);
            page.Controls.Add(jobs, 0, 2);
            page.SetColumnSpan(jobs, 2);
            page.Controls.Add(bottom, 0, 3);
            page.SetColumnSpan(bottom, 2);
            Controls.Add(page);

            AcceptButton = save;
            save.Click += async (s, e) => await Apply();
            test.Click += (s, e) => Test?.Invoke();
            other.Click += async (s, e) => await PrintOther();
            code.Click += (s, e) => bridge.RequestCode();
            log.Click += (s, e) => TrayApp.OpenLog();
            hold.Click += (s, e) => ToggleHold();
            cancel.Click += async (s, e) => await CancelSelected();
            purge.Click += async (s, e) => await PurgeAll();
            jobs.SelectedIndexChanged += async (s, e) => { if (!filling) { Sync(); await ShowPreview(); } };
            rotate.CheckedChanged += (s, e) => Turn();
            printers.SelectedIndexChanged += (s, e) => Turn();
            startup.Click += (s, e) => Settings.StartsWithWindows = startup.Checked;
            bridge.Changed += Sync;
            bridge.CodeIssued += value => { codeText.Text = value; codeEnds = DateTime.Now.AddSeconds(120); };
            clock.Tick += async (s, e) => await Poll();
            VisibleChanged += async (s, e) => { clock.Enabled = Visible; if (Visible) { await Poll(); await ShowPreview(); } };
            Sync();
        }

        static Button Action(string text) => new Button { Text = text, AutoSize = true, Padding = new Padding(6, 1, 6, 1) };
        static FlowLayoutPanel Bar(params Control[] items)
        {
            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 4) };
            bar.Controls.AddRange(items);
            return bar;
        }
        static Label Caption(string text) => new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 12, 6) };

        static void Row(TableLayoutPanel grid, Control first, int span, params Control[] rest)
        {
            var row = grid.RowCount++;
            grid.RowStyles.Add(new RowStyle());
            grid.Controls.Add(first, 0, row);
            grid.SetColumnSpan(first, span);
            for (var i = 0; i < rest.Length; i++) grid.Controls.Add(rest[i], span + i, row);
        }

        public static string Describe(Bridge bridge, Settings settings)
        {
            if (!settings.Ready) return "Elige una impresora y pulsa Guardar";
            switch (bridge.State)
            {
                case BridgeState.Running: return (settings.Held ? "En pausa: " : "Activo: ") + settings.Destination;
                case BridgeState.Starting: return "Iniciando";
                case BridgeState.Failed: return bridge.Problem;
                default: return "Detenido";
            }
        }

        void Sync()
        {
            var active = bridge.State == BridgeState.Running;
            status.Text = Describe(bridge, settings);
            status.ForeColor = bridge.State == BridgeState.Failed ? Color.FromArgb(185, 28, 28) : SystemColors.ControlText;
            test.Enabled = other.Enabled = active && !printing;
            code.Enabled = active && settings.Origin.Length > 0;
            save.Enabled = !saving;
            hold.Enabled = active;
            hold.Text = settings.Held ? "Reanudar impresión" : "Pausar impresión";
            cancel.Enabled = active && Selected?.Queued == true;
            purge.Enabled = active;
            if (!active) codeText.Text = "";
        }

        public void Reveal()
        {
            if (shutting) return;
            if (!Visible)
            {
                printers.Items.Clear();
                try { foreach (string name in PrinterSettings.InstalledPrinters) printers.Items.Add(name); }
                catch (Exception error) { Log.Write("No se pudo leer la lista de impresoras: " + error.Message); }
                if (settings.Printer.Length > 0 && !printers.Items.Contains(settings.Printer)) printers.Items.Add(settings.Printer);
                printers.Items.Add(CaptureChoice);
                printers.SelectedItem = settings.CaptureOnly ? CaptureChoice : settings.Printer;
                jobs.SelectedItems.Clear();
                rotate.Checked = settings.Rotate;
                origin.Text = settings.Origin;
                startup.Checked = Settings.StartsWithWindows;
            }
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        async Task Apply()
        {
            var choice = printers.SelectedItem as string;
            if (string.IsNullOrEmpty(choice)) { Warn("Elige una impresora."); return; }
            if (!Settings.TryOrigin(origin.Text, out var address))
            {
                Warn("Escribe solo la dirección del sitio, por ejemplo https://app.example.org");
                return;
            }
            var target = choice == CaptureChoice ? "" : choice;
            var moving = settings.Ready && (settings.CaptureOnly != (choice == CaptureChoice) || settings.Printer != target);
            var pending = rows.Count(row => row.Queued);
            if (moving && pending > 0 && bridge.State == BridgeState.Running &&
                !Ask("Hay " + Labels(pending) + " en cola para " + settings.Destination + ". Para cambiar de destino hay que cancelarlas.")) return;
            saving = true;
            Sync();
            try
            {
                if (moving && bridge.State == BridgeState.Running) await bridge.Purge();
                // Stop before changing the destination so a label in progress ends where it started.
                await bridge.Stop();
                settings.CaptureOnly = choice == CaptureChoice;
                settings.Printer = settings.CaptureOnly ? "" : choice;
                settings.Rotate = rotate.Checked;
                settings.Origin = origin.Text = address;
                settings.Save();
                if (!shutting) bridge.Start(settings);
            }
            catch (Exception error)
            {
                Log.Write("No se guardó la configuración: " + error.Message);
                Warn("No se pudo guardar la configuración. Revisa el registro.");
            }
            finally { saving = false; Sync(); }
        }

        async Task PrintOther()
        {
            using (var dialog = new OpenFileDialog { Filter = "PDF (*.pdf)|*.pdf", Title = "Imprimir un PDF" })
                if (dialog.ShowDialog(this) == DialogResult.OK) await Print(dialog.FileName);
        }

        public async Task Print(string file)
        {
            if (printing) return;
            printing = true;
            Sync();
            try
            {
                jobs.SelectedItems.Clear();
                await bridge.Print(file);
                await Poll();
            }
            catch (Exception error)
            {
                Log.Write("Impresión sin confirmar: " + error.Message);
                Reveal();
                Warn(error is InvalidOperationException && !(error is System.Net.WebException) ? error.Message
                    : "No se confirmó la impresión. Revisa la impresora y la cola de Windows antes de repetir.");
            }
            finally { printing = false; Sync(); }
        }

        JobRow Selected => jobs.SelectedItems.Count == 0 ? null : (JobRow)jobs.SelectedItems[0].Tag;
        static string Labels(int count) => count == 1 ? "1 trabajo" : count + " trabajos";
        bool Ask(string text) => MessageBox.Show(this, text + "\n\n¿Continuar?", Text, MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

        public void ToggleHold()
        {
            settings.Held = !settings.Held;
            try { settings.Save(); }
            catch (Exception error) { Log.Write("No se guardó la pausa: " + error.Message); }
            bridge.Hold(settings.Held);
        }

        async Task CancelSelected()
        {
            var job = Selected;
            if (job == null) return;
            try
            {
                if (!await bridge.Cancel(job.Id)) Warn("Ese trabajo ya salió de la cola.");
                await Poll();
            }
            catch (Exception error) { Fail("No se canceló el trabajo", error); }
        }

        async Task PurgeAll()
        {
            var printer = settings.Printer;
            var sent = 0;
            try { sent = await Task.Run(() => WindowsQueue.Count(printer, out _)); }
            catch (Exception error) { Log.Write("No se leyó la cola de Windows: " + error.Message); }
            var pending = rows.Count(row => row.Queued);
            if (pending + sent == 0) { Warn("La cola ya está vacía."); return; }
            if (!Ask("Se cancelarán " + Labels(pending) + " en espera" + (sent > 0 ? " y " + Labels(sent) + " en la cola de Windows" : "") + ". " +
                "Los documentos de otros programas no se tocan.")) return;
            try
            {
                var cancelled = await bridge.Purge();
                var removed = await Task.Run(() => WindowsQueue.Purge(printer));
                Log.Write("Cola vaciada: " + cancelled + " en espera, " + removed + " en Windows.");
                await Poll();
                if (removed < sent) Warn("Windows no eliminó todos los trabajos. Apaga y enciende la impresora y revisa su cola.");
            }
            catch (Exception error) { Fail("No se vació la cola", error); }
        }

        void Fail(string text, Exception error)
        {
            Log.Write(text + ": " + error.Message);
            Warn(text + ". Revisa el registro.");
        }

        async Task Poll()
        {
            if (codeText.Text.Length > 0 && DateTime.Now >= codeEnds) codeText.Text = "";
            if (!Visible || polling || bridge.State != BridgeState.Running) return;
            polling = true;
            try
            {
                var printer = settings.Printer;
                var problem = "";
                var sent = await Task.Run(() => WindowsQueue.Count(printer, out problem));
                var latest = await bridge.Jobs();
                if (IsDisposed) return;
                rows = latest;
                queue.Text = "En espera: " + rows.Count(row => row.Queued) + (sent > 0 ? ". En la cola de Windows: " + sent : "") +
                    (problem.Length > 0 ? " (" + problem + ")" : "");
                pollFailed = false;
                Fill();
                Sync();
                await ShowPreview();
            }
            catch (Exception error)
            {
                if (!pollFailed) Log.Write("No se leyeron los trabajos: " + error.Message);
                pollFailed = true;
            }
            finally { polling = false; }
        }

        void Fill()
        {
            var state = string.Join("|", rows.Select(row => row.Id + row.Status));
            if (state == listed) return;
            listed = state;
            var selected = Selected?.Id;
            filling = true;
            jobs.BeginUpdate();
            jobs.Items.Clear();
            foreach (var row in rows)
                jobs.Items.Add(new ListViewItem(new[] { row.Time.ToString("dd/MM/yyyy HH:mm:ss"),
                    row.Owner == "local" ? "Este equipo" : row.Owner, row.Copies.ToString(), StatusText(row.Status) })
                { Tag = row, Selected = row.Id == selected });
            jobs.EndUpdate();
            filling = false;
        }

        /// <summary>Follows the newest job until the user selects one. Without documents it shows the test label.</summary>
        async Task ShowPreview()
        {
            var job = Selected ?? rows.FirstOrDefault();
            var chosen = Selected != null;
            var key = (chosen ? "+" : "") + job?.Id;
            if (key == wanted) return;
            wanted = key;
            try
            {
                var pdf = job == null || bridge.State != BridgeState.Running ? null : await bridge.Document(job.Id);
                var name = chosen ? "Trabajo seleccionado" : "Último trabajo";
                if (pdf == null && chosen)
                {
                    if (key == wanted) { preview.Show(null); shown = null; previewText.Text = "El PDF de ese trabajo ya no está guardado."; }
                    return;
                }
                if (pdf == null)
                {
                    name = "Etiqueta de prueba";
                    pdf = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "etiqueta-prueba.pdf"));
                }
                var label = await LabelImage.Render(pdf);
                if (key != wanted || IsDisposed) { label.Image.Dispose(); return; }
                preview.Show(label);
                shown = name + ": " + label.Width.ToString("0.#") + " × " + label.Height.ToString("0.#") + " mm" +
                    (label.Pages > 1 ? ". Página 1 de " + label.Pages : "");
                Turn();
            }
            catch (Exception error)
            {
                Log.Write("Sin vista previa: " + error.Message);
                if (key == wanted && !IsDisposed) { preview.Show(null); shown = null; previewText.Text = "No se pudo mostrar este PDF."; }
            }
        }

        void Turn()
        {
            preview.Turned = rotate.Checked;
            if (shown != null) previewText.Text = shown + (rotate.Checked ? ". Girada 90°" : "");
        }

        static string StatusText(string value)
        {
            switch (value)
            {
                case "queued": return "En cola";
                case "submitting": return "Enviando";
                case "spooled": return "Enviado a Windows";
                case "captured": return "PDF guardado";
                case "cancelled": return "Cancelado";
                default: return "Sin confirmar";
            }
        }

        void Warn(string text) => MessageBox.Show(this, text, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);

        public void Shut()
        {
            shutting = true;
            clock.Stop();
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!shutting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
            base.OnFormClosing(e);
        }
    }
}
