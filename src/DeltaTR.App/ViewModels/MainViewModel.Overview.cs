using System.ComponentModel;

namespace DeltaTR.App.ViewModels;

public sealed class OverviewPanelChoice : INotifyPropertyChanged
{
    private readonly MainViewModel owner;
    public string Key { get; }
    public string Label { get; }
    public bool Shown
    {
        get => owner.IsOverviewPanelShown(Key);
        set => owner.SetOverviewPanelShown(Key, value);
    }

    internal OverviewPanelChoice(MainViewModel owner, string key, string label)
    {
        this.owner = owner;
        Key = key;
        Label = label;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    internal void NotifyShown() => PropertyChanged?.Invoke(this, new(nameof(Shown)));
}

public sealed partial class MainViewModel
{
    private Dictionary<string, OverviewPanelChoice>? overviewPanels;
    public Dictionary<string, OverviewPanelChoice> OverviewPanels => overviewPanels ??=
        new (string Key, string Label)[]
        {
            ("speed", "车速"), ("fuel", "剩余燃油"), ("position", "当前排名"),
            ("trend", "遥测走势"), ("wheels", "轮胎读数"), ("brief", "赛况简报"), ("source", "连接状态")
        }.ToDictionary(p => p.Key, p => new OverviewPanelChoice(this, p.Key, p.Label));

    public bool OverviewEmpty => OverviewPanels.Values.All(p => !p.Shown);

    internal bool IsOverviewPanelShown(string key) =>
        SelectedGame.Id is not { } game ||
        activeSettings.HiddenOverviewPanels.GetValueOrDefault(game.ToString())?.Contains(key) != true;

    internal void SetOverviewPanelShown(string key, bool shown)
    {
        if (!HasGame || !OverviewPanels.ContainsKey(key) || IsOverviewPanelShown(key) == shown) return;
        var game = SelectedGame.Id!.Value.ToString();
        var hidden = (activeSettings.HiddenOverviewPanels.GetValueOrDefault(game) ?? []).ToHashSet();
        if (shown) hidden.Remove(key);
        else hidden.Add(key);
        SaveOverviewPanels(game, hidden);
    }

    internal void RestoreOverviewPanels()
    {
        if (HasGame) SaveOverviewPanels(SelectedGame.Id!.Value.ToString(), []);
    }

    private void SaveOverviewPanels(string game, HashSet<string> hidden)
    {
        var preferences = new Dictionary<string, string[]>(activeSettings.HiddenOverviewPanels);
        if (hidden.Count == 0) preferences.Remove(game);
        else preferences[game] = hidden.Order(StringComparer.Ordinal).ToArray();
        var next = activeSettings with { HiddenOverviewPanels = preferences };
        try
        {
            next.Save(settingsPath);
            activeSettings = next;
        }
        catch (Exception e) { ReportActionResult("面板设置保存失败：" + e.Message); }
        NotifyOverviewPanels();
    }

    private void NotifyOverviewPanels()
    {
        foreach (var panel in OverviewPanels.Values) panel.NotifyShown();
        Changed(nameof(OverviewEmpty));
    }
}
