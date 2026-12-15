using System.Diagnostics;
using System.Reflection;
using System.Windows;
using GimboCovery.App.Services;
using GimboCovery.App.ViewModels;
using GimboCovery.Core.Media;
using GimboCovery.Core.Settings;
using GimboCovery.Core.Util;
using ThemeMode = GimboCovery.Core.Settings.ThemeMode;

namespace GimboCovery.App;

public partial class App : Application
{
    public static MainViewModel Vm { get; private set; } = null!;

    /// <summary>Bildschirmfoto-Modus (README, CI): Demodaten, alle Seiten als PNG, dann Ende. Nichts wird geschrieben.</summary>
    public static DemoData? Demo { get; private set; }

    public static string? ScreenshotFolder { get; private set; }
    public static bool Offscreen { get; private set; }

    public static Version Version { get; } = AppUpdate.Norm(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 1, 0));
    public static string VersionText => Version.ToString(3);

    private bool _skipSave;
    private SingleInstance? _single;
    private Tray? _tray;
    private bool _trayHintShown;
    private readonly System.Windows.Threading.DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(1) };

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Unerwarteter Fehler in einem Knopf: melden statt das Programm still zu beenden
        DispatcherUnhandledException += (_, ex) =>
        {
            ex.Handled = true;
            Vm?.Show(L.T("Unerwarteter Fehler: ", "Unexpected error: ") + ex.Exception.Message, Wpf.Ui.Controls.InfoBarSeverity.Error);
            if (Vm is null) System.Windows.MessageBox.Show(ex.Exception.Message, "Gimbo Covery");
        };
        TaskScheduler.UnobservedTaskException += (_, ex) => ex.SetObserved();
        var args = e.Args;
        string? Arg(string name) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        ScreenshotFolder = Arg("--screenshots");
        Offscreen = args.Contains("--offscreen");

        SettingsStore store;
        AppSettings settings;
        bool trayStart = args.Contains("--tray");
        if (ScreenshotFolder is null)
        {
            // Nur ein Gimbo Covery: ein zweiter Start holt das laufende Fenster nach vorn. Nach einem Update kurz auf die alte Fassung warten.
            _single = new SingleInstance(args.Contains("--nach-update") ? TimeSpan.FromSeconds(15) : default);
            if (!_single.IsFirst)
            {
                _single.SignalFirst();
                _skipSave = true;
                Shutdown();
                return;
            }
            _single.OnShow(() => Dispatcher.Invoke(ShowMainWindow));
        }

        if (ScreenshotFolder is not null)
        {
            Directory.CreateDirectory(ScreenshotFolder);
            store = new SettingsStore(Path.Combine(Path.GetTempPath(), "gimbo-covery-shots-" + Guid.NewGuid().ToString("N")[..6]));
            settings = new AppSettings { Language = Arg("--lang") == "en" ? UiLanguage.English : UiLanguage.German, Theme = Core.Settings.ThemeMode.Dark };
            Demo = new DemoData();
        }
        else
        {
            store = new SettingsStore();
            settings = store.Load();
            if (Environment.ProcessPath is { } exe)
            {
                AppUpdate.CleanupOld(exe);
                Services.InstallInfo.RefreshVersion(exe, VersionText);
            }
        }
        L.Set(settings.Language);
        Thread.CurrentThread.CurrentCulture = L.Culture;
        Thread.CurrentThread.CurrentUICulture = L.Culture;

        Vm = new MainViewModel(store, settings);
        var window = new MainWindow();
        MainWindow = window;
        ThemeHelper.Apply(settings.Theme);
        window.Loaded += (_, _) => ThemeHelper.Apply(Vm.Settings.Theme);
        window.HiddenToTray += () =>
        {
            if (_trayHintShown) return;
            _trayHintShown = true;
            _tray?.Balloon("Gimbo Covery", L.T("Läuft im Infobereich weiter.", "Keeps running in the notification area."));
        };

        if (Demo is null)
        {
            _tray = new Tray(Vm, ShowMainWindow, page => { ShowMainWindow(); window.NavigateTo(page); }, () => window.Exit());
            ApplyShellSettings();
            Vm.ShellSettingsChanged += ApplyShellSettings;
        }
        // Autostart mit „nur im Infobereich“: kein Fenster, nur das Symbol (ohne Symbol wäre das Programm unerreichbar)
        if (!(trayStart && settings.ShowTrayIcon)) window.Show();

        if (Demo is not null)
        {
            _skipSave = true;
            _ = Screenshots.RunAsync(window, ScreenshotFolder!);
            return;
        }
        _ = StartBackgroundAsync(settings);
        // Läuft das Programm länger (Infobereich), alle 6 Stunden nach Updates sehen (die Prüfung selbst achtet auf den Abstand)
        _updateTimer.Tick += async (_, _) => await Vm.CheckUpdateAutoAsync();
        _updateTimer.Start();
    }

    private static async Task StartBackgroundAsync(AppSettings settings)
    {
        try
        {
            Vm.EmbeddedFfmpeg = await Task.Run(() => BundledFfmpeg.EnsureExtracted(
                () => typeof(App).Assembly.GetManifestResourceStream(BundledFfmpeg.ResourceName), Vm.Store.FfmpegFolder));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Vm.Show(L.T("Eingebautes ffmpeg ließ sich nicht entpacken: ", "Built-in ffmpeg could not be unpacked: ") + ex.Message, Wpf.Ui.Controls.InfoBarSeverity.Error);
        }
        await Vm.ResolveFfmpegAsync();
        if (settings.ReopenLast)
        {
            // Was zuletzt offen war, wieder laden; verschwundene Ordner und Dateien (abgesteckte Laufwerke) fallen still weg.
            static List<string> Still(List<string> p) => p.Where(x => Directory.Exists(x) || File.Exists(x)).ToList();
            var lib = Still(settings.LibraryPaths.Count > 0 ? settings.LibraryPaths : [settings.LastFolder]);
            if (lib.Count > 0) await Vm.LoadAsync(lib, replace: true, restoring: true);
            if (Still(settings.RenamePaths) is { Count: > 0 } rp) await Vm.RenameSource.LoadAsync(rp, add: false, restoring: true);
            if (Still(settings.ConvertPaths) is { Count: > 0 } cp) await Vm.ConvertSource.LoadAsync(cp, add: false, restoring: true);
        }
        await Vm.CheckUpdateAutoAsync();
    }

    /// <summary>Fenster zeigen und nach vorn holen (Infobereich, zweiter Start).</summary>
    public void ShowMainWindow()
    {
        if (MainWindow is not { } w) return;
        if (!w.IsVisible) w.Show();
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
        w.Topmost = true;
        w.Topmost = false;
        w.Focus();
    }

    /// <summary>Infobereich und Autostart nach den Einstellungen.</summary>
    private void ApplyShellSettings()
    {
        var s = Vm.Settings;
        if (_tray is not null) _tray.Visible = s.ShowTrayIcon;
        if (Autostart.IsOn != s.StartWithWindows || s.StartWithWindows) Autostart.Set(s.StartWithWindows, s.StartMinimized && s.ShowTrayIcon);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _updateTimer.Stop();
        _tray?.Dispose();
        _single?.Dispose();
        if (!_skipSave && Demo is null && Vm is not null) Vm.SaveSettings();
        base.OnExit(e);
    }

    /// <summary>Neu starten (Wiederherstellen, Update). Ohne Speichern, damit eine bereitgelegte Sicherung nicht überschrieben wird.</summary>
    public static void Restart(bool saveSettings, bool afterUpdate = false)
    {
        if (Current is App app) app._skipSave = !saveSettings;
        if (saveSettings) Vm.SaveSettings();
        // Neue Fassung wartet auf das Ende dieser (Einzelinstanz); lief das Fenster nicht sichtbar, startet sie wieder im Infobereich.
        var args = afterUpdate ? "--nach-update" + (Current.MainWindow is { IsVisible: true } ? "" : " --tray") : "--nach-update";
        if (Environment.ProcessPath is { } exe) Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false });
        Current.Shutdown();
    }
}

