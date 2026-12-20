using System.Windows;
using System.Windows.Media;

namespace GimboCovery.App.Controls;

/// <summary>Kontrast nach WCAG 2.x: relative Leuchtdichte, Kontrastverhältnis, Mischen mit Deckkraft, lesbar machen.</summary>
public static class Contrast
{
    public static double Luminance(Color c)
    {
        static double Lin(byte v) { var s = v / 255d; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    /// <summary>Kontrastverhältnis (1 bis 21) zweier deckender Farben.</summary>
    public static double Ratio(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>Legt <paramref name="top"/> mit seiner Deckkraft auf die deckende Farbe <paramref name="bottom"/>.</summary>
    public static Color Over(Color top, Color bottom)
    {
        var a = top.A / 255d;
        byte Mix(byte t, byte b) => (byte)Math.Round(t * a + b * (1 - a));
        return Color.FromRgb(Mix(top.R, bottom.R), Mix(top.G, bottom.G), Mix(top.B, bottom.B));
    }

    public static Color WithAlpha(Color c, double opacity) => Color.FromArgb((byte)Math.Round(255 * Math.Clamp(opacity, 0, 1)), c.R, c.G, c.B);

    /// <summary>Dunkelt bzw. hellt die Farbe nur so weit ab, bis sie auf <paramref name="background"/> <paramref name="min"/>:1 erreicht; der Farbton bleibt erkennbar.</summary>
    public static Color Readable(Color color, Color background, double min) => Readable(color, _ => background, min);

    /// <summary>Hintergrund hängt von der Farbe ab (z. B. Chip in eigener Tönung); jede Stufe wird gegen ihren eigenen Hintergrund geprüft.</summary>
    public static Color Readable(Color color, Func<Color, Color> background, double min)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        if (Ratio(c, background(c)) >= min) return c;
        var toward = Luminance(background(c)) > 0.18 ? Colors.Black : Colors.White;
        for (var t = 0.02; t <= 1.0001; t += 0.02)
        {
            byte Mix(byte from, byte to) => (byte)Math.Round(from + (to - from) * t);
            var x = Color.FromRgb(Mix(c.R, toward.R), Mix(c.G, toward.G), Mix(c.B, toward.B));
            if (Ratio(x, background(x)) >= min) return x;
        }
        return toward;
    }
}

/// <summary>
/// Alle design- und akzentabhängigen Farben. Die Pinsel bleiben dieselben Objekte, nur ihre Farbe wechselt: wer einen hält,
/// zeigt das neue Design ohne neue Bindung. Text mindestens 4,5:1 gegen Karte, Grund und eigene Tönung, Flächen und Symbole 3:1.
/// </summary>
public static class ThemeBrushes
{
    // Ungünstigste Unterlagen je Design (im Dunklen die helleren Zeilen und Pillen); Karten werden zusätzlich geprüft.
    /// <summary>Fester Seitengrund im hellen Design statt Mica.</summary>
    public static readonly Color LightGround = Color.FromRgb(0xE9, 0xEC, 0xF0);
    private static readonly Color LightBase = LightGround, LightCard = Colors.White;
    private static readonly Color DarkBase = Color.FromRgb(0x33, 0x33, 0x33), DarkCard = Color.FromRgb(0x2B, 0x2B, 0x2B);

    /// <summary>Etwas über 4,5:1 als Puffer für Rundung und schwankenden Untergrund.</summary>
    public const double TextMin = 4.6;

    /// <summary>WCAG 1.4.11: 3:1 für Symbole, Balken, Ringe.</summary>
    public const double GraphicMin = 3.0;

    /// <summary>Deckkraft der getönten Flächen hinter Text (Chips, Abzeichen).</summary>
    public const double ChipTint = 0.18;

    private static readonly (string Light, string Dark) OkHex = ("#116329", "#56D364");
    private static readonly (string Light, string Dark) WarnHex = ("#7D4E00", "#E3B341");
    private static readonly (string Light, string Dark) ErrHex = ("#B42318", "#FF7B72");
    private static readonly (string Light, string Dark) InfoHex = ("#0550AE", "#79B8FF");
    private static readonly (string Light, string Dark) PurpleHex = ("#6639BA", "#C297FF");
    private static readonly (string Light, string Dark) NeutralHex = ("#4B535D", "#AEB7C1");
    private static readonly (string Light, string Dark) OrangeHex = ("#953800", "#FFA657");
    private static readonly (string Light, string Dark) AccentTextHex = ("#006B73", "#6BE6EE");

    // Flächen für Diagramme, Ringe, Balken, Symbolkreise; Index 0 ist die Akzentfarbe der App.
    private static readonly (string Light, string Dark)[] SeriesHex =
    [
        ("#007C85", "#60CDFF"), // Ersatz, falls die Akzent-Ressource fehlt
        ("#7C3AED", "#A78BFA"),
        ("#B45309", "#FBBF24"),
        ("#DB2777", "#F472B6"),
        ("#15803D", "#4ADE80"),
        ("#0F766E", "#2DD4BF"),
        ("#64748B", "#94A3B8"),
        ("#DC2626", "#F87171"),
    ];

    private static SolidColorBrush New() => new(Colors.Gray);

    public static readonly SolidColorBrush Ok = New(), Warn = New(), Err = New(), Info = New(), Purple = New(), Neutral = New(), Orange = New(), AccentText = New();

    // WPF-UI-Schriftfarben als feste Pinsel für Code, der Pinsel speichert.
    public static readonly SolidColorBrush TextPrimary = New(), TextSecondary = New(), TextTertiary = New();

    public static readonly SolidColorBrush[] Series = SeriesHex.Select(_ => New()).ToArray();

    private static bool _hooked;
    private static int _sinceSweep;
    private static readonly List<(WeakReference<SolidColorBrush> Target, SolidColorBrush Source, Func<Color, Color> Make)> Derived = [];

    /// <summary>Für Steuerelemente, die ihre Formen selbst zeichnen.</summary>
    public static event Action? Changed;

    public static bool IsLight =>
        Wpf.Ui.Appearance.ApplicationThemeManager.GetAppTheme() == Wpf.Ui.Appearance.ApplicationTheme.Light;

    /// <summary>Ungünstigste Unterlage für Text im aktuellen Design.</summary>
    public static Color Base => IsLight ? LightBase : DarkBase;

    public static Color Card => IsLight ? LightCard : DarkCard;

    static ThemeBrushes() => Refresh();

    /// <summary>Hängt sich einmal an den Designwechsel von WPF-UI.</summary>
    public static void Ensure()
    {
        if (_hooked) return;
        _hooked = true;
        Wpf.Ui.Appearance.ApplicationThemeManager.Changed += (_, _) => Refresh();
        Refresh();
    }

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static Color Res(string key, Color fallback) =>
        Application.Current?.TryFindResource(key) switch
        {
            SolidColorBrush b => b.Color,
            Color c => c,
            _ => fallback,
        };

    /// <summary>Textfarbe mit 4,5:1 auch auf ihrer eigenen Tönung (Chip).</summary>
    public static Color TextOn(Color c) => Contrast.Readable(c, x => Contrast.Over(Contrast.WithAlpha(x, ChipTint), Base), TextMin);

    /// <summary>Symbolfarbe mit 3:1 auf ihrer eigenen Tönung (Symbolkreis).</summary>
    public static Color GraphicOn(Color c) => Contrast.Readable(c, x => Contrast.Over(Contrast.WithAlpha(x, ChipTint), Card), GraphicMin);

    public static void Refresh()
    {
        var light = IsLight;
        Color Pick((string Light, string Dark) p) => C(light ? p.Light : p.Dark);

        if (Application.Current is { } app) AdjustResources(app, light);

        Ok.Color = TextOn(Pick(OkHex));
        Warn.Color = TextOn(Pick(WarnHex));
        Err.Color = TextOn(Pick(ErrHex));
        Info.Color = TextOn(Pick(InfoHex));
        Purple.Color = TextOn(Pick(PurpleHex));
        Neutral.Color = TextOn(Pick(NeutralHex));
        Orange.Color = TextOn(Pick(OrangeHex));
        AccentText.Color = TextOn(Res("AccentTextFillColorPrimaryBrush", Pick(AccentTextHex)));

        TextPrimary.Color = Res("TextFillColorPrimaryBrush", light ? Color.FromArgb(0xE4, 0, 0, 0) : Colors.White);
        TextSecondary.Color = Res("TextFillColorSecondaryBrush", light ? Color.FromArgb(0x9E, 0, 0, 0) : Color.FromArgb(0xC5, 0xFF, 0xFF, 0xFF));
        TextTertiary.Color = Res("TextFillColorTertiaryBrush", TertiaryText(light));

        for (var i = 0; i < Series.Length; i++)
            Series[i].Color = GraphicOn(i == 0 ? Res("AccentFillColorDefaultBrush", Pick(SeriesHex[0])) : Pick(SeriesHex[i]));

        lock (Derived)
        {
            Derived.RemoveAll(d => !d.Target.TryGetTarget(out _));
            foreach (var (target, source, make) in Derived)
                if (target.TryGetTarget(out var t)) t.Color = make(source.Color);
        }

        UiTheme.Apply();
        Changed?.Invoke();
    }

    /// <summary>WPF-UI-Tertiärschrift ist im Hellen zu blass (≈ 3,3:1); Ersatz erreicht 4,5:1 auf Grund, Karten und Pillen.</summary>
    private static Color TertiaryText(bool light) => light ? Color.FromArgb(0xAC, 0, 0, 0) : Color.FromArgb(0x96, 0xFF, 0xFF, 0xFF);

    /// <summary>
    /// Bessert WPF-UI-Ressourcen nach; muss nach jedem Designwechsel laufen, weil WPF-UI sie neu schreibt. Im Hellen wird die
    /// Akzentfläche abgedunkelt, bis weiße Schrift 4,5:1 erreicht (Windows-Akzentfarben sind oft zu hell).
    /// </summary>
    private static void AdjustResources(Application app, bool light)
    {
        var tertiary = new SolidColorBrush(TertiaryText(light));
        tertiary.Freeze();
        app.Resources["TextFillColorTertiaryBrush"] = tertiary;

        // WPF-UI legt im Hellen fast weiße Karten auf Mica (≈ 1,05:1), Karten, Felder und Umrisse verschwinden;
        // daher fester Grauton als Grund, deckende Karten, sichtbare Rahmen, kräftigere Schrift.
        foreach (var (key, brush) in LightOverrides)
            if (ReferenceEquals(app.Resources[key], brush)) app.Resources.Remove(key);
        LightOverrides.Clear();
        if (light)
        {
            void Put(string key, Brush b)
            {
                b.Freeze();
                app.Resources[key] = b;
                LightOverrides.Add((key, b));
            }
            void Solid(string key, Color c) => Put(key, new SolidColorBrush(c));
            Solid("ApplicationBackgroundBrush", LightGround);
            Solid("CardBackgroundFillColorDefaultBrush", Colors.White);
            Solid("CardBackgroundFillColorSecondaryBrush", Color.FromRgb(0xF6, 0xF7, 0xF9));
            Solid("CardStrokeColorDefaultBrush", Color.FromRgb(0xCF, 0xD4, 0xDB));
            Solid("CardStrokeColorDefaultSolidBrush", Color.FromRgb(0xCF, 0xD4, 0xDB));
            Solid("DividerStrokeColorDefaultBrush", Color.FromRgb(0xD9, 0xDD, 0xE2));
            Solid("ControlStrokeColorDefaultBrush", Color.FromArgb(0x2C, 0, 0, 0));
            Solid("ControlStrokeColorSecondaryBrush", Color.FromArgb(0x50, 0, 0, 0));
            Solid("SurfaceStrokeColorDefaultBrush", Color.FromArgb(0x30, 0, 0, 0));
            Solid("TextFillColorPrimaryBrush", Color.FromArgb(0xF5, 0, 0, 0));
            Solid("TextFillColorSecondaryBrush", Color.FromArgb(0xCC, 0, 0, 0));
            // Felder und Knöpfe von WPF-UI wären auf weißer Karte unsichtbar.
            Solid("ControlFillColorDefaultBrush", Color.FromRgb(0xF7, 0xF8, 0xFA));
            Solid("ControlFillColorSecondaryBrush", Color.FromRgb(0xEE, 0xF0, 0xF3));
            Solid("ControlFillColorInputActiveBrush", Colors.White);
            Solid("SubtleFillColorSecondaryBrush", Color.FromArgb(0x10, 0, 0, 0));
            Solid("SubtleFillColorTertiaryBrush", Color.FromArgb(0x0A, 0, 0, 0));
            // Umriss-Verlauf von WPF-UI behalten, nur doppelt so kräftig.
            foreach (var key in new[] { "ControlElevationBorderBrush", "TextControlElevationBorderBrush" })
                if (app.TryFindResource(key) is LinearGradientBrush g)
                {
                    var copy = g.Clone();
                    foreach (var stop in copy.GradientStops) stop.Color = Color.FromArgb((byte)Math.Min(255, stop.Color.A * 2), stop.Color.R, stop.Color.G, stop.Color.B);
                    Put(key, copy);
                }
        }

        // Eigene Akzentflächen vom letzten Mal entfernen, sonst blieben sie im Dunklen stehen.
        foreach (var (key, brush) in AccentOverrides)
            if (ReferenceEquals(app.Resources[key], brush)) app.Resources.Remove(key);
        AccentOverrides.Clear();
        if (!light) return;
        if (app.TryFindResource("AccentFillColorDefaultBrush") is not SolidColorBrush fill) return;
        var onAccent = (app.TryFindResource("TextOnAccentFillColorPrimaryBrush") as SolidColorBrush)?.Color ?? Colors.White;
        if (Contrast.Ratio(onAccent, fill.Color) >= TextMin) return;
        var dark = Contrast.Readable(fill.Color, onAccent, TextMin);
        void Set(string key, double opacity)
        {
            var b = new SolidColorBrush(Contrast.WithAlpha(dark, opacity));
            b.Freeze();
            app.Resources[key] = b;
            AccentOverrides.Add((key, b));
        }
        Set("AccentFillColorDefaultBrush", 1);
        Set("AccentFillColorSecondaryBrush", 0.9);
        Set("AccentFillColorTertiaryBrush", 0.8);
        // Akzentknöpfe (Appearance="Primary") haben eigene Schlüssel.
        Set("AccentButtonBackground", 1);
        Set("AccentButtonBackgroundPointerOver", 0.9);
        Set("AccentButtonBackgroundPressed", 0.8);
    }

    private static readonly List<(string Key, Brush Brush)> AccentOverrides = [];
    private static readonly List<(string Key, Brush Brush)> LightOverrides = [];

    /// <summary>Pinsel aus <paramref name="source"/>, beim Designwechsel neu berechnet; schwach gehalten, außerhalb des UI-Threads fest.</summary>
    public static SolidColorBrush Derive(Brush? source, Func<Color, Color> make)
    {
        var src = source as SolidColorBrush ?? new SolidColorBrush(Colors.Gray);
        var b = new SolidColorBrush(make(src.Color));
        if (Application.Current?.Dispatcher.CheckAccess() != true)
        {
            b.Freeze();
            return b;
        }
        lock (Derived)
        {
            if (++_sinceSweep >= 256)
            {
                _sinceSweep = 0;
                Derived.RemoveAll(d => !d.Target.TryGetTarget(out _));
            }
            Derived.Add((new WeakReference<SolidColorBrush>(b), src, make));
        }
        return b;
    }

    public static SolidColorBrush Tint(Brush? source, double opacity) => Derive(source, c => Contrast.WithAlpha(c, opacity));

    /// <summary>Schrift mit 4,5:1 auf der eigenen Tönung.</summary>
    public static SolidColorBrush ReadableText(Brush? source, double tint) =>
        Derive(source, c => Contrast.Readable(c, Contrast.Over(Contrast.WithAlpha(c, tint), Base), TextMin));

    /// <summary>Symbol mit 3:1 auf der eigenen Tönung.</summary>
    public static SolidColorBrush ReadableGraphic(Brush? source, double tint) =>
        Derive(source, c => Contrast.Readable(c, Contrast.Over(Contrast.WithAlpha(c, tint), Card), GraphicMin));
}
