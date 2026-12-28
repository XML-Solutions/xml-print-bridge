using System;
using System.Drawing;
using System.Drawing.Printing;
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
        readonly Timer clock = new Timer { Interval = 2000 };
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
            ClientSize = new Size(600, 500);
            MinimumSize = new Size(560, 460);
            MaximizeBox = false;
            status.Font = new Font(Font, FontStyle.Bold);
            jobs.Columns.Add("Hora", 130);
            jobs.Columns.Add("Origen", 200);
            jobs.Columns.Add("Copias", 60);
            jobs.Columns.Add("Estado", 150);

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 3 };
            grid.ColumnStyles.Add(new ColumnStyle());
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle());
            Row(grid, status, 3);
            Row(grid, Caption("Impresora"), 1, printers, rotate);
            Row(grid, Caption("Dirección web"), 1, origin, save);
            var actions = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 6, 0, 12) };
            actions.Controls.AddRange(new Control[] { test, other });
            Row(grid, new Label { AutoSize = true }, 1, actions);
            grid.SetColumnSpan(actions, 2);
            Row(grid, Caption("Código"), 1, codeText, code);
            Row(grid, Caption("Últimos trabajos"), 3);
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.Controls.Add(jobs, 0, grid.RowCount++);
            grid.SetColumnSpan(jobs, 3);
            var log = Action("Ver registro");
            Row(grid, startup, 2, log);
            Controls.Add(grid);

            AcceptButton = save;
            save.Click += async (s, e) => await Apply();
            test.Click += (s, e) => Test?.Invoke();
            other.Click += async (s, e) => await PrintOther();
            code.Click += (s, e) => bridge.RequestCode();
            log.Click += (s, e) => TrayApp.OpenLog();
            startup.Click += (s, e) => Settings.StartsWithWindows = startup.Checked;
            bridge.Changed += Sync;
            bridge.CodeIssued += value => { codeText.Text = value; codeEnds = DateTime.Now.AddSeconds(120); };
            clock.Tick += async (s, e) => await Poll();
            VisibleChanged += (s, e) => clock.Enabled = Visible;
            Sync();
        }

        static Button Action(string text) => new Button { Text = text, AutoSize = true, Padding = new Padding(6, 1, 6, 1) };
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
                case BridgeState.Running: return "Activo: " + settings.Destination;
                case BridgeState.Starting: return "Iniciando";
                case BridgeState.Failed: return bridge.Problem;
                default: return "En pausa";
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
            saving = true;
            Sync();
            try
            {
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

        async Task Poll()
        {
            if (codeText.Text.Length > 0 && DateTime.Now >= codeEnds) codeText.Text = "";
            if (!Visible || polling || bridge.State != BridgeState.Running) return;
            polling = true;
            try
            {
                var rows = await bridge.Jobs();
                if (IsDisposed) return;
                jobs.BeginUpdate();
                jobs.Items.Clear();
                foreach (var row in rows)
                    jobs.Items.Add(new ListViewItem(new[] { row.Time.ToString("dd/MM/yyyy HH:mm"),
                        row.Owner == "local" ? "Este equipo" : row.Owner, row.Copies.ToString(), StatusText(row.Status) }));
                jobs.EndUpdate();
            }
            catch (System.Net.WebException error) { Log.Write("No se leyeron los trabajos: " + error.Message); }
            finally { polling = false; }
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
