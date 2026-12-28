using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GimboCovery.App.Services;
using GimboCovery.App.ViewModels;
using GimboCovery.App.Views;
using GimboCovery.Core.Util;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace GimboCovery.App;

/// <summary>Alle Seiten, Karte, Menü, Hinweise und Rückfrage hell, warm und dunkel als PNG, dann Ende.</summary>
public static class Screenshots
{
    public static async Task RunAsync(MainWindow window, string folder)
    {
        try
        {
            var vm = App.Vm;
            App.Demo!.Fill(vm);
            vm.UpdateText = L.T("Aktuell.", "Up to date.");
            // GIMBO_SHOT_SIZE=1080x680 (kleinste Fenstergröße) zeigt abgeschnittene Texte
            if (Environment.GetEnvironmentVariable("GIMBO_SHOT_SIZE")?.Split('x') is [var sw, var sh] && double.TryParse(sw, out var ww) && double.TryParse(sh, out var hh))
                (window.Width, window.Height) = (ww, hh);

            foreach (var (design, suffix) in new[] { (Core.Settings.ThemeMode.Light, "-hell"), (Core.Settings.ThemeMode.Warm, "-warm"), (Core.Settings.ThemeMode.Dark, "") })
            {
                vm.Design = design;
                async Task Page(string page, string name)
                {
                    vm.Page = page;
                    await Save((FrameworkElement)window.Content, folder, name + suffix);
                }

                vm.Source = vm.Sources[1];
                await Page("home", "uebersicht");
                await Page("drives", "laufwerke");
                vm.Current = vm.Found[2];
                await Page("found", "funde");
                await Page("phone", "handy");
                await Page("image", "abbild");
                foreach (var tab in new[] { 0, 1, 2, 3 })
                {
                    vm.SettingsTab = tab;
                    await Page("settings", "einstellungen" + (tab == 0 ? "" : "-" + tab));
                }
                vm.SettingsTab = 0;

                vm.SidebarLabels = false;
                await Page("home", "uebersicht-schmal");
                vm.SidebarLabels = true;

                vm.Show(L.T("1.284 Dateien gefunden.", "1,284 files found."), Tone.Ok);
                await Card(new TrayFlyout(vm, _ => { }), folder, "infobereich" + suffix);
                using (var tray = new Tray(vm, _ => { }, () => { })) await Menu(tray, folder, "menue" + suffix);

                var job = Job.Demo(vm.Jobs, vm.ResultsTitle, L.T("Schnellsuche", "Quick scan"), SymbolRegular.Search24, TimeSpan.FromMinutes(7), 0.37,
                    L.T("1.284 Funde", "1,284 found"), L.T("Durchsucht 22,1 GB von 59,6 GB", "Searched 22.1 GB of 59.6 GB"));
                await Page("home", "uebersicht-laeuft");
                vm.Notice = "";
                await Page("found", "funde-laeuft");
                await Card(new TrayFlyout(vm, _ => { }), folder, "infobereich-laeuft" + suffix);
                using (var tray = new Tray(vm, _ => { }, () => { })) await Menu(tray, folder, "menue-laeuft" + suffix);
                job.End();

                await Card(new Toast(new Note(L.T("Suche fertig", "Scan finished"), L.T("1.284 Dateien gefunden, 1.091 mit guten Chancen", "1,284 files found, 1,091 with good chances"), Tone.Ok, SymbolRegular.Search24, L.T("Funde ansehen", "View found files")), () => { }), folder, "hinweis" + suffix);
                await Card(new Toast(new Note(L.T("Suche gescheitert", "Scan failed"), L.T("Das Laufwerk wurde getrennt.", "The drive was disconnected."), Tone.Error, SymbolRegular.Warning24), () => { }), folder, "hinweis-fehler" + suffix);
                await Card(new DialogWindow(L.T("Es läuft noch: Schnellsuche · USB-Stick (E:). Abbrechen und beenden? Schon gerettete Dateien bleiben.", "Still running: Quick scan · USB stick (E:). Cancel and exit? Files already recovered are kept."),
                    L.T("Beenden", "Exit"), L.T("Weiterlaufen lassen", "Keep running")), folder, "rueckfrage" + suffix);
            }
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(folder, "FEHLER.txt"), ex.ToString());
        }
        Application.Current.Shutdown();
    }

    private static async Task Card(Window card, string folder, string name)
    {
        card.WindowStartupLocation = WindowStartupLocation.Manual;
        card.ShowActivated = false;
        card.ShowInTaskbar = false;
        (card.Left, card.Top) = (-32000, -32000);
        card.Show();
        (card.Left, card.Top) = (-32000, -32000);
        await Save((FrameworkElement)card.Content, folder, name);
        card.Close();
    }

    private static async Task Menu(Tray tray, string folder, string name)
    {
        var menu = tray.BuildMenu();
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.AbsolutePoint;
        (menu.HorizontalOffset, menu.VerticalOffset) = (-32000, -32000);
        menu.StaysOpen = true;
        menu.IsOpen = true;
        await Save(menu, folder, name);
        menu.IsOpen = false;
    }

    // feste Zeit für Animationen, dann warten, bis WPF fertig gezeichnet hat (die Funde-Seite braucht beim ersten Mal länger)
    private static async Task Settle()
    {
        await Task.Delay(500);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static async Task Save(FrameworkElement root, string folder, string name)
    {
        await Settle();
        root.UpdateLayout();
        // Karten haben einen Rand für den Schatten, der gehört ins Bild
        var m = root.Margin;
        int w = (int)Math.Ceiling(root.ActualWidth + m.Left + m.Right), h = (int)Math.Ceiling(root.ActualHeight + m.Top + m.Bottom);
        var ground = (SolidColorBrush)Application.Current.FindResource("Bg0");
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(ground, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h), Stretch = Stretch.None }, null, new Rect(0, 0, w, h));
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        CheckContrast(root, folder, name, ground);
        await using var fs = File.Create(Path.Combine(folder, name + ".png"));
        enc.Save(fs);
    }

    /// <summary>Sichtbarer Text unter 3:1 gegen die deckende Fläche dahinter landet in KONTRAST.txt.</summary>
    private static void CheckContrast(FrameworkElement root, string folder, string name, Brush windowBg)
    {
        var bad = new List<string>();
        void Walk(DependencyObject d)
        {
            if (d is UIElement { IsVisible: false }) return;
            if (d is TextBlock { IsEnabled: true } tb && tb.Opacity > 0.9)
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

    private static IEnumerable<(string, Brush)> Texts(TextBlock tb) =>
        tb.Inlines.Count == 0 ? [(tb.Text, tb.Foreground)]
            : tb.Inlines.OfType<System.Windows.Documents.Run>().Select(r => (r.Text, r.Foreground));

    /// <summary>Flächen der Eltern über dem Seitengrund gemischt; null bei Verlauf, Bild oder Abblendung (nicht prüfbar).</summary>
    private static Color? Behind(DependencyObject d, Brush windowBg)
    {
        var layers = new List<(Color C, double A)>();
        for (var p = VisualTreeHelper.GetParent(d); p is not null and not Window; p = VisualTreeHelper.GetParent(p))
        {
            if (p is UIElement { Opacity: < 0.9 }) return null;
            // nur Border und Panel malen selbst; Control.Background malt erst der Border der Vorlage
            var b = p switch { Border x => x.Background, Panel x => x.Background, _ => null };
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

}
