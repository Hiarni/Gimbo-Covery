using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Wpf.Ui.Controls;

namespace GimboCovery.App.Controls;

/// <summary>Inhalt eines Knopfs: Symbol und Text. Der Text wird auch der Name für Bildschirmleser.</summary>
public sealed class IconText : StackPanel
{
    private readonly SymbolIcon _icon = new();
    private readonly System.Windows.Controls.TextBlock _text = new() { VerticalAlignment = VerticalAlignment.Center };

    public IconText()
    {
        Orientation = Orientation.Horizontal;
        _icon.SetResourceReference(StyleProperty, "BtnIcon");
        Children.Add(_icon);
        Children.Add(_text);
        Loaded += (_, _) =>
        {
            if (Parent is ButtonBase b && string.IsNullOrEmpty(AutomationProperties.GetName(b))) AutomationProperties.SetName(b, Text);
        };
    }

    public SymbolRegular Icon
    {
        get => _icon.Symbol;
        set => _icon.Symbol = value;
    }

    public string Text
    {
        get => _text.Text;
        set => _text.Text = value;
    }
}
