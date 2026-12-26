// Instalación por usuario (sin permisos de administrador):
//   %LOCALAPPDATA%\Programs\XboxBatteryTray\XboxBatteryTray.exe
//   + acceso directo en el menú Inicio
//   + inicio con Windows (HKCU\...\Run)
//   + entrada en Configuración > Aplicaciones para desinstalar

using System.Diagnostics;
using Microsoft.Win32;
using static Lang;

static class Installer
{
    public const string DisplayName = "Batería Mando Xbox";
    public const string ExeName = "XboxBatteryTray.exe";
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string RunValue = "XboxBatteryTray";
    public const string AppKey = @"Software\XboxBatteryTray";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\XboxBatteryTray";

    public static string InstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "XboxBatteryTray");

    static string InstalledExe => Path.Combine(InstallDir, ExeName);

    static string ShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), DisplayName + ".lnk");

    public static bool IsInstalledCopy =>
        string.Equals(Path.GetDirectoryName(Environment.ProcessPath)?.TrimEnd('\\'),
                      InstallDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// Pregunta si instalar. Devuelve true si el programa debe terminar aquí.
    public static bool OfferInstall()
    {
        bool update = File.Exists(InstalledExe);
        var r = MessageBox.Show(
            (update ? T("Ya hay una versión instalada. ¿Quieres reemplazarla por esta?\n\n",
                        "A version is already installed. Do you want to replace it with this one?\n\n")
                    : T("¿Quieres instalar " + DisplayName + " en este PC?\n\n",
                        "Do you want to install " + DisplayName + " on this PC?\n\n")) +
            T("• Se copiará a tu carpeta de programas.\n" +
              "• Aparecerá en el menú Inicio.\n" +
              "• Se iniciará sola con Windows.\n" +
              "• Podrás desinstalarla desde Configuración > Aplicaciones.\n\n" +
              "Sí = instalar     No = solo abrirla esta vez",
              "• It will be copied to your programs folder.\n" +
              "• It will appear in the Start menu.\n" +
              "• It will start with Windows.\n" +
              "• You can uninstall it from Settings > Apps.\n\n" +
              "Yes = install     No = just open it this once"),
            DisplayName, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);

        if (r == DialogResult.Cancel) return true;
        if (r == DialogResult.No) return false;

        try
        {
            Install();
            MessageBox.Show(
                T(DisplayName + " se ha instalado y ya está funcionando.\n\n" +
                  "Su icono está junto al reloj. Si no lo ves, pulsa la flechita ^ de la barra de tareas.\n\n" +
                  "Ya puedes borrar el archivo que has usado para instalarla.",
                  DisplayName + " is installed and running.\n\n" +
                  "Its icon is next to the clock. If you can't see it, click the ^ arrow on the taskbar.\n\n" +
                  "You can now delete the file you used to install it."),
                DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(T("No se pudo instalar:\n\n", "Could not install:\n\n") + ex.Message, DisplayName,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        return true;
    }

    static void Install()
    {
        StopOtherInstances();

        Directory.CreateDirectory(InstallDir);
        File.Copy(Environment.ProcessPath!, InstalledExe, overwrite: true);

        using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
            run.SetValue(RunValue, $"\"{InstalledExe}\"");
        using (var app = Registry.CurrentUser.CreateSubKey(AppKey))
            app.SetValue("NoAutostart", 0, RegistryValueKind.DWord);

        CreateShortcut();

        using (var u = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            u.SetValue("DisplayName", DisplayName);
            u.SetValue("DisplayVersion", Application.ProductVersion.Split('+')[0]);
            u.SetValue("Publisher", "Uso personal");
            u.SetValue("DisplayIcon", InstalledExe);
            u.SetValue("InstallLocation", InstallDir);
            u.SetValue("UninstallString", $"\"{InstalledExe}\" --uninstall");
            u.SetValue("NoModify", 1, RegistryValueKind.DWord);
            u.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            u.SetValue("EstimatedSize", (int)(new FileInfo(InstalledExe).Length / 1024), RegistryValueKind.DWord);
        }

        Process.Start(new ProcessStartInfo(InstalledExe) { UseShellExecute = true, WorkingDirectory = InstallDir });
    }

    public static void Uninstall()
    {
        var r = MessageBox.Show(T("¿Quieres desinstalar ", "Do you want to uninstall ") + DisplayName + "?", DisplayName,
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (r != DialogResult.Yes) return;

        StopOtherInstances();

        try
        {
            using (var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
                run?.DeleteValue(RunValue, false);
            Registry.CurrentUser.DeleteSubKeyTree(AppKey, false);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath);

            // El .exe no puede borrarse a sí mismo mientras se ejecuta:
            // se borra la carpeta unos segundos después de cerrarse.
            if (Directory.Exists(InstallDir))
            {
                Process.Start(new ProcessStartInfo("cmd.exe",
                    $"/c timeout /t 3 /nobreak >nul & rmdir /s /q \"{InstallDir}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetTempPath(),
                });
            }

            MessageBox.Show(DisplayName + T(" se ha desinstalado.", " has been uninstalled."), DisplayName,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(T("No se pudo desinstalar del todo:\n\n", "Could not uninstall completely:\n\n") + ex.Message, DisplayName,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    static void StopOtherInstances()
    {
        int me = Environment.ProcessId;
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName)))
        {
            try
            {
                if (p.Id == me) continue;
                p.Kill();
                p.WaitForExit(5000);
            }
            catch { }
            finally { p.Dispose(); }
        }
    }

    static void CreateShortcut()
    {
        try
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return;
            dynamic shell = Activator.CreateInstance(t)!;
            dynamic lnk = shell.CreateShortcut(ShortcutPath);
            lnk.TargetPath = InstalledExe;
            lnk.WorkingDirectory = InstallDir;
            lnk.IconLocation = InstalledExe + ",0";
            lnk.Description = T("Muestra la batería del mando Xbox en la bandeja", "Shows the Xbox controller battery in the tray");
            lnk.Save();
        }
        catch { /* sin acceso directo no pasa nada */ }
    }
}
