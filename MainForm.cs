using System.Diagnostics;
using System.Globalization;

namespace Yotube;

sealed class MainForm : Form
{
    readonly Engine engine = new();
    readonly TextBox url = new() { Dock = DockStyle.Fill, PlaceholderText = "Pega enlaces de YouTube o Instagram, uno por línea", Multiline = true, ScrollBars = ScrollBars.Vertical };
    readonly TextBox folder = new() { Dock = DockStyle.Fill, ReadOnly = true };
    readonly Button analyze = Button("Analizar y añadir");
    readonly Button clear = Button("Vaciar cola");
    readonly Button estimate = Button("Calcular tamaños");
    readonly Button choose = Button("Elegir carpeta…");
    readonly Button open = Button("Abrir carpeta");
    readonly Button start = Button("Descargar", true);
    readonly Button cancel = Button("Cancelar");
    readonly Button retry = Button("Reintentar fallidos");
    readonly Button version = Button("Versión yt-dlp");
    readonly Button checkApp = Button("Comprobar actualizaciones");
    readonly Button update = Button("Actualizar yt-dlp");
    readonly Button all = Button("Seleccionar todos");
    readonly Button none = Button("Quitar selección");
    readonly RadioButton video = new() { Text = "Vídeo + audio", AutoSize = true, Checked = true };
    readonly RadioButton audio = new() { Text = "Solo audio", AutoSize = true };

    readonly ComboBox quality = Combo(224, "Calidad");
    readonly ComboBox variant = Combo(465, "Códec, contenedor de origen y rango dinámico");
    readonly ComboBox audioType = Combo(150, "Formato de audio");
    readonly Label title = new() { Dock = DockStyle.Fill, Font = new("Segoe UI", 16, FontStyle.Bold), AutoEllipsis = true };
    readonly Label detail = new() { Dock = DockStyle.Fill, AutoEllipsis = true };
    readonly Label preview = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    readonly Label status = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    readonly PictureBox thumbnail = new() { SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill, BackColor = Color.FromArgb(224, 232, 240) };
    readonly ProgressBar progress = new() { Width = 128, Height = 22, Margin = new(8, 8, 3, 0) };
    readonly DataGridView grid = new()
    {
        Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, MultiSelect = false,
        RowHeadersVisible = false, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = Color.White,
        BorderStyle = BorderStyle.FixedSingle, AutoGenerateColumns = false
    };
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    readonly List<Entry> entries = [];
    Analysis? current;
    CancellationTokenSource? active;
    CancellationTokenSource? imageLoad;
    bool initialized;
    bool rebuilding;
    bool closeRequested;

    sealed record Choice(int Resolution, double Fps, string Label, Track[]? Tracks = null)
    {
        public override string ToString() => Label;
    }

    sealed class Entry(Media media, DataGridViewRow row)
    {
        public Media Media { get; set; } = media;
        public DataGridViewRow Row { get; } = row;
        public bool Inspected { get; set; }
        public string Size { set => Row.Cells[4].Value = value; }
        public string Eta { set => Row.Cells[5].Value = value; }
        public Options? Previous { get; set; }
        public string State => Convert.ToString(Row.Cells[2].Value) ?? "";
        public void Set(string state, string description = "")
        {
            Row.Cells[2].Value = state;
            Row.Cells[3].Value = description;
            Row.Cells[3].ToolTipText = description;
        }
    }

