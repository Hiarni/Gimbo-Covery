using System.Windows;
using System.Windows.Media;
using GimboCovery.Core.Settings;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using ThemeMode = GimboCovery.Core.Settings.ThemeMode;

namespace GimboCovery.App.Services;

/// <summary>Tauscht die Farbtafel (Themes/Dark.xaml, Light.xaml, Warm.xaml); „Wie Windows“ folgt auch einem Wechsel im laufenden Betrieb.</summary>
public static class Theme
{
    private static ThemeMode _mode;
    private static bool _watching;

    public static void Apply(ThemeMode mode)
    {
        _mode = mode;
        if (!_watching)
        {
            _watching = true;
            SystemEvents.UserPreferenceChanged += OnWindowsChanged;
        }
        Show(mode == ThemeMode.System ? FromWindows() : mode);
    }

    private static void Show(ThemeMode look)
    {
        var theme = look == ThemeMode.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light;
        // Schalter und Häkchen in den Tönen der Farbtafel statt in der Windows-Akzentfarbe; vor der Tafel, sonst behalten sichtbare Schalter den vorigen Ton
        ApplicationAccentColorManager.Apply(look switch
        {
            ThemeMode.Light => Color.FromRgb(0x56, 0x62, 0x7C),
            ThemeMode.Warm => Color.FromRgb(0xA6, 0x7B, 0x4D),
            _ => Color.FromRgb(0x8E, 0x99, 0xB0),
        }, theme);
        ApplicationThemeManager.Apply(theme, Wpf.Ui.Controls.WindowBackdropType.None, updateAccent: false);

        var all = Application.Current.Resources.MergedDictionaries;
        var fresh = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Themes/{look}.xaml") };
        int at = -1;
        for (int i = 0; i < all.Count; i++)
            if (all[i].Contains("Bg0")) at = i;
        if (at < 0) all.Add(fresh);
        else all[at] = fresh;
    }

    public static void Stop() => SystemEvents.UserPreferenceChanged -= OnWindowsChanged;

    private static void OnWindowsChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General && _mode == ThemeMode.System)
            Application.Current?.Dispatcher.BeginInvoke(() => Show(FromWindows()));
    }

    private static ThemeMode FromWindows()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return k?.GetValue("AppsUseLightTheme") is 0 ? ThemeMode.Dark : ThemeMode.Light;
    }
}
