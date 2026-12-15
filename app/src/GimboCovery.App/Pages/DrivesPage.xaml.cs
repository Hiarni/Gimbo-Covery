using System.Windows.Controls;

namespace GimboCovery.App.Pages;

public partial class DrivesPage : Page
{
    public DrivesPage()
    {
        InitializeComponent();
        DataContext = App.Vm;
    }
}
