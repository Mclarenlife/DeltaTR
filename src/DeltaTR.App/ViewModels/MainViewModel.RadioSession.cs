using DeltaTR.Core;
using DeltaTR.Engineer;

namespace DeltaTR.App.ViewModels;

public sealed partial class MainViewModel
{
    public string SessionTrack { get; private set; } = "等待赛道信息";
    public string SessionCar { get; private set; } = "等待车辆信息";
    public string SessionWeather { get; private set; } = "等待天气遥测";
    public string RosterStatus { get; private set; } = "等待赛事计时";
    public IReadOnlyList<string> Opponents { get; private set; } = [];

    private void UpdateRadioSession(RaceSnapshot? frame, DateTimeOffset now)
    {
        bool driving = frame?.Phase == SessionPhase.Live;
        bool live = driving && RaceReports.Fresh(frame!.CapturedAt, now);
        bool venueKnown = frame?.Phase is SessionPhase.Live or SessionPhase.Paused or SessionPhase.Idle &&
            RaceReports.Fresh(frame.CapturedAt, now);
        var track = venueKnown && !string.IsNullOrWhiteSpace(frame!.Track) ? frame.Track : "等待赛道信息";
        var car = venueKnown && !string.IsNullOrWhiteSpace(frame!.CarModel) ? frame.CarModel : "等待车辆信息";
        var weather = live ? DescribeWeather(frame!, now) : driving ? "天气遥测已过期" : "等待天气遥测";
        if (SessionTrack != track) { SessionTrack = track; Changed(nameof(SessionTrack)); }
        if (SessionCar != car) { SessionCar = car; Changed(nameof(SessionCar)); }
        if (SessionWeather != weather) { SessionWeather = weather; Changed(nameof(SessionWeather)); }

        var traffic = live ? frame!.Traffic : null;
        // Without a matched ACC broadcast session the shared-memory adapter only supplies the local ID.
        if (live && frame!.Game == RacingGame.ACC && frame.Broadcast is { } broadcast)
            traffic = broadcast.Traffic;
        string[] names = [];
        var status = driving && !live || traffic != null && !RaceReports.Fresh(traffic.ObservedAt, now)
            ? "名单数据已过期"
            : live && frame!.Game == RacingGame.ACC ? "等待 ACC 赛事广播名单" : "等待赛事计时";
        if (traffic is { PlayerId: >= 0 } && RaceReports.Fresh(traffic.ObservedAt, now))
        {
            var cars = traffic.Cars.Where(c => c.Id >= 0 && RaceReports.Fresh(c.ObservedAt, now)).ToArray();
            names = cars.Where(c => c.Id != traffic.PlayerId).OrderBy(c => c.Position > 0 ? c.Position : int.MaxValue)
                .ThenBy(c => c.Id).Select(c => string.IsNullOrWhiteSpace(c.DriverName)
                    ? string.IsNullOrWhiteSpace(c.Name) ? $"车辆编号 {c.Id}" : c.Name
                    : $"{c.Name} · {c.DriverName}").ToArray();
            if (names.Length > 0) status = $"{names.Length} 位";
            else if (cars.Any(c => c.Id == traffic.PlayerId)) status = "当前计时名单中仅有本车";
        }
        if (RosterStatus != status) { RosterStatus = status; Changed(nameof(RosterStatus)); }
        if (!Opponents.SequenceEqual(names)) { Opponents = names; Changed(nameof(Opponents)); }
    }

    internal (string Air, string Road, string Conditions) RadioWeatherReadings()
    {
        var now = DateTimeOffset.UtcNow;
        if (stopped || shown?.Phase != SessionPhase.Live || !RaceReports.Fresh(shown.CapturedAt, now))
            return ("—", "—", SessionWeather);

        string Temperature(string key) =>
            shown.Reading(key) is { Value: double value } reading && reading.IsUsable(now, Metrics.MaxAge)
                ? $"{value:0.#} {reading.Unit}" : "—";
        return (Temperature("airTemperature"), Temperature("roadTemperature"),
            DescribeWeather(shown, now, includeTemperatures: false));
    }

    private static string DescribeWeather(RaceSnapshot frame, DateTimeOffset now, bool includeTemperatures = true)
    {
        Measurement? Read(string key) => frame.Reading(key) is { } m && m.IsUsable(now, Metrics.MaxAge) ? m : null;
        if (frame.Game == RacingGame.ACC && frame.Broadcast?.Traffic != null &&
            Read("UDP.weather")?.TextValue is { Length: > 0 } conditions)
            return conditions.TrimEnd('。');

        var parts = new List<string>(4);
        if (frame.Game == RacingGame.IRacing && Read("IR.Var.Skies")?.Value is double sky)
        {
            var label = sky switch { 0 => "晴朗", 1 => "少云", 2 => "多云", 3 => "阴天", _ => null };
            if (label != null) parts.Add(label);
        }
        if (frame.Game == RacingGame.ACC && Read("rainIntensity")?.Value is double rain)
        {
            var label = rain switch { 0 => "无雨", 1 => "毛毛雨", 2 => "小雨", 3 => "中雨", 4 => "大雨", 5 => "雷暴雨", _ => null };
            if (label != null) parts.Add(label);
        }
        else if (frame.Game is RacingGame.LMU or RacingGame.IRacing)
        {
            string key = frame.Game == RacingGame.LMU ? "LMU.Session.mRaining" : "IR.Var.Precipitation";
            if (Read(key) is { Unit: "%", Value: >= 0 and <= 100 } precip)
                parts.Add($"降水强度 {precip.Value:0.#}%");
        }
        if (!includeTemperatures) return string.Join("  ·  ", parts);
        if (Read("airTemperature") is { Value: double air } a) parts.Add($"气温 {air:0.#} {a.Unit}");
        if (Read("roadTemperature") is { Value: double road } r) parts.Add($"路温 {road:0.#} {r.Unit}");
        return parts.Count > 0 ? string.Join("  ·  ", parts) : "暂无有效天气读数";
    }
}
