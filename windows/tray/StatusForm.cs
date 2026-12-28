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
        static readonly string CaptureChoice = Language.T("Save PDF without printing (test)", "Guardar PDF sin imprimir (prueba)");
        readonly Settings settings;
        readonly Bridge bridge;
        // Shown in the footer once it has an address.
        const string Coffee = "";
        readonly Label status = Caption("", Theme.Strong, Theme.Snow);
        readonly Picker printers = new Picker();
        readonly Field origin = new Field();
        readonly Field codeText = new Field(true);
        readonly FlatButton save = new FlatButton(Language.T("Save", "Guardar"));
        readonly FlatButton test = new FlatButton(Language.T("Print test label", "Imprimir etiqueta de prueba"), true);
        readonly FlatButton other = new FlatButton(Language.T("Print a PDF", "Imprimir un PDF"));
        readonly FlatButton code = new FlatButton(Language.T("Show code", "Mostrar código"));
        readonly FlatButton hold = new FlatButton(Language.T("Pause printing", "Pausar impresión"));
        readonly FlatButton cancel = new FlatButton(Language.T("Cancel job", "Cancelar trabajo"));
        readonly FlatButton purge = new FlatButton(Language.T("Clear queue", "Vaciar cola"));
        readonly JobList jobs = new JobList();
        readonly Toggle rotate = new Toggle(Language.T("Turn 90°", "Girar 90°"));
        readonly Toggle startup = new Toggle(Language.T("Start with Windows", "Iniciar con Windows"));
        readonly Label remembered = Caption("", Theme.Text, Theme.Muted);
        readonly LinkLabel forget;
        readonly Label queue = Caption("", Theme.Text, Theme.Slate);
        readonly Label empty = Caption(Language.T("No jobs yet.", "Aún no hay trabajos."), Theme.Text, Theme.Muted);
        readonly Label paperText = Caption("", Theme.Text, Theme.Muted);
        readonly PreviewPane preview = new PreviewPane { Dock = DockStyle.Fill };
        readonly Label previewText = Caption("", Theme.Text, Theme.Slate);
        LabelImage current;
        Paper paper;
        readonly Timer clock = new Timer { Interval = 1000 };
        List<JobRow> rows = new List<JobRow>();
        string listed = "", shown, wanted;
        bool filling, pollFailed;
        DateTime codeEnds;
        bool shutting, polling, printing, saving;

        public event Action Test;
        public event Action Switch;

        public StatusForm(Settings settings, Bridge bridge, Icon icon)
        {
            this.settings = settings;
            this.bridge = bridge;
            Text = "XML Print Bridge";
            Icon = icon;
            BackColor = Theme.Base;
            ForeColor = Theme.Snow;
            Font = Theme.Text;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1040, 700);
            jobs.Columns.Add(Language.T("Time", "Hora"));
            jobs.Columns.Add(Language.T("Source", "Origen"));
            jobs.Columns.Add(Language.T("Copies", "Copias"));
            jobs.Columns.Add(Language.T("Status", "Estado"));
            jobs.Resize += (s, e) => jobs.Fit(180, 0, 70, 170);
            codeText.Input.ReadOnly = true;

            forget = Link(Language.T("Forget", "Olvidar"), ForgetBrowsers, Theme.Slate);

            var label = new Section(1);
            Row(label, Heading(Language.T("Preview", "Vista previa")));
            label.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            label.Controls.Add(preview, 0, label.RowCount++);
            previewText.Margin = new Padding(0, 8, 0, 10);
            Row(label, previewText);
            Row(label, Bar(test, other));

            var setup = new Section(2);
            Wide(setup, Heading(Language.T("Printer", "Impresora")));
            Row(setup, printers, rotate);
            paperText.Margin = new Padding(0, 8, 0, 18);
            paperText.MaximumSize = new Size(400, 0);
            Wide(setup, paperText);
            Wide(setup, Heading(Language.T("Web connection", "Conexión con la web")));
            Wide(setup, Caption(Language.T("Address", "Dirección"), Theme.Text, Theme.Muted));
            Row(setup, origin, save);
            var caption = Caption(Language.T("Pairing code", "Código de emparejamiento"), Theme.Text, Theme.Muted);
            caption.Margin = new Padding(0, 12, 0, 4);
            Wide(setup, caption);
            Row(setup, codeText, code);
            remembered.Margin = new Padding(0, 10, 12, 0);
            forget.Margin = new Padding(0, 10, 0, 0);
            var browsers = Bar(remembered, forget);
            Wide(setup, browsers);
            setup.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            setup.RowCount++;

            var list = new Section(2, true) { Padding = new Padding(0, 18, 0, 0) };
            var title = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, BackColor = Theme.Base, Anchor = AnchorStyles.Left };
            var name = Heading(Language.T("Queue", "Cola"));
            name.Margin = new Padding(0, 0, 14, 0);
            queue.Margin = new Padding(0, 3, 0, 0);
            title.Controls.AddRange(new Control[] { name, queue });
            Row(list, title, Bar(hold, cancel, purge));
            list.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Base, Margin = new Padding(0, 10, 0, 0) };
            empty.Location = new Point(6, 36);
            body.Controls.Add(empty);
            body.Controls.Add(jobs);
            list.Controls.Add(body, 0, list.RowCount++);
            list.SetColumnSpan(body, 2);

            var page = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(28, 4, 28, 8), ColumnCount = 2, BackColor = Theme.Base };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 340));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            page.Controls.Add(Brand(), 0, 0);
            status.AutoSize = false;
            status.Dock = DockStyle.Fill;
            status.TextAlign = ContentAlignment.MiddleRight;
            status.Margin = Padding.Empty;
            page.Controls.Add(status, 1, 0);
            label.Margin = new Padding(0, 0, 24, 20);
            setup.Margin = new Padding(24, 0, 0, 20);
            list.Margin = Padding.Empty;
            page.Controls.Add(label, 0, 1);
            page.Controls.Add(setup, 1, 1);
            page.Controls.Add(list, 0, 2);
            page.SetColumnSpan(list, 2);
            startup.Margin = Padding.Empty;
            page.Controls.Add(startup, 0, 3);
            var links = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
            if (Coffee.Length > 0) links.Controls.Add(Link(Language.T("Buy me a coffee", "Invítame un café"), () => Open(Coffee), Theme.Emerald));
            links.Controls.Add(Link(Language.T("View log", "Ver registro"), TrayApp.OpenLog, Theme.Slate));
            links.Controls.Add(Link(Language.Spanish ? "English" : "Español", () => Switch?.Invoke(), Theme.Slate));
            links.Controls.Add(Link("xmls.app", () => Open("https://xmls.app"), Theme.Slate));
            var version = Caption("v" + Application.ProductVersion.Split('+')[0], Theme.Mono, Theme.Muted);
            version.Margin = new Padding(12, 1, 0, 0);
            links.Controls.Add(version);
            page.Controls.Add(links, 1, 3);
            Controls.Add(page);

            // Everything above is in 96 dpi units. Fonts are in points and scale on their own.
            var factor = DeviceDpi / 96f;
            if (factor > 1) Scale(new SizeF(factor, factor));
            var area = Screen.FromPoint(Cursor.Position).WorkingArea.Size;
            var least = SizeFromClientSize(new Size(Theme.Px(this, 940), Theme.Px(this, 600)));
            MinimumSize = new Size(Math.Min(least.Width, area.Width), Math.Min(least.Height, area.Height));
            Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));

            AcceptButton = save;
            save.Click += async (s, e) => await Apply();
            test.Click += (s, e) => Test?.Invoke();
            other.Click += async (s, e) => await PrintOther();
            code.Click += (s, e) => bridge.RequestCode();
            hold.Click += (s, e) => ToggleHold();
            cancel.Click += async (s, e) => await CancelSelected();
            purge.Click += async (s, e) => await PurgeAll();
            jobs.SelectedIndexChanged += async (s, e) => { if (!filling) { Sync(); await ShowPreview(); } };
            rotate.CheckedChanged += (s, e) => Turn();
            printers.SelectedIndexChanged += (s, e) => ReadPaper();
            startup.Click += (s, e) => Settings.StartsWithWindows = startup.Checked;
            bridge.Changed += Sync;
            bridge.CodeIssued += value => { codeText.Input.Text = value; codeEnds = DateTime.Now.AddSeconds(120); };
            clock.Tick += async (s, e) => await Poll();
            VisibleChanged += async (s, e) => { clock.Enabled = Visible; if (Visible) { await Poll(); await ShowPreview(); } };
            Sync();
        }

        static Label Caption(string text, Font font, Color color) =>
            new Label { Text = text, Font = font, ForeColor = color, AutoSize = true, Margin = new Padding(0, 0, 0, 4), UseMnemonic = false };
        static Label Heading(string text)
        {
            var label = Caption(text, Theme.Title, Theme.Snow);
            label.Margin = new Padding(0, 0, 0, 10);
            return label;
        }

        static LinkLabel Link(string text, Action action, Color color)
        {
            var link = new LinkLabel
            {
                Text = text, AutoSize = true, Font = Theme.Text, LinkColor = color, ActiveLinkColor = Theme.Emerald,
                LinkBehavior = LinkBehavior.HoverUnderline, Margin = new Padding(12, 0, 0, 0)
            };
            link.LinkClicked += (s, e) => action();
            return link;
        }

        static void Open(string address)
        {
            try { System.Diagnostics.Process.Start(address)?.Dispose(); }
            catch (Exception error) { Log.Write("The browser did not open: " + error.Message); }
        }

        static Control Brand()
        {
            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Left, Margin = Padding.Empty };
            using (var stream = typeof(StatusForm).Assembly.GetManifestResourceStream("logo.png"))
            using (var image = Image.FromStream(stream))
                bar.Controls.Add(new PictureBox { Image = new Bitmap(image), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(138, 26), Margin = new Padding(0, 0, 14, 0) });
            var name = Caption("Print Bridge", Theme.Title, Theme.Slate);
            name.Margin = new Padding(0, 2, 0, 0);
            bar.Controls.Add(name);
            return bar;
        }

        static FlowLayoutPanel Bar(params Control[] items)
        {
            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, BackColor = Theme.Base };
            if (items[items.Length - 1] is FlatButton last) last.Margin = Padding.Empty;
            bar.Controls.AddRange(items);
            return bar;
        }

        static void Row(TableLayoutPanel grid, params Control[] items)
        {
            grid.RowStyles.Add(new RowStyle());
            for (var i = 0; i < items.Length; i++) grid.Controls.Add(items[i], i, grid.RowCount);
            grid.RowCount++;
        }

        static void Wide(TableLayoutPanel grid, Control item)
        {
            Row(grid, item);
            grid.SetColumnSpan(item, 2);
        }

        public static string Describe(Bridge bridge, Settings settings)
        {
            if (!settings.Ready) return Language.T("Choose a printer and click Save", "Elige una impresora y pulsa Guardar");
            switch (bridge.State)
            {
                case BridgeState.Running: return (settings.Held ? Language.T("Paused: ", "En pausa: ") : Language.T("Ready: ", "Activo: ")) + settings.Destination;
                case BridgeState.Starting: return Language.T("Starting", "Iniciando");
                case BridgeState.Failed: return bridge.Problem;
                default: return Language.T("Stopped", "Detenido");
            }
        }

        void Sync()
        {
            var active = bridge.State == BridgeState.Running;
            status.Text = Describe(bridge, settings);
            status.ForeColor = bridge.State == BridgeState.Failed ? Theme.Danger : !settings.Ready || settings.Held ? Theme.Warning
                : active ? Theme.Emerald : Theme.Slate;
            test.Enabled = other.Enabled = active && !printing;
            code.Enabled = active && settings.Origin.Length > 0;
            remembered.Visible = active && settings.Origin.Length > 0;
            forget.Visible = remembered.Visible && bridge.Remembered > 0;
            remembered.Text = Language.T("Remembered browsers: ", "Navegadores recordados: ") + bridge.Remembered;
            save.Enabled = !saving;
            hold.Enabled = active;
            hold.Text = settings.Held ? Language.T("Resume printing", "Reanudar impresión") : Language.T("Pause printing", "Pausar impresión");
            cancel.Enabled = active && Selected?.Queued == true;
            purge.Enabled = active;
            if (!active) codeText.Input.Text = "";
        }

        public void Reveal()
        {
            if (shutting) return;
            if (!Visible)
            {
                printers.Items.Clear();
                try { foreach (string name in PrinterSettings.InstalledPrinters) printers.Items.Add(name); }
                catch (Exception error) { Log.Write("Could not list printers: " + error.Message); }
                if (settings.Printer.Length > 0 && !printers.Items.Contains(settings.Printer)) printers.Items.Add(settings.Printer);
                printers.Items.Add(CaptureChoice);
                printers.SelectedItem = settings.CaptureOnly ? CaptureChoice : settings.Printer;
                jobs.SelectedItems.Clear();
                rotate.Checked = settings.Rotate;
                origin.Input.Text = settings.Origin;
                startup.Checked = Settings.StartsWithWindows;
            }
            else ReadPaper();
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        async Task Apply()
        {
            var choice = printers.SelectedItem as string;
            if (string.IsNullOrEmpty(choice)) { Warn(Language.T("Choose a printer.", "Elige una impresora.")); return; }
            if (!Settings.TryOrigin(origin.Input.Text, out var address))
            {
                Warn(Language.T("Enter only the address of the site, for example https://app.example.org", "Escribe solo la dirección del sitio, por ejemplo https://app.example.org"));
                return;
            }
            var target = choice == CaptureChoice ? "" : choice;
            var moving = settings.Ready && (settings.CaptureOnly != (choice == CaptureChoice) || settings.Printer != target);
            var pending = rows.Count(row => row.Queued);
            if (moving && pending > 0 && bridge.State == BridgeState.Running &&
                !Ask(Language.T(Labels(pending) + " waiting for " + settings.Destination + ". Changing the printer cancels " + (pending == 1 ? "it." : "them."),
                    "Hay " + Labels(pending) + " en cola para " + settings.Destination + ". Para cambiar de destino hay que " + (pending == 1 ? "cancelarlo." : "cancelarlos.")), Language.T("Cancel and change", "Cancelar y cambiar"))) return;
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
                settings.Origin = origin.Input.Text = address;
                settings.Save();
                if (!shutting) bridge.Start(settings);
            }
            catch (Exception error)
            {
                Log.Write("Settings not saved: " + error.Message);
                Warn(Language.T("The settings could not be saved. Check the log.", "No se pudo guardar la configuración. Revisa el registro."));
            }
            finally { saving = false; Sync(); }
        }

        async Task PrintOther()
        {
            using (var dialog = new OpenFileDialog { Filter = "PDF (*.pdf)|*.pdf", Title = other.Text })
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
                Log.Write("Printing not confirmed: " + error.Message);
                Reveal();
                Warn(error is InvalidOperationException && !(error is System.Net.WebException) ? error.Message
                    : Language.T("Printing was not confirmed. Check the printer and the Windows queue before trying again.", "No se confirmó la impresión. Revisa la impresora y la cola de Windows antes de repetir."));
            }
            finally { printing = false; Sync(); }
        }

        JobRow Selected => jobs.SelectedItems.Count == 0 ? null : (JobRow)jobs.SelectedItems[0].Tag;
        static string Labels(int count) => count + (count == 1 ? Language.T(" job", " trabajo") : Language.T(" jobs", " trabajos"));
        bool Ask(string text, string action) => Prompt.Show(this, text, action);

        void ForgetBrowsers()
        {
            if (Ask(Language.T("These browsers will need a new code to print.", "Estos navegadores necesitarán un código nuevo para imprimir."),
                Language.T("Forget browsers", "Olvidar navegadores"))) bridge.ForgetBrowsers();
        }

        public void ToggleHold()
        {
            settings.Held = !settings.Held;
            try { settings.Save(); }
            catch (Exception error) { Log.Write("Pause not saved: " + error.Message); }
            bridge.Hold(settings.Held);
        }

        async Task CancelSelected()
        {
            var job = Selected;
            if (job == null) return;
            try
            {
                if (!await bridge.Cancel(job.Id)) Warn(Language.T("That job already left the queue.", "Ese trabajo ya salió de la cola."));
                await Poll();
            }
            catch (Exception error) { Fail(Language.T("The job was not cancelled", "No se canceló el trabajo"), error); }
        }

        async Task PurgeAll()
        {
            var printer = settings.Printer;
            var sent = 0;
            try { sent = await Task.Run(() => WindowsQueue.Count(printer, out _)); }
            catch (Exception error) { Log.Write("Windows queue not read: " + error.Message); }
            var pending = rows.Count(row => row.Queued);
            if (pending + sent == 0) { Warn(Language.T("The queue is already empty.", "La cola ya está vacía.")); return; }
            if (!Ask(Language.T(
                "Waiting: " + Labels(pending) + (sent > 0 ? ". In the Windows queue: " + Labels(sent) : "") + ". All will be cancelled. Documents from other programs stay.",
                Language.T("Waiting: ", "En espera: ") + Labels(pending) + (sent > 0 ? Language.T(". In the Windows queue: ", ". En la cola de Windows: ") + Labels(sent) : "") + ". Se cancelará todo. Los documentos de otros programas no se tocan."), Language.T("Clear queue", "Vaciar cola"))) return;
            try
            {
                var cancelled = await bridge.Purge();
                var removed = await Task.Run(() => WindowsQueue.Purge(printer));
                Log.Write("Queue cleared: " + cancelled + " waiting, " + removed + " in Windows.");
                await Poll();
                if (removed < sent) Warn(Language.T("Windows did not remove every job. Turn the printer off and on, and check its queue.", "Windows no eliminó todos los trabajos. Apaga y enciende la impresora y revisa su cola."));
            }
            catch (Exception error) { Fail(Language.T("The queue was not cleared", "No se vació la cola"), error); }
        }

        void Fail(string text, Exception error)
        {
            Log.Write(text + ": " + error.Message);
            Warn(text + Language.T(". Check the log.", ". Revisa el registro."));
        }

        async Task Poll()
        {
            if (codeText.Input.Text.Length > 0 && DateTime.Now >= codeEnds) codeText.Input.Text = "";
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
                queue.Text = Language.T("Waiting: ", "En espera: ") + rows.Count(row => row.Queued) + (sent > 0 ? Language.T(". In the Windows queue: ", ". En la cola de Windows: ") + sent : "") +
                    (problem.Length > 0 ? " (" + problem + ")" : "");
                pollFailed = false;
                Fill();
                Sync();
                await ShowPreview();
            }
            catch (Exception error)
            {
                if (!pollFailed) Log.Write("Jobs not read: " + error.Message);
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
                jobs.Items.Add(new ListViewItem(new[] { row.Time.ToString(Language.T("yyyy-MM-dd HH:mm:ss", "dd/MM/yyyy HH:mm:ss")),
                    row.Owner == "local" ? Language.T("This computer", "Este equipo") : row.Owner, row.Copies.ToString(), StatusText(row.Status) })
                { Tag = row, Selected = row.Id == selected });
            foreach (ListViewItem item in jobs.Items) item.SubItems[3].ForeColor = StatusColor(((JobRow)item.Tag).Status);
            empty.Visible = rows.Count == 0;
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
                var name = chosen ? Language.T("Selected job", "Trabajo seleccionado") : Language.T("Latest job", "Último trabajo");
                if (pdf == null && chosen)
                {
                    if (key == wanted) { preview.Show(null); current = null; shown = null; previewText.Text = Language.T("The PDF of that job is no longer stored.", "El PDF de ese trabajo ya no está guardado."); }
                    return;
                }
                if (pdf == null)
                {
                    name = Language.T("Test label", "Etiqueta de prueba");
                    pdf = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "etiqueta-prueba.pdf"));
                }
                var label = await LabelImage.Render(pdf);
                if (key != wanted || IsDisposed) { label.Image.Dispose(); return; }
                preview.Show(label);
                current = label;
                shown = name + ": " + Paper.Size(label.Width, label.Height) +
                    (label.Pages > 1 ? Language.T(". Page 1 of ", ". Página 1 de ") + label.Pages : "");
                Turn();
            }
            catch (Exception error)
            {
                Log.Write("No preview: " + error.Message);
                if (key == wanted && !IsDisposed) { preview.Show(null); current = null; shown = null; previewText.Text = Language.T("This PDF could not be shown.", "No se pudo mostrar este PDF."); }
            }
        }

        void ReadPaper()
        {
            paper = null;
            var choice = printers.SelectedItem as string;
            if (!string.IsNullOrEmpty(choice) && choice != CaptureChoice)
            {
                try { paper = Paper.Read(choice); }
                catch (Exception error) { Log.Write("Driver paper not read: " + error.Message); }
            }
            Turn();
        }

        void Turn()
        {
            ShowPaper();
            preview.Turned = rotate.Checked;
            if (shown != null) previewText.Text = shown + (rotate.Checked ? Language.T(". Turned 90°", ". Girada 90°") : "");
        }

        void ShowPaper()
        {
            var fits = paper == null || current == null || paper.Fits(current.Width, current.Height);
            paperText.ForeColor = fits ? Theme.Muted : Theme.Warning;
            paperText.Text = paper == null ? Language.T("The driver does not report the paper size.", "El driver no informa el tamaño del papel.")
                : Language.T("Paper in Windows: ", "Papel en Windows: ") + paper + (fits ? "" : Language.T(". It does not match the label.", ". No coincide con la etiqueta."));
            if (printers.SelectedItem as string == CaptureChoice) paperText.Text = Language.T("PDFs are saved without printing.", "Los PDF se guardan sin imprimir.");
            if (printers.SelectedItem == null) paperText.Text = "";
        }

        static Color StatusColor(string value) => value == "spooled" || value == "captured" ? Theme.Emerald
            : value == "queued" || value == "submitting" ? Theme.Warning : value == "cancelled" ? Theme.Muted : Theme.Danger;

        static string StatusText(string value)
        {
            switch (value)
            {
                case "queued": return Language.T("Queued", "En cola");
                case "submitting": return Language.T("Sending", "Enviando");
                case "spooled": return Language.T("Sent to Windows", "Enviado a Windows");
                case "captured": return Language.T("PDF saved", "PDF guardado");
                case "cancelled": return Language.T("Cancelled", "Cancelado");
                default: return Language.T("Unconfirmed", "Sin confirmar");
            }
        }

        void Warn(string text) => Prompt.Show(this, text);

        public void Shut()
        {
            shutting = true;
            clock.Stop();
            Close();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkFrame(this);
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
