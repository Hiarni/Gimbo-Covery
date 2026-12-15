using System.Windows;

namespace GimboCovery.App.Behaviors;

/// <summary>
/// Hinweisfläche beim Hineinziehen: <c>DropHint.Enabled="True"</c> an der Seite setzt <c>IsDragOver</c>, solange Dateien
/// über ihr schweben; die Fläche (Stil „DropOverlay“) bindet daran.
/// </summary>
public static class DropHint
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(DropHint), new PropertyMetadata(false, OnEnabled));

    public static readonly DependencyProperty IsDragOverProperty = DependencyProperty.RegisterAttached(
        "IsDragOver", typeof(bool), typeof(DropHint), new PropertyMetadata(false));

    public static bool GetEnabled(DependencyObject d) => (bool)d.GetValue(EnabledProperty);
    public static void SetEnabled(DependencyObject d, bool value) => d.SetValue(EnabledProperty, value);
    public static bool GetIsDragOver(DependencyObject d) => (bool)d.GetValue(IsDragOverProperty);
    public static void SetIsDragOver(DependencyObject d, bool value) => d.SetValue(IsDragOverProperty, value);

    private static void OnEnabled(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement el || !(bool)e.NewValue) return;
        el.PreviewDragEnter += (_, a) => el.SetValue(IsDragOverProperty, a.Data.GetDataPresent(DataFormats.FileDrop));
        el.PreviewDragOver += (_, a) => el.SetValue(IsDragOverProperty, a.Data.GetDataPresent(DataFormats.FileDrop));
        // Wechsel zwischen inneren Elementen meldet auch „verlassen“: nur ausblenden, wenn die Maus wirklich draußen ist
        el.PreviewDragLeave += (_, a) =>
        {
            var p = a.GetPosition(el);
            if (p.X <= 0 || p.Y <= 0 || p.X >= el.ActualWidth || p.Y >= el.ActualHeight) el.SetValue(IsDragOverProperty, false);
        };
        el.PreviewDrop += (_, _) => el.SetValue(IsDragOverProperty, false);
    }
}
