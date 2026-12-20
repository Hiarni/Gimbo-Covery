using System.Windows;
using System.Windows.Media;

namespace GimboCovery.App.Controls;

public enum UiTone
{
    Accent,
    Ok,
    Info,
    Warn,
    Error,
    Neutral,
    Purple,
    Orange,
}

/// <summary>
/// Farben der Ui-Bausteine als Anwendungs-Ressourcen: „Ui.{Ton}“ (Text, Symbol), „.Fill“ (getönter Grund), „.Stroke“ (Rahmen).
/// Nur per DynamicResource bzw. SetResourceReference nutzen, sonst zieht der Designwechsel nicht nach.
/// </summary>
public static class UiTheme
{
    public static string Key(UiTone tone) => "Ui." + tone;

    public static string FillKey(UiTone tone) => "Ui." + tone + ".Fill";

    public static string StrokeKey(UiTone tone) => "Ui." + tone + ".Stroke";

    public static void Ensure() => ThemeBrushes.Ensure();

    public static Color ToneColor(UiTone tone) => tone switch
    {
        UiTone.Accent => ThemeBrushes.AccentText.Color,
        UiTone.Ok => ThemeBrushes.Ok.Color,
        UiTone.Info => ThemeBrushes.Info.Color,
        UiTone.Warn => ThemeBrushes.Warn.Color,
        UiTone.Error => ThemeBrushes.Err.Color,
        UiTone.Purple => ThemeBrushes.Purple.Color,
        UiTone.Orange => ThemeBrushes.Orange.Color,
        _ => ThemeBrushes.Neutral.Color,
    };

    private static SolidColorBrush Brush(Color c, byte alpha)
    {
        var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    /// <summary>Erst nach den Grundfarben in <see cref="ThemeBrushes.Refresh"/> aufrufen.</summary>
    internal static void Apply()
    {
        if (Application.Current is not { } app) return;
        var light = ThemeBrushes.IsLight;
        // Im Hellen kräftiger getönt, sonst kaum vom Weiß der Karte zu unterscheiden.
        var fill = (byte)Math.Round(255 * (light ? 0.13 : 0.16));
        var stroke = light ? (byte)0x66 : (byte)0x5C;
        foreach (var tone in Enum.GetValues<UiTone>())
        {
            var c = ToneColor(tone);
            app.Resources[Key(tone)] = Brush(c, 0xFF);
            app.Resources[FillKey(tone)] = Brush(c, fill);
            app.Resources[StrokeKey(tone)] = Brush(c, stroke);
        }
        // WPF-UI-Danger (#F44336) gibt weißer Schrift nur 3,7:1; Windows-Rot erreicht 5,7:1, alle Stufen über 4,5:1.
        app.Resources["Ui.DangerButton"] = Brush(Color.FromRgb(0xC4, 0x2B, 0x1C), 0xFF);
        app.Resources["Ui.DangerButtonHover"] = Brush(Color.FromRgb(0xB7, 0x28, 0x1A), 0xFF);
        app.Resources["Ui.DangerButtonPressed"] = Brush(Color.FromRgb(0xA4, 0x24, 0x18), 0xFF);
        // Im Hellen fester Grund, damit weiße Karten sich abheben; im Dunklen bleibt Mica sichtbar.
        app.Resources["Ui.WindowGround"] = light ? Brush(ThemeBrushes.LightGround, 0xFF) : Brush(Colors.Transparent, 0);
        app.Resources["Ui.Overlay"] = Brush(light ? Color.FromRgb(0xF7, 0xF9, 0xFB) : Color.FromRgb(0x1B, 0x1F, 0x27), 0xE6);
        app.Resources["Ui.OverlayText"] = Brush(light ? Color.FromRgb(0x1F, 0x23, 0x28) : Color.FromRgb(0xF0, 0xF3, 0xF6), 0xFF);
        app.Resources["Ui.OverlaySubtext"] = Brush(light ? Color.FromRgb(0x4B, 0x53, 0x5D) : Color.FromRgb(0xC9, 0xD1, 0xD9), 0xFF);
    }
}
