// XboxBatteryTray
// Icono en la bandeja de Windows con la batería de los mandos Xbox (Bluetooth LE o adaptador inalámbrico oficial).
//
//   PadMonitor    busca los mandos y lee su batería
//   PadModel      identifica el modelo y la conexión
//   DrainTracker  calcula el tiempo restante
//   GipPads       luz de los mandos del adaptador
//   LedPolicy     decide cómo debe estar la luz
//   TrayContext   icono, menú y avisos
//   Updater       avisa de versiones nuevas
//   Installer     instalación y desinstalación
//
// Modo prueba (sin icono): XboxBatteryTray.exe --test <archivo.txt>

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--test")
            return Task.Run(() => TestAsync(args[1])).GetAwaiter().GetResult();

        ApplicationConfiguration.Initialize();
        Lang.Load();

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
        var mon = new PadMonitor();
        await Task.Delay(2000); // Windows tarda un momento en listar los mandos del adaptador
        var s = await mon.CheckAsync();
        File.WriteAllLines(path, s.Pads
            .Select(p => $"modelo={p.Model} conexion={p.Link} nivel={(p.Level?.ToString() ?? "-")}")
            .Prepend($"{DateTime.Now:HH:mm:ss} mandos={s.Pads.Count} emparejados={s.AnyPaired}"));
        return 0;
    }
}
