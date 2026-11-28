using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using DeltaTR.App.ViewModels;

namespace DeltaTR.App.Views;

public partial class AssistantSurface : UserControl
{
    public static readonly DependencyProperty PlacementProperty = DependencyProperty.Register(
        nameof(Placement), typeof(string), typeof(AssistantSurface), new PropertyMetadata("Right", (d, _) => ((AssistantSurface)d).ArrangeLayers()));
    public string Placement { get => (string)GetValue(PlacementProperty); set => SetValue(PlacementProperty, value); }
    public AssistantSurface()
    {
        InitializeComponent();
        ArrangeLayers();
        Bubble.IsVisibleChanged += (_, e) => { if (e.NewValue is true) MessageScroll.ScrollToTop(); };
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is INotifyPropertyChanged oldSource)
            {
                PropertyChangedEventManager.RemoveHandler(oldSource, OnNewMessage, nameof(MainViewModel.LastQuestion));
                PropertyChangedEventManager.RemoveHandler(oldSource, OnNewMessage, nameof(MainViewModel.LastRaceAlert));
            }
            if (e.NewValue is INotifyPropertyChanged newSource)
            {
                PropertyChangedEventManager.AddHandler(newSource, OnNewMessage, nameof(MainViewModel.LastQuestion));
                PropertyChangedEventManager.AddHandler(newSource, OnNewMessage, nameof(MainViewModel.LastRaceAlert));
            }
        };
    }

    // A live telemetry reply can update several times per second. Keep its reading position until the next turn.
    private void OnNewMessage(object? sender, PropertyChangedEventArgs e) => MessageScroll.ScrollToTop();

    private void ArrangeLayers()
    {
        var horizontal = Placement is "Left" or "Right";
        var textFirst = Placement is "Left" or "Top";
        Bubble.Margin = Placement switch
        {
            "Left" => new Thickness(0, 0, 5, 0),
            "Top" => new Thickness(0, 0, 0, 5),
            "Bottom" => new Thickness(0, 5, 0, 0),
            _ => new Thickness(5, 0, 0, 0)
        };
        Grid.SetColumn(Bubble, horizontal && !textFirst ? 1 : 0);
        Grid.SetRow(Bubble, !horizontal && !textFirst ? 1 : 0);
        Grid.SetColumn(Avatar, horizontal && textFirst ? 1 : 0);
        Grid.SetRow(Avatar, !horizontal && textFirst ? 1 : 0);
    }
}