public static class ThemeHelper
{
    public static void Apply(ThemeMode mode)
    {
        Controls.ThemeBrushes.Ensure();
        // Beobachten geht erst, wenn das Fenster geladen ist; OnStartup ruft Apply dafür nach Loaded noch einmal
        var window = Application.Current?.MainWindow is { IsLoaded: true } w ? w : null;
        Wpf.Ui.Appearance.ApplicationTheme theme;
        if (mode == ThemeMode.System)
        {
            if (window is not null) Wpf.Ui.Appearance.SystemThemeWatcher.Watch(window);
            theme = Wpf.Ui.Appearance.ApplicationThemeManager.GetSystemTheme() == Wpf.Ui.Appearance.SystemTheme.Dark
                ? Wpf.Ui.Appearance.ApplicationTheme.Dark : Wpf.Ui.Appearance.ApplicationTheme.Light;
        }
        else
        {
            if (window is not null) Wpf.Ui.Appearance.SystemThemeWatcher.UnWatch(window);
            theme = mode == ThemeMode.Light ? Wpf.Ui.Appearance.ApplicationTheme.Light : Wpf.Ui.Appearance.ApplicationTheme.Dark;
        }
        Apply(theme);
    }

    /// <summary>Im Bildschirmfoto-Modus immer das Gimbo-Türkis als Akzent, damit die README-Bilder überall gleich aussehen.</summary>
    public static void Apply(Wpf.Ui.Appearance.ApplicationTheme theme)
    {
        if (App.Demo is null)
        {
            Wpf.Ui.Appearance.ApplicationThemeManager.Apply(theme);
            return;
        }
        Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(System.Windows.Media.Color.FromRgb(0x00, 0xB7, 0xC3), theme);
        Wpf.Ui.Appearance.ApplicationThemeManager.Apply(theme, updateAccent: false);
    }
}
