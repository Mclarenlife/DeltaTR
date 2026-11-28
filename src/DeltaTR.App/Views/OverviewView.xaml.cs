using System.Windows.Controls;
using System.Windows;
using DeltaTR.App.ViewModels;

namespace DeltaTR.App.Views;

public partial class OverviewView : UserControl
{
    public OverviewView() => InitializeComponent();

    private void ToggleLayout(object sender, RoutedEventArgs e)
    {
        bool editing = LayoutSettings.Visibility != Visibility.Visible;
        LayoutSettings.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        LayoutButton.Content = editing ? "完成" : "自定义面板";
    }

    private void RestoreLayout(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.RestoreOverviewPanels();
    }
}
