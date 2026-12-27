using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GimboCovery.App.ViewModels;

namespace GimboCovery.App.Views;

/// <summary>Karte am Infobereich (Linksklick auf das Symbol); schließt bei Fokusverlust und wird wiederverwendet.</summary>
public partial class TrayFlyout : Window
{
    private readonly Action<string?> _open;

    /// <summary>Ein Klick auf das Symbol, der die Karte gerade zugemacht hat, öffnet sie nicht gleich wieder.</summary>
    public DateTime HiddenAt { get; private set; }

    /// <param name="open">Fenster zeigen, mit Seite oder ohne.</param>
    public TrayFlyout(MainViewModel vm, Action<string?> open)
    {
        InitializeComponent();
        Language = App.Lang;
        _open = open;
        DataContext = vm;
        Deactivated += (_, _) => Close2();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close2();
        };
    }

    /// <summary>Zeigen, am Rand des Arbeitsbereichs beim Mauszeiger (in Pixeln), dort wo die Taskleiste ist.</summary>
    public void ShowAt(System.Drawing.Point cursor)
    {
        var screen = System.Windows.Forms.Screen.FromPoint(cursor);
        System.Drawing.Rectangle work = screen.WorkingArea, bounds = screen.Bounds;
        // erst unsichtbar zeigen, damit Größe und DPI des Bildschirms bekannt sind; WPF rechnet Left/Top bei gemischter Skalierung falsch um
        Opacity = 0;
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        Move(hwnd, work.Left, work.Top);
        Show();
        UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(this);
        double w = ActualWidth * dpi.DpiScaleX, h = ActualHeight * dpi.DpiScaleY;

        double x = cursor.X - w / 2, y = work.Top > bounds.Top ? work.Top : work.Bottom - h;
        if (work.Right < bounds.Right) x = work.Right - w;
        else if (work.Left > bounds.Left) x = work.Left;
        x = Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - w));
        y = Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - h));

        Move(hwnd, (int)x, (int)y);
        Opacity = 1;
        Activate();
    }

    private static void Move(IntPtr hwnd, int x, int y) => SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010); // NOSIZE, NOZORDER, NOACTIVATE

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    private void Close2()
    {
        if (!IsVisible) return;
        HiddenAt = DateTime.UtcNow;
        Hide();
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        Close2();
        _open(null);
    }

    private void Search_Click(object sender, RoutedEventArgs e)
    {
        Close2();
        _open("drives");
    }
}
