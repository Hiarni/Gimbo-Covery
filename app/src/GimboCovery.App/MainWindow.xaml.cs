using System.ComponentModel;
using System.Windows;
using GimboCovery.App.Pages;
using GimboCovery.Core.Settings;
using GimboCovery.Core.Util;
using Wpf.Ui.Controls;

namespace GimboCovery.App;

public partial class MainWindow : FluentWindow
{
    private const double DefaultWidth = 1320, DefaultHeight = 860;
    private bool _closeConfirmed;
    private bool _reallyClose;

    /// <summary>Fenster in den Infobereich versteckt (für den einmaligen Hinweis).</summary>
    public event Action? HiddenToTray;

    private bool TrayOn => App.Demo is null && App.Vm.Settings.ShowTrayIcon;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = App.Vm;
        if (App.Offscreen)
        {
            // Prüfbilder ohne sichtbares Fenster: weit außerhalb, ohne Fokus und Taskleiste; Mica gibt es dort nicht.
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -32000;
            Top = -32000;
            ShowActivated = false;
            ShowInTaskbar = false;
        }
        else if (App.Demo is null)
        {
            RestorePlace(App.Vm.Settings.Window);
        }
        if (App.Demo is not null) WindowBackdropType = WindowBackdropType.None;
        // Startseite nicht speichern: immer die Bibliothek (Gimbo-Oberflaeche.md).
        Loaded += (_, _) =>
        {
            RootNavigation.Navigate(typeof(LibraryPage));
            if (App.Demo is not null) return;
            // Seitenleiste offen oder zu wie beim letzten Mal (wie Gimbo Converter)
            RootNavigation.IsPaneOpen = App.Vm.Settings.SidebarOpen;
            RootNavigation.PaneOpened += (_, _) => RememberSidebar(true);
            RootNavigation.PaneClosed += (_, _) => RememberSidebar(false);
        };
        Closing += OnClosing;
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized && TrayOn && App.Vm.Settings.MinimizeToTray) ToTray();
        };
    }

    private void OnExitClick(object sender, RoutedEventArgs e) => Exit();

    /// <summary>Wirklich beenden (Knopf „Beenden“, Menü im Infobereich), nicht nur in den Infobereich.</summary>
    public void Exit()
    {
        _reallyClose = true;
        if (!IsVisible) Show();
        Close();
    }

    private void ToTray()
    {
        Hide();
        HiddenToTray?.Invoke();
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_reallyClose && TrayOn && App.Vm.Settings.CloseToTray)
        {
            e.Cancel = true;
            App.Vm.Settings.Window = CurrentPlace();
            App.Vm.SaveSettings();
            ToTray();
            return;
        }
        if (!_closeConfirmed && App.Vm.Jobs.FirstOrDefault() is { } job)
        {
            e.Cancel = true;
            // Speichern, Umbenennen und Updates lassen sich nicht abbrechen: mittendrin beenden könnte Dateien beschädigen
            if (App.Vm.Jobs.Any(j => !j.CanCancel))
            {
                App.Vm.Show(L.T($"Bitte kurz warten, bis „{job.Title}“ fertig ist, dann beenden.", $"Please wait a moment until “{job.Title}” is done, then exit."), Wpf.Ui.Controls.InfoBarSeverity.Warning);
                _reallyClose = false;
                return;
            }
            var answer = await new Wpf.Ui.Controls.MessageBox
            {
                Title = "Gimbo Covery",
                Content = L.T($"Es läuft noch: {job.Title}. Abbrechen und beenden? Fertige Dateien bleiben.", $"Still running: {job.Title}. Cancel and exit? Finished files are kept."),
                PrimaryButtonText = L.T("Beenden", "Exit"),
                CloseButtonText = L.T("Weiterlaufen lassen", "Keep running"),
            }.ShowDialogAsync();
            if (answer != Wpf.Ui.Controls.MessageBoxResult.Primary)
            {
                _reallyClose = false;
                return;
            }
            foreach (var j in App.Vm.Jobs.ToList()) j.CancelCommand.Execute(null);
            _closeConfirmed = true;
            Close();
            return;
        }
        // nie gezeigt (Start im Infobereich): Left/Top sind NaN, das ließe sich nicht als JSON speichern
        if (App.Demo is null && IsLoaded) App.Vm.Settings.Window = CurrentPlace();
    }

    public void NavigateTo(Type page) => RootNavigation.Navigate(page);

    private static void RememberSidebar(bool open)
    {
        if (App.Vm.Settings.SidebarOpen == open) return;
        App.Vm.Settings.SidebarOpen = open;
        App.Vm.SaveSettings();
    }

    private WindowPlace CurrentPlace()
    {
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        return new WindowPlace { Left = r.Left, Top = r.Top, Width = r.Width, Height = r.Height, Maximized = WindowState == WindowState.Maximized };
    }

    // shortcut: prüft nur gegen die Fläche aller Bildschirme zusammen, nicht je Bildschirm; reicht für abgesteckte Zweitbildschirme.
    private void RestorePlace(WindowPlace? p)
    {
        if (p is null || p.Width < MinWidth || p.Height < MinHeight) return;
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var title = new Rect(p.Left + 40, p.Top, Math.Max(1, p.Width - 80), 32);
        if (!screen.IntersectsWith(title)) return;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = p.Left;
        Top = p.Top;
        Width = p.Width;
        Height = p.Height;
        if (p.Maximized) WindowState = WindowState.Maximized;
    }

    /// <summary>Ursprüngliche Größe, mittig auf dem Arbeitsbereich, nicht maximiert (Karte „Fenstergröße“).</summary>
    public void ResetPlace()
    {
        WindowState = WindowState.Normal;
        var area = SystemParameters.WorkArea;
        Width = Math.Min(DefaultWidth, area.Width);
        Height = Math.Min(DefaultHeight, area.Height);
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
    }
}
