using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using DeltaTR.App.ViewModels;

namespace DeltaTR.App.Views;

public sealed class SpokenPhraseLines : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string text ? text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : Array.Empty<string>();

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public partial class VocabularyView : UserControl
{
    public VocabularyView() => InitializeComponent();

    private void ClearSearch(object sender, RoutedEventArgs e)
    {
        Search.Clear();
        Search.Focus();
    }

    private void ToggleEditor(object sender, RoutedEventArgs e) =>
        ShowEditor(EditorPanel.Visibility != Visibility.Visible);

    private void EditPhrase(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Content: string phrase }) return;
        ShowEditor(true);
        int offset = 0;
        foreach (string line in Phrases.Text.Split('\n'))
        {
            if (line.Trim() == phrase)
            {
                Phrases.Select(offset + line.IndexOf(phrase, StringComparison.Ordinal), phrase.Length);
                Phrases.ScrollToLine(Phrases.GetLineIndexFromCharacterIndex(Phrases.SelectionStart));
                break;
            }
            offset += line.Length + 1;
        }
    }

    private void ShowEditor(bool edit)
    {
        EditorPanel.Visibility = edit ? Visibility.Visible : Visibility.Collapsed;
        PhraseSheet.Visibility = edit ? Visibility.Collapsed : Visibility.Visible;
        EditSwitch.Content = edit ? "浏览问法" : "编辑问法";
        if (edit) { EditorPanel.UpdateLayout(); Phrases.Focus(); }
    }

    private void PinSelected(object sender, RoutedEventArgs e) => SetPinned(true);
    private void UnpinSelected(object sender, RoutedEventArgs e) => SetPinned(false);

    private void SetPinned(bool pin)
    {
        if (DataContext is not MainViewModel vm) return;
        var selection = Fields.SelectedItems.Cast<VocabularyEntry>().ToArray();
        if (selection.Length == 0) return;
        vm.SetVocabularyPinned(selection, pin);
        var keys = selection.Select(entry => entry.Field.Key).ToHashSet();
        foreach (var entry in Fields.Items.Cast<VocabularyEntry>().Where(row => keys.Contains(row.Field.Key)))
            if (!Fields.SelectedItems.Contains(entry)) Fields.SelectedItems.Add(entry);
    }
}