    public MainForm()
    {
        Text = $"YOTUBE DESCARGAS {AppUpdate.Current.ToString(3)}";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        Font = new("Segoe UI", 10);
        MinimumSize = new(805, 650);
        Size = new(1130, 760);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(242, 246, 250);
        ForeColor = Color.FromArgb(21, 40, 64);
        folder.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 10, Padding = new(20, 14, 20, 12) };
        foreach (int height in new[] { 46, 71, 41, 99, 34, 43, 30, -1, 39, 38 })
            layout.RowStyles.Add(new(height < 0 ? SizeType.Percent : SizeType.Absolute, height < 0 ? 100 : height));
        var heading = new Label
        {
            Text = "YOTUBE DESCARGAS", Font = new("Segoe UI", 21, FontStyle.Bold), Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(Field("Enlaces", url, analyze, clear), 0, 1);
        layout.Controls.Add(Field("Destino", folder, choose, open), 0, 2);
        var media = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = new(0, 4, 0, 6) };
        media.ColumnStyles.Add(new(SizeType.Absolute, 155));
        media.ColumnStyles.Add(new(SizeType.Percent, 100));
        media.RowStyles.Add(new(SizeType.Percent, 58));
        media.RowStyles.Add(new(SizeType.Percent, 42));
        media.Controls.Add(thumbnail, 0, 0);
        media.SetRowSpan(thumbnail, 2);
        title.Margin = detail.Margin = new(12, 4, 3, 0);
        title.Text = "Pega un enlace de YouTube o Instagram";
        media.Controls.Add(title, 1, 0);
        media.Controls.Add(detail, 1, 1);
        layout.Controls.Add(media, 0, 3);
        layout.Controls.Add(Flow(video, audio, estimate), 0, 4);
        layout.Controls.Add(Flow(quality, variant, audioType), 0, 5);
        layout.Controls.Add(preview, 0, 6);
        layout.Controls.Add(grid, 0, 7);
        layout.Controls.Add(Flow(start, cancel, retry, all, none, progress), 0, 8);
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.AutoSize));
        footer.Controls.Add(status, 0, 0);
        var engineActions = Flow(checkApp, version, update);
        engineActions.AutoSize = true;
        footer.Controls.Add(engineActions, 1, 0);
        layout.Controls.Add(footer, 0, 9);
        Controls.Add(layout);

        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Elegir", AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Width = 62 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Vídeo", FillWeight = 42, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Estado", FillWeight = 22, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Progreso y detalles", FillWeight = 36, ReadOnly = true,
            DefaultCellStyle = new() { WrapMode = DataGridViewTriState.True }
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tamaño aprox.", FillWeight = 17, MinimumWidth = 100, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tiempo restante", FillWeight = 13, MinimumWidth = 108, ReadOnly = true });
        foreach (DataGridViewColumn column in grid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        grid.CellValueChanged += (_, e) => { if (e.ColumnIndex == 0) Render(); };

        audioType.Items.AddRange(["Original", "MP3", "M4A (AAC)"]);
        audioType.SelectedIndex = 0;
        video.CheckedChanged += (_, _) => Render();

        quality.SelectedIndexChanged += (_, _) => { if (!rebuilding) FillVariants(); };
        variant.SelectedIndexChanged += (_, _) => Render();
        audioType.SelectedIndexChanged += (_, _) => Render();
        analyze.Click += async (_, _) => await Analyze();
        url.KeyDown += (_, e) => { if (e.Control && e.KeyCode == Keys.Enter && analyze.Enabled) { e.SuppressKeyPress = true; analyze.PerformClick(); } };
        clear.Click += (_, _) => ResetAnalysis();
        estimate.Click += async (_, _) => await Estimate();
        choose.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = "Carpeta de destino", SelectedPath = folder.Text, UseDescriptionForTitle = true };
            if (dialog.ShowDialog(this) == DialogResult.OK) folder.Text = dialog.SelectedPath;
        };
        open.Click += (_, _) =>
        {
            try { Directory.CreateDirectory(folder.Text); Process.Start(new ProcessStartInfo(folder.Text) { UseShellExecute = true }); }
            catch (Exception ex) { ShowError(ex.Message); }
        };
        all.Click += (_, _) => SelectAll(true);
        none.Click += (_, _) => SelectAll(false);
        start.Click += async (_, _) => await Queue(false);
        retry.Click += async (_, _) => await Queue(true);
        cancel.Click += (_, _) => active?.Cancel();
        checkApp.Click += async (_, _) => await Work(async token =>
        {
            if (await AppUpdate.Check(this, message => status.Text = message, token))
                closeRequested = true;
        });
        version.Click += async (_, _) => await Work(async token =>
            MessageBox.Show(this, "yt-dlp " + (await engine.Version(token)).Trim(), Text, MessageBoxButtons.OK, MessageBoxIcon.Information));
        update.Click += async (_, _) => await Work(async token =>
        {
            status.Text = "Buscando una actualización oficial de yt-dlp…";
            await engine.Update(token);
            status.Text = "Versión instalada de yt-dlp: " + (await engine.Version(token)).Trim();
        });
        Shown += async (_, _) => await Work(async _ =>
        {
            await engine.Initialize();
            initialized = true;
            status.Text = "Lista para analizar un enlace.";
        });
        FormClosing += (_, e) =>
        {
            imageLoad?.Cancel();
            if (active is null) return;
            e.Cancel = true;
            closeRequested = true;
            active.Cancel();
        };
        status.Text = "Preparando herramientas…";
        Render();
    }

    static Button Button(string text, bool primary = false)
    {
        var b = new Button { Text = text, AutoSize = true, MinimumSize = new(0, 30), FlatStyle = FlatStyle.Flat };
        b.FlatAppearance.BorderColor = Color.FromArgb(173, 190, 210);
        b.BackColor = primary ? Color.FromArgb(22, 79, 171) : Color.White;
        b.ForeColor = primary ? Color.White : Color.FromArgb(21, 40, 64);
        return b;
    }

    static ComboBox Combo(int width, string name) =>
        new() { Width = width, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = name, Margin = new(3, 5, 6, 0) };

    static FlowLayoutPanel Flow(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        panel.Controls.AddRange(controls);
        return panel;
    }

    static TableLayoutPanel Field(string label, Control field, params Button[] buttons)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 + buttons.Length, Margin = Padding.Empty };
        row.ColumnStyles.Add(new(SizeType.Absolute, 68));
        row.ColumnStyles.Add(new(SizeType.Percent, 100));
        row.Controls.Add(new Label { Text = label, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 0);
        field.Margin = new(3, 7, 5, 0);
        field.AccessibleName = label;
        row.Controls.Add(field, 1, 0);
        for (int i = 0; i < buttons.Length; i++)
        {
            row.ColumnStyles.Add(new(SizeType.AutoSize));
            row.Controls.Add(buttons[i], i + 2, 0);
        }
        return row;
    }

    void ShowError(string message) => MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);

    async Task Work(Func<CancellationToken, Task> work)
    {
        if (active is not null) return;
        using var source = new CancellationTokenSource();
        active = source;
        Render();
        try { await work(source.Token); }
        catch (OperationCanceledException) { status.Text = "Operación cancelada."; }
        catch (Exception ex)
        {
            status.Text = "No se pudo completar la operación.";
            if (!closeRequested) ShowError(ex.Message);
        }
        finally
        {
            active = null;
            progress.Value = 0;
            Render();
            if (closeRequested) Close();
        }
    }

    async Task Analyze()
    {
        var links = new List<(string Url, bool Playlist)>();
        foreach (string value in url.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Distinct())
        {
            (string? single, string? playlist) parsed;
            try { parsed = Engine.ParseUrl(value); }
            catch (ArgumentException ex) { ShowError($"{ex.Message}\n\n{value}"); return; }
            bool usePlaylist = parsed.single is null;
            if (parsed.single is not null && parsed.playlist is not null)
            {
                var choice = MessageBox.Show(this, $"El enlace incluye un vídeo y una lista.\n{value}\n\nSí: añadir la lista completa.\nNo: añadir solo el vídeo.",
                    "Elegir contenido", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (choice == DialogResult.Cancel) return;
                usePlaylist = choice == DialogResult.Yes;
            }
            links.Add(((usePlaylist ? parsed.playlist : parsed.single)!, usePlaylist));
        }
        if (links.Count == 0) return;
        await Work(async token =>
        {
            status.Text = "Consultando enlaces…";
            var failures = new List<string>();
            using var slots = new SemaphoreSlim(3);
            var results = await Task.WhenAll(links.Distinct().Select(async link =>
            {
                await slots.WaitAsync(token);
                try { return (Result: await engine.Inspect(link.Url, link.Playlist, token), Error: ""); }
                catch (Exception ex) when (ex is not OperationCanceledException) { return (Result: (Analysis?)null, Error: link.Url + "\n" + ex.Message); }
                finally { slots.Release(); }
            }));
            bool group = current?.Entries is not null || results.Any(r => r.Result?.Entries is not null);
            foreach (var result in results)
            {
                if (result.Result is not { } analysis) { failures.Add(result.Error); continue; }
                foreach (var item in analysis.Entries ?? [analysis.Info])
                {
                    if (entries.Any(e => e.Media.Id == item.Id && e.Media.Instagram == item.Instagram)) continue;
                    int index = grid.Rows.Add(true, item.Title, "Pendiente", "", "Por calcular", "—");
                    entries.Add(new(item, grid.Rows[index]) { Inspected = analysis.Entries is null || item.Instagram });
                }
            }
            if (entries.Count > 0)
            {
                var items = entries.Select(e => e.Media).ToArray();
                var header = results.Length == 1 && results[0].Result?.Entries is not null && items.Length == results[0].Result!.Entries!.Length
                    ? results[0].Result!.Info : items[0];
                current = new(header, group || items.Length > 1 ? items : null);
                title.Text = current.Entries is null || header != items[0] ? header.Title : "Cola de descargas";
                detail.Text = current.Entries is not null ? $"{items.Length} vídeos · Marca los que quieras descargar" :
                    header.Duration > 0 ? $"Duración  {TimeSpan.FromSeconds(header.Duration):g}" : "";
                FillQualities();
                imageLoad?.Cancel();
                thumbnail.Image?.Dispose();
                thumbnail.Image = null;
                _ = LoadImage(header.Thumbnail);
            }
            if (failures.Count == 0) url.Clear();
            status.Text = failures.Count == 0 ? "Cola actualizada." : $"{failures.Count} enlaces no se pudieron analizar.";
            if (failures.Count > 0 && !closeRequested) ShowError(string.Join("\n\n", failures.Take(3)));
        });
    }

    async Task RunBatch(Entry[] items, CancellationToken token, Func<Entry, Task> action)
    {
        using var slots = new SemaphoreSlim(3);
        await Task.WhenAll(items.Select(async entry =>
        {
            await slots.WaitAsync(token);
            try { await action(entry); }
            finally { slots.Release(); }
        }));
    }

    async Task InspectEntry(Entry entry, CancellationToken token)
    {
        if (entry.Inspected) return;
        entry.Set("Consultando formatos");
        entry.Media = (await engine.Inspect(entry.Media.Url, false, token)).Info;
        entry.Inspected = true;
    }

    async Task Estimate()
    {
        var settings = Settings();
        var pending = entries.Where(e => Selected(e) && !e.Inspected).ToArray();
        await Work(async token =>
        {
            status.Text = "Consultando los tamaños de los elementos seleccionados…";
            await RunBatch(pending, token, async entry =>
            {
                try
                {
                    await InspectEntry(entry, token);
                    var plan = Engine.Select(entry.Media, settings);
                    entry.Size = plan.SizeLabel(entry.Media.Duration);
                    entry.Set("Pendiente", plan.Description);
                }
                catch (SkipException ex) { entry.Set("Pendiente", ex.Message); }
                catch (OperationCanceledException) { entry.Set("Pendiente"); throw; }
                catch (Exception ex) { entry.Set("Pendiente", ex.Message.ReplaceLineEndings(" ")); }
            });
            status.Text = "Cálculo de tamaños completado.";
        });
    }

    async Task LoadImage(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != "https") return;
        using var source = new CancellationTokenSource();
        imageLoad = source;
        try
        {
            var bytes = await Http.GetByteArrayAsync(uri, source.Token);
            if (source.IsCancellationRequested || IsDisposed) return;
            using var buffer = new MemoryStream(bytes);
            using var image = Image.FromStream(buffer);
            thumbnail.Image = new Bitmap(image);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or ArgumentException) { }
        finally { if (imageLoad == source) imageLoad = null; }
    }

    void ResetAnalysis()
    {
        imageLoad?.Cancel();
        thumbnail.Image?.Dispose();
        thumbnail.Image = null;
        current = null;
        entries.Clear();
        grid.Rows.Clear();
        title.Text = "Pega un enlace de YouTube o Instagram";
        detail.Text = "";
        FillQualities();
    }

    void FillQualities()
    {
        rebuilding = true;
        quality.Items.Clear();
        if (current?.Entries is not null)
        {
            quality.Items.Add(new Choice(0, 0, "Mejor calidad disponible"));
            foreach (int p in new[] { 4320, 2160, 1440, 1080 }.Concat(entries.Where(e => e.Media.Instagram)
                .SelectMany(e => e.Media.Videos).Select(t => t.Resolution).Where(p => p > 0)).Distinct().OrderDescending())
                quality.Items.Add(new Choice(p, 0, $"{p}p"));
        }
        else if (current is not null)
        {
            foreach (var group in current.Info.Videos.GroupBy(t => (t.Resolution, t.Fps)))
                quality.Items.Add(new Choice(group.Key.Resolution, group.Key.Fps,
                    $"{(group.Key.Resolution > 0 ? $"{group.Key.Resolution}p" : "Resolución sin identificar")} · {(group.Key.Fps > 0 ? $"{group.Key.Fps:0.##} fps" : "FPS sin identificar")}", group.ToArray()));
        }
        if (quality.Items.Count > 0) quality.SelectedIndex = 0;
        rebuilding = false;
        FillVariants();
    }

    void FillVariants()
    {
        rebuilding = true;
        variant.Items.Clear();
        if (quality.SelectedItem is Choice { Tracks: { } tracks })
        {
            variant.Items.AddRange(tracks);
            variant.SelectedIndex = 0;
        }
        rebuilding = false;
        Render();
    }

    Options Settings()
    {
        var q = quality.SelectedItem as Choice;
        return new(folder.Text, audio.Checked ? (string)audioType.SelectedItem! : "", 
            q?.Resolution ?? 0, q?.Fps ?? 0, (variant.SelectedItem as Track)?.Id);
    }

    void Render()
    {
        if (rebuilding) return;
        bool idle = active is null;
        bool playlist = current?.Entries is not null;
        url.Enabled = idle;
        analyze.Enabled = initialized && idle;
        choose.Enabled = idle;
        checkApp.Enabled = version.Enabled = update.Enabled = initialized && idle;
        cancel.Enabled = !idle && initialized;
        grid.Columns[0].ReadOnly = !idle || !playlist;
        all.Visible = none.Visible = playlist;
        all.Enabled = none.Enabled = idle;
        video.Enabled = audio.Enabled = idle;
        clear.Enabled = idle && entries.Count > 0;
        estimate.Visible = playlist;
        estimate.Enabled = idle && entries.Any(e => Selected(e) && !e.Inspected);
        quality.Visible = video.Checked;
        variant.Visible = video.Checked && !playlist;
        quality.Enabled = idle && quality.Items.Count > 0;
        variant.Enabled = idle && variant.Items.Count > 0;
        audioType.Visible = audio.Checked;
        audioType.Enabled = idle;
        bool viable = false;
        preview.Text = "";
        if (playlist)
        {
            viable = true;
            preview.Text = audio.Checked ? $"Salida: {audioType.SelectedItem}; Original conserva el contenedor de cada pista."
                : "Salida: un MP4 por vídeo · H.264 + AAC para Premiere · YouTube desde 1080p.";
        }
        else if (current is not null)
        {
            try
            {
                var plan = Engine.Select(current.Info, Settings());
                preview.Text = "Salida: " + plan.Description + " · " + plan.SizeLabel(current.Info.Duration);
                viable = true;
            }
            catch (SkipException ex) { preview.Text = ex.Message + (video.Checked ? " Puedes usar Solo audio." : ""); }
        }
        if (idle && current is not null)
        {
            foreach (var entry in entries.Where(e => e.Inspected && e.State != "Completado"))
            {
                try { entry.Size = Engine.Select(entry.Media, Settings()).SizeLabel(entry.Media.Duration); }
                catch (SkipException) { entry.Size = "—"; }
            }
        }
        start.Text = playlist ? "Descargar selección" : "Descargar";
        start.Enabled = idle && viable && entries.Any(e => Selected(e) && e.State != "Completado");
        retry.Enabled = idle && entries.Any(Failed);
    }

    static bool Selected(Entry entry) => entry.Row.Cells[0].Value is true;
    static bool Failed(Entry entry) => entry.Previous is not null && entry.State is "Fallido" or "Cancelado";

    void SelectAll(bool selected)
    {
        rebuilding = true;
        foreach (var entry in entries) entry.Row.Cells[0].Value = selected;
        rebuilding = false;
        Render();
    }

    async Task Queue(bool retrying)
    {
        var settings = Settings();
        var pending = entries.Where(retrying ? Failed : entry => Selected(entry) && entry.State != "Completado").ToArray();
        await Work(async token =>
        {
            status.Text = $"Procesando {pending.Length} vídeos · Hasta 3 a la vez";
            foreach (var entry in pending)
            {
                entry.Previous = retrying ? entry.Previous : settings;
                entry.Eta = "En cola";
                entry.Set("En espera");
            }
            try
            {
                await RunBatch(pending, token, async entry =>
                {
                    var options = entry.Previous!;
                    try
                    {
                        entry.Eta = "Calculando…";
                        await InspectEntry(entry, token);
                        var plan = Engine.Select(entry.Media, options);
                        entry.Size = plan.SizeLabel(entry.Media.Duration);
                        entry.Set("Preparando", plan.Description);
                        var path = await engine.Download(entry.Media, options, transfer =>
                        {
                            if (!IsDisposed) BeginInvoke(() =>
                            {
                                if (active is null || token.IsCancellationRequested || entry.State is "Completado" or "Fallido") return;
                                entry.Set(transfer.Stage, (transfer.Percent is int p ? $"{p}% · " : "") +
                                    (transfer.Detail == "" ? plan.Description : transfer.Detail));
                                entry.Eta = transfer.Eta == "" ? "Calculando…" : transfer.Eta;
                            });
                        }, token);
                        entry.Size = Plan.FormatBytes(new FileInfo(path).Length);
                        entry.Set("Completado", path);
                    }
                    catch (SkipException ex) { entry.Set("Omitido", ex.Message); }
                    catch (OperationCanceledException) { entry.Set("Cancelado", "Las opciones se conservan para reintentar."); throw; }
                    catch (Exception ex) { entry.Set("Fallido", ex.Message.ReplaceLineEndings(" ")); }
                    finally
                    {
                        entry.Eta = "—";
                        progress.Value = pending.Count(e => e.State is "Completado" or "Omitido" or "Fallido") * 100 / pending.Length;
                    }
                });
            }
            finally
            {
                foreach (var entry in pending.Where(e => e.State == "En espera"))
                {
                    entry.Eta = "—";
                    entry.Set("Cancelado", "Las opciones se conservan para reintentar.");
                }
            }
            int Count(string state) => pending.Count(e => e.State == state);
            status.Text = $"{Count("Completado")} completados · {Count("Omitido")} omitidos · {Count("Fallido")} fallidos";
        });
    }
}
