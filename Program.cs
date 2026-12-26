// XboxBatteryTray
// Icono en la bandeja de Windows con la batería del mando Xbox (Bluetooth LE o adaptador inalámbrico oficial).
// - Se inicia solo con Windows (se puede desactivar desde el menú del icono).
// - Gris con "–" cuando el mando está apagado; al encenderlo muestra el nivel (sin notificaciones).
// - Avisa cuando la batería baja del 15 %.
//
// Bluetooth: lee la característica estándar Battery Level (0x2A19) del servicio Battery (0x180F).
// Adaptador inalámbrico Xbox: lee el informe de batería de Windows.Gaming.Input (XInput no lo da).
// En el mando solo escribe para activar las notificaciones de batería y, si se elige en el menú, el brillo de la luz (GipLed.cs).
//
// Modo prueba (sin icono): XboxBatteryTray.exe --test <archivo.txt>

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Gaming.Input;
using Windows.Storage.Streams;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--test")
            return Task.Run(() => TestAsync(args[1])).GetAwaiter().GetResult();

        ApplicationConfiguration.Initialize();

        if (args.Length == 1 && args[0] == "--uninstall")
        {
            Installer.Uninstall();
            return 0;
        }

        // Si no se está ejecutando desde la carpeta de instalación, ofrece instalar
        if (!Installer.IsInstalledCopy && Installer.OfferInstall())
            return 0;

        using var mutex = new Mutex(true, "XboxBatteryTray_UnaSolaInstancia", out bool first);
        if (!first) return 0; // ya se está ejecutando

        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        Application.Run(new TrayContext());
        return 0;
    }

    static async Task<int> TestAsync(string path)
    {
        var mon = new XboxBattery();
        await Task.Delay(2000); // Windows tarda un momento en listar los mandos del adaptador
        var (status, level) = await mon.CheckAsync();
        File.WriteAllText(path, $"{DateTime.Now:HH:mm:ss} estado={status} nivel={(level?.ToString() ?? "-")} modelo={mon.Model} conexion={mon.Link}");
        return 0;
    }
}

enum PadStatus { NotPaired, Off, On }

/// Busca el mando (Bluetooth o adaptador inalámbrico), sigue su conexión y lee la batería.
sealed class XboxBattery
{
    public event Action<PadStatus, int?>? Changed;
    /// Windows ha detectado un mando (también los que ya estaban al arrancar)
    public event Action? PadConnected;
    public string Model { get; private set; } = "Xbox";
    public PadLink Link { get; private set; }

    readonly SemaphoreSlim _gate = new(1, 1);
    BluetoothLEDevice? _dev;
    GattDeviceService? _svc;
    GattCharacteristic? _ch;
    int? _level;

    public XboxBattery()
    {
        try
        {
            // Al suscribirse, Windows empieza a listar los mandos y avisa de los que ya estaban conectados
            RawGameController.RawGameControllerAdded += (_, _) => { CheckSoon(); PadConnected?.Invoke(); };
            RawGameController.RawGameControllerRemoved += (_, _) => CheckSoon();
        }
        catch { /* sin Windows.Gaming.Input: queda solo Bluetooth */ }
    }

    // Da un momento al mando para terminar de conectarse antes de leer
    void CheckSoon() => _ = Task.Delay(2000).ContinueWith(_ => CheckAsync());

    public async Task<(PadStatus, int?)> CheckAsync()
    {
        await _gate.WaitAsync();
        try
        {
            var (status, level) = await ReadBluetoothAsync();

            if (status == PadStatus.On)
                (Model, Link) = (BluetoothModel(), PadLink.Bluetooth);

            // Sin dato por Bluetooth LE: prueba con los mandos que ve Windows (adaptador inalámbrico)
            if (level == null && await ReadWindowsPadAsync() is { } pad)
            {
                (status, level) = (PadStatus.On, pad.Level);
                (Model, Link) = PadModel.Identify(pad.Pid);
            }
            if (status != PadStatus.On) Link = PadLink.None;

            return Report(status, level);
        }
        finally
        {
            _gate.Release();
        }
    }

    static List<RawGameController> WirelessPads() => RawGameController.RawGameControllers
        .Where(c => c.HardwareVendorId == PadModel.MicrosoftVendorId && c.IsWireless).ToList();

    /// Modelo del mando conectado por Bluetooth, si Windows ya lo ha listado.
    static string BluetoothModel()
    {
        try
        {
            return WirelessPads().Select(c => PadModel.Identify(c.HardwareProductId))
                .FirstOrDefault(m => m.Link == PadLink.Bluetooth).Name ?? "Xbox";
        }
        catch { return "Xbox"; }
    }

    /// Mando inalámbrico listado por Windows y su batería; null si no hay ninguno.
    static async Task<(int Pid, int? Level)?> ReadWindowsPadAsync()
    {
        try
        {
            for (int attempt = 0; ; attempt++)
            {
                var pads = WirelessPads();
                if (pads.Count == 0) return null;

                foreach (var c in pads)
                {
                    var r = c.TryGetBatteryReport();
                    if (r?.RemainingCapacityInMilliwattHours is int rem && r.FullChargeCapacityInMilliwattHours is int full && full > 0)
                        return (c.HardwareProductId, Math.Clamp((int)Math.Round(rem * 100.0 / full), 0, 100));
                }

                // Recién encendido, el mando puede tardar unos segundos en informar de la batería
                if (attempt == 4) return (pads[0].HardwareProductId, null);
                await Task.Delay(1000);
            }
        }
        catch
        {
            return null;
        }
    }

