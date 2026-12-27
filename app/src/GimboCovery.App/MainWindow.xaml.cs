using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboCovery.App.ViewModels;
using GimboCovery.App.Views;
using GimboCovery.Core.Settings;
using GimboCovery.Core.Util;

namespace GimboCovery.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly Dictionary<string, UserControl> _pages = [];

    /// <summary>Schließen beendet wirklich, ohne Frage und ohne Infobereich.</summary>
    public bool ReallyClose { get; set; }

    /// <summary>Statt zu schließen in den Infobereich gelegt.</summary>
    public event Action? HiddenToTray;
    /// <summary>Geschlossen, das Programm soll enden.</summary>
    public event Action? ExitRequested;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        Language = App.Lang;
        DataContext = _vm = vm;
        if (App.Offscreen)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            (Left, Top) = (-32000, -32000);
            ShowActivated = false;
            ShowInTaskbar = false;
        }
        else
        {
            FitToScreen();
            if (App.Demo is null) RestorePlace(vm.Settings.Window);
        }
        ShowPage(vm.Page);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Page)) ShowPage(vm.Page);
        };
        StateChanged += (_, _) =>
        {
            if (WindowState != WindowState.Minimized) ShownState = WindowState;
            UpdateMaxState();
        };
        ShownState = WindowState;
        UpdateMaxState();
    }

    /// <summary>Zustand vor dem Minimieren.</summary>
    public WindowState ShownState { get; private set; }

    // im Fenster statt in der Seite: gilt auch, wenn die Seitenleiste den Fokus hat
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.F5) return;
        var refresh = _vm.Page switch { "drives" => _vm.RefreshDrivesCommand, "phone" => _vm.RefreshPhonesCommand, _ => null };
        if (refresh is null) return;
        e.Handled = true;
        if (refresh.CanExecute(null)) refresh.Execute(null);
    }

    private void ShowPage(string key)
    {
        if (!_pages.TryGetValue(key, out var page))
            _pages[key] = page = key switch
            {
                "drives" => new DrivesView(),
                "phone" => new PhoneView(),
                "found" => new ResultsView(),
                "image" => new ImageView(),
                "settings" => new SettingsView(),
                _ => new HomeView(),
            };
        Host.Content = page;
    }

    private void UpdateMaxState()
    {
        bool max = WindowState == WindowState.Maximized;
        // WindowChrome ragt maximiert über den Bildschirmrand hinaus
        Root.Margin = new Thickness(max ? 7 : 0);
        MaxButton.Content = max ? "\uE923" : "\uE922";
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        ((RadioButton)sender).IsChecked = false;
        Exit();
    }

    /// <summary>Nur in die Zwischenablage: eine Datei könnte die gesuchten Daten überschreiben.</summary>
    private void Screenshot_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dpi = VisualTreeHelper.GetDpi(Root);
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(Root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(Root.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            bmp.Render(Root);
            Clipboard.SetImage(bmp);
            _vm.Show(L.T("Bildschirmfoto in der Zwischenablage.", "Screenshot copied to the clipboard."), Tone.Ok);
        }
        catch (ExternalException)
        {
            _vm.Show(L.T("Die Zwischenablage ist gerade belegt.", "The clipboard is busy right now."), Tone.Warn);
        }
    }

    /// <summary>Beenden, auch wenn „Schließen“ sonst in den Infobereich legt.</summary>
    public void Exit()
    {
        if (!MayExit()) return;
        ReallyClose = true;
        Close();
    }

    private bool MayExit()
    {
        if (_vm.CurrentJob is not { } job) return _vm.MayDrop(L.T("Beenden", "Exit"));
        // Updates lassen sich nicht abbrechen: mittendrin beenden könnte das Programm beschädigen
        if (!job.CanCancel)
        {
            if (!IsVisible) Show();
            _vm.Show(L.T($"Bitte kurz warten, bis „{job.Title}“ fertig ist, dann beenden.", $"Please wait a moment until “{job.Title}” is done, then exit."), Tone.Warn);
            return false;
        }
        if (!Dialog.Ask(L.T($"Es läuft noch: {job.Title}. Abbrechen und beenden? Schon gerettete Dateien bleiben.", $"Still running: {job.Title}. Cancel and exit? Files already recovered are kept."),
                L.T("Beenden", "Exit"), L.T("Weiterlaufen lassen", "Keep running"))) return false;
        _vm.CurrentJob?.CancelCommand.Execute(null);
        return true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        // nie gezeigt (Start im Infobereich): Left und Top sind NaN und nicht als JSON speicherbar
        if (App.Demo is null && IsLoaded) _vm.Settings.Window = CurrentPlace();
        if (ReallyClose) return;
        if (_vm.Settings is { CloseToTray: true, ShowTrayIcon: true })
        {
            e.Cancel = true;
            Hide();
            HiddenToTray?.Invoke();
        }
        else if (!MayExit()) e.Cancel = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        ExitRequested?.Invoke();
    }

    private WindowPlace CurrentPlace()
    {
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        return new WindowPlace { Left = r.Left, Top = r.Top, Width = r.Width, Height = r.Height, Maximized = ShownState == WindowState.Maximized };
    }

    // kleine Laptops oder hohe Skalierung: nie größer als der Bildschirm starten
    private void FitToScreen()
    {
        var area = SystemParameters.WorkArea;
        MinWidth = Math.Min(MinWidth, area.Width);
        MinHeight = Math.Min(MinHeight, area.Height);
        Width = Math.Min(Width, area.Width);
        Height = Math.Min(Height, area.Height);
    }

    // shortcut: prüft nur gegen die Fläche aller Bildschirme zusammen, nicht je Bildschirm; reicht für abgesteckte Zweitbildschirme.
    private void RestorePlace(WindowPlace? p)
    {
        if (p is null || p.Width < MinWidth || p.Height < MinHeight) return;
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (!screen.IntersectsWith(new Rect(p.Left + 40, p.Top + 10, Math.Max(1, p.Width - 80), 40))) return;
        WindowStartupLocation = WindowStartupLocation.Manual;
        (Left, Top, Width, Height) = (p.Left, p.Top, Math.Min(p.Width, screen.Width), Math.Min(p.Height, screen.Height));
        if (p.Maximized) WindowState = WindowState.Maximized;
    }

    /// <summary>Ursprüngliche Größe, mittig, nicht maximiert.</summary>
    public void ResetPlace()
    {
        WindowState = WindowState.Normal;
        (Width, Height) = (1500, 940);
        FitToScreen();
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
    }
}
