using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace GimboCovery.App.Behaviors;

/// <summary>
/// Einheitliches Scrollen für Seiten und Listen: gleicher Schritt je Rastung, innen erst die Liste, dann die Seite,
/// und kein Springen beim Anklicken (WPF holt sonst jedes angeklickte Feld ganz ins Bild).
/// Listen mit Virtualisierung brauchen dazu VirtualizingPanel.ScrollUnit="Pixel", sonst rechnen sie in ganzen Zeilen.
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

    // Der ScrollViewer behandelt "ins Bild holen" in seinem Klassen-Handler, also vor eigenen Handlern an ihm selbst:
    // abfangen muss es sein Inhalt. Inhalt erst nach dem Laden sicher gesetzt (auch das ItemsPresenter einer Liste).
    private static void OnLoaded(object sender, RoutedEventArgs? e)
    {
        if (sender is not ScrollViewer { Content: FrameworkElement content }) return;
        content.RequestBringIntoView -= OnRequestBringIntoView;
        content.RequestBringIntoView += OnRequestBringIntoView;
    }

    // Mit der Maus angeklickt: das Element ist schon zu sehen, die Seite bleibt stehen (wie im Browser).
    // Über die Tastatur (Tab) oder aus dem Code gilt weiter: ins Bild holen.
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

    // Offset in Pixeln? Eine Liste, die in ganzen Zeilen scrollt, behält ihr eigenes Verhalten.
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