    async Task<(PadStatus Status, int? Level)> ReadBluetoothAsync()
    {
        try
        {
            if (_dev == null)
            {
                var found = await WithTimeout(DeviceInformation.FindAllAsync(
                    BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)), 10000);
                var info = found?.FirstOrDefault(d => d.Name.Contains("Xbox", StringComparison.OrdinalIgnoreCase));
                if (info == null) return (PadStatus.NotPaired, null);

                _dev = await WithTimeout(BluetoothLEDevice.FromIdAsync(info.Id), 10000);
                if (_dev == null) return (PadStatus.Off, null);
                _dev.ConnectionStatusChanged += OnConnectionChanged;
            }

            if (_dev.ConnectionStatus != BluetoothConnectionStatus.Connected)
            {
                DropBattery();
                return (PadStatus.Off, null);
            }

            if (_ch == null)
            {
                var sr = await WithTimeout(_dev.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Uncached), 10000);
                if (sr == null || sr.Status != GattCommunicationStatus.Success || sr.Services.Count == 0)
                    return (PadStatus.On, _level);
                _svc = sr.Services[0];

                var cr = await WithTimeout(_svc.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Uncached), 10000);
                if (cr == null || cr.Status != GattCommunicationStatus.Success || cr.Characteristics.Count == 0)
                {
                    DropBattery();
                    return (PadStatus.On, _level);
                }
                _ch = cr.Characteristics[0];
                _ch.ValueChanged += OnBatteryNotify;
                try
                {
                    await _ch.WriteClientCharacteristicConfigurationDescriptorAsync(
                        GattClientCharacteristicConfigurationDescriptorValue.Notify);
                }
                catch { /* sin notificaciones: queda la lectura periódica */ }
            }

            var rr = await WithTimeout(_ch.ReadValueAsync(BluetoothCacheMode.Uncached), 8000);
            if (rr != null && rr.Status == GattCommunicationStatus.Success && rr.Value is { Length: > 0 })
                _level = Parse(rr.Value);
            else
                DropBattery(); // se volverá a pedir en la próxima comprobación

            return (PadStatus.On, _level);
        }
        catch
        {
            DropBattery();
            return (PadStatus.Off, null);
        }
    }

    void OnConnectionChanged(BluetoothLEDevice sender, object args)
    {
        if (sender.ConnectionStatus == BluetoothConnectionStatus.Connected)
        {
            CheckSoon();
        }
        else
        {
            // Puede quedar otro mando conectado por el adaptador, así que se vuelve a comprobar todo
            _ = Task.Run(CheckAsync);
        }
    }

    void OnBatteryNotify(GattCharacteristic sender, GattValueChangedEventArgs args)
    {
        if (args.CharacteristicValue is { Length: > 0 })
        {
            _level = Parse(args.CharacteristicValue);
            Report(PadStatus.On, _level);
        }
    }

    void DropBattery()
    {
        if (_ch != null) _ch.ValueChanged -= OnBatteryNotify;
        _ch = null;
        _svc?.Dispose();
        _svc = null;
        _level = null;
    }

    (PadStatus, int?) Report(PadStatus s, int? level)
    {
        Changed?.Invoke(s, level);
        return (s, level);
    }

    static int Parse(IBuffer buf)
    {
        var b = new byte[buf.Length];
        DataReader.FromBuffer(buf).ReadBytes(b);
        return Math.Clamp((int)b[0], 0, 100);
    }

    static async Task<T?> WithTimeout<T>(Windows.Foundation.IAsyncOperation<T> op, int ms) where T : class
    {
        var task = op.AsTask();
        if (await Task.WhenAny(task, Task.Delay(ms)) == task) return await task;
        try { op.Cancel(); } catch { }
        return null;
    }
}

/// El icono de la bandeja y su menú.
sealed class TrayContext : ApplicationContext
{
    const string RunKey = Installer.RunKey;
    const string AppKey = Installer.AppKey;
    const string AppName = Installer.RunValue;
    const int LowLevel = 15;

    readonly SynchronizationContext _ui;
    readonly NotifyIcon _tray;
    readonly ToolStripMenuItem _header, _autostart, _led;
    readonly System.Windows.Forms.Timer _timer;
    readonly XboxBattery _mon = new();

    PadStatus? _status;
    int? _level;
    bool _lowWarned;
    IntPtr _hIcon;

