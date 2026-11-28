using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows.Input;
using DeltaTR.App.Input;
using DeltaTR.App.ViewModels;

namespace DeltaTR.App.WebBridge;

internal static class SettingsWorkspace
{
    private const int FieldsPerPage = 50;

    private sealed class Tabs
    {
        public string Settings = "race";
        public string Overlay = "desktop";
        public int FieldPage;
        public GameChoice? FieldGame;
    }

    private static readonly ConditionalWeakTable<MainViewModel, Tabs> OpenTabs = new();

    public static object Snapshot(MainViewModel vm, string page)
    {
        var tabs = OpenTabs.GetOrCreateValue(vm);
        if (page == "overlay")
            return new { section = tabs.Overlay, body = tabs.Overlay == "wheel" ? Wheel(vm) : Desktop(vm) };

        object body = tabs.Settings switch
        {
            "input" => new
            {
                devices = vm.InputDevices, device = vm.SelectedInput?.Number,
                vm.TestMicrophoneLabel, vm.CanTestMicrophone, vm.AudioLevel, vm.AcceptedInputLevel,
                vm.InputThreshold, vm.InputMeterStatus, vm.LastInput, vm.EnhanceVoice, vm.ReduceNoise,
                vm.VoiceEnabled, vm.BoundDeviceLabel, vm.BindingInput, vm.BindButtonLabel, vm.BindingHelp,
                vm.RecognitionDescription
            },
            "output" => new
            {
                devices = vm.OutputDevices, device = vm.SelectedOutput?.Number, vm.Volume, vm.SpeakReplies,
                vm.SpeechRate, vm.SpeechRateLabel, vm.OutputDescription, vm.UseTencentTts, vm.TencentAppId,
                vm.TencentVoices, tencentVoice = vm.SelectedTencentVoice?.Id,
                hasCloudId = vm.TencentSecretId.Length > 0, hasCloudKey = vm.TencentSecretKey.Length > 0,
                vm.SpeechOutputStatus
            },
            "ai" => new { vm.WakeWordEdit, vm.ApiAddress, vm.ApiModel, hasKey = vm.ApiKeyEdit.Length > 0 },
            "fields" => Fields(vm, tabs),
            "theme" => new { vm.LightTheme, vm.PhotoScene },
            _ => new
            {
                vm.GameName, vm.SourceDescription, vm.ConnectLabel, vm.SourceLabel, vm.ImperialUnits,
                vm.AccFeatures, vm.BroadcastStatus, vm.NativeRaceStatus,
                games = vm.AlertGames.Select(g => new { id = g.Id.ToString(), g.Name }),
                alertGame = vm.AlertGame.Id.ToString(),
                alerts = new { yellow = vm.AnnounceYellow, blue = vm.AnnounceBlue, green = vm.AnnounceGreen,
                    position = vm.AnnouncePosition, penalty = vm.AnnouncePenalty, pit = vm.AnnouncePit,
                    lap = vm.AnnounceLap, session = vm.AnnounceSession }
            }
        };
        return new { section = tabs.Settings, body, vm.SettingsStatus };
    }

    private static object Fields(MainViewModel vm, Tabs tabs)
    {
        if (tabs.FieldGame != vm.SelectedGame)
        {
            tabs.FieldGame = vm.SelectedGame;
            tabs.FieldPage = 0;
        }
        var page = vm.ReadFieldPage(tabs.FieldPage, FieldsPerPage);
        tabs.FieldPage = page.Page;
        return new
        {
            vm.FieldFilter, rows = page.Rows, fieldTotal = page.Count, fieldPage = page.Page, fieldPages = page.Pages,
            vm.EmptyFieldMessage, vm.Status, vm.FrameInfo, vm.ShowTechnicalDetails, vm.AccFeatures, vm.CalibrationSummary
        };
    }

    private static object Desktop(MainViewModel vm) => new
    {
        vm.DesktopStyle, vm.TextPlacement, vm.Placements, vm.AvatarSizePercent, vm.BubbleSizePercent, vm.TextOpacityPercent,
        vm.AvatarOpacityPercent, vm.BackdropOpacityPercent, vm.OverlayButtonText, vm.OverlayPhase, vm.OverlayCaption,
        vm.BubbleVisible, vm.BubbleText, vm.IsListening, vm.AudioLevel, vm.LightTheme, vm.PhotoScene
    };

