using System.Windows;
using GimboCovery.Core.Settings;

namespace GimboCovery.App;

/// <summary>Fenster wie „Online suchen“ und „Änderungen prüfen“: beim ersten Mal groß, danach in der zuletzt gewählten Größe.</summary>
public static class DialogSize
{
    public static void Remember(Window w, string key, double width, double height)
    {
        var area = SystemParameters.WorkArea;
        var saved = App.Vm.Settings.Dialogs.GetValueOrDefault(key);
        // kleiner Bildschirm oder starke Skalierung: Mindestgröße kann über dem Bildschirm liegen, Clamp darf dann nicht werfen
        w.Width = Math.Clamp(saved is { Width: > 0 } ? saved.Width : width, w.MinWidth, Math.Max(w.MinWidth, area.Width * 0.96));
        w.Height = Math.Clamp(saved is { Height: > 0 } ? saved.Height : height, w.MinHeight, Math.Max(w.MinHeight, area.Height * 0.96));
        if (saved?.Maximized == true) w.WindowState = WindowState.Maximized;
        w.Closing += (_, _) =>
        {
            if (App.Demo is not null) return;
            var r = w.WindowState == WindowState.Normal ? new Rect(w.Left, w.Top, w.ActualWidth, w.ActualHeight) : w.RestoreBounds;
            App.Vm.Settings.Dialogs[key] = new WindowPlace { Width = Math.Round(r.Width), Height = Math.Round(r.Height), Maximized = w.WindowState == WindowState.Maximized };
            App.Vm.SaveSettings();
        };
    }
}
