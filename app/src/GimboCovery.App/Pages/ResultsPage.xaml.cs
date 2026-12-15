using System.Windows;
using System.Windows.Controls;

namespace GimboCovery.App.Pages;

public partial class ResultsPage : Page
{
    public ResultsPage()
    {
        InitializeComponent();
        DataContext = App.Vm;
    }

    private void OnAllClick(object sender, RoutedEventArgs e) => App.Vm.MarkAll(AllBox.IsChecked == true);
}
