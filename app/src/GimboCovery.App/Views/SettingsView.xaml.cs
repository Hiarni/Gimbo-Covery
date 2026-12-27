using System.Windows;
using System.Windows.Controls;

namespace GimboCovery.App.Views;

public partial class SettingsView : UserControl
{
    private const string Libraries = """
        .NET, WPF, CommunityToolkit.Mvvm: Copyright (c) .NET Foundation and Contributors (MIT)
        WPF UI: Copyright (c) Leszek Pomianowski and WPF UI Contributors (MIT)
        Fluent UI System Icons: Copyright (c) Microsoft Corporation (MIT)


        """;

    public SettingsView() => InitializeComponent();

    private void Licenses_Click(object sender, RoutedEventArgs e)
    {
        if (LicenseText.Text.Length == 0)
        {
            using var reader = new StreamReader(typeof(SettingsView).Assembly.GetManifestResourceStream("LICENSE")!);
            LicenseText.Text = Libraries + reader.ReadToEnd().Trim();
        }
        LicenseBox.Visibility = LicenseBox.IsVisible ? Visibility.Collapsed : Visibility.Visible;
    }
}
