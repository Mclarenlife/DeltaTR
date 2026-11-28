using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;

namespace DeltaTR.App;

public partial class RadioOverlay : Window
{
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    private Point? avatarAnchor;
    private bool dragging, alignmentPending;

    public RadioOverlay()
    {
        InitializeComponent();
        var work = SystemParameters.WorkArea;
        Left = Math.Max(work.Left, work.Right - 450);
        Top = work.Top + 24;
        SourceInitialized += (_, _) =>
        {
            var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            source?.AddHook(KeepGameFocus);
        };
        Loaded += (_, _) => ScheduleAlignment();
        SizeChanged += (_, _) => ScheduleAlignment();
        DpiChanged += (_, _) => ScheduleAlignment();
    }

    private static IntPtr KeepGameFocus(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int MouseActivate = 0x21, DoNotActivate = 3;
        if (message != MouseActivate) return IntPtr.Zero;
        handled = true;
        return new IntPtr(DoNotActivate);
    }

    private void PlacementUpdated(object sender, DataTransferEventArgs args)
    {
        if (args.Property == Views.AssistantSurface.PlacementProperty) ScheduleAlignment();
    }

    private Point AvatarCenterOnScreen() =>
        Surface.Avatar.PointToScreen(new Point(Surface.Avatar.ActualWidth / 2, Surface.Avatar.ActualHeight / 2));

    private void ScheduleAlignment()
    {
        if (!IsLoaded || dragging || alignmentPending) return;
        alignmentPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            alignmentPending = false;
            if (!IsVisible || dragging || Surface.Avatar.ActualWidth <= 0) return;
            var center = AvatarCenterOnScreen();
            // The driver positions the dial. The card can then grow on any of its four sides.
            var anchor = avatarAnchor ??= center;
            var handle = new WindowInteropHelper(this).Handle;
            var point = new NativePoint { X = (int)Math.Round(anchor.X), Y = (int)Math.Round(anchor.Y) };
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(MonitorFromPoint(point, 2), ref info) || !GetWindowRect(handle, out var rect)) return;
            var area = info.Work;
            int x = Math.Clamp(rect.Left + (int)Math.Round(anchor.X - center.X), area.Left,
                Math.Max(area.Left, area.Right - (rect.Right - rect.Left)));
            int y = Math.Clamp(rect.Top + (int)Math.Round(anchor.Y - center.Y), area.Top,
                Math.Max(area.Top, area.Bottom - (rect.Bottom - rect.Top)));
            if (x != rect.Left || y != rect.Top)
                SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010); // no resize, reorder or activation
        });
    }

    private void DragHeader(object sender, MouseButtonEventArgs args)
    {
        if (args.LeftButton != MouseButtonState.Pressed) return;
        dragging = true;
        try { DragMove(); }
        finally
        {
            dragging = false;
            if (IsVisible) { avatarAnchor = AvatarCenterOnScreen(); ScheduleAlignment(); }
        }
    }
    private void CloseOverlay(object sender, RoutedEventArgs args) => Close();
}