    private static object Wheel(MainViewModel vm) => new
    {
        vm.WheelStyle, vm.WheelButtonText, vm.WheelStatus, vm.WheelConnectionModes, vm.UsePitHouseBridge, vm.CanChangeWheelMode,
        vm.WheelPorts, port = vm.SelectedWheelPort?.Port, vm.WheelSmartSwitch, vm.WheelAutoPopup,
        vm.PitHousePath, vm.WheelConnectionHelp
    };

    public static bool Handle(MainViewModel vm, string action, JsonElement args)
    {
        if (!vm.HasGame) return false;
        var value = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("value", out var v) ? v : default;
        string s = value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
        bool flag = value.ValueKind == JsonValueKind.True;
        bool boolean = value.ValueKind is JsonValueKind.True or JsonValueKind.False;
        int n = 0;
        bool number = value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out n);
        var tabs = OpenTabs.GetOrCreateValue(vm);
        switch (action)
        {
            case "settings.tab" when s is "race" or "input" or "output" or "ai" or "fields" or "theme":
                if (tabs.Settings == "input" && s != "input")
                {
                    vm.SetBindingMode(false);
                    vm.StopMicrophoneTest();
                }
                tabs.Settings = s; break;
            case "overlay.tab" when s is "desktop" or "wheel": tabs.Overlay = s; break;
            case "settings.connect": Run(vm.LiveCommand); break;
            case "settings.disconnect": Run(vm.StopCommand); break;
            case "settings.enableBroadcast" when vm.AccFeatures: Run(vm.EnableBroadcastCommand); break;
            case "settings.units" when s == "imperial": vm.ImperialUnits = true; break;
            case "settings.units" when s == "metric": vm.MetricUnits = true; break;
            case "settings.alertGame" when vm.AlertGames.FirstOrDefault(g => g.Id.ToString() == s) is { } game:
                vm.AlertGame = game; break;
            case "settings.alert" when boolean:
                if (!args.TryGetProperty("key", out var key) || key.ValueKind != JsonValueKind.String) return false;
                return SetAlert(vm, key.GetString(), flag);
            case "settings.inputDevice" when number && vm.InputDevices.Find(d => d.Number == n) is { } input:
                vm.SelectedInput = input; break;
            case "settings.outputDevice" when number && vm.OutputDevices.Find(d => d.Number == n) is { } output:
                vm.SelectedOutput = output; break;
            case "settings.refreshDevices": Run(vm.RefreshDevicesCommand); break;
            case "settings.testMic" when vm.CanTestMicrophone: Run(vm.TestMicrophoneCommand); break;
            case "settings.threshold" when number: vm.InputThreshold = n; break;
            case "settings.enhance" when boolean: vm.EnhanceVoice = flag; break;
            case "settings.noise" when boolean: vm.ReduceNoise = flag; break;
            case "settings.voiceEnabled" when boolean: vm.VoiceEnabled = flag; break;
            case "settings.bind" when boolean: vm.SetBindingMode(flag); break;
            case "settings.bindKey" when number && vm.BindingInput: vm.AcceptBinding(TalkBinding.Keyboard(n)); break;
            case "settings.speak" when boolean: vm.SpeakReplies = flag; break;
            case "settings.volume" when number: vm.Volume = Math.Clamp(n, 0, 100); break;
            case "settings.rate" when number: vm.SpeechRate = n; break;
            case "settings.testSpeaker": Run(vm.TestSpeakerCommand); break;
            case "settings.cloud" when boolean: vm.UseTencentTts = flag; break;
            case "settings.cloudVoice" when number && vm.TencentVoices.FirstOrDefault(x => x.Id == n) is { } voice:
                vm.SelectedTencentVoice = voice; break;
            case "settings.cloudAppId" when value.ValueKind == JsonValueKind.String: vm.TencentAppId = s; break;
            case "settings.cloudId" when value.ValueKind == JsonValueKind.String: vm.TencentSecretId = s; break;
            case "settings.cloudKey" when value.ValueKind == JsonValueKind.String: vm.TencentSecretKey = s; break;
            case "settings.wakeWord" when value.ValueKind == JsonValueKind.String: vm.WakeWordEdit = s; break;
            case "settings.apiAddress" when value.ValueKind == JsonValueKind.String: vm.ApiAddress = s; break;
            case "settings.apiModel" when value.ValueKind == JsonValueKind.String: vm.ApiModel = s; break;
            case "settings.apiKey" when value.ValueKind == JsonValueKind.String: vm.ApiKeyEdit = s; break;
            case "settings.save": Run(vm.SaveSettingsCommand); break;
            case "settings.saveOutput": Run(vm.SaveSpeechOutputCommand); break;
            case "settings.filter" when value.ValueKind == JsonValueKind.String:
                if (vm.FieldFilter != s) { vm.FieldFilter = s; tabs.FieldPage = 0; }
                break;
            case "settings.fieldStep" when tabs.Settings == "fields" && number && n is -1 or 1:
                tabs.FieldPage += n; break;
            case "settings.calibration" when vm.AccFeatures: Run(vm.CalibrationWizardCommand); break;
            case "settings.loadCalibration" when vm.AccFeatures: Run(vm.CalibrationCommand); break;
            case "settings.appearance" when s == "light": vm.LightMode = true; break;
            case "settings.appearance" when s == "dark": vm.DarkMode = true; break;
            case "settings.scene" when s == "photo": vm.PhotoScene = true; break;
            case "settings.scene" when s == "pattern": vm.PatternScene = true; break;
            case "overlay.toggle": Run(vm.ToggleOverlayCommand); break;
            case "overlay.desktopStyle" when s is "studio" or "apex" or "glass": vm.DesktopStyle = s; break;
            case "overlay.placement" when vm.Placements.Any(p => p.Key == s): vm.TextPlacement = s; break;
            case "overlay.avatarSize" when number: vm.AvatarSizePercent = n; break;
            case "overlay.bubbleSize" when number: vm.BubbleSizePercent = n; break;
            case "overlay.textOpacity" when number: vm.TextOpacityPercent = n; break;
            case "overlay.avatarOpacity" when number: vm.AvatarOpacityPercent = n; break;
            case "overlay.backdropOpacity" when number: vm.BackdropOpacityPercent = n; break;
            case "overlay.toggleWheel": Run(vm.ToggleWheelScreenCommand); break;
            case "overlay.wheelFolder": Run(vm.OpenWheelDashboardCommand); break;
            case "overlay.bridge" when vm.CanChangeWheelMode && boolean: vm.UsePitHouseBridge = flag; break;
            case "overlay.port" when vm.WheelPorts.FirstOrDefault(p => p.Port == s) is { } port:
                vm.SelectedWheelPort = port; break;
            case "overlay.refreshPorts": Run(vm.RefreshWheelPortsCommand); break;
            case "overlay.smart" when boolean: vm.WheelSmartSwitch = flag; break;
            case "overlay.popup" when boolean: vm.WheelAutoPopup = flag; break;
            case "overlay.path" when value.ValueKind == JsonValueKind.String: vm.PitHousePath = s; break;
            case "overlay.choosePitHouse": Run(vm.ChoosePitHouseCommand); break;
            case "overlay.installBridge": Run(vm.InstallPitHouseBridgeCommand); break;
            case "overlay.restoreBridge": Run(vm.RestorePitHouseBridgeCommand); break;
            default: return false;
        }
        return true;
    }

    private static void Run(ICommand command)
    {
        if (command.CanExecute(null)) command.Execute(null);
    }

    private static bool SetAlert(MainViewModel vm, string? key, bool enabled)
    {
        switch (key)
        {
            case "yellow": vm.AnnounceYellow = enabled; break;
            case "green": vm.AnnounceGreen = enabled; break;
            case "blue": vm.AnnounceBlue = enabled; break;
            case "position": vm.AnnouncePosition = enabled; break;
            case "penalty": vm.AnnouncePenalty = enabled; break;
            case "pit": vm.AnnouncePit = enabled; break;
            case "lap": vm.AnnounceLap = enabled; break;
            case "session": vm.AnnounceSession = enabled; break;
            default: return false;
        }
        return true;
    }
}
