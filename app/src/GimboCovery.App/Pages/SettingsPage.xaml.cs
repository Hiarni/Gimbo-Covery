using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GimboCovery.Core.Util;

namespace GimboCovery.App.Pages;

public partial class SettingsPage : Page
{
    public SettingsPage()
    {
        InitializeComponent();
        DataContext = App.Vm;
        BuildChangelog();
    }

    /// <summary>
    /// Eingebauter Changelog wie Gimbo Wall 2.1.10: die installierte Version zugeklappt, darunter zugeklappt „Frühere Versionen · N“
    /// mit den 5 neuesten früheren und einem Link für den Rest.
    /// </summary>
    private void BuildChangelog()
    {
        var entries = Changelog.Load(L.German);
        const int shownEarlier = 5;
        var earlier = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(20, 0, 0, 0) };
        var older = new StackPanel { Visibility = Visibility.Collapsed };

        static TextBlock Text(string text, double size, string brush, bool bold = false, bool wrap = false)
        {
            var t = new TextBlock { Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
            if (wrap) t.TextWrapping = TextWrapping.Wrap;
            else t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        // Kopfzeile mit Pfeil, die target auf- und zuklappt
        Button Toggle(UIElement target, string text, string teaser, double size)
        {
            var arrow = new System.Windows.Shapes.Path
            {
                Width = 10, Height = 10, Margin = new Thickness(2, 0, 10, 0), Stretch = Stretch.Uniform, StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                VerticalAlignment = VerticalAlignment.Center,
            };
            arrow.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "TextFillColorSecondaryBrush");
            var title = Text(text, size, "TextFillColorPrimaryBrush", bold: true);
            var head = new DockPanel();
            DockPanel.SetDock(arrow, Dock.Left);
            DockPanel.SetDock(title, Dock.Left);
            head.Children.Add(arrow);
            head.Children.Add(title);
            head.Children.Add(Text(teaser, 12.5, "TextFillColorSecondaryBrush"));
            void SetArrow() => arrow.Data = Geometry.Parse(target.Visibility == Visibility.Visible ? "M 1 3 L 5 7 L 9 3" : "M 3 1 L 7 5 L 3 9");
            SetArrow();
            var button = new Button { Content = head, Style = (Style)FindResource("ChangelogHeaderButton") };
            System.Windows.Automation.AutomationProperties.SetName(button, text);
            button.Click += (_, _) =>
            {
                target.Visibility = target.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                SetArrow();
            };
            return button;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            bool current = i == 0;
            var panel = current ? ChangelogPanel : i <= shownEarlier ? earlier : older;
            if (i == 1)
            {
                var group = Toggle(earlier, L.T("Frühere Versionen", "Earlier versions"), "  ·  " + (entries.Count - 1), 13.5);
                group.Margin = new Thickness(0, 4, 0, 0);
                ChangelogPanel.Children.Add(group);
                ChangelogPanel.Children.Add(earlier);
            }

            var body = new StackPanel { Margin = new Thickness(26, 2, 0, current ? 4 : 8), Visibility = Visibility.Collapsed };
            foreach (var point in entry.Points)
            {
                var t = Text("✓  " + point, 12.5, "TextFillColorPrimaryBrush", wrap: true);
                t.Margin = new Thickness(0, 2, 0, 2);
                body.Children.Add(t);
            }
            if (entry.Fixes.Length > 0)
            {
                var head = Text(entry.Fixes.Length == 1 ? L.T("1 Fehlerbehebung", "1 fix") : L.T($"{entry.Fixes.Length} Fehlerbehebungen", $"{entry.Fixes.Length} fixes"),
                    12, "TextFillColorSecondaryBrush", bold: true);
                head.Margin = new Thickness(0, 8, 0, 2);
                body.Children.Add(head);
                foreach (var fix in entry.Fixes)
                {
                    var t = Text("•  " + fix, 12, "TextFillColorSecondaryBrush", wrap: true);
                    t.Margin = new Thickness(0, 1, 0, 1);
                    body.Children.Add(t);
                }
            }
            panel.Children.Add(Toggle(body,
                current ? L.T($"Neuerungen in {entry.Version}", $"What's new in {entry.Version}") : entry.Version,
                current || entry.Points.Length == 0 ? "" : "  ·  " + entry.Points[0],
                current ? 13.5 : 13));
            panel.Children.Add(body);
        }
        if (older.Children.Count == 0) return;

        int hidden = entries.Count - 1 - shownEarlier;
        string More() => hidden == 1 ? L.T("1 ältere Version anzeigen", "Show 1 older version") : L.T($"{hidden} ältere Versionen anzeigen", $"Show {hidden} older versions");
        var label = Text(More(), 12.5, "AccentTextFillColorPrimaryBrush", bold: true);
        label.Margin = new Thickness(22, 4, 0, 0);
        var more = new Button { Content = label, Style = (Style)FindResource("ChangelogHeaderButton") };
        more.Click += (_, _) =>
        {
            bool open = older.Visibility != Visibility.Visible;
            older.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            label.Text = open ? L.T("Weniger anzeigen", "Show less") : More();
        };
        earlier.Children.Add(older);
        earlier.Children.Add(more);
    }
}
