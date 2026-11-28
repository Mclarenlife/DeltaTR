using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DeltaTR.App.ViewModels;

namespace DeltaTR.App.Views;

public partial class AutomationView : UserControl
{
    public AutomationView() => InitializeComponent();

    private void ShowEditor(object sender, RoutedEventArgs e) => SetMode(true);
    private void ShowLibrary(object sender, RoutedEventArgs e) => SetMode(false);

    private void OpenRule(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: AutomationChoice rule }) return;
        RuleList.SelectedItem = rule;
        SetMode(true);
    }

    private void OpenSelected(object sender, MouseButtonEventArgs e)
    {
        if (RuleList.SelectedItem != null && e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(RuleList, source) is ListBoxItem) SetMode(true);
    }

    private void OpenOnEnter(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || RuleList.SelectedItem == null) return;
        SetMode(true);
        e.Handled = true;
    }

    private void SetMode(bool editing)
    {
        LibraryPanel.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        EditorPanel.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        BackButton.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        ResumeButton.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
    }
}
