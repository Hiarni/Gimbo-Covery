using System.Windows;
using System.Windows.Media;
using GimboCovery.Core.Settings;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using ThemeMode = GimboCovery.Core.Settings.ThemeMode;

namespace GimboCovery.App.Services;

/// <summary>Tauscht Themes/Dark.xaml und Themes/Light.xaml; „Wie Windows“ folgt auch einem Wechsel im laufenden Betrieb.</summary>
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
        Apply(mode == ThemeMode.Light || mode == ThemeMode.System && WindowsIsLight());
    }

    public static void Apply(bool light)
    {
        var theme = light ? ApplicationTheme.Light : ApplicationTheme.Dark;
        // Schalter und Häkchen grau wie in Gimbo Bench statt in der Windows-Akzentfarbe; vor der Tafel, sonst behalten sichtbare Schalter den vorigen Ton
        ApplicationAccentColorManager.Apply(light ? Color.FromRgb(0x56, 0x62, 0x7C) : Color.FromRgb(0x8E, 0x99, 0xB0), theme);
        ApplicationThemeManager.Apply(theme, Wpf.Ui.Controls.WindowBackdropType.None, updateAccent: false);

        var all = Application.Current.Resources.MergedDictionaries;
        var fresh = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Themes/{(light ? "Light" : "Dark")}.xaml") };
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
            Application.Current?.Dispatcher.BeginInvoke(() => Apply(WindowsIsLight()));
    }

    private static bool WindowsIsLight()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return k?.GetValue("AppsUseLightTheme") is not 0;
    }
}
