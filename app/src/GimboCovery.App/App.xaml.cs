using System.Diagnostics;
using System.Reflection;
using System.Windows;
using GimboCovery.App.Services;
using GimboCovery.App.ViewModels;
using GimboCovery.Core.Settings;
using GimboCovery.Core.Util;
using ThemeMode = GimboCovery.Core.Settings.ThemeMode;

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

    private bool _skipSave;
    private SingleInstance? _single;
    private readonly System.Windows.Threading.DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(1) };

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Fehler in einem Knopf melden, statt das Programm still zu beenden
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
        Vm.Navigate += window.NavigateTo;
        ThemeHelper.Apply(settings.Theme);
        window.Loaded += (_, _) => ThemeHelper.Apply(Vm.Settings.Theme);

        window.Show();

        if (Demo is not null)
        {
            _skipSave = true;
            _ = Screenshots.RunAsync(window, ScreenshotFolder!);
            return;
        }
        _ = StartBackgroundAsync(settings);
        // die Prüfung selbst achtet auf den Abstand von 6 Stunden
        _updateTimer.Tick += async (_, _) => await Vm.CheckUpdateAutoAsync();
        _updateTimer.Start();
    }

    private static async Task StartBackgroundAsync(AppSettings settings)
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

    protected override void OnExit(ExitEventArgs e)
    {
        _updateTimer.Stop();
        _single?.Dispose();
        if (!_skipSave && Demo is null && Vm is not null) Vm.SaveSettings();
        base.OnExit(e);
    }

    /// <summary>Ohne <paramref name="saveSettings"/> bleibt eine bereitgelegte Sicherung unangetastet.</summary>
    public static void Restart(bool saveSettings, bool afterUpdate = false)
    {
        if (Current is App app) app._skipSave = !saveSettings;
        if (saveSettings) Vm.SaveSettings();
        // Die neue Fassung wartet auf das Ende dieser (Einzelinstanz).
        var args = "--nach-update";
        if (Environment.ProcessPath is { } exe) Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false });
        Current.Shutdown();
    }
}

public static class ThemeHelper
{
    public static void Apply(ThemeMode mode)
    {
        Controls.ThemeBrushes.Ensure();
        // Beobachten geht erst nach Loaded; OnStartup ruft Apply dann noch einmal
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

    /// <summary>Im Bildschirmfoto-Modus fester Akzent, damit die Bilder auf jedem PC gleich aussehen.</summary>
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
