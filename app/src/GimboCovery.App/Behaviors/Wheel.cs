using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace GimboCovery.App.Behaviors;

/// <summary>
/// Einheitliches Scrollen: gleicher Schritt je Rastung, innen erst die Liste, dann die Seite, kein Springen beim Anklicken.
/// Virtualisierte Listen brauchen VirtualizingPanel.ScrollUnit="Pixel", sonst rechnen sie in ganzen Zeilen.
/// </summary>
public static class Wheel
{
    public static readonly DependencyProperty ScrollPageProperty = DependencyProperty.RegisterAttached(
        "ScrollPage", typeof(bool), typeof(Wheel), new PropertyMetadata(false, OnChanged));

    public static bool GetScrollPage(DependencyObject d) => (bool)d.GetValue(ScrollPageProperty);
    public static void SetScrollPage(DependencyObject d, bool value) => d.SetValue(ScrollPageProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer sv) return;
        sv.PreviewMouseWheel -= OnPreviewMouseWheel;
        sv.Loaded -= OnLoaded;
        if (!(bool)e.NewValue) return;
        sv.PreviewMouseWheel += OnPreviewMouseWheel;
        sv.Loaded += OnLoaded;
        if (sv.IsLoaded) OnLoaded(sv, null);
    }

    // Der ScrollViewer behandelt "ins Bild holen" im Klassen-Handler vor eigenen Handlern, daher am Inhalt abfangen;
    // der steht erst nach dem Laden sicher fest.
    private static void OnLoaded(object sender, RoutedEventArgs? e)
    {
        if (sender is not ScrollViewer { Content: FrameworkElement content }) return;
        content.RequestBringIntoView -= OnRequestBringIntoView;
        content.RequestBringIntoView += OnRequestBringIntoView;
    }

    // Nur bei Mausklick unterdrücken; Tab und Code holen weiter ins Bild.
    private static void OnRequestBringIntoView(object sender, RequestBringIntoViewEventArgs e)
    {
        if (Mouse.LeftButton == MouseButtonState.Pressed || Mouse.RightButton == MouseButtonState.Pressed) e.Handled = true;
    }

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not ScrollViewer sv || sv.ScrollableHeight <= 0 || !InPixels(sv)) return;
        var up = e.Delta > 0;

        for (var d = e.OriginalSource as DependencyObject; d is not null && !ReferenceEquals(d, sv); d = Parent(d))
        {
            switch (d)
            {
                case Popup:
                case ComboBox { IsDropDownOpen: true }:
                    return;
                case ScrollViewer inner when inner.ScrollableHeight > 0:
                    if (up ? inner.VerticalOffset > 0 : inner.VerticalOffset < inner.ScrollableHeight) return;
                    break;
            }
        }

        if (e.OriginalSource is Visual v && PresentationSource.FromVisual(v) != PresentationSource.FromVisual(sv)) return;

        sv.ScrollToVerticalOffset(sv.VerticalOffset - e.Delta * 0.6);
        e.Handled = true;
    }

    // Listen, die in ganzen Zeilen scrollen, behalten ihr eigenes Verhalten.
    private static bool InPixels(ScrollViewer sv) =>
        !sv.CanContentScroll || (sv.TemplatedParent is DependencyObject owner && VirtualizingPanel.GetScrollUnit(owner) == ScrollUnit.Pixel);

    private static DependencyObject? Parent(DependencyObject d) => d switch
    {
        Visual or System.Windows.Media.Media3D.Visual3D => VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d),
        FrameworkContentElement fce => fce.Parent,
        ContentElement ce => ContentOperations.GetParent(ce) ?? LogicalTreeHelper.GetParent(ce),
        _ => LogicalTreeHelper.GetParent(d),
    };
}
