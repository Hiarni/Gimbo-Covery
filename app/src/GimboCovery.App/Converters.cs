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

/// <summary>RadioButton an einer Aufzählung: IsChecked = (Wert == Parameter), beim Anklicken zurück der Parameter.</summary>
public sealed class EqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && parameter is string s ? (targetType.IsEnum ? Enum.Parse(targetType, s) : System.Convert.ChangeType(s, targetType, CultureInfo.InvariantCulture)) : Binding.DoNothing;
}

public sealed class UpperConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => (value as string)?.ToUpper(culture) ?? "";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}
