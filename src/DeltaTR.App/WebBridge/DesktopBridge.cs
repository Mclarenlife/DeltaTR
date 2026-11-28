using System.Buffers;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using DeltaTR.App.ViewModels;
using DeltaTR.Core;
using DeltaTR.Telemetry.Abstractions;

namespace DeltaTR.App.WebBridge;

internal sealed class DesktopBridge(MainViewModel vm, Action<string> post, Func<RacingGame, IGameAdapter>? fixture = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };
    private readonly record struct ShellState(string Page, string Game, bool HasGame, bool CanSelectGame, bool LightTheme, bool PhotoScene);
    private ShellState? previousShell;
    private ArrayBufferWriter<byte> currentPage = new(), previousPage = new();
    private object? previousVocabulary;
    internal bool EditingText { get; private set; }
    internal bool Ready { get; private set; }
    internal int SentUpdates { get; private set; }

    internal void ReleaseInput()
    {
        EditingText = false;
        vm.SetBindingMode(false);
        RadioWorkspace.CancelPointerTalk(vm);
    }

    internal void Reset()
    {
        Ready = false;
        ReleaseInput();
        previousShell = null;
        ResetPage();
    }

    private void ResetPage()
    {
        previousVocabulary = null;
        // A large field inspector or conversation should not size buffers for other pages.
        currentPage = new();
        previousPage = new();
    }

    internal void Receive(string message)
    {
        using var doc = JsonDocument.Parse(message);
        var body = doc.RootElement;
        if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("action", out var name) ||
            name.ValueKind != JsonValueKind.String || !body.TryGetProperty("args", out var args) ||
            args.ValueKind != JsonValueKind.Object) return;
        var action = name.GetString()!;
        if (action == "shell.ready") { Reset(); Ready = true; return; }
        if (!Ready) return;
        var game = vm.SelectedGame.Id?.ToString() ?? "";
        var page = vm.HasGame ? vm.SelectedPage.Key : "";
        if (!body.TryGetProperty("game", out var requestedGame) || requestedGame.GetString() != game ||
            !body.TryGetProperty("page", out var requestedPage) || requestedPage.GetString() != page) return;
        switch (action)
        {
            case "shell.focus":
                EditingText = args.GetProperty("editing").ValueKind == JsonValueKind.True;
                return;
            case "shell.theme":
                vm.ToggleTheme(); return;
            case "shell.game":
                var choice = vm.Games.FirstOrDefault(item => (item.Id?.ToString() ?? "") == args.GetProperty("id").GetString());
                if (vm.CanSelectGame && choice != null && choice != vm.SelectedGame)
                {
                    ReleaseInput();
                    _ = vm.SelectGameAsync(choice, fixture);
                }
                return;
        }
        if (!vm.HasGame) return;
        if (action == "shell.page")
        {
            var next = vm.Navigation.FirstOrDefault(item => item.Key == args.GetProperty("key").GetString());
            if (next != null && next != vm.SelectedPage) { ReleaseInput(); vm.SelectedPage = next; }
            return;
        }
        if (!action.StartsWith(page + ".", StringComparison.Ordinal)) return;
        _ = page switch
        {
            "radio" or "overview" => RadioWorkspace.Handle(vm, action, args),
            "settings" or "overlay" => SettingsWorkspace.Handle(vm, action, args),
            "vocabulary" or "automation" or "strategy" => EditorWorkspace.Handle(vm, action, args),
            _ => false
        };
    }

    internal void Publish()
    {
        if (!Ready) return;
        var page = vm.HasGame ? vm.SelectedPage.Key : "";
        var game = vm.SelectedGame.Id?.ToString() ?? "";
        var shell = new ShellState(page, game, vm.HasGame, vm.CanSelectGame, vm.LightTheme, vm.PhotoScene);
        if (previousShell != shell)
        {
            if (previousShell?.Page != page || previousShell?.Game != game) ResetPage();
            post(JsonSerializer.Serialize(new { type = "shell", state = new
            {
                page, game, vm.HasGame, vm.CanSelectGame, vm.LightTheme, vm.PhotoScene,
                games = vm.Games.Where(g => g.Id.HasValue).Select(g => new { id = g.Id.ToString(), g.Name }),
                navigation = vm.Navigation.Select(p => new { p.Key, p.Title, icon = p.IconPath })
            } }, Json));
            previousShell = shell;
        }
        if (page == "") return;
        object snapshot = page switch
        {
            "radio" or "overview" => RadioWorkspace.Snapshot(vm, page),
            "settings" or "overlay" => SettingsWorkspace.Snapshot(vm, page),
            _ => EditorWorkspace.Snapshot(vm, page)
        };
        // Vocabulary snapshots contain immutable, paginated data. Other views can contain
        // live collections, so their serialized values must still be compared each tick.
        if (page == "vocabulary" && Equals(previousVocabulary, snapshot)) return;
        currentPage.ResetWrittenCount();
        using (var writer = new Utf8JsonWriter(currentPage, new JsonWriterOptions { Encoder = Json.Encoder }))
            JsonSerializer.Serialize(writer, snapshot, Json);
        if (currentPage.WrittenSpan.SequenceEqual(previousPage.WrittenSpan))
        {
            if (page == "vocabulary") previousVocabulary = snapshot;
            return;
        }
        using var doc = JsonDocument.Parse(currentPage.WrittenMemory);
        using var before = previousPage.WrittenCount == 0 ? null : JsonDocument.Parse(previousPage.WrittenMemory);
        var changes = new Dictionary<string, JsonElement>();
        foreach (var item in doc.RootElement.EnumerateObject())
        {
            var name = item.Name;
            if (before == null || !before.RootElement.TryGetProperty(name, out var old) ||
                !JsonMarshal.GetRawUtf8Value(item.Value).SequenceEqual(JsonMarshal.GetRawUtf8Value(old)))
                changes.Add(name, item.Value);
        }
        var removed = new List<string>();
        if (before != null)
            foreach (var old in before.RootElement.EnumerateObject())
                if (!doc.RootElement.TryGetProperty(old.Name, out _)) removed.Add(old.Name);
        post(JsonSerializer.Serialize(new { type = "page", page, game, changes, removed }, Json));
        // Long replies and user drafts can temporarily exceed the large-object threshold.
        // Reclaim spare capacity once the active page becomes much smaller again.
        var keepCapacity = Math.Max(85_000L, 4L * currentPage.WrittenCount);
        var spare = previousPage.Capacity > keepCapacity ? new ArrayBufferWriter<byte>() : previousPage;
        if (currentPage.Capacity > keepCapacity)
        {
            previousPage = new(currentPage.WrittenCount);
            previousPage.Write(currentPage.WrittenSpan);
        }
        else previousPage = currentPage;
        currentPage = spare;
        if (page == "vocabulary") previousVocabulary = snapshot;
        SentUpdates++;
    }

    internal void ShowFeedback(string message)
    {
        if (Ready) post(JsonSerializer.Serialize(new { type = "feedback", message }, Json));
    }
}
