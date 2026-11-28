using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows.Input;
using DeltaTR.App.ViewModels;

namespace DeltaTR.App.WebBridge;

internal static class EditorWorkspace
{
    private const int PageSize = 48;
    private static readonly ConditionalWeakTable<MainViewModel, VocabularyList> Lists = new();
    private sealed record FieldItem(string Key, string Title, string Group, bool Pinned);

    private sealed class VocabularyList
    {
        private IReadOnlyList<VocabularyEntry>? entries;
        private FieldItem[]? visible;
        private int visiblePage;
        public int Page { get; set; }

        public VocabularyList(MainViewModel vm)
        {
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(vm.FilteredVocabulary)) { entries = null; visible = null; }
                if (e.PropertyName == nameof(vm.SelectedGame)) Page = 0;
            };
        }

        public IReadOnlyList<VocabularyEntry> Entries(MainViewModel vm) => entries ??= vm.FilteredVocabulary;

        public FieldItem[] VisibleFields(MainViewModel vm)
        {
            if (visible is null || visiblePage != Page)
            {
                visible = Entries(vm).Skip(Page * PageSize).Take(PageSize)
                    .Select(x => new FieldItem(x.Field.Key, x.Field.Title, x.Field.Group, x.IsPinned)).ToArray();
                visiblePage = Page;
            }
            return visible;
        }
    }

    public static object Snapshot(MainViewModel vm, string page) => page switch
    {
        "vocabulary" => Vocabulary(vm),
        "automation" => new
        {
            rules = vm.Automations.Select(x => new { id = x.Rule.Id, x.Name, x.Summary, x.Rule.Enabled }),
            selected = vm.SelectedAutomation?.Rule.Id,
            name = vm.AutomationName, enabled = vm.AutomationEnabled,
            trigger = vm.AutomationTrigger.Id.ToString(), triggers = vm.AutomationTriggers.Select(x => new { id = x.Id.ToString(), x.Name }),
            interval = vm.AutomationInterval, usesInterval = vm.AutomationUsesInterval,
            actions = vm.AutomationActions.Select(x => new { id = x.Id.ToString(), x.Name }),
            sequence = vm.ActionSequence.Select(x => new { id = x.Id.ToString(), x.Name }), status = vm.AutomationStatus
        },
        "strategy" => new
        {
            game = vm.GameName, session = vm.StrategyDataStatus, instructions = vm.StrategyInstructions,
            length = vm.StrategyLength.Id.ToString(), lengths = vm.StrategyLengths.Select(x => new { id = x.Id.ToString(), x.Name }),
            approach = vm.StrategyBias.Id.ToString(), approaches = vm.StrategyApproaches.Select(x => new { id = x.Id.ToString(), x.Name }),
            cards = new[] { Card("pit", vm.PitAnalysis, vm.ShowPitAnalysis), Card("tyres", vm.TyreAnalysis, vm.ShowTyreAnalysis),
                Card("pace", vm.PaceAnalysis, vm.ShowPaceAnalysis) }, status = vm.StrategyStatus
        },
        _ => throw new ArgumentOutOfRangeException(nameof(page))
    };

    private static object Card(string key, StrategyAnalysis item, bool shown) => new
    {
        key, shown, item.Title, item.Description, item.Evidence, item.Result, item.UpdatedText, canRun = item.RunCommand.CanExecute(null)
    };

    private static object Vocabulary(MainViewModel vm)
    {
        var list = Lists.GetValue(vm, v => new(v));
        var entries = list.Entries(vm);
        var pages = Math.Max(1, (entries.Count + PageSize - 1) / PageSize);
        list.Page = Math.Clamp(list.Page, 0, pages - 1);
        return new
        {
            vm.CatalogSummary, filter = vm.VocabularyFilter, total = entries.Count, page = list.Page, pages,
            fields = list.VisibleFields(vm),
            field = vm.SelectedField, value = vm.FieldAvailability, phrases = vm.PhraseEditor, status = vm.VocabularyStatus
        };
    }

    public static bool Handle(MainViewModel vm, string action, JsonElement args)
    {
        if (!vm.HasGame) return false;
        return vm.SelectedPage.Key switch
        {
            "vocabulary" => HandleVocabulary(vm, action, args),
            "automation" => HandleAutomation(vm, action, args),
            "strategy" => HandleStrategy(vm, action, args),
            _ => false
        };
    }

    private static bool HandleVocabulary(MainViewModel vm, string action, JsonElement args)
    {
        var list = Lists.GetValue(vm, v => new(v));
        switch (action)
        {
            case "vocabulary.filter":
                list.Page = 0;
                vm.VocabularyFilter = Text(args);
                break;
            case "vocabulary.page":
                var entries = list.Entries(vm);
                int next = args.GetProperty("index").GetInt32();
                if (next >= 0 && next < (entries.Count + PageSize - 1) / PageSize)
                {
                    list.Page = next;
                    vm.SelectedField = entries[next * PageSize].Field;
                }
                break;
            case "vocabulary.select":
                var selected = list.Entries(vm).FirstOrDefault(x => x.Field.Key == Text(args, "key"));
                if (selected != null) vm.SelectedField = selected.Field;
                break;
            case "vocabulary.pin":
                var keys = args.GetProperty("keys").EnumerateArray().Select(k => k.GetString()).ToHashSet(StringComparer.Ordinal);
                vm.SetVocabularyPinned(list.Entries(vm).Where(x => keys.Contains(x.Field.Key)), args.GetProperty("pin").GetBoolean());
                break;
            case "vocabulary.edit":
                if (vm.SelectedField.Key == Text(args, "key")) vm.PhraseEditor = Text(args);
                break;
            case "vocabulary.reset": Run(vm.ResetFieldCommand); break;
            case "vocabulary.save": Run(vm.SaveVocabularyCommand); break;
            default: return false;
        }
        return true;
    }

    private static bool HandleAutomation(MainViewModel vm, string action, JsonElement args)
    {
        switch (action)
        {
            case "automation.new": Run(vm.NewAutomationCommand); break;
            case "automation.startTemplate": Run(vm.RaceStartTemplateCommand); break;
            case "automation.intervalTemplate": Run(vm.IntervalTemplateCommand); break;
            case "automation.open":
                if (Guid.TryParse(Text(args, "id"), out var id) && vm.Automations.FirstOrDefault(x => x.Rule.Id == id) is { } saved)
                    vm.SelectedAutomation = saved;
                break;
            case "automation.name": vm.AutomationName = Text(args); break;
            case "automation.enabled": vm.AutomationEnabled = args.GetProperty("value").GetBoolean(); break;
            case "automation.interval": vm.AutomationInterval = Text(args); break;
            case "automation.trigger":
                if (vm.AutomationTriggers.FirstOrDefault(x => x.Id.ToString() == Text(args)) is { } trigger)
                    vm.AutomationTrigger = trigger;
                break;
            case "automation.add":
                if (vm.AutomationActions.FirstOrDefault(x => x.Id.ToString() == Text(args)) is { } choice)
                {
                    vm.ActionToAdd = choice;
                    Run(vm.AddAutomationActionCommand);
                }
                break;
            case "automation.up":
            case "automation.down":
            case "automation.remove":
                // A rule can repeat the same action. Identify this occurrence by position.
                int index = args.GetProperty("index").GetInt32();
                if (index < 0 || index >= vm.ActionSequence.Count || vm.ActionSequence[index].Id.ToString() != Text(args, "id")) break;
                if (action == "automation.remove") vm.ActionSequence.RemoveAt(index);
                else
                {
                    int target = index + (action == "automation.up" ? -1 : 1);
                    if (target >= 0 && target < vm.ActionSequence.Count) vm.ActionSequence.Move(index, target);
                }
                break;
            case "automation.save": Run(vm.SaveAutomationCommand); break;
            case "automation.preview": Run(vm.PreviewAutomationCommand); break;
            case "automation.delete":
                if (Guid.TryParse(Text(args, "id"), out var remove) && vm.SelectedAutomation?.Rule.Id == remove) Run(vm.DeleteAutomationCommand);
                break;
            default: return false;
        }
        return true;
    }

    private static bool HandleStrategy(MainViewModel vm, string action, JsonElement args)
    {
        switch (action)
        {
            case "strategy.length":
                if (vm.StrategyLengths.FirstOrDefault(x => x.Id.ToString() == Text(args)) is { } length) vm.StrategyLength = length;
                break;
            case "strategy.approach":
                if (vm.StrategyApproaches.FirstOrDefault(x => x.Id.ToString() == Text(args)) is { } approach) vm.StrategyBias = approach;
                break;
            case "strategy.instructions": vm.StrategyInstructions = Text(args); break;
            case "strategy.shown":
                bool shown = args.GetProperty("value").GetBoolean();
                switch (Text(args, "key"))
                {
                    case "pit": vm.ShowPitAnalysis = shown; break;
                    case "tyres": vm.ShowTyreAnalysis = shown; break;
                    case "pace": vm.ShowPaceAnalysis = shown; break;
                    default: return false;
                }
                break;
            case "strategy.run":
                switch (Text(args, "key"))
                {
                    case "pit" when vm.ShowPitAnalysis: Run(vm.PitAnalysis.RunCommand); break;
                    case "tyres" when vm.ShowTyreAnalysis: Run(vm.TyreAnalysis.RunCommand); break;
                    case "pace" when vm.ShowPaceAnalysis: Run(vm.PaceAnalysis.RunCommand); break;
                    default: return false;
                }
                break;
            case "strategy.save": Run(vm.SaveStrategyCommand); break;
            case "strategy.reset": Run(vm.ResetStrategyCommand); break;
            default: return false;
        }
        return true;
    }

    private static string Text(JsonElement args, string key = "value") => args.GetProperty(key).GetString() ?? "";
    private static void Run(ICommand command) { if (command.CanExecute(null)) command.Execute(null); }
}
