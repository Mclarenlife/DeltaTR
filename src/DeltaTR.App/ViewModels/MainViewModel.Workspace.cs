using System.Collections.ObjectModel;
using DeltaTR.Core;

namespace DeltaTR.App.ViewModels;

public sealed record RadioExchange(string Time, string Question, string Reply);
public sealed record TraceSample(DateTimeOffset At, double? Speed, double?[] Tyres);

public sealed partial class MainViewModel
{
    public ObservableCollection<RadioExchange> RadioLog { get; } = [];
    private readonly List<TraceSample> trace = [];
    public IReadOnlyList<TraceSample> Trace { get; private set; } = [];
    private (string Session, string Track, string Car, bool Imperial)? traceSession;
    public string SpeedUnit => ImperialUnits ? "mph" : "km/h";
    public string ThermalUnit => ImperialUnits ? "°F" : "°C";

    private void CollectTrace(RaceSnapshot? frame, DateTimeOffset now)
    {
        if (stopped || frame?.Phase != SessionPhase.Live || now - frame.CapturedAt > Metrics.MaxAge)
        {
            ClearTrace();
            return;
        }
        var session = (frame.SessionId, frame.Track, frame.CarModel, ImperialUnits);
        if (traceSession != session) ClearTrace();
        traceSession = session;
        if (trace.Count > 0 && frame.CapturedAt - trace[^1].At < TimeSpan.FromMilliseconds(900)) return;
        double? Read(string key) => frame.Fields.TryGetValue(key, out var value) && value.IsUsable(now, Metrics.MaxAge) ? value.Value : null;
        string prefix = frame.Game == RacingGame.IRacing ? "pitTemp." : "temperature.";
        trace.RemoveAll(row => frame.CapturedAt - row.At > TimeSpan.FromMinutes(1));
        trace.Add(new(frame.CapturedAt, Read("speed"), Metrics.Wheels.Select(w => Read(prefix + w)).ToArray()));
        PublishTrace();
    }

    private void ClearTrace()
    {
        traceSession = null;
        if (trace.Count == 0) return;
        trace.Clear();
        PublishTrace();
    }

    private void PublishTrace()
    {
        Trace = trace.ToArray();
        Changed(nameof(Trace));
        Changed(nameof(SpeedUnit));
        Changed(nameof(ThermalUnit));
    }

    private void LogExchange()
    {
        RadioLog.Insert(0, new(DateTime.Now.ToString("HH:mm:ss"), LastQuestion, Answer));
        if (RadioLog.Count > 12) RadioLog.RemoveAt(RadioLog.Count - 1);
    }
}
