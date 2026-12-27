using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GimboCovery.App;

/// <summary>Modale Rückfrage im Stil der App.</summary>
public static class Dialog
{
    public static bool Ask(string text, string yes, string no)
    {
        // eine zweite Rückfrage (etwa nochmal „Beenden“ im Infobereich) holt nur die offene nach vorn
        if (Application.Current.Windows.OfType<DialogWindow>().FirstOrDefault() is { } open)
        {
            open.Activate();
            return false;
        }
        if (App.Demo is not null) return false;
        var w = new DialogWindow(text, yes, no);
        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(x => x.IsActive && x is MainWindow)
                    ?? (Application.Current.MainWindow is { IsVisible: true } m ? m : null);
        w.Owner = owner;
        w.WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        w.ShowInTaskbar = owner is null;
        return w.ShowDialog() == true;
    }
}

internal sealed class DialogWindow : Window
{
    public DialogWindow(string text, string yes, string no)
    {
        Title = "Gimbo Covery";
        Language = App.Lang;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        SizeToContent = SizeToContent.WidthAndHeight;
        UseLayoutRounding = true;

        var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        dot.SetResourceReference(Border.BackgroundProperty, "AccentGrad");
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        head.Children.Add(dot);
        head.Children.Add(new TextBlock { Text = "GIMBO COVERY", Style = (Style)FindResource("Caps") });

        var body = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21, Style = (Style)FindResource("Body"), TextTrimming = TextTrimming.None };
        body.FontSize = 14;

        var cancel = new Button { Content = no, Style = (Style)FindResource("Ghost"), Height = 36, MinWidth = 96, Margin = new Thickness(0, 0, 10, 0), IsCancel = true };
        var ok = new Button { Content = yes, Style = (Style)FindResource("GoButton"), Height = 36, MinWidth = 96, IsDefault = true };
        ok.Click += (_, _) => DialogResult = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);

        var panel = new StackPanel { Margin = new Thickness(28, 26, 28, 22), MaxWidth = 480 };
        panel.Children.Add(head);
        panel.Children.Add(body);
        panel.Children.Add(buttons);

        var card = new Border { Margin = new Thickness(22), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Child = panel };
        card.SetResourceReference(Border.BackgroundProperty, "Bg2");
        card.SetResourceReference(Border.BorderBrushProperty, "Stroke2");
        card.SetResourceReference(EffectProperty, "ShadowCard");
        Content = card;
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        Loaded += (_, _) => ok.Focus();
    }
}
