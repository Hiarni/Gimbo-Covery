using System.Diagnostics;
using System.Reflection;
using System.Windows;
using GimboCovery.App.Services;
using GimboCovery.App.ViewModels;
using GimboCovery.App.Views;
using GimboCovery.Core.Settings;
using GimboCovery.Core.Util;

namespace GimboCovery.App;

public partial class App : Application
{
    public static MainViewModel Vm { get; private set; } = null!;

    /// <summary>Bildschirmfoto-Modus: Demodaten, alle Seiten als PNG, dann Ende; nichts wird geschrieben.</summary>
    public static DemoData? Demo { get; private set; }

    public static string? ScreenshotFolder { get; private set; }
    public static bool Offscreen { get; private set; }

    public static Version Version { get; } = AppUpdate.Norm(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 1, 0));
    public static string VersionText => Version.ToString(3);

    /// <summary>Für jedes eigene Fenster: Zahlen und Daten in der gewählten Sprache.</summary>
    public static System.Windows.Markup.XmlLanguage Lang => System.Windows.Markup.XmlLanguage.GetLanguage(L.Culture.IetfLanguageTag);

    private MainWindow _window = null!;
    private Tray? _tray;
    private bool _skipSave, _toldTray;
    private SingleInstance? _single;
    private readonly System.Windows.Threading.DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(1) };

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Fehler in einem Knopf melden, statt das Programm still zu beenden
        DispatcherUnhandledException += (_, ex) =>
        {
            ex.Handled = true;
            if (_window is not null)
            {
                Vm.Show(L.T("Unerwarteter Fehler: ", "Unexpected error: ") + ex.Exception.Message, Tone.Error);
                return;
            }
            // schon beim Start: ohne Fenster bliebe das Programm unsichtbar laufen
            System.Windows.MessageBox.Show(ex.Exception.Message, "Gimbo Covery");
            _skipSave = true;
            Shutdown(1);
        };
        TaskScheduler.UnobservedTaskException += (_, ex) => ex.SetObserved();
        var args = e.Args;
        string? Arg(string name) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        ScreenshotFolder = Arg("--screenshots");
        Offscreen = args.Contains("--offscreen");

        SettingsStore store;
        AppSettings settings;
        if (ScreenshotFolder is null)
        {
            // Nach einem Update kurz warten, bis sich die alte Fassung beendet hat.
            _single = new SingleInstance(args.Contains("--nach-update") ? TimeSpan.FromSeconds(15) : default);
            if (!_single.IsFirst)
            {
                _single.SignalFirst();
                _skipSave = true;
                Shutdown();
                return;
            }
            _single.OnShow(() => Dispatcher.BeginInvoke(ShowMainWindow));
        }

        if (ScreenshotFolder is not null)
        {
            Directory.CreateDirectory(ScreenshotFolder);
            store = new SettingsStore(Path.Combine(Path.GetTempPath(), "gimbo-covery-shots-" + Guid.NewGuid().ToString("N")[..6]));
            settings = new AppSettings { Language = Arg("--lang") == "en" ? UiLanguage.English : UiLanguage.German, Theme = Core.Settings.ThemeMode.Dark, Updates = UpdateMode.Notify };
            Demo = new DemoData();
        }
        else
        {
            store = new SettingsStore();
            settings = store.Load();
            if (Environment.ProcessPath is { } exe)
            {
                AppUpdate.CleanupOld(exe);
                InstallInfo.RefreshVersion(exe, VersionText);
            }
        }
        L.Set(settings.Language);
        Thread.CurrentThread.CurrentCulture = L.Culture;
        Thread.CurrentThread.CurrentUICulture = L.Culture;

        Vm = new MainViewModel(store, settings);
        Theme.Apply(settings.Theme);
        MainWindow = _window = new MainWindow(Vm);
        _window.ExitRequested += Shutdown;

        if (Demo is not null)
        {
            _skipSave = true;
            _window.Show();
            _ = Screenshots.RunAsync(_window, ScreenshotFolder!);
            return;
        }
        _tray = new Tray(Vm, OpenPage, _window.Exit) { Visible = settings.ShowTrayIcon };
        Vm.TrayChanged += () => _tray.Visible = settings.ShowTrayIcon;
        Vm.Finished += OnFinished;
        Vm.UpdateFound += note =>
        {
            if (settings.NotifyDone && settings.NotifyUpdate && !InFront) Toast.Show(note, ShowMainWindow);
        };
        _window.HiddenToTray += () =>
        {
            if (_toldTray) return;
            _toldTray = true;
            Toast.Show(new Note(L.T("Läuft im Infobereich weiter", "Keeps running in the notification area"), L.T("Ganz beenden: Rechtsklick auf das Symbol.", "To exit: right-click the icon."), Tone.Info, Wpf.Ui.Controls.SymbolRegular.Info24), ShowMainWindow);
        };
        // nach einem Update aus dem Infobereich dort bleiben
        if (!args.Contains("--tray") || !settings.ShowTrayIcon) _window.Show();
        _ = StartBackgroundAsync();
        // die Prüfung selbst achtet auf den Abstand von 6 Stunden
        _updateTimer.Tick += async (_, _) => await Vm.CheckUpdateAutoAsync();
        _updateTimer.Start();
    }

    private static async Task StartBackgroundAsync()
    {
        Vm.FindAdb();
        _ = Task.Run(Core.Android.Adb.RemoveOldDownload);
        await Task.Run(PruneRuntime);
        await Vm.RefreshDrives();
        await Vm.CheckUpdateAutoAsync();
    }

    /// <summary>Ältere Versionen haben in eigene Unterordner von „Laufzeit“ entpackt.</summary>
    private static void PruneRuntime()
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            var wpf = self.Modules.Cast<ProcessModule>().FirstOrDefault(m => m.ModuleName.Equals("wpfgfx_cor3.dll", StringComparison.OrdinalIgnoreCase))?.FileName;
            if (Path.GetDirectoryName(wpf) is not { } current || !current.StartsWith(SafeFolder.Runtime + "\\", StringComparison.OrdinalIgnoreCase)) return;
            SafeFolder.PruneRuntime(Path.GetDirectoryName(current)!, current);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
        }
    }

    private bool InFront => _window is { IsVisible: true, IsActive: true } && _window.WindowState != WindowState.Minimized;

    private void OnFinished(Note note, bool tookLong)
    {
        if (tookLong && Vm.PlaySound) System.Media.SystemSounds.Asterisk.Play();
        if (Vm.NotifyDone && !InFront) Toast.Show(note, ShowMainWindow);
    }

    private void OpenPage(string? page)
    {
        ShowMainWindow();
        if (page is not null) Vm.Page = page;
    }

    private void ShowMainWindow()
    {
        if (_window is null) return;
        if (!_window.IsVisible) _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = _window.ShownState;
        _window.Activate();
        _window.Topmost = true;
        _window.Topmost = false;
        _window.Focus();
    }

    // Abmelden oder Herunterfahren nicht mit Rückfrage oder Infobereich aufhalten
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        if (_window is not null) _window.ReallyClose = true;
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _updateTimer.Stop();
        Theme.Stop();
        Toast.CloseAll();
        _tray?.Dispose();
        _single?.Dispose();
        if (!_skipSave && Demo is null && Vm is not null) Vm.SaveSettings();
        Core.Android.Adb.StopServer();
        base.OnExit(e);
    }

    /// <summary>Ohne <paramref name="saveSettings"/> bleibt eine bereitgelegte Sicherung unangetastet.</summary>
    public static void Restart(bool saveSettings)
    {
        var app = (App)Current;
        app._skipSave = !saveSettings;
        if (saveSettings) Vm.SaveSettings();
        // Die neue Fassung wartet auf das Ende dieser (Einzelinstanz).
        var args = "--nach-update" + (app._window.IsVisible ? "" : " --tray");
        if (Environment.ProcessPath is { } exe) Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false });
        app._window.ReallyClose = true;
        app.Shutdown();
    }
}
