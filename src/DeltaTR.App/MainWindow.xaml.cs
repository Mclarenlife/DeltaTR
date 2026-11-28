using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Runtime.InteropServices;

namespace DeltaTR.App;

public partial class MainWindow : Window
{
    private const int DwmWindowCornerPreference = 33;
    private const int DwmRound = 2;
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, in int value, int size);

    public MainWindow()
    {
        InitializeComponent();
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            // A nonzero glass margin keeps WindowChrome from setting a binary GDI window region.
            // DWM owns the outline and adapts it to DPI, snap and maximization.
            SourceInitialized += (_, _) =>
            {
                int preference = DwmRound;
                DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, DwmWindowCornerPreference,
                    in preference, sizeof(int));
            };
        }
        else
        {
            // Earlier Windows versions have no composited corner preference. Blend the edge with
            // the desktop using per-pixel alpha. Keep WindowChrome for caption/resize hit testing.
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            WindowChrome.GetWindowChrome(this).GlassFrameThickness = new Thickness(0);
            WindowFrame.SizeChanged += (_, _) => UpdateLegacyMask();
        }
        StateChanged += (_, _) =>
        {
            var maximized = WindowState == WindowState.Maximized;
            WindowFrame.Margin = maximized ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
            if (AllowsTransparency) UpdateLegacyMask();
            MaximizeGlyph.Text = maximized ? "\uE923" : "\uE922";
            MaximizeButton.ToolTip = maximized ? "还原" : "最大化";
        };
    }

    private void UpdateLegacyMask()
    {
        var bounds = new Rect(WindowFrame.RenderSize);
        if (WindowState != WindowState.Normal || bounds.Width == 0 || bounds.Height == 0)
        {
            WindowFrame.OpacityMask = null;
            return;
        }
        var outline = new RectangleGeometry(bounds, 12, 12);
        var mask = new DrawingBrush(new GeometryDrawing(Brushes.White, null, outline));
        mask.Freeze();
        WindowFrame.OpacityMask = mask;
    }
    private void MinimizeWindow(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void SwitchTheme(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainViewModel viewModel) viewModel.ToggleTheme();
    }
    private void ChooseSimulator(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ViewModels.GameChoice game } &&
            DataContext is ViewModels.MainViewModel viewModel)
            viewModel.SelectedGame = game;
    }
    private void ToggleMaximize(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }
    private void CloseWindow(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);
}
