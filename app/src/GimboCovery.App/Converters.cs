using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace GimboCovery.App;

public sealed class BoolVisConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Shown(value) ^ Invert ? Visibility.Visible : Visibility.Collapsed;

    // true, Zahl über 0, nicht leerer Text oder irgendein Objekt (z. B. ein Bild) = sichtbar
    private static bool Shown(object? value) => value switch
    {
        null => false,
        bool b => b,
        int i => i > 0,
        string s => s.Length > 0,
        _ => true,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class NotConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>Für RadioButtons an einer Aufzählung: IsChecked = Wert == Parameter; beim Anklicken den Parameter zurück.</summary>
public sealed class EqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && parameter is string s ? (targetType.IsEnum ? Enum.Parse(targetType, s) : s) : Binding.DoNothing;
}

public sealed class TextVisConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}
