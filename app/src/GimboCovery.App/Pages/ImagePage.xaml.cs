using System.Windows.Controls;

namespace GimboCovery.App.Pages;

public partial class ImagePage : Page
{
    public ImagePage()
    {
        InitializeComponent();
        DataContext = App.Vm;
    }
}
