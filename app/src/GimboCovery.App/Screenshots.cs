using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboCovery.App.Pages;
using GimboCovery.App.ViewModels;
using GimboCovery.Core.Util;

namespace GimboCovery.App;

/// <summary>Bildschirmfoto-Modus: alle Seiten dunkel und hell als PNG (README, CI), dann Ende.</summary>
public static class Screenshots
{
    public static async Task RunAsync(MainWindow window, string folder)
    {
        try
        {
            var vm = App.Vm;
            App.Demo!.Fill(vm);
            vm.UpdateText = L.T("Aktuell.", "Up to date.");
            // Prüfen auf abgeschnittene Texte: GIMBO_SHOT_SIZE=1000x640 (kleinste Fenstergröße)
            if (Environment.GetEnvironmentVariable("GIMBO_SHOT_SIZE")?.Split('x') is [var sw, var sh] && double.TryParse(sw, out var ww) && double.TryParse(sh, out var hh))
                (window.Width, window.Height) = (ww, hh);

            foreach (var (theme, suffix) in new[] { (Wpf.Ui.Appearance.ApplicationTheme.Light, "-hell"), (Wpf.Ui.Appearance.ApplicationTheme.Dark, "") })
            {
                ThemeHelper.Apply(theme);
                await Settle();

                vm.Source = vm.Sources[1];
                window.NavigateTo(typeof(DrivesPage));
                await Save(window, folder, "laufwerke" + suffix);

                window.NavigateTo(typeof(ResultsPage));
                vm.Current = vm.Found[2];
                await Save(window, folder, "funde" + suffix);
                var job = ViewModels.Job.Demo(vm.Jobs, vm.ResultsTitle, Wpf.Ui.Controls.SymbolRegular.ScanText24, TimeSpan.FromMinutes(7), 0.37,
                    L.T("1.284 Funde", "1,284 found"), L.T("Durchsucht 22,1 GB von 59,6 GB", "Searched 22.1 GB of 59.6 GB"));
                await Save(window, folder, "funde-laeuft" + suffix);
                job.End();

                window.NavigateTo(typeof(PhonePage));
                await Save(window, folder, "handy" + suffix);

                vm.Source = vm.Sources[0];
                window.NavigateTo(typeof(ImagePage));
                await Save(window, folder, "abbild" + suffix);

                window.NavigateTo(typeof(SettingsPage));
                await Save(window, folder, "einstellungen" + suffix);
                if (FindChild<System.Windows.Controls.TabControl>(window) is { } tabs)
                {
                    for (var i = 1; i < tabs.Items.Count; i++)
                    {
                        tabs.SelectedIndex = i;
                        await Save(window, folder, $"einstellungen-{i}" + suffix);
                    }
                    tabs.SelectedIndex = 0;
                }
            }
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(folder, "FEHLER.txt"), ex.ToString());
        }
        Application.Current.Shutdown();
    }

    // feste Zeit für Animationen, dann warten, bis WPF alles aufgebaut und gezeichnet hat (die Funde-Seite braucht beim ersten Öffnen länger)
    private static async Task Settle()
    {
        await Task.Delay(600);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private static async Task Save(Window window, string folder, string name)
    {
        await Settle();
        if (window.Content is not FrameworkElement root) return;
        window.UpdateLayout();
        int w = (int)Math.Ceiling(root.ActualWidth), h = (int)Math.Ceiling(root.ActualHeight);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var bg = window.TryFindResource("ApplicationBackgroundBrush") as Brush ?? Brushes.Black;
            dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, w, h));
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        CheckContrast(root, folder, name, window.TryFindResource("ApplicationBackgroundBrush") as Brush ?? Brushes.Black);
        await using var fs = File.Create(Path.Combine(folder, name + ".png"));
        enc.Save(fs);
    }

    /// <summary>
    /// Kontrastprüfung je Bild: jeder sichtbare, aktive Text gegen die nächste deckende Fläche dahinter. Unter 3 : 1 landet er in
    /// KONTRAST.txt (z. B. schwarzer Text im dunklen Design, weil ein Element die Schriftfarbe nicht aus dem Design erbt).
    /// </summary>
    private static void CheckContrast(FrameworkElement root, string folder, string name, Brush windowBg)
    {
        var bad = new List<string>();
        void Walk(DependencyObject d)
        {
            if (d is UIElement { IsVisible: false }) return;
            if (d is System.Windows.Controls.TextBlock { IsEnabled: true } tb && tb.Opacity > 0.9)
            {
                var bg = Behind(tb, windowBg);
                foreach (var (text, fg) in Texts(tb))
                    if (text.Trim().Length > 0 && fg is SolidColorBrush { Color.A: > 200 } f && bg is { } b && Ratio(f.Color, b) < 3)
                        bad.Add($"{name}: „{text.Trim()}“ {f.Color} auf {b} ({Ratio(f.Color, b):0.0} : 1)");
            }
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) Walk(VisualTreeHelper.GetChild(d, i));
        }
        Walk(root);
        if (bad.Count > 0) File.AppendAllLines(Path.Combine(folder, "KONTRAST.txt"), bad.Distinct());
    }

    private static IEnumerable<(string, Brush)> Texts(System.Windows.Controls.TextBlock tb) =>
        tb.Inlines.Count == 0 ? [(tb.Text, tb.Foreground)]
            : tb.Inlines.OfType<System.Windows.Documents.Run>().Select(r => (r.Text, r.Foreground));

    /// <summary>
    /// Sichtbare Farbe hinter einem Element: alle Flächen der Eltern (halbtransparente Karten eingeschlossen) über dem
    /// Seitengrund gemischt. Verläufe, Bilder und abgeblendete Teile: null (nicht prüfbar).
    /// </summary>
    private static Color? Behind(DependencyObject d, Brush windowBg)
    {
        var layers = new List<(Color C, double A)>();
        for (var p = VisualTreeHelper.GetParent(d); p is not null and not Window; p = VisualTreeHelper.GetParent(p))
        {
            if (p is UIElement { Opacity: < 0.9 }) return null;
            // nur Border und Panel malen ihre Fläche selbst; Control.Background malt erst die Vorlage (ihr Border steht im Baum)
            var b = p switch { System.Windows.Controls.Border x => x.Background, System.Windows.Controls.Panel x => x.Background, _ => null };
            if (b is null) continue;
            if (b is not SolidColorBrush sb) return null;
            if (sb.Color.A > 0 && sb.Opacity > 0) layers.Add((sb.Color, sb.Color.A / 255.0 * sb.Opacity));
            if (sb.Color.A == 255 && sb.Opacity >= 1) break;
        }
        if (windowBg is not SolidColorBrush wb) return null;
        double r = wb.Color.R, g = wb.Color.G, bl = wb.Color.B;
        for (var i = layers.Count - 1; i >= 0; i--)
        {
            var (c, a) = layers[i];
            (r, g, bl) = (r + (c.R - r) * a, g + (c.G - g) * a, bl + (c.B - bl) * a);
        }
        return Color.FromRgb((byte)Math.Round(r), (byte)Math.Round(g), (byte)Math.Round(bl));
    }

    private static double Ratio(Color a, Color b)
    {
        static double L(Color c)
        {
            static double Ch(byte v) => v / 255.0 is var x && x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
            return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        }
        double la = L(a), lb = L(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static T? FindChild<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t) return t;
            if (FindChild<T>(c) is { } x) return x;
        }
        return null;
    }
}
