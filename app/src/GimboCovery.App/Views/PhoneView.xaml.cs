using System.Windows.Controls;

namespace GimboCovery.App.Views;

public partial class PhoneView : UserControl
{
    public PhoneView()
    {
        InitializeComponent();
        Loaded += async (_, _) => await App.Vm.RefreshPhones();
    }
}