    public TrayContext()
    {
        _ui = SynchronizationContext.Current!;

        _header = new ToolStripMenuItem("Buscando mando...") { Enabled = false };
        _autostart = new ToolStripMenuItem("Iniciar con Windows") { CheckOnClick = true };
        _autostart.Click += (_, _) => SetAutostart(_autostart.Checked);

        var menu = new ContextMenuStrip();
        menu.Items.Add(_header);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Actualizar ahora", null, (_, _) => _ = _mon.CheckAsync());
        _led = BuildLedMenu();
        menu.Items.Add(_led);
        menu.Items.Add(_autostart);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { ContextMenuStrip = menu, Visible = true, Text = "Mando Xbox: buscando..." };
        SetIcon(null, false);
        // Clic izquierdo: vuelve a leer la batería (sin notificación; el número se ve en el icono)
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) _ = _mon.CheckAsync();
        };

        InitAutostart();

        _mon.Changed += (s, l) => _ui.Post(_ => Apply(s, l), null);
        _mon.PadConnected += () => _ui.Post(_ => ApplySavedLed(), null);
        ApplySavedLed();

        // Comprobación periódica de respaldo (por si se pierde algún aviso de Windows)
        _timer = new System.Windows.Forms.Timer { Interval = 60_000 };
        _timer.Tick += (_, _) => _ = _mon.CheckAsync();
        _timer.Start();

        _ = _mon.CheckAsync();
    }

    void Apply(PadStatus s, int? level)
    {
        _status = s;
        _level = s == PadStatus.On ? level : null;

        // Sin avisos al conectar/desconectar: el nivel se ve en el icono.
        // Solo se avisa una vez cuando la batería baja del 15 %.
        if (s == PadStatus.On && _level is int lv)
        {
            if (lv <= LowLevel && !_lowWarned)
            {
                _lowWarned = true;
                _tray.ShowBalloonTip(6000, "Batería baja", $"Al mando Xbox le queda un {lv} %. Cambia las pilas o cárgalo.", ToolTipIcon.Warning);
            }
            else if (lv > LowLevel + 5)
            {
                _lowWarned = false;
            }
        }

        // La luz solo se puede cambiar con el mando conectado por el adaptador
        _led.Enabled = s == PadStatus.On && _mon.Link == PadLink.Adapter;
        _led.Text = _led.Enabled ? "Luz del mando" : "Luz del mando (solo con adaptador)";

        string text = StatusText();
        _header.Text = text;
        _tray.Text = text.Length > 63 ? text[..63] : text;
        SetIcon(_level, s == PadStatus.On);
    }

    string StatusText() => _status switch
    {
        PadStatus.On when _level is int lv => $"{PadText()}: {lv} %" + (_mon.Link == PadLink.Adapter ? " aprox." : ""),
        PadStatus.On => $"{PadText()}: leyendo batería...",
        PadStatus.Off => "Mando Xbox apagado",
        PadStatus.NotPaired => "No hay ningún mando Xbox conectado",
        _ => "Buscando mando...",
    };

    string PadText() => $"Mando {_mon.Model}" + _mon.Link switch
    {
        PadLink.Adapter => " (adaptador)",
        PadLink.Bluetooth => " (Bluetooth)",
        _ => "",
    };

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
                     : level <= LowLevel ? Color.FromArgb(196, 43, 28)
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

    // ---------- Luz del mando (solo con el adaptador inalámbrico) ----------

    const string LedValue = "LedLevel";

    ToolStripMenuItem BuildLedMenu()
    {
        var root = new ToolStripMenuItem("Luz del mando (solo con adaptador)") { Enabled = false };
        int? saved = SavedLed();
        foreach (var (name, level) in new[] { ("Apagada", 0), ("Muy baja", 6), ("Baja", 12), ("Normal", 20), ("Alta", 30), ("Máxima", GipLed.MaxLevel) })
        {
            var item = new ToolStripMenuItem(name) { Checked = saved == level };
            item.Click += (_, _) =>
            {
                foreach (ToolStripMenuItem other in root.DropDownItems) other.Checked = other == item;
                try
                {
                    using var k = Registry.CurrentUser.CreateSubKey(AppKey);
                    k.SetValue(LedValue, level, RegistryValueKind.DWord);
                }
                catch { /* sin permisos: vale solo para ahora */ }
                Task.Run(() => GipLed.SetAll(level));
            };
            root.DropDownItems.Add(item);
        }
        return root;
    }

    static int? SavedLed()
    {
        using var k = Registry.CurrentUser.OpenSubKey(AppKey);
        return k?.GetValue(LedValue) as int?;
    }

    /// El mando olvida el brillo al apagarse: se repite al conectar. Si nunca se ha elegido, no se toca.
    static async void ApplySavedLed()
    {
        if (SavedLed() == null) return;
        await Task.Delay(2000);
        if (SavedLed() is int level) await Task.Run(() => GipLed.SetAll(level));
    }

    // ---------- Inicio con Windows ----------

    void InitAutostart()
    {
        bool disabled = false;
        using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
            disabled = (k?.GetValue("NoAutostart") as int?) == 1;

        // La copia instalada se registra sola en el arranque (salvo que se haya desactivado);
        // una copia suelta solo lo hace si se marca a mano en el menú.
        if (Installer.IsInstalledCopy && !disabled) SetAutostart(true);

        string? current;
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey))
            current = run?.GetValue(AppName) as string;
        _autostart.Checked = string.Equals(current?.Trim('"'), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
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
