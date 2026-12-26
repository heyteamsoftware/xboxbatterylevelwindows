// El icono de la bandeja y su menú.

using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using static Lang;

sealed class TrayContext : ApplicationContext
{
    const string RunKey = Installer.RunKey;
    const string AppKey = Installer.AppKey;
    const string AppName = Installer.RunValue;
    const int DefaultLow = 15;

    readonly SynchronizationContext _ui;
    readonly NotifyIcon _tray;
    readonly System.Windows.Forms.Timer _timer;
    readonly PadMonitor _mon = new();
    readonly DrainTracker _drain = new(Settings.Drain);

    // Se crean de nuevo al cambiar de idioma
    readonly List<ToolStripItem> _padLines = new();
    ToolStripMenuItem _led = null!, _update = null!;

    PadSnapshot? _snapshot;
    readonly HashSet<string> _lowWarned = new();
    Version? _newVersion;
    DateTime _nextUpdateCheck = DateTime.UtcNow.AddSeconds(30);
    bool _balloonIsUpdate;
    string _lastLed = "";
    IntPtr _hIcon;

    public TrayContext()
    {
        _ui = SynchronizationContext.Current!;

        _tray = new NotifyIcon { Visible = true };
        // Clic izquierdo: vuelve a leer la batería (sin notificación; el número se ve en el icono)
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) _ = _mon.CheckAsync();
        };
        _tray.BalloonTipClicked += (_, _) => { if (_balloonIsUpdate) OpenDownloadPage(); };

        InitAutostart();
        BuildMenu();
        Refresh();

        _mon.Changed += s => _ui.Post(_ => Apply(s), null);
        // El mando olvida el brillo al apagarse: se repite al conectar
        _mon.PadConnected += () => _ui.Post(async _ => { await Task.Delay(2500); UpdateLed(force: true); }, null);

        // Comprobación periódica de respaldo (por si se pierde algún aviso de Windows)
        _timer = new System.Windows.Forms.Timer { Interval = 60_000 };
        _timer.Tick += (_, _) =>
        {
            _ = _mon.CheckAsync();
            if (Settings.CheckUpdates && DateTime.UtcNow >= _nextUpdateCheck) CheckUpdates(manual: false);
        };
        _timer.Start();

        _ = _mon.CheckAsync();
    }

    // ---------- Estado de los mandos ----------

    void Apply(PadSnapshot s)
    {
        _snapshot = s;

        foreach (var p in s.Pads)
            if (p.Level is int level) _drain.Update(p.Id, level, DateTime.UtcNow);
        if (s.Pads.Any(p => p.Level != null)) Settings.Drain = _drain.ToJson();

        WarnLow(s);
        Refresh();
        UpdateLed();
    }

    /// Avisa una sola vez por mando; se rearma cuando la batería vuelve a subir.
    void WarnLow(PadSnapshot s)
    {
        int low = Settings.LowLevel;
        if (low == 0) return;
        foreach (var p in s.Pads)
        {
            if (p.Level is not int level) continue;
            if (level > low + 5) _lowWarned.Remove(p.Id);
            else if (level <= low && _lowWarned.Add(p.Id))
                Balloon(T("Batería baja", "Low battery"),
                    T($"A tu {PadName(p)} le queda un {level} %. Cambia las pilas o cárgalo.",
                      $"Your {PadName(p)} is at {level} %. Change the batteries or charge it."), ToolTipIcon.Warning, isUpdate: false);
        }
    }

    static bool IsLow(int level) => level <= (Settings.LowLevel == 0 ? DefaultLow : Settings.LowLevel);

    /// Repinta el icono, el texto y las líneas del menú con el último estado.
    void Refresh()
    {
        var pads = _snapshot?.Pads ?? [];
        var lines = pads.Select(PadLine).ToList();
        if (lines.Count == 0)
            lines.Add(_snapshot == null ? T("Buscando mando...", "Looking for a controller...")
                : _snapshot.AnyPaired ? T("Mando Xbox apagado", "Xbox controller is off")
                : T("No hay ningún mando Xbox conectado", "No Xbox controller connected"));

        var items = _tray.ContextMenuStrip!.Items;
        foreach (var old in _padLines) { items.Remove(old); old.Dispose(); }
        _padLines.Clear();
        for (int i = 0; i < lines.Count; i++)
        {
            var item = new ToolStripMenuItem(lines[i]) { Enabled = false };
            _padLines.Add(item);
            items.Insert(i, item);
        }

        string tip = string.Join("\n", lines);
        _tray.Text = tip.Length > 127 ? tip[..127] : tip;

        // Con varios mandos, el icono muestra el que tiene menos batería
        SetIcon(pads.Min(p => p.Level), pads.Count > 0);

        // La luz solo se puede cambiar con el mando conectado por el adaptador
        bool adapter = pads.Any(p => p.Link == PadLink.Adapter);
        _led.Enabled = adapter;
        _led.Text = T("Luz del mando", "Controller light") + (adapter ? "" : T(" (solo con adaptador)", " (adapter only)"));

        _update.Text = _newVersion is { } v
            ? T($"Descargar la versión {v}", $"Download version {v}")
            : T("Buscar actualizaciones", "Check for updates");
    }

    string PadLine(Pad p)
    {
        string name = PadName(p);
        name = char.ToUpper(name[0]) + name[1..];
        if (p.Level is not int level) return name + T(": leyendo batería...", ": reading battery...");

        string text = $"{name}: {level} %";
        if (p.Link == PadLink.Adapter) text += T(" aprox.", " approx.");
        if (_drain.HoursLeft(p.Id) is double h)
            text += h < 1 ? T(", menos de 1 h", ", under 1 h") : T($", unas {Math.Round(h)} h", $", about {Math.Round(h)} h");
        return text;
    }

    static string PadName(Pad p) => T($"mando {p.Model}", $"{p.Model} controller") + p.Link switch
    {
        PadLink.Adapter => T(" (adaptador)", " (adapter)"),
        PadLink.Bluetooth => " (Bluetooth)",
        _ => "",
    };

    void Balloon(string title, string text, ToolTipIcon icon, bool isUpdate)
    {
        _balloonIsUpdate = isUpdate;
        _tray.ShowBalloonTip(6000, title, text, icon);
    }

    // ---------- Menú ----------

    void BuildMenu()
    {
        var old = _tray.ContextMenuStrip;
        _padLines.Clear();

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(T("Actualizar ahora", "Refresh now"), null, (_, _) => _ = _mon.CheckAsync());
        menu.Items.Add(_led = BuildLedMenu());
        menu.Items.Add(Choice(T("Avisar con batería baja", "Low battery warning"),
            [(T("No avisar", "Never"), 0), ("10 %", 10), ("15 %", 15), ("20 %", 20), ("30 %", 30),
             (T("40 % (nivel bajo con adaptador)", "40 % (low level with adapter)"), 40)],
            () => Settings.LowLevel, v => { Settings.LowLevel = v; _lowWarned.Clear(); Reapply(); }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Check(T("Iniciar con Windows", "Start with Windows"), IsAutostart, SetAutostart));
        menu.Items.Add(Choice(T("Idioma", "Language"),
            [(T("El de Windows", "Same as Windows"), ""), ("Castellano", "es"), ("English", "en")],
            () => Settings.Language, v => { Settings.Language = v; Load(); _ui.Post(_ => { BuildMenu(); Refresh(); }, null); }));
        menu.Items.Add(Check(T("Avisar de versiones nuevas", "Notify about new versions"),
            () => Settings.CheckUpdates, v => Settings.CheckUpdates = v));
        menu.Items.Add(_update = new ToolStripMenuItem("", null, (_, _) =>
        {
            if (_newVersion != null) OpenDownloadPage(); else CheckUpdates(manual: true);
        }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(T("Salir", "Exit"), null, (_, _) => ExitThread());

        _tray.ContextMenuStrip = menu;
        old?.Dispose();
    }

    ToolStripMenuItem BuildLedMenu()
    {
        (string, int)[] levels =
        [
            (T("Apagada", "Off"), 0), (T("Muy baja", "Very low"), 6), (T("Baja", "Low"), 12),
            ("Normal", LedState.Normal), (T("Alta", "High"), 30), (T("Máxima", "Maximum"), LedState.Max),
        ];

        // Los niveles van en el propio submenú de la luz
        var root = Choice("", levels, () => Settings.LedLevel ?? -1, v => { Settings.LedLevel = v; UpdateLed(force: true); });
        root.DropDownItems.Add(new ToolStripSeparator());
        root.DropDownItems.Add(Check(T("Parpadear al 10 % de batería", "Blink at 10 % battery"),
            () => Settings.LedBlinkLow, v => { Settings.LedBlinkLow = v; UpdateLed(force: true); }));

        var night = new ToolStripMenuItem(T("Modo noche", "Night mode"));
        night.DropDownItems.Add(Check(T("Activado", "Enabled"), () => Settings.Night, v => { Settings.Night = v; UpdateLed(force: true); }));
        night.DropDownItems.Add(Choice(T("Desde", "From"), Hours(18, 9), () => Settings.NightFrom, v => { Settings.NightFrom = v; UpdateLed(force: true); }));
        night.DropDownItems.Add(Choice(T("Hasta", "Until"), Hours(5, 8), () => Settings.NightTo, v => { Settings.NightTo = v; UpdateLed(force: true); }));
        night.DropDownItems.Add(Choice(T("Brillo", "Brightness"), levels[..3], () => Settings.NightLevel, v => { Settings.NightLevel = v; UpdateLed(force: true); }));
        root.DropDownItems.Add(night);
        return root;
    }

    static (string, int)[] Hours(int first, int count) =>
        Enumerable.Range(first, count).Select(h => ($"{h % 24}:00", h % 24)).ToArray();

    /// Submenú en el que solo puede haber una opción marcada.
    static ToolStripMenuItem Choice<TValue>(string title, (string Text, TValue Value)[] options, Func<TValue> get, Action<TValue> set)
    {
        var root = new ToolStripMenuItem(title);
        var items = options.Select(o => (Item: new ToolStripMenuItem(o.Text), o.Value)).ToList();
        void Mark() { foreach (var (item, value) in items) item.Checked = Equals(value, get()); }
        foreach (var (item, value) in items)
        {
            item.Click += (_, _) => { set(value); Mark(); };
            root.DropDownItems.Add(item);
        }
        Mark();
        return root;
    }

    static ToolStripMenuItem Check(string text, Func<bool> get, Action<bool> set)
    {
        var item = new ToolStripMenuItem(text) { CheckOnClick = true, Checked = get() };
        item.Click += (_, _) => set(item.Checked);
        return item;
    }

    void Reapply()
    {
        if (_snapshot != null) Apply(_snapshot);
    }

    // ---------- Luz del mando (solo con el adaptador inalámbrico) ----------

    async void UpdateLed(bool force = false)
    {
        var pads = _snapshot?.Pads.Where(p => p.Link == PadLink.Adapter).ToList();
        if (pads == null || pads.Count == 0) { _lastLed = ""; return; }

        // Dos mandos del mismo modelo comparten PID: si uno está bajo, parpadean los dos
        var states = pads.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => LedPolicy.Desired(
            g.Any(p => p.Level is int l && LedPolicy.IsCritical(l)), DateTime.Now.Hour, Settings.LedLevel,
            Settings.LedBlinkLow, Settings.Night, Settings.NightFrom, Settings.NightTo, Settings.NightLevel));

        // Si se acaba de desactivar todo, se deja la luz como viene de fábrica
        if (_lastLed != "")
            foreach (var pid in states.Keys) states[pid] ??= LedState.Steady(LedState.Normal);

        if (states.Values.All(s => s == null)) return;
        string key = string.Join(";", states.OrderBy(s => s.Key));
        if (!force && key == _lastLed) return;

        int sent = await Task.Run(() => GipPads.SetLed(pid => states.GetValueOrDefault(pid)));
        _lastLed = sent > 0 ? key : ""; // si no ha llegado, se repite en la próxima comprobación
    }

    // ---------- Versiones nuevas ----------

    async void CheckUpdates(bool manual)
    {
        _nextUpdateCheck = DateTime.UtcNow.AddHours(24);
        try
        {
            _newVersion = await Updater.FindNewerAsync();
            Refresh();
            if (_newVersion is { } v && (manual || Settings.NotifiedVersion != v.ToString()))
            {
                Settings.NotifiedVersion = v.ToString();
                Balloon(T("Hay una versión nueva", "New version available"),
                    T($"Versión {v}. Pulsa aquí para descargarla.", $"Version {v}. Click here to download it."), ToolTipIcon.Info, isUpdate: true);
            }
            else if (manual)
                Balloon(Installer.DisplayName, T("Ya tienes la última versión.", "You have the latest version."), ToolTipIcon.Info, isUpdate: false);
        }
        catch
        {
            if (manual)
                Balloon(Installer.DisplayName, T("No se ha podido consultar GitHub. Inténtalo más tarde.", "Could not reach GitHub. Try again later."), ToolTipIcon.Warning, isUpdate: false);
        }
    }

    static void OpenDownloadPage()
    {
        try { Process.Start(new ProcessStartInfo(Updater.DownloadPage) { UseShellExecute = true }); }
        catch { /* sin navegador */ }
    }

    // ---------- Icono dibujado con el porcentaje ----------

    void SetIcon(int? level, bool on)
    {
        int size = SystemInformation.SmallIconSize.Width;
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            Color bg = !on || level == null ? Color.FromArgb(110, 110, 110)
                     : IsLow(level.Value) ? Color.FromArgb(196, 43, 28)
                     : level <= 40 ? Color.FromArgb(202, 138, 0)
                     : Color.FromArgb(16, 124, 16);

            using (var path = RoundedRect(new RectangleF(0, 0, size - 1, size - 1), size / 4f))
            using (var brush = new SolidBrush(bg))
                g.FillPath(brush, path);

            string s = on && level != null ? level.Value.ToString() : "–";
            float fontPx = size * 0.8f;
            Font font;
            while (true)
            {
                font = new Font("Segoe UI", fontPx, FontStyle.Bold, GraphicsUnit.Pixel);
                var m = g.MeasureString(s, font, PointF.Empty, StringFormat.GenericTypographic);
                if (m.Width <= size - 1 || fontPx <= 6) break;
                font.Dispose();
                fontPx -= 0.5f;
            }
            using (font)
            using (var fmt = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(s, font, Brushes.White, new RectangleF(0, 0, size, size + 1), fmt);
        }

        IntPtr h = bmp.GetHicon();
        var old = _tray.Icon;
        IntPtr oldH = _hIcon;
        _tray.Icon = Icon.FromHandle(h);
        _hIcon = h;
        old?.Dispose();
        if (oldH != IntPtr.Zero) DestroyIcon(oldH);
    }

    static GraphicsPath RoundedRect(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    // ---------- Inicio con Windows ----------

    void InitAutostart()
    {
        bool disabled = false;
        using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
            disabled = (k?.GetValue("NoAutostart") as int?) == 1;

        // La copia instalada se registra sola en el arranque (salvo que se haya desactivado);
        // una copia suelta solo lo hace si se marca a mano en el menú.
        if (Installer.IsInstalledCopy && !disabled) SetAutostart(true);
    }

    static bool IsAutostart()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey);
        return string.Equals((run?.GetValue(AppName) as string)?.Trim('"'), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
    }

    static void SetAutostart(bool on)
    {
        try
        {
            using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) run.SetValue(AppName, $"\"{Environment.ProcessPath}\"");
                else run.DeleteValue(AppName, false);
            }
            using var app = Registry.CurrentUser.CreateSubKey(AppKey);
            app.SetValue("NoAutostart", on ? 0 : 1, RegistryValueKind.DWord);
        }
        catch { /* sin permisos: se ignora */ }
    }

    protected override void ExitThreadCore()
    {
        _timer.Stop();
        _tray.Visible = false;
        _tray.Dispose();
        if (_hIcon != IntPtr.Zero) DestroyIcon(_hIcon);
        base.ExitThreadCore();
    }
}
