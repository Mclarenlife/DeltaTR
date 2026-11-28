using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DeltaTR.App.ViewModels;
using DeltaTR.App.Views;

namespace DeltaTR.App.Diagnostics;

internal static class EditorNavigationSmoke
{
    internal static async Task RunAsync(MainWindow window, MainViewModel vm)
    {
        var originalPage = vm.SelectedPage;
        Task Layout() => window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ContextIdle).Task;

        async Task<T> Open<T>(string key) where T : UserControl
        {
            vm.SelectedPage = vm.Navigation.Single(item => item.Key == key);
            await Layout();
            return Find<T>(window) ?? throw new InvalidOperationException($"Editor page did not open: {key}");
        }

        async Task Click(Button button)
        {
            Require(button.IsVisible && button.IsEnabled, $"Button must be available: {button.Name}");
            var peer = UIElementAutomationPeer.CreatePeerForElement(button) ?? new ButtonAutomationPeer(button);
            var provider = (IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!;
            provider.Invoke();
            await Layout();
        }

        try
        {
            var vocabulary = await Open<VocabularyView>("vocabulary");
            string originalPhrases = vm.PhraseEditor;
            var phrase = Find<Button>(vocabulary.PhraseSheet);
            if (phrase != null)
            {
                await Click(phrase);
                Require(vocabulary.Phrases.IsVisible && vocabulary.Phrases.SelectedText == (string)phrase.Content,
                    "Opening a spoken phrase selects exactly that phrase");
            }
            else
            {
                await Click(vocabulary.EditSwitch);
                Require(vocabulary.Phrases.IsVisible, "An empty word list can still be edited");
            }
            await Click(vocabulary.EditSwitch);
            Require(vocabulary.PhraseSheet.IsVisible && originalPhrases == vm.PhraseEditor, "Word-list browsing preserves draft text");

            var strategy = await Open<StrategyView>("strategy");
            await Click(strategy.ModeSwitch);
            Require(strategy.PreferencePanel.IsVisible && strategy.LengthSelector.IsVisible, "Engineer preferences open");
            await Click(strategy.ModeSwitch);
            Require(strategy.AnalysisPanel.IsVisible && !strategy.PreferencePanel.IsVisible, "Returning from preferences restores analyses");

            var automation = await Open<AutomationView>("automation");
            var selection = vm.SelectedAutomation;
            var name = vm.AutomationName;
            var interval = vm.AutomationInterval;
            var trigger = vm.AutomationTrigger;
            var enabled = vm.AutomationEnabled;
            var actions = vm.ActionSequence.ToArray();
            var selectedAction = vm.SelectedAction;
            try
            {
                await Click(automation.IntervalTemplateButton);
                Require(automation.RuleName.IsVisible && vm.AutomationUsesInterval && vm.ActionSequence.Count == 3,
                    "Interval template opens the prefilled workflow editor");
                await Click(automation.BackButton);
                Require(automation.RuleList.IsVisible && automation.ResumeButton.IsVisible, "Rule library is reachable from the editor");
                await Click(automation.ResumeButton);
                Require(automation.IntervalSeconds.IsVisible && vm.ActionSequence.Count == 3,
                    "Resuming a workflow preserves its actions");
            }
            finally
            {
                vm.SelectedAutomation = selection;
                vm.AutomationName = name;
                vm.AutomationInterval = interval;
                vm.AutomationTrigger = trigger;
                vm.AutomationEnabled = enabled;
                vm.ActionSequence.Clear();
                foreach (var action in actions) vm.ActionSequence.Add(action);
                vm.SelectedAction = selectedAction;
            }
        }
        finally
        {
            vm.SelectedPage = originalPage;
            await Layout();
        }
    }

    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Editor navigation smoke failed: " + label);
    }

    private static T? Find<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is T target) return target;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            if (Find<T>(VisualTreeHelper.GetChild(parent, i)) is { } child) return child;
        return null;
    }
}
