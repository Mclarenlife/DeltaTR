using System.Runtime.CompilerServices;
using System.Text.Json;
using DeltaTR.App.ViewModels;

namespace DeltaTR.App.WebBridge;

internal static class RadioWorkspace
{
    // The hardware hotkey and the on-screen button can be used independently.
    private sealed record PointerCapture(int Version);
    private static readonly ConditionalWeakTable<MainViewModel, PointerCapture> Captures = new();
    private readonly record struct PlotSample(long At, double? Speed, double?[] Tyres);
    // Trace is replaced only when the one-minute history changes.
    private static readonly ConditionalWeakTable<IReadOnlyList<TraceSample>, PlotSample[]> Plots = new();

    public static object Snapshot(MainViewModel vm, string page)
    {
        if (page == "overview")
        {
            return new
            {
                vm.GameName, vm.SessionTrack, vm.SessionCar, vm.SourceLabel, vm.SourceDescription, vm.Status,
                vm.Speed, vm.SpeedQuality, vm.SpeedUnit, vm.Fuel, vm.FuelQuality, vm.Position, vm.RaceBrief,
                vm.ThermalTraceTitle, vm.ThermalUnit, vm.WheelDescription, vm.Wheels,
                Panels = vm.OverviewPanels.Values.Select(p => new { p.Key, p.Label, p.Shown }).ToArray(),
                Trace = vm.OverviewPanels["trend"].Shown ? Plots.GetValue(vm.Trace, static samples =>
                    samples.Select(p => new PlotSample(p.At.ToUnixTimeMilliseconds(), p.Speed, p.Tyres)).ToArray()) : []
            };
        }
        var weather = vm.RadioWeatherReadings();
        return new
        {
            vm.GameName, vm.SessionTrack, vm.SessionCar, vm.RosterStatus, vm.Opponents,
            vm.SourceDescription, vm.PhotoScene, weather.Air, weather.Road, weather.Conditions,
            vm.Question, vm.LastQuestion, vm.RadioAnswerLabel, vm.Answer, vm.RadioLog, vm.QuickQuestions,
            vm.LastRaceAlert, vm.VoiceStatus, vm.AudioLevel, vm.WakeHint, vm.TalkLabel,
            vm.TalkHint, vm.CanTalk, vm.IsListening, vm.AiConversation
        };
    }

    public static bool Handle(MainViewModel vm, string action, JsonElement args)
    {
        switch (action)
        {
            case "radio.draft":
            case "radio.query":
                if (args.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String &&
                    text.GetString() is string question)
                {
                    vm.Question = question;
                    if (action == "radio.query" && !string.IsNullOrWhiteSpace(question))
                        vm.QueryCommand.Execute(null);
                }
                return true;
            case "radio.talkStart":
                if (vm.CanTalk && !vm.IsListening)
                {
                    vm.BeginTalk();
                    if (vm.IsListening)
                    {
                        Captures.Remove(vm);
                        Captures.Add(vm, new(vm.CaptureVersion));
                    }
                }
                return true;
            case "radio.talkEnd":
                if (ReleaseCapture(vm)) _ = vm.EndTalkAsync();
                return true;
            case "radio.talkCancel":
                CancelPointerTalk(vm);
                return true;
            case "radio.silence":
                vm.SilenceCommand.Execute(null);
                return true;
            case "overview.panel":
                if (args.TryGetProperty("key", out var key) && key.ValueKind == JsonValueKind.String &&
                    vm.OverviewPanels.TryGetValue(key.GetString()!, out var panel) &&
                    args.TryGetProperty("shown", out var shown) && shown.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    panel.Shown = shown.GetBoolean();
                return true;
            case "overview.restore":
                vm.RestoreOverviewPanels();
                return true;
            case "overview.radio":
                vm.OpenRadioCommand.Execute(null);
                return true;
            case "overview.disconnect":
                vm.StopCommand.Execute(null);
                return true;
            default:
                return false;
        }
    }

    public static void CancelPointerTalk(MainViewModel vm)
    {
        if (ReleaseCapture(vm)) vm.CancelVoice();
    }

    private static bool ReleaseCapture(MainViewModel vm)
    {
        if (!Captures.TryGetValue(vm, out var owned)) return false;
        Captures.Remove(vm);
        return vm.IsListening && vm.CaptureVersion == owned.Version;
    }
}
