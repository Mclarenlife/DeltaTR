using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DeltaTR.App.ViewModels;

namespace DeltaTR.App.Diagnostics;

/// <summary>Opt-in integration smoke: exercise actual bindings, page views and native window commands.</summary>
internal static class ShellSmoke
{
    internal static Telemetry.Abstractions.IGameAdapter CreateFixtureAdapter(Core.RacingGame game) => new Telemetry.ACC.SyntheticAdapter(game);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("user32.dll")]
    private static extern int GetWindowRgn(IntPtr window, IntPtr region);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);

    public static async Task RunAsync(MainWindow window, MainViewModel vm, string folder, Func<Window, string, Task> render, SmokeChatHandler api, string settingsFile)
    {
        async Task WaitForState(WindowState expected)
        {
            for (var i = 0; i < 40 && window.WindowState != expected; i++)
                await Task.Delay(50);
        }
        var checks = new List<string>();
        void Require(bool condition, string check)
        {
            if (!condition) throw new InvalidOperationException("Shell smoke failed: " + check);
            checks.Add("PASS " + check);
        }
        foreach (double scale in new[] { 1.0, 1.25, 1.5 })
        {
            SurfaceRenderingSmoke.Check(scale);
            checks.Add($"PASS Card silhouette and shadow at {scale:P0} raster scale");
        }
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            var region = CreateRectRgn(0, 0, 0, 0);
            try
            {
                Require(region != IntPtr.Zero && GetWindowRgn(hwnd, region) == 0 &&
                    DwmGetWindowAttribute(hwnd, 33, out int preference, sizeof(int)) == 0 && preference == 2,
                    "Desktop compositor owns the rounded outline without a hard GDI region");
            }
            finally { DeleteObject(region); }
        }
        else Require(window.AllowsTransparency && window.WindowFrame.OpacityMask != null,
            "Earlier Windows uses an alpha-masked outline");
        Require(vm.Opponents.Count > 0 && vm.SessionWeather.Contains("气温"),
            "Radio reads weather and opponents from the connected timing fixture");
        Require(vm.PatternScene, "New profile defaults to abstract linework");
        Require(vm.UsePitHouseBridge && vm.WheelConnectionModes.Count == 2 && vm.CanChangeWheelMode,
            "Wheel display defaults to opt-in Pit House bridge with explicit independent alternative");
        vm.UsePitHouseBridge = false;
        Require(vm.WheelConnectionHelp.Contains("串口"), "Independent wheel mode explains serial ownership");
        vm.UsePitHouseBridge = true;
        Require(vm.WheelConnectionHelp.Contains("专用文字字段") && vm.WheelConnectionHelp.Contains("Fullscreen Radio") && vm.WheelButtonText.Contains("开启"),
            "Dedicated field upgrade guidance is visible and display does not start automatically");
        vm.WheelSmartSwitch = false; vm.WheelAutoPopup = false;
        Require(!Settings.RadioSettings.Load(settingsFile).WheelSmartSwitch && !Settings.RadioSettings.Load(settingsFile).WheelAutoPopup,
            "Wheel smart switching and automatic popup preferences persist");
        vm.WheelSmartSwitch = true; vm.WheelAutoPopup = true;
        var legacy = System.Text.Json.JsonSerializer.Deserialize<Settings.RadioSettings>(
            """{"RecognitionEngine":1,"UseZipformer":true,"WakeWord":"领队","InputThreshold":7}""")!;
        Require(legacy.WakeWord == "领队" && legacy.InputThreshold == 7 &&
            !System.Text.Json.JsonSerializer.Serialize(legacy).Contains("RecognitionEngine"),
            "Legacy engine selection is ignored while radio preferences survive");
        // Exercise the session switch and the same shortcut used from the radio workspace.
        var radio = FindVisual<Views.RadioView>(window)!;
        var question = vm.QuickQuestions.First();
        var exampleButton = FindShortcutButton(radio, question);
        Require(exampleButton is not null, "Radio quick question is reachable");
        exampleButton!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(vm.RadioLog.Count > 0 && vm.RadioLog[0].Question == question &&
            vm.RadioLog[0].Reply == vm.Answer, "Quick query uses normal radio route and logs one completed turn");
        int logSize = vm.RadioLog.Count;
        await Task.Delay(2200);
        Require(vm.Trace.Count >= 2 && vm.Trace[^1].Speed.HasValue && vm.Trace[^1].Tyres.All(t => t.HasValue),
            "Independent speed and four-wheel samples arrive in the workspace");
        Require(vm.RadioLog.Count == logSize, "Telemetry refresh does not duplicate a radio turn");
        if (vm.LightTheme) window.ThemeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        foreach (var page in vm.Navigation)
        {
            window.NavigationList.SelectedItem = page;
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
            Require(vm.SelectedPage == page, "Navigation binding: " + page.Key);
            var expected = page.Key switch { "overview" => "OverviewView", "radio" => "RadioView", "overlay" => "OverlayView", "vocabulary" => "VocabularyView", "automation" => "AutomationView", "strategy" => "StrategyView", _ => "SettingsView" };
            Require(FindVisual<UserControl>(window)?.GetType().Name == expected, "Content view: " + page.Key);
            await render(window, Path.Combine(folder, "page-" + page.Key + ".png"));
            var contentView = FindVisual<UserControl>(window);
            var darkBackground = ((SolidColorBrush)window.FindResource("Canvas")).Color;
            window.ThemeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await render(window, Path.Combine(folder, "light-" + page.Key + ".png"));
            Require(vm.LightTheme && Settings.RadioSettings.Load(settingsFile).LightTheme &&
                ((SolidColorBrush)window.FindResource("Canvas")).Color != darkBackground &&
                contentView == FindVisual<UserControl>(window) && vm.SelectedPage == page,
                "Light theme persists and preserves the open view: " + page.Key);
            window.ThemeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(!vm.LightTheme && ((SolidColorBrush)window.FindResource("Canvas")).Color == darkBackground,
                "Dark theme restores: " + page.Key);
        }
        await EditorNavigationSmoke.RunAsync(window, vm);
        vm.SelectedPage = vm.Navigation.Single(page => page.Key == "overview");
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
        var overview = FindVisual<Views.OverviewView>(window)!;
        overview.LayoutButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();
        await render(window, Path.Combine(folder, "custom-panels.png"));
        foreach (var item in overview.LayoutChoices.Items)
        {
            var container = overview.LayoutChoices.ItemContainerGenerator.ContainerFromItem(item)!;
            FindVisual<CheckBox>(container)!.SetCurrentValue(CheckBox.IsCheckedProperty, false);
        }
        window.UpdateLayout();
        Require(vm.OverviewEmpty && !overview.SpeedTile.IsVisible && !overview.TrendTile.IsVisible &&
            overview.LayoutButton.IsVisible, "All dashboard data panels can be hidden without losing the layout editor");
        vm.OverviewPanels["trend"].Shown = true;
        window.UpdateLayout();
        Require(overview.TrendTile.IsVisible && Math.Abs(overview.TrendTile.ActualWidth - overview.DetailGrid.ActualWidth) < 1,
            "Single remaining dashboard panel expands across the available space");
        overview.RestoreLayoutButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(vm.OverviewPanels.Values.All(p => p.Shown), "Restore default dashboard panels");
        vm.OverviewPanels["fuel"].Shown = false;
        Require(Settings.RadioSettings.Load(settingsFile).HiddenOverviewPanels["ACC"].SequenceEqual(["fuel"]),
            "Dashboard preference persists for selected simulator");
        checks.Add("PASS Phrase selection, strategy preferences and automation editor navigation");
        vm.SelectedPage = vm.Navigation.Single(page => page.Key == "vocabulary");
        vm.VocabularyFilter = "刹车温度";
        Require(vm.FilteredVocabulary.Count == 5, "Search finds aggregate and four individual brake temperatures");
        vm.VocabularyFilter = "";
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
        var vocabularyView = FindVisual<Views.VocabularyView>(window)!;
        var list = vocabularyView.Fields;
        list.SelectedItems.Clear();
        foreach (var entry in list.Items.Cast<VocabularyEntry>().Where(row => row.Field.Key is "fuel" or "position"))
            list.SelectedItems.Add(entry);
        vocabularyView.PinFields.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(vm.FilteredVocabulary.Take(2).All(row => row.IsPinned) && list.SelectedItems.Count == 2 &&
            Settings.RadioSettings.Load(settingsFile).PinnedVocabulary[vm.GameName].SetEquals(["fuel", "position"]), "Multi-select pin persists and keeps selection");
        vm.VocabularyFilter = "fuel";
        list.SelectedIndex = 0;
        vocabularyView.UnpinFields.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        vm.VocabularyFilter = "";
        Require(vm.FilteredVocabulary[0] is { IsPinned: true, Field.Key: "position" } &&
            vm.FilteredVocabulary.Count(row => row.IsPinned) == 1, "Unpin filtered field without losing another pin");
        await vm.SubmitQuestionAsync("刹车温度多少");
        Require(vm.Answer.Contains("左前、右前、左后、右后") && vm.Answer.Contains("°C"), "Brake temperatures reach the radio");
        checks.Add($"Radio vocabulary: {vm.VocabularyFields.Count} selectable queries");
        vm.SelectedField = vm.VocabularyFields.Single(f => f.Key == "airTemperature");
        vm.PhraseEditor = "报告气温\n气温";
        vm.SaveVocabularyCommand.Execute(null);
        Require(Settings.RadioSettings.Load(settingsFile).PhraseOverrides["airTemperature"].Contains("报告气温"), "Vocabulary aliases persist");
        await vm.SubmitQuestionAsync("报告气温");
        Require(vm.Answer.Contains("气温") && vm.Answer.Contains("【测试数据】"), "Custom alias queries the selected metric");
        await vm.SubmitQuestionAsync("左前胎多少");
        Require(vm.Answer.Contains("左前胎温还是胎压"), "Ask which tyre reading the driver needs");
        await vm.SubmitQuestionAsync("胎压");
        Require(vm.Answer.Contains("左前胎压") && !vm.Answer.Contains("依次"), "Follow-up answers only the requested wheel");
        vm.PhraseEditor = "油量";
        vm.SaveVocabularyCommand.Execute(null);
        Require(vm.VocabularyStatus.StartsWith("未保存"), "Conflicting alias rejected");
        vm.ResetFieldCommand.Execute(null);
        vm.SaveVocabularyCommand.Execute(null);
        Require(!Settings.RadioSettings.Load(settingsFile).PhraseOverrides.ContainsKey("airTemperature"), "Restore built-in aliases");
        vm.SelectedPage = vm.Navigation.Single(page => page.Key == "overlay");
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
        await vm.StartAsync(CreateFixtureAdapter);
        await Task.Delay(350);
        vm.ToggleOverlayCommand.Execute(null);
        var overlay = Application.Current.Windows.OfType<RadioOverlay>().Single();
        await window.Dispatcher.InvokeAsync(overlay.UpdateLayout, DispatcherPriority.ContextIdle);
        Require(vm.OverlayPhase == "idle" && !vm.BubbleVisible && overlay.IsVisible && overlay.Surface.Avatar.IsVisible &&
            overlay.Surface.Bubble.Visibility == Visibility.Collapsed, "Connected idle shows only the avatar");
        Point DialCenter() => overlay.Surface.Avatar.PointToScreen(
            new Point(overlay.Surface.Avatar.ActualWidth / 2, overlay.Surface.Avatar.ActualHeight / 2));
        var anchor = await overlay.Dispatcher.InvokeAsync(DialCenter, DispatcherPriority.ApplicationIdle);
        var handle = new WindowInteropHelper(overlay).Handle;
        // WM_MOUSEACTIVATE with HTCLIENT / WM_LBUTTONDOWN. Query the window procedure without sending a real click.
        Require(SendMessage(handle, 0x21, handle, new IntPtr((0x0201 << 16) | 1)) == new IntPtr(3),
            "Clicking the overlay requests MA_NOACTIVATE");
        await vm.StopAsync();
        await window.Dispatcher.InvokeAsync(overlay.UpdateLayout, DispatcherPriority.ContextIdle);
        Require(vm.OverlayPhase == "offline" && overlay.Surface.Bubble.IsVisible &&
            overlay.Surface.Message.Text == "未连接", "Disconnected desktop overlay shows its short status");
        // The short offline caption fits either side of the initial anchor, well inside the monitor work area.
        foreach (var side in new[] { "Left", "Right" })
        {
            vm.TextPlacement = side;
            var center = await overlay.Dispatcher.InvokeAsync(DialCenter, DispatcherPriority.ApplicationIdle);
            Require((center - anchor).Length <= 2, $"Dial stays anchored in physical pixels with short caption on {side}");
        }
        await vm.StartAsync(CreateFixtureAdapter);
        await Task.Delay(350);
        Require(!vm.BubbleVisible, "Reconnect clears the disconnected bubble");
        var reconnectedCenter = await overlay.Dispatcher.InvokeAsync(DialCenter, DispatcherPriority.ApplicationIdle);
        Require((reconnectedCenter - anchor).Length <= 2, "Collapsing the bubble preserves the dial anchor");
        vm.Question = "轮胎温度多少";
        Require(vm.OverlayPhase == "typing" && vm.OverlayCaption == "车手输入" &&
            vm.BubbleText == vm.Question, "Overlay shows driver role and draft while typing");
        Require(overlay.IsVisible && overlay.Topmost && !overlay.ShowActivated, "Independent topmost conversation window");
        var origin = overlay.PointToScreen(new Point(0, 0));
        Require(GetWindowRect(new WindowInteropHelper(overlay).Handle, out var bounds) && Math.Abs(origin.Y - bounds.Top) <= 1,
            "Overlay content begins at the native top edge");
        var pageView = FindVisual<Views.OverlayView>(window)!;
        pageView.AvatarSizeSlider.Value = 125;
        pageView.BubbleSizeSlider.Value = 80;
        pageView.TextSlider.Value = 72;
        pageView.AvatarSlider.Value = 85;
        pageView.BackdropSlider.Value = 30;
        foreach (var layout in vm.Placements)
        {
            vm.TextPlacement = layout.Key;
            await window.Dispatcher.InvokeAsync(overlay.UpdateLayout, DispatcherPriority.ContextIdle);
            foreach (var surface in new[] { overlay.Surface, pageView.Preview })
            {
                Require(Grid.GetColumn(surface.Bubble) == (layout.Key == "Right" ? 1 : 0) &&
                    Grid.GetRow(surface.Bubble) == (layout.Key == "Bottom" ? 1 : 0) &&
                    Grid.GetColumn(surface.Avatar) == (layout.Key == "Left" ? 1 : 0) &&
                    Grid.GetRow(surface.Avatar) == (layout.Key == "Top" ? 1 : 0), "Text placement " + layout.Key);
                Require(Math.Abs(surface.Avatar.Width - 92.5) < .001 && surface.Bubble.LayoutTransform.Value.M11 == .8,
                    "Independent dial and transcript scales");
                Require(Math.Abs(surface.Transcript.Opacity - .72) < .001 && Math.Abs(surface.Avatar.Opacity - .85) < .001 &&
                    Math.Abs(surface.Backdrop.Opacity - .30) < .001, "Three independent opacity bindings");
            }
        }
        vm.TextPlacement = "Right";
        // Capture the production appearance at its default dimensions. The edited profile is restored below.
        vm.AvatarSizePercent = vm.BubbleSizePercent = vm.TextOpacityPercent = vm.AvatarOpacityPercent = vm.BackdropOpacityPercent = 100;
        var surfaceView = overlay.Surface;
        var avatar = surfaceView.Avatar;
        await window.Dispatcher.InvokeAsync(overlay.UpdateLayout, DispatcherPriority.ContextIdle);
        var quietFrame = CaptureAvatar(avatar);
        surfaceView.DataContext = new
        {
            vm.LightTheme, vm.DesktopStyle, vm.AvatarSide, vm.BubbleScale, vm.TextAlpha, vm.AvatarAlpha, vm.BackdropAlpha, vm.TextPlacement,
            IsListening = true, AudioLevel = 88d, BubbleVisible = true, OverlayPhase = "listen",
            OverlayCaption = "正在收音", BubbleText = "松开讲话键发送"
        };
        try
        {
            await Task.Delay(240);
            Require(avatar.Listening && avatar.Level == 88 && avatar.Phase == "listen" &&
                surfaceView.Caption.Text == "正在收音" && !quietFrame.SequenceEqual(CaptureAvatar(avatar)),
                "Listening fixture changes the rendered radio signal and caption");
            await render(overlay, Path.Combine(folder, "overlay-listening-fixture.png"));
        }
        finally { surfaceView.ClearValue(FrameworkElement.DataContextProperty); }
        await window.Dispatcher.InvokeAsync(overlay.UpdateLayout, DispatcherPriority.ContextIdle);
        Require(!avatar.Listening && avatar.Phase == vm.OverlayPhase && avatar.Level == 0, "Dial returns to the live input state");
        await vm.SubmitQuestionAsync("工程师，我应该第几圈进站");
        Require(vm.VoiceStatus == "AI 尚未配置", "Wake request without API gives setup guidance");
        await vm.SubmitQuestionAsync("轮胎温度多少");
        Require(vm.Answer.Contains("胎温") && vm.Answer.Contains("测试数据"), "Ordinary question uses local telemetry");
        await window.Dispatcher.InvokeAsync(overlay.UpdateLayout, DispatcherPriority.ContextIdle);
        Require(surfaceView.Caption.Text == "比赛工程师" && surfaceView.Message.Text == vm.Answer &&
            avatar.Phase == "reply" && overlay.DataContext == vm, "Engineer reply reaches the native caption, transcript and dial");
        var darkInk = ((SolidColorBrush)surfaceView.Message.Foreground).Color;
        Require(!avatar.LightTheme, "Dial starts in the active dark theme");
        await render(overlay, Path.Combine(folder, "overlay-reply-dark.png"));
        vm.LightMode = true;
        await window.Dispatcher.InvokeAsync(overlay.UpdateLayout, DispatcherPriority.ContextIdle);
        Require(avatar.LightTheme && darkInk != ((SolidColorBrush)surfaceView.Message.Foreground).Color,
            "Switching theme changes both dial and message ink in the open overlay");
        await render(overlay, Path.Combine(folder, "overlay-reply-light.png"));
        vm.DarkMode = true;
        await Task.Delay(TimeSpan.FromSeconds(8.5));
        Require(!vm.BubbleVisible && overlay.IsVisible && overlay.Surface.Avatar.IsVisible &&
            overlay.Surface.Bubble.Visibility == Visibility.Collapsed, "Reply expires while the avatar stays visible");
        await render(overlay, Path.Combine(folder, "overlay-idle.png"));
        await vm.SubmitQuestionAsync("左前胎温");
        var firstReading = vm.Answer;
        for (var i = 0; i < 20 && vm.Answer == firstReading; i++) await Task.Delay(100);
        Require(vm.Answer != firstReading && vm.Answer.Contains("左前胎温"), "Tyre reading follows new samples without another question");
        await vm.SubmitQuestionAsync("左前胎温");
        Require(vm.Answer != firstReading && vm.BubbleText == vm.Answer, "Repeated tyre question reads the current sample");
        var longAlert = string.Concat(Enumerable.Repeat("前方出现黄旗，请保持车距，留意赛道指示。", 18));
        vm.PresentRaceMessage(longAlert);
        await window.Dispatcher.InvokeAsync(overlay.UpdateLayout, DispatcherPriority.ContextIdle);
        var scroll = surfaceView.MessageScroll;
        Require(avatar.Phase == "alert" && surfaceView.Caption.Text == "赛事提醒" &&
            surfaceView.Message.Text == longAlert && surfaceView.Message.TextWrapping == TextWrapping.Wrap &&
            scroll.ScrollableHeight > 0 && scroll.ScrollableWidth < 1,
            "Long race alert wraps and scrolls vertically in the native bubble");
        scroll.ScrollToEnd();
        await window.Dispatcher.InvokeAsync(overlay.UpdateLayout, DispatcherPriority.ContextIdle);
        Require(Math.Abs(scroll.VerticalOffset - scroll.ScrollableHeight) <= 1, "Last line of the long alert is reachable");
        vm.AvatarSizePercent = 125; vm.BubbleSizePercent = 80;
        vm.TextOpacityPercent = 72; vm.AvatarOpacityPercent = 85; vm.BackdropOpacityPercent = 30;
        overlay.Close();
        Require(vm.OverlayButtonText == "开启屏显", "Closing overlay resets switch");
        vm.SelectedPage = vm.Navigation.Single(p => p.Key == "settings");
        var style = Settings.RadioSettings.Load(settingsFile);
        Require(style.TextOpacity == 72 && style.AvatarOpacity == 85 && style.BackdropOpacity == 30 && style.TextPlacement == "Right" && style.AvatarSizePercent == 125 && style.BubbleSizePercent == 80, "Overlay style persists");
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
        if (Environment.GetCommandLineArgs().Contains("--smoke-mic-level"))
        {
            var samples = 0;
            void CountLevel(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (args.PropertyName == nameof(vm.AudioLevel)) samples++;
            }
            vm.PropertyChanged += CountLevel;
            try
            {
                vm.TestMicrophoneCommand.Execute(null);
                for (var i = 0; i < 20 && samples < 3; i++) await Task.Delay(50);
                Require(vm.TestMicrophoneLabel == "停止测试" && samples >= 3 && !vm.IsListening, "Selected microphone produces meter samples without PTT");
            }
            finally
            {
                vm.PropertyChanged -= CountLevel;
                if (vm.TestMicrophoneLabel == "停止测试") vm.TestMicrophoneCommand.Execute(null);
            }
            Require(vm.AudioLevel == 0 && vm.TestMicrophoneLabel == "测试麦克风", "Meter stops and clears");
        }
        var settingsView = FindVisual<Views.SettingsView>(window)!;
        settingsView.Categories.SelectedIndex = 5;
        settingsView.UpdateLayout();
        Require(settingsView.PatternChoice.IsVisible && settingsView.PatternChoice.IsChecked == true, "Theme category opens on the abstract background");
        settingsView.PhotoChoice.IsChecked = true;
        Require(vm.PhotoScene && Settings.RadioSettings.Load(settingsFile).PhotoScene, "Photographic theme is selected and saved");
        await render(window, Path.Combine(folder, "theme-settings.png"));
        vm.SelectedPage = vm.Navigation.Single(p => p.Key == "radio");
        await render(window, Path.Combine(folder, "photo-radio.png"));
        vm.SelectedPage = vm.Navigation.Single(p => p.Key == "settings");
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
        settingsView = FindVisual<Views.SettingsView>(window)!;
        settingsView.Categories.SelectedIndex = 5;
        settingsView.PatternChoice.IsChecked = true;
        Require(vm.PatternScene && !Settings.RadioSettings.Load(settingsFile).PhotoScene, "Pattern selection restores the background");
        settingsView.Categories.SelectedIndex = 0;
        string savedWakeWord = vm.WakeWordEdit;
        vm.WakeWordEdit = "测试草稿";
        window.ThemeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(vm.WakeWordEdit == "测试草稿" && Settings.RadioSettings.Load(settingsFile).WakeWord == savedWakeWord,
            "Appearance switching keeps unsaved radio edits in memory only");
        vm.WakeWordEdit = savedWakeWord;
        window.ThemeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task CheckInputsAsync(Views.SettingsView controlsView)
        {
            controlsView.Categories.SelectedIndex = 0;
            controlsView.UpdateLayout();
            var picker = controlsView.AlertGameSelector;
            var originalSelection = picker.SelectedIndex;
            picker.BringIntoView();
            picker.Focus();
            picker.ApplyTemplate();
            var toggle = (System.Windows.Controls.Primitives.ToggleButton)picker.Template.FindName("DropToggle", picker);
            toggle.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
            await Task.Delay(200);
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
            Require(picker.IsDropDownOpen, "Themed dropdown opens from its toggle");
            var popup = (System.Windows.Controls.Primitives.Popup)picker.Template.FindName("PART_Popup", picker);
            var menu = (FrameworkElement)popup.Child;
            var popupBitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth),
                (int)Math.Ceiling(menu.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            popupBitmap.Render(menu);
            var popupEncoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            popupEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(popupBitmap));
            using (var menuImage = File.Create(Path.Combine(folder, "dropdown-open.png"))) popupEncoder.Save(menuImage);
            picker.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(window), Environment.TickCount, System.Windows.Input.Key.Down)
                { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
            picker.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(window), Environment.TickCount, System.Windows.Input.Key.Enter)
                { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
            Require(picker.SelectedIndex == originalSelection + 1, "Themed dropdown supports arrow-key selection and Enter commits");
            picker.SetCurrentValue(System.Windows.Controls.ComboBox.IsDropDownOpenProperty, true);
            await Task.Delay(200);
            picker.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(window), Environment.TickCount, System.Windows.Input.Key.Escape)
                { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
            Require(!picker.IsDropDownOpen, "Escape dismisses the themed dropdown");
            await Task.Delay(200);
            Require(System.Windows.Input.Mouse.Captured == null, "Closing dropdown releases mouse capture");
            picker.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedIndexProperty, originalSelection);
            var originalThreshold = vm.InputThreshold;
            controlsView.Categories.SelectedIndex = 1;
            controlsView.UpdateLayout();
            controlsView.InputThresholdSlider.BringIntoView();
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
            controlsView.InputThresholdSlider.SetCurrentValue(System.Windows.Controls.Primitives.RangeBase.ValueProperty, 20d);
            var sliderTrack = (System.Windows.Controls.Primitives.Track)controlsView.InputThresholdSlider.Template.FindName("PART_Track", controlsView.InputThresholdSlider);
            sliderTrack.Thumb.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(30, 0));
            Require(vm.InputThreshold > 20, "Themed slider drag updates the bound microphone threshold");
            await render(window, Path.Combine(folder, "settings-sliders.png"));
            controlsView.InputThresholdSlider.SetCurrentValue(System.Windows.Controls.Primitives.RangeBase.ValueProperty, (double)originalThreshold);
        }
        settingsView.AlertGameSelector.SelectedItem = vm.Games.Single(g => g.Id == Core.RacingGame.LMU);
        settingsView.YellowAlertChoice.IsChecked = false;
        var alerts = Settings.RadioSettings.Load(settingsFile).RaceAlerts;
        Require(!alerts["LMU"].HasFlag(Engineer.RaceAlertKind.Yellow) && vm.SelectedGame.Id == Core.RacingGame.ACC,
            "Race alert checkboxes persist for another game without changing the connected simulator");
        settingsView.AlertGameSelector.SelectedItem = vm.SelectedGame;
        Require(settingsView.YellowAlertChoice.IsChecked == true, "Current game's yellow flag choice stays enabled");
        // Hold a sample constant so that only dragging the settings slider can change the gate.
        Require(vm.CanTalk && vm.RecognitionDescription.Contains("SenseVoice"), "Offline recognizer available");
        settingsView.Categories.SelectedIndex = 1;
        settingsView.UpdateLayout();
        await render(window, Path.Combine(folder, "sensevoice-settings.png"));
        var previousThreshold = vm.InputThreshold;
        vm.AudioLevel = 11.75;
        settingsView.InputThresholdSlider.Value = 12;
        Require(settingsView.ThresholdLine.Threshold == 12 && settingsView.AcceptedInputMeter.Value == 0 &&
            settingsView.RawInputMeter.Value == 11.75, "Input below the threshold stays visible as raw audio only");
        settingsView.InputThresholdSlider.Value = 11;
        Require(settingsView.ThresholdLine.Threshold == 11 && settingsView.AcceptedInputMeter.Value == 11.75 &&
            vm.InputThreshold == 11, "Dragging the threshold accepts the same sample immediately");
        vm.AudioLevel = 0;
        settingsView.InputThresholdSlider.Value = previousThreshold;
        settingsView.ImperialChoice.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
        Require(Settings.RadioSettings.Load(settingsFile).ImperialUnits && vm.Speed.Contains("mph") &&
            vm.Wheels.All(w => w.Values.Contains("°F") && w.Values.Contains("psi")), "Imperial switch refreshes dashboard and persists");
        await vm.SubmitQuestionAsync("气温");
        Require(vm.Answer.Contains("75.2 °F"), "Radio temperature in Fahrenheit");
        settingsView.MetricChoice.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
        var metricPersisted = !Settings.RadioSettings.Load(settingsFile).ImperialUnits;
        Require(vm.Answer.Contains("24.0 °C") && vm.Wheels.All(w => w.Values.Contains("psi")) && metricPersisted,
            $"Metric switch updates local reply and tyre readings (answer={vm.Answer}, metric saved={metricPersisted})");
        settingsView.BindTalkButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        using (var controllers = new Input.WheelButtons())
        {
            var hardware = controllers.Read(new WindowInteropHelper(window).Handle);
            checks.Add("DirectInput read: " + controllers.Status + " (" + hardware.Count + ")");
        }
        var wheelId = Guid.NewGuid();
        var releasedWheel = new Input.WheelState(wheelId, "测试方向盘", new bool[128]);
        var pressedWheel = releasedWheel with { Buttons = new bool[128] };
        pressedWheel.Buttons[63] = true;
        Require(Input.PushToTalk.FindPressedButton([], [pressedWheel]) is null, "Held button on attach does not bind");
        var wheelBinding = Input.PushToTalk.FindPressedButton([releasedWheel], [pressedWheel])!;
        vm.AcceptBinding(wheelBinding);
        Require(Settings.RadioSettings.Load(settingsFile).PushToTalkBinding == wheelBinding &&
            vm.BoundDeviceLabel == "测试方向盘 · 按钮 64", "Wheel device ID and button persist");
        var held = new Input.HoldButton();
        Require(new bool?[] { false, true, true, false, true, null, true }.Select(held.Update).SequenceEqual(
            [Input.TalkEdge.None, Input.TalkEdge.Press, Input.TalkEdge.None, Input.TalkEdge.Release, Input.TalkEdge.Press, Input.TalkEdge.Lost, Input.TalkEdge.None]), "Hold, release, unplug and rearm");
        settingsView.BindTalkButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var keyPress = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(settingsView), Environment.TickCount, System.Windows.Input.Key.F9)
        { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent };
        settingsView.BindTalkButton.RaiseEvent(keyPress);
        Require(Settings.RadioSettings.Load(settingsFile).PushToTalkBinding == Input.TalkBinding.Keyboard(0x78) && vm.TalkLabel.Contains("F9"), "Selected talk key applies and persists");
        settingsView.Categories.SelectedIndex = 4;
        settingsView.UpdateLayout();
        FindVisual<Expander>(window)!.IsExpanded = true;
        vm.FieldFilter = "pressure."; vm.CompactTables = true;
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
        var table = FindVisual<DataGrid>(window)!;
        Require(table.Items.Count == 4 && table.RowHeight == 30, "Field filter + compact preference in actual DataGrid");
        vm.FieldFilter = "no-such-field";
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
        Require(table.Items.Count == 0, "Empty field filter");
        vm.FieldFilter = ""; vm.CompactTables = false;
        vm.ApiAddress = "http://localhost:8080/v1";
        vm.UseTencentTts = true;
        vm.TestSpeakerCommand.Execute(null);
        Require(vm.SpeechOutputStatus.Contains("AppID"), "Incomplete Tencent preview explains missing credentials");
        vm.TencentAppId = "12345"; vm.TencentSecretId = "fixture-cloud-id"; vm.TencentSecretKey = "fixture-cloud-key";
        vm.SelectedTencentVoice = vm.TencentVoices.Single(v => v.Id == 101018);
        settingsView.OutputRate.Value = 2;
        vm.SaveSpeechOutputCommand.Execute(null);
        var tts = Settings.RadioSettings.Load(settingsFile);
        Require(tts.SpeechRate == 2 && vm.SpeechRateLabel == "快速", "Output rate slider and saved preference");
        Require(tts.UseTencentTts && tts.TencentVoiceId == vm.SelectedTencentVoice.Id &&
            Settings.RadioSettings.Decrypt(tts.ProtectedTencentKey) == vm.TencentSecretKey &&
            Settings.RadioSettings.Decrypt(tts.ProtectedTencentId) == vm.TencentSecretId &&
            !File.ReadAllText(settingsFile).Contains("fixture-cloud-") && vm.OutputDescription.Contains("智靖"),
            "Tencent voice selection persists with protected credentials");
        vm.UseTencentTts = false;
        vm.SaveSpeechOutputCommand.Execute(null);
        Require(!vm.OutputDescription.Contains("腾讯云"), "Local speech restored after disabling cloud output");
        vm.ApiModel = "smoke-model";
        vm.ApiKeyEdit = "synthetic-smoke-key";
        Require(!vm.EnhanceVoice && !vm.ReduceNoise, "Existing settings leave microphone effects off");
        settingsView.ReduceNoiseChoice.IsChecked = true;
        Require(vm.ReduceNoise && !vm.EnhanceVoice, "Noise suppression can be used independently");
        settingsView.EnhanceVoiceChoice.IsChecked = true;
        vm.WakeWordEdit = "队长";
        vm.SaveSettingsCommand.Execute(null);
        var saved = Settings.RadioSettings.Load(settingsFile);
        Require(saved.EnhanceVoice && saved.ReduceNoise, "Microphone effects persist");
        Require(saved.WakeWord == "队长" && saved.Decrypt() == vm.ApiKeyEdit &&
            !File.ReadAllText(settingsFile).Contains(vm.ApiKeyEdit), "Settings and user-encrypted key round trip");
        await vm.SubmitQuestionAsync("轮胎温度多少");
        Require(api.Requests == 0 && vm.Answer.Contains("胎温"), "Telemetry bypasses configured API");
        await vm.SubmitQuestionAsync("工程师，我应该第几圈进站");
        Require(api.Requests == 0, "Former wake word cannot send to API");
        await vm.SubmitQuestionAsync("队长，我应该第几圈进站");
        Require(api.Requests == 1 && vm.Answer.Contains("每圈油耗") && vm.Answer.StartsWith("【测试数据】"), "Custom wake routes to API and labels reply");
        await vm.SubmitQuestionAsync("队长，为什么");
        Require(api.Requests == 2 && api.LastBody.Contains("assistant"), "AI follow-up includes prior conversation");
        vm.SelectedPage = vm.Navigation.Single(p => p.Key == "strategy");
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
        var strategyView = FindVisual<Views.StrategyView>(window)!;
        strategyView.LengthSelector.SelectedItem = vm.StrategyLengths.Single(p => p.Id == Engineer.ReplyLength.Detailed);
        strategyView.ApproachSelector.SelectedItem = vm.StrategyApproaches.Single(p => p.Id == Engineer.StrategyApproach.Conservative);
        strategyView.InstructionsEditor.SetCurrentValue(TextBox.TextProperty, "先给结论，称呼我为车手。");
        strategyView.InstructionsEditor.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        strategyView.TyreChoice.IsChecked = false;
        strategyView.SaveButton.Command.Execute(null);
        var strategy = Settings.RadioSettings.Load(settingsFile).Strategies["ACC"];
        Require(strategy.ReplyLength == Engineer.ReplyLength.Detailed && strategy.Approach == Engineer.StrategyApproach.Conservative &&
            !strategy.ShowTyres && strategy.Instructions.Contains("先给结论"), "Strategy preferences and display choices persist");
        Require(!strategyView.TyreCard.IsVisible && strategyView.PitCard.IsVisible, "Strategy display selection controls cards");
        var beforeStrategy = api.Requests;
        vm.PitAnalysis.RunCommand.Execute(null);
        for (var i = 0; i < 100 && vm.PitAnalysis.Result.Contains("正在分析"); i++) await Task.Delay(20);
        Require(api.Requests == beforeStrategy + 1 && vm.PitAnalysis.Result.Contains("每圈油耗") &&
            vm.PitAnalysis.UpdatedText.Contains("ACC"), "Pit analysis uses existing AI route and shows a timestamped result");
        using (var body = System.Text.Json.JsonDocument.Parse(api.LastBody))
        {
            var messages = body.RootElement.GetProperty("messages");
            Require(messages[0].GetProperty("content").GetString()!.Contains("优先完赛") &&
                messages[messages.GetArrayLength() - 1].GetProperty("content").GetString()!.Contains("先给结论"),
                "Saved conversation preferences reach the AI request");
        }
        await render(window, Path.Combine(folder, "strategy-analysis.png"));
        await vm.SubmitQuestionAsync("轮胎温度多少");
        var originalWidth = window.Width; var originalHeight = window.Height;
        window.Width = 1080; window.Height = 720;
        foreach (var page in vm.Navigation)
        {
            window.NavigationList.SelectedItem = page;
            await render(window, Path.Combine(folder, "compact-" + page.Key + ".png"));
        }
        window.Width = originalWidth; window.Height = originalHeight;
        window.MaximizeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitForState(WindowState.Maximized);
        Require(window.WindowState == WindowState.Maximized, "Caption maximize command (state: " + window.WindowState + ", enabled: " + window.IsEnabled + ", captured: " + System.Windows.Input.Mouse.Captured + ")");
        await render(window, Path.Combine(folder, "maximized.png"));
        window.MaximizeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitForState(WindowState.Normal);
        Require(window.WindowState == WindowState.Normal, "Caption restore command");
        window.MinimizeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitForState(WindowState.Minimized);
        Require(window.WindowState == WindowState.Minimized, "Caption minimize command");
        SystemCommands.RestoreWindow(window);
        await Task.Delay(120);
        // Exercise native caption commands before popup focus on a non-interactive test desktop.
        vm.SelectedPage = vm.Navigation.Single(page => page.Key == "settings");
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
        await CheckInputsAsync(FindVisual<Views.SettingsView>(window)!);
        vm.SelectedPage = vm.Navigation[0];
        vm.LiveCommand.Execute(null);
        await Task.Delay(1100);
        Require(vm.ConnectLabel == "重新检测 ACC" && vm.Notice == vm.SourceDescription, "Connect action switches from the test fixture and reports actual state");
        checks.Add(vm.SourceLabel + " · " + vm.SourceDescription);
        if (Environment.GetCommandLineArgs().Contains("--smoke-live-tyres"))
        {
            for (var sample = 0; sample < 3; sample++)
            {
                await vm.SubmitQuestionAsync("胎压");
                checks.Add($"{vm.RadioAnswerLabel} · {vm.Answer}");
                await vm.SubmitQuestionAsync("胎温");
                checks.Add($"{vm.RadioAnswerLabel} · {vm.Answer}");
                if (sample < 2) await Task.Delay(2500);
            }
        }
        var acc = vm.Games.Single(g => g.Id == Core.RacingGame.ACC);
        foreach (var game in new[] { Core.RacingGame.LMU, Core.RacingGame.IRacing })
        {
            window.GamePicker.SelectedItem = vm.Games.Single(g => g.Id == game);
            for (var i = 0; i < 100 && (!vm.HasGame || vm.SelectedGame.Id != game); i++) await Task.Delay(20);
            Require(vm.HasGame && vm.SelectedGame.Id == game && !vm.AccFeatures, "Sidebar activates " + game);
            Require(vm.OverviewPanels["fuel"].Shown, "Dashboard panel visibility is isolated for " + game);
            Require(vm.VocabularyFields.All(f => !f.Key.StartsWith("UDP.")), "ACC broadcast vocabulary hidden in " + game);
            await vm.StartAsync(CreateFixtureAdapter); await Task.Delay(350);
            await vm.SubmitQuestionAsync(game == Core.RacingGame.LMU ? "胎压" : "左前冷胎压多少");
            Require(vm.Answer.Contains("psi") && vm.Answer.Contains("测试数据"), "Per-game tyre query in " + game);
            await vm.SubmitQuestionAsync("前车是谁");
            Require(vm.Answer.Contains("示例前车车手") && vm.Answer.Contains("测试数据"), "Local race reports in " + game);
            checks.Add($"{game} vocabulary: {vm.VocabularyFields.Count} query items");
            await render(window, Path.Combine(folder, $"radio-{game}.png"));
            vm.SelectedField = vm.VocabularyFields.Single(f => f.Key == "fuel");
            vm.PhraseEditor = game == Core.RacingGame.LMU ? "勒芒剩油" : "爱赛车剩油";
            vm.SaveVocabularyCommand.Execute(null);
            await vm.SubmitQuestionAsync(vm.PhraseEditor);
            Require(vm.Answer.Contains("燃油"), "Per-game phrase overrides apply in " + game);
            if (game == Core.RacingGame.IRacing)
            {
                vm.SelectedPage = vm.Navigation.Single(p => p.Key == "vocabulary");
                vm.VocabularyFilter = "Precipitation";
                Require(vm.FilteredVocabulary.Any(f => f.Field.Key == "IR.Var.Precipitation"), "iRacing reference variable searchable by SDK name");
                vm.SelectedField = vm.VocabularyFields.Single(f => f.Key == "IR.Var.Precipitation");
                Require(vm.PhraseEditor.Contains("下雨吗") && vm.SelectedField.Detail.Contains("原始单位"),
                    "iRacing weather aliases and source metadata shown");
                await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
                await render(window, Path.Combine(folder, "vocabulary-IRacing.png"));
                vm.VocabularyFilter = "";
                vm.SelectedPage = vm.Navigation.Single(p => p.Key == "radio");
                var previousQuestion = vm.LastQuestion;
                for (int i = 0; i < 125 && !vm.LastRaceAlert.Contains("黄旗"); i++) await Task.Delay(200);
                Require(vm.LastRaceAlert.Contains("黄旗") && vm.BubbleText == vm.LastRaceAlert &&
                    vm.LastQuestion == previousQuestion && vm.Answer.Contains("燃油"),
                    $"Simulated yellow reaches the radio and overlay without replacing the driver's query (alert={vm.LastRaceAlert}, bubble={vm.BubbleText}, answer={vm.Answer})");
            }
        }
        await vm.SelectGameAsync(acc); await vm.StartAsync(CreateFixtureAdapter); await Task.Delay(300);
        Require(!vm.OverviewPanels["fuel"].Shown, "Dashboard restores ACC panel selection on return");
        vm.RestoreOverviewPanels();
        await vm.SubmitQuestionAsync("勒芒剩油");
        Require(vm.Answer.Contains("未匹配"), "LMU custom phrases do not leak into ACC");
        vm.SelectedPage = vm.Navigation.Single(p => p.Key == "automation");
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle);
        var automationView = FindVisual<Views.AutomationView>(window)!;
        automationView.StartTemplateButton.Command.Execute(null);
        automationView.SaveRuleButton.Command.Execute(null);
        Require(Settings.RadioSettings.Load(settingsFile).Automations.Any(r => r.Trigger == Engineer.RadioTrigger.RaceStart),
            "Race-start template saves with current-game binding");
        automationView.IntervalTemplateButton.Command.Execute(null);
        automationView.IntervalSeconds.SetCurrentValue(TextBox.TextProperty, "10");
        automationView.IntervalSeconds.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        automationView.SaveRuleButton.Command.Execute(null);
        var savedRule = Settings.RadioSettings.Load(settingsFile).Automations.Single(r => r.Trigger == Engineer.RadioTrigger.Interval);
        Require(savedRule.IntervalSeconds == 10 && savedRule.Actions.SequenceEqual(new[] {
            Engineer.RadioAction.Position, Engineer.RadioAction.GapLeader, Engineer.RadioAction.GapAhead }),
            "Interval template preserves action order and edited seconds");
        vm.SelectedAction = vm.ActionSequence[2];
        vm.MoveAutomationActionUpCommand.Execute(null);
        Require(vm.ActionSequence[1].Id == Engineer.RadioAction.GapAhead, "Action reorder");
        vm.SelectedAction = vm.ActionSequence[1];
        vm.MoveAutomationActionDownCommand.Execute(null);
        vm.SaveAutomationCommand.Execute(null);
        await vm.StartAsync(CreateFixtureAdapter);
        for (int i = 0; i < 65 && !vm.AutomationStatus.Contains("头车"); i++) await Task.Delay(200);
        Require(vm.AutomationStatus.Contains("上次执行") && vm.LastRaceAlert.Contains("12.4 秒") &&
            vm.LastRaceAlert.Contains("1.8 秒"), "Periodic automation reaches the normal radio and overlay pipeline");
        await render(window, Path.Combine(folder, "automation-running.png"));
        vm.AutomationEnabled = false; vm.SaveAutomationCommand.Execute(null);
        Require(Settings.RadioSettings.Load(settingsFile).Automations.Single(r => r.Id == savedRule.Id).Enabled == false,
            "Disable automation persists");
        await vm.SelectGameAsync(vm.Games.Single(g => g.Id == Core.RacingGame.LMU));
        Require(vm.Automations.Count == 0, "Automations do not leak across games");
        Require(vm.StrategyInstructions == "" && vm.ShowTyreAnalysis && vm.PitAnalysis.UpdatedText == "",
            "Strategy preferences and results are isolated by game");
        await vm.SelectGameAsync(acc);
        Require(vm.StrategyInstructions.Contains("先给结论") && !vm.ShowTyreAnalysis,
            "Strategy preferences restore when returning to the game");
        await vm.SelectGameAsync(vm.Games[0]);
        Require(!vm.HasGame && !vm.CanTalk && !window.GameWorkspace.IsVisible && !vm.LiveCommand.CanExecute(null),
            "Clearing the game locks the workspace and PTT");
        await render(window, Path.Combine(folder, "choose-game.png"));
        await vm.SelectGameAsync(acc);
        await File.WriteAllLinesAsync(Path.Combine(folder, "shell-smoke.log"), checks);
    }

    private static byte[] CaptureAvatar(FrameworkElement avatar)
    {
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)avatar.ActualWidth, (int)avatar.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        avatar.UpdateLayout();
        var bounds = new Rect(0, 0, avatar.ActualWidth, avatar.ActualHeight);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            context.DrawRectangle(new VisualBrush(avatar) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds }, null, bounds);
        bitmap.Render(visual);
        var stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    private static Button? FindShortcutButton(DependencyObject node, string question)
    {
        if (node is Button { Content: string text } button && text == question) return button;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            if (FindShortcutButton(VisualTreeHelper.GetChild(node, i), question) is { } found) return found;
        return null;
    }

    private static T? FindVisual<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) return found;
            var nested = FindVisual<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }
}
