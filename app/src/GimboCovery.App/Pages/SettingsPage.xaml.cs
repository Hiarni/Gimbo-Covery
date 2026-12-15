using System.Windows.Controls;

namespace GimboCovery.App.Pages;

public partial class SettingsPage : Page
{
    public SettingsPage()
    {
        InitializeComponent();
        DataContext = App.Vm;
    }
}
