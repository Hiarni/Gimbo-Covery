using System.Windows;
using System.Windows.Controls;
using GimboCovery.Core.Util;

namespace GimboCovery.App;

/// <summary>Rückfrage vor Schritten, die Dateien ändern („Wirklich …?“), im Stil von WPF-UI.</summary>
public static class Ask
{
    public static async Task<bool> YesAsync(string title, string text, string yes)
    {
        if (App.Demo is not null) return false;
        var box = new Wpf.Ui.Controls.MessageBox
        {
            Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 },
            PrimaryButtonText = yes,
            CloseButtonText = L.T("Abbrechen", "Cancel"),
            Owner = Application.Current.MainWindow is { IsVisible: true } w ? w : null,
        };
        return await box.ShowDialogAsync() == Wpf.Ui.Controls.MessageBoxResult.Primary;
    }

    /// <summary>Einen Text erfragen (z. B. den Namen einer Vorlage). null bei Abbrechen oder leerem Text.</summary>
    public static async Task<string?> TextAsync(string title, string label, string initial, string ok)
    {
        if (App.Demo is not null) return null;
        var input = new Wpf.Ui.Controls.TextBox { Text = initial, MinWidth = 380, Margin = new Thickness(0, 8, 0, 0) };
        input.Loaded += (_, _) =>
        {
            input.Focus();
            input.SelectAll();
        };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 });
        panel.Children.Add(input);
        var box = new TextBox
        {
            Title = title,
            Content = panel,
            PrimaryButtonText = ok,
            CloseButtonText = L.T("Abbrechen", "Cancel"),
            Owner = Application.Current.MainWindow is { IsVisible: true } w ? w : null,
        };
        // Enter bestätigt wie der Knopf
        input.KeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            e.Handled = true;
            box.Accept();
        };
        var text = await box.ShowDialogAsync() == Wpf.Ui.Controls.MessageBoxResult.Primary ? input.Text.Trim() : "";
        return text.Length > 0 ? text : null;
    }

    /// <summary>Eigener Inhalt (Eingaben, Auswahl, Vorschau) mit Bestätigen und Abbrechen.</summary>
    public static async Task<bool> FormAsync(string title, UIElement content, string ok, double width = 560)
    {
        if (App.Demo is not null) return false;
        var box = new Wpf.Ui.Controls.MessageBox
        {
            Title = title,
            Content = content,
            PrimaryButtonText = ok,
            CloseButtonText = L.T("Abbrechen", "Cancel"),
            MinWidth = width,
            MaxWidth = width + 80,
            Owner = Application.Current.MainWindow is { IsVisible: true } w ? w : null,
        };
        return await box.ShowDialogAsync() == Wpf.Ui.Controls.MessageBoxResult.Primary;
    }

    private sealed class TextBox : Wpf.Ui.Controls.MessageBox
    {
        public void Accept() => OnButtonClick(Wpf.Ui.Controls.MessageBoxButton.Primary);
    }
}
