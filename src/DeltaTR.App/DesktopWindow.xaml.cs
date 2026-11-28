using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DeltaTR.App.ViewModels;
using DeltaTR.App.WebBridge;
using DeltaTR.Core;
using DeltaTR.Telemetry.Abstractions;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace DeltaTR.App;

public partial class DesktopWindow : Window
{
    private const string Host = "deltatr.example";
    private const string StartPage = "https://" + Host + "/index.html";
    private readonly MainViewModel model;
    private readonly DesktopBridge bridge;
    private readonly DispatcherTimer display = new(DispatcherPriority.Background);
    private readonly string profile;
    private WebView2? browser;
    private bool closed, loading, initializing;
    private DateTime lastCommandUpdate;
    internal bool EditingText => bridge.EditingText;
    internal CoreWebView2? Engine => browser?.CoreWebView2;
    internal DesktopBridge Bridge => bridge;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, in int value, int size);

    internal DesktopWindow(MainViewModel vm, string? testProfile = null, Func<RacingGame, IGameAdapter>? fixture = null)
    {
        InitializeComponent();
        model = vm;
        DataContext = vm;
        profile = testProfile ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeltaTR", "WebView2");
        bridge = new(vm, json => Engine?.PostWebMessageAsJson(json), fixture);
        SourceInitialized += (_, _) =>
        {
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            {
                int round = 2;
                DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33, in round, sizeof(int));
            }
        };
        Loaded += async (_, _) => await LoadAsync();
        Deactivated += (_, _) => bridge.ReleaseInput();
        display.Interval = TimeSpan.FromMilliseconds(180);
        display.Tick += (_, _) => UpdateDisplay();
        IsVisibleChanged += (_, _) => SetDisplayActivity();
        StateChanged += (_, _) =>
        {
            Frame.Margin = WindowState == WindowState.Maximized ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
            MaxGlyph.Text = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
            SetDisplayActivity();
        };
        vm.PropertyChanged += ModelChanged;
        vm.OperationFeedback += bridge.ShowFeedback;
        Closed += (_, _) =>
        {
            closed = true;
            display.Stop();
            vm.PropertyChanged -= ModelChanged;
            vm.OperationFeedback -= bridge.ShowFeedback;
            DiscardBrowser();
        };
        SetTitleColor();
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(model.LightTheme)) SetTitleColor();
    }

    private void SetTitleColor()
    {
        var color = model.LightTheme ? Color.FromRgb(241,243,245) : Color.FromRgb(23,28,32);
        Frame.Background = TitleBar.Background = new SolidColorBrush(color);
        if (browser != null) browser.DefaultBackgroundColor = System.Drawing.Color.FromArgb(color.R, color.G, color.B);
    }

    private void SetDisplayActivity()
    {
        var visible = !closed && IsVisible && WindowState != WindowState.Minimized;
        if (browser != null) browser.Visibility = visible ? Visibility.Visible : Visibility.Hidden;
        if (visible) { UpdateDisplay(); display.Start(); }
        else { display.Stop(); bridge.ReleaseInput(); }
    }

    private void DiscardBrowser()
    {
        bridge.Reset();
        if (browser is not { } old) return;
        browser = null;
        BrowserArea.Children.Remove(old);
        old.Dispose();
    }

    private async Task LoadAsync()
    {
        if (loading || closed) return;
        loading = true;
        try
        {
            DiscardBrowser();
            initializing = true;
            Loading.Visibility = Visibility.Visible;
            Retry.Visibility = Visibility.Collapsed;
            LoadingText.Text = "正在打开车队无线电…";
            var folder = Path.Combine(AppContext.BaseDirectory, "Web");
            if (!File.Exists(Path.Combine(folder, "index.html"))) throw new FileNotFoundException("发布目录缺少 Web/index.html。请从完整的 DeltaTR 文件夹启动。");
            var environment = await CoreWebView2Environment.CreateAsync(null, profile);
            if (closed) return;
            var view = browser = new WebView2 { AllowDrop = false };
            SetTitleColor();
            BrowserArea.Children.Add(view);
            await view.EnsureCoreWebView2Async(environment);
            if (closed || browser != view) return;
            var core = view.CoreWebView2;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.AreDefaultScriptDialogsEnabled = false;
            core.SetVirtualHostNameToFolderMapping(Host, folder, CoreWebView2HostResourceAccessKind.DenyCors);
            core.NavigationStarting += (_, e) => { if (e.Uri != StartPage) e.Cancel = true; else bridge.Reset(); };
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.WebMessageReceived += (_, e) =>
            {
                if (closed || browser != view || e.Source != StartPage) return;
                try
                {
                    bridge.Receive(e.WebMessageAsJson);
                    // A burst of range/input events needs only one visual acknowledgement per frame.
                    if (DateTime.UtcNow - lastCommandUpdate > TimeSpan.FromMilliseconds(25))
                    {
                        UpdateDisplay();
                        lastCommandUpdate = DateTime.UtcNow;
                    }
                    if (bridge.Ready) { Loading.Visibility = Visibility.Collapsed; initializing = false; }
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException or KeyNotFoundException or FormatException)
                { bridge.ShowFeedback("操作未完成：" + ex.Message); }
            };
            core.ProcessFailed += (_, e) =>
            {
                if (browser == view && e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited)
                    Dispatcher.BeginInvoke(() => { if (browser == view) Failed("界面进程已退出。可以重新加载车队无线电。"); });
            };
            core.NavigationCompleted += async (_, e) =>
            {
                if (closed || browser != view) return;
                if (!e.IsSuccess) { Failed("界面加载失败：" + e.WebErrorStatus); return; }
                await Task.Delay(TimeSpan.FromSeconds(6));
                if (browser == view && !closed && !bridge.Ready) Failed("界面资源未能加载。请检查发布目录中的 Web 文件夹。");
            };
            core.Navigate(StartPage);
            SetDisplayActivity();
        }
        catch (WebView2RuntimeNotFoundException) { Failed("需要 Microsoft Edge WebView2 运行时。安装 Microsoft Edge WebView2 Evergreen Runtime 后，点击重新加载。"); }
        catch (Exception ex) { if (!closed) Failed("无法打开无线电界面：" + ex.Message); }
        finally { loading = false; }
    }

    private void Failed(string reason)
    {
        if (closed) return;
        initializing = false;
        DiscardBrowser();
        Loading.Visibility = Retry.Visibility = Visibility.Visible;
        LoadingText.Text = reason;
    }

    private void UpdateDisplay()
    {
        if (closed || !IsVisible || WindowState == WindowState.Minimized || !bridge.Ready) return;
        try { bridge.Publish(); }
        catch (Exception ex) { if (!initializing && !closed) Failed("无法更新界面：" + ex.Message); }
    }

    private async void RetryLoad(object sender, RoutedEventArgs args) => await LoadAsync();
    private void Minimize(object sender, RoutedEventArgs args) => SystemCommands.MinimizeWindow(this);
    private void Maximize(object sender, RoutedEventArgs args)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }
    private void CloseDesktop(object sender, RoutedEventArgs args) => Close();
}
