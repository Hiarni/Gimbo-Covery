using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Wpf.Ui.Controls;

namespace GimboCovery.App.Controls;

/// <summary>Farbe über den Namen einer Ressource (auch gebunden); folgt anders als ein gebundener Pinsel dem Designwechsel.</summary>
public static class Tint
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached("Key", typeof(string), typeof(Tint), new PropertyMetadata(null, OnChanged));

    public static string? GetKey(DependencyObject o) => (string?)o.GetValue(KeyProperty);
    public static void SetKey(DependencyObject o, string? value) => o.SetValue(KeyProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe || e.NewValue is not string key) return;
        fe.SetResourceReference(fe switch
        {
            Shape => Shape.FillProperty,
            Meter => Meter.FillProperty,
            Border => Border.BackgroundProperty,
            IconElement => IconElement.ForegroundProperty,
            _ => System.Windows.Controls.TextBlock.ForegroundProperty,
        }, key);
    }
}
