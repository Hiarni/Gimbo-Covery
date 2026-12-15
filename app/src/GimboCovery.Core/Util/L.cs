using System.Globalization;

namespace GimboCovery.Core.Util;

public enum UiLanguage
{
    Auto,
    German,
    English,
}

public static class L
{
    private static readonly CultureInfo DeCulture = CultureInfo.GetCultureInfo("de-AT");
    private static readonly CultureInfo EnCulture = CultureInfo.GetCultureInfo("en-GB");

    // Sprache des Systems beim Start merken: das Programm stellt die Thread-Kultur danach selbst um,
    // eine spätere Abfrage würde sonst die eigene Einstellung statt der Windows-Sprache liefern.
    private static readonly bool SystemGerman = DetectSystem();

    public static bool German { get; private set; } = SystemGerman;

    public static CultureInfo Culture => German ? DeCulture : EnCulture;

    public static string T(string de, string en) => German ? de : en;

    public static void Set(UiLanguage lang) => German = lang switch
    {
        UiLanguage.German => true,
        UiLanguage.English => false,
        _ => Detect(),
    };

    public static bool Detect() => SystemGerman;

    private static bool DetectSystem()
    {
        try { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("de", StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }
}
