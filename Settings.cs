// Ajustes del usuario, guardados en HKCU\Software\XboxBatteryTray.

using Microsoft.Win32;

static class Settings
{
    /// Porcentaje del aviso de batería baja (0 = no avisar)
    public static int LowLevel { get => Int("LowLevel") ?? 15; set => Set("LowLevel", value); }
    /// Brillo elegido para la luz (null = nunca se ha tocado)
    public static int? LedLevel { get => Int("LedLevel"); set => Set("LedLevel", value); }
    public static bool LedBlinkLow { get => Int("LedBlinkLow") != 0; set => Set("LedBlinkLow", value ? 1 : 0); }
    public static bool Night { get => Int("Night") == 1; set => Set("Night", value ? 1 : 0); }
    public static int NightFrom { get => Int("NightFrom") ?? 22; set => Set("NightFrom", value); }
    public static int NightTo { get => Int("NightTo") ?? 8; set => Set("NightTo", value); }
    public static int NightLevel { get => Int("NightLevel") ?? 0; set => Set("NightLevel", value); }
    /// "es", "en" o "" (el idioma de Windows)
    public static string Language { get => Str("Language") ?? ""; set => Set("Language", value); }
    public static bool CheckUpdates { get => Int("CheckUpdates") != 0; set => Set("CheckUpdates", value ? 1 : 0); }
    /// Última versión de la que ya se ha avisado
    public static string? NotifiedVersion { get => Str("NotifiedVersion"); set => Set("NotifiedVersion", value); }
    public static string? Drain { get => Str("Drain"); set => Set("Drain", value); }

    static object? Get(string name)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Installer.AppKey);
            return k?.GetValue(name);
        }
        catch { return null; }
    }

    static int? Int(string name) => Get(name) as int?;
    static string? Str(string name) => Get(name) as string;

    static void Set(string name, object? value)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Installer.AppKey);
            if (value == null) k.DeleteValue(name, false);
            else k.SetValue(name, value, value is int ? RegistryValueKind.DWord : RegistryValueKind.String);
        }
        catch { /* sin permisos: el ajuste no se guarda */ }
    }
}
