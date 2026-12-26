// Textos en castellano e inglés.

using System.Globalization;

static class Lang
{
    public static bool English { get; private set; }

    /// Aplica el idioma elegido; sin elegir, castellano si Windows está en castellano, catalán, gallego o euskera.
    public static void Load() => English = Settings.Language switch
    {
        "es" => false,
        "en" => true,
        _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is not ("es" or "ca" or "gl" or "eu"),
    };

    public static string T(string es, string en) => English ? en : es;
}
