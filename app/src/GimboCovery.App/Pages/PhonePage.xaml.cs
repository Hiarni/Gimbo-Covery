using System.Windows.Controls;

namespace GimboCovery.App.Pages;

public partial class PhonePage : Page
{
    public PhonePage()
    {
        InitializeComponent();
        DataContext = App.Vm;
        Loaded += async (_, _) => await App.Vm.RefreshPhones();
    }
}
