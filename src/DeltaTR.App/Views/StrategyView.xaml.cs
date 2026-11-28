using System.Windows;
using System.Windows.Controls;

namespace DeltaTR.App.Views;

public partial class StrategyView : UserControl
{
    public StrategyView() => InitializeComponent();

    private void ToggleMode(object sender, RoutedEventArgs e)
    {
        bool preferences = PreferencePanel.Visibility != Visibility.Visible;
        AnalysisPanel.Visibility = preferences ? Visibility.Collapsed : Visibility.Visible;
        PreferencePanel.Visibility = preferences ? Visibility.Visible : Visibility.Collapsed;
        ModeSwitch.Content = preferences ? "返回分析" : "工程师偏好";
    }
}
