using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Noted;

/// <summary>Something to go to.</summary>
/// <param name="Location">Where it is, such as the notebook and section of a page. Can be searched too.</param>
/// <param name="Keys">Its keyboard shortcut, if it has one.</param>
/// <param name="CanPreview">It can be shown behind the window while it is selected.</param>
public sealed record GoToEntry(string Name, string Location, string Keys, bool CanPreview, Action Open)
{
    /// <summary>What a setting can be set to, such as Light and Dark. Can be searched too.</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];
}

/// <param name="FindByLocation">Entries are found by their location alone. Otherwise a word must be in the name,
/// so that the name of a notebook doesn't find all its pages.</param>
public sealed record GoToGroup(string Title, IReadOnlyList<GoToEntry> Entries, bool FindByLocation = false);

/// <summary>The heading of a group, in the list of results.</summary>
public sealed record GoToHeader(string Text);

/// <summary>Searches several groups at once. Groups without results are hidden.</summary>
public partial class GoToWindow : Window
{
    private const int PageStep = 10;

    private sealed class RowStyleSelector(Style header, Style entry) : StyleSelector
    {
        public override Style SelectStyle(object item, DependencyObject container) => item is GoToHeader ? header : entry;
    }

    private readonly List<GoToGroup> _groups;

    /// <summary>All results, with a heading before each group.</summary>
    private List<object> _rows = [];

    private readonly GoToEntry? _current;
    private readonly Action<GoToEntry?> _preview;
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(90) };

    private GoToEntry? _previewed;

    /// <param name="current">What is open now. Selected until something is typed.</param>
    /// <param name="preview">Shows an entry behind the window. Null, or an entry that can't be previewed, means what was open from the start.</param>
    public GoToWindow(IEnumerable<GoToGroup> groups, GoToEntry? current, Action<GoToEntry?> preview)
    {
        InitializeComponent();
        _current = current;
        _previewed = current;
        _preview = preview;

        _groups = [.. groups];
        ResultsList.ItemContainerStyleSelector = new RowStyleSelector(
            (Style)FindResource("HeaderContainerStyle"), (Style)FindResource("EntryContainerStyle"));

        // Holding down an arrow key should not open every page on the way.
        _previewTimer.Tick += (_, _) => PreviewSelected();
        Closed += (_, _) => _previewTimer.Stop();
        PreviewKeyDown += OnPreviewKeyDown;
        Loaded += (_, _) =>
        {
            RefreshResults();
            FocusSearchBox();
        };
    }

    /// <summary>What was chosen, or null if the window was closed without choosing.</summary>
    public GoToEntry? Chosen { get; private set; }

    private GoToEntry? Selected => ResultsList.SelectedItem as GoToEntry;

    private void FocusSearchBox()
    {
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
    }

    // ── Searching ───────────────────────────────────────────────────────────

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded)
            RefreshResults();
    }

    private void RefreshResults()
    {
        var words = SearchBox.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var rows = new List<object>();
        foreach (var group in _groups)
        {
            var results = Search(group, words);
            if (results.Count == 0)
                continue;
            rows.Add(new GoToHeader($"{group.Title} ({results.Count})"));
            rows.AddRange(results);
        }

        _rows = rows;
        ResultsList.ItemsSource = rows;
        NothingFoundText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var current = words.Length == 0 && _current != null
            ? rows.FindIndex(row => ReferenceEquals(row, _current))
            : -1;
        // The first row is a heading.
        Select(current >= 0 ? current : rows.Count > 0 ? 1 : -1);
    }

    /// <summary>Every word must be found, and normally at least one of them in the name or a choice. The best
    /// matches come first.</summary>
    private static List<GoToEntry> Search(GoToGroup group, string[] words)
    {
        if (words.Length == 0)
            return [.. group.Entries];

        var start = string.Join(' ', words);
        var found = new List<(GoToEntry Entry, int Rank)>();
        foreach (var entry in group.Entries)
        {
            bool InName(string word) => Contains(entry.Name, word)
                                        || group.FindByLocation && Contains(entry.Location, word);

            // Only the start of a word, since some settings have many choices.
            string? FindChoice(string word)
                => entry.Choices.FirstOrDefault(choice => string.Equals(choice, word, StringComparison.OrdinalIgnoreCase))
                   ?? entry.Choices.FirstOrDefault(choice => HasWordStartingWith(choice, word));

            if (!words.Any(word => InName(word) || FindChoice(word) != null))
                continue;

            var otherWords = words
                .Where(word => !InName(word) && !Contains(entry.Location, word) && !Contains(group.Title, word))
                .ToList();
            var choices = otherWords.Select(FindChoice).OfType<string>().ToList();
            if (choices.Count < otherWords.Count)
                continue;

            if (choices.Count > 0)
            {
                var isExact = choices.SequenceEqual(otherWords, StringComparer.OrdinalIgnoreCase);
                found.Add((entry with { Location = $"{entry.Location}: {string.Join(", ", choices.Distinct())}" }, isExact ? 2 : 4));
            }
            else if (words.Any(InName))
            {
                found.Add((entry, entry.Name.StartsWith(start, StringComparison.OrdinalIgnoreCase) ? 0
                    : words.All(word => HasWordStartingWith(entry.Name, word)) ? 1
                    : 3));
            }
        }
        return found.OrderBy(match => match.Rank).Select(match => match.Entry).ToList();
    }

    private static bool Contains(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);

    private static bool HasWordStartingWith(string text, string word)
    {
        for (var i = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); i >= 0;
             i = i + 1 < text.Length ? text.IndexOf(word, i + 1, StringComparison.OrdinalIgnoreCase) : -1)
        {
            if (i == 0 || !char.IsLetterOrDigit(text[i - 1]))
                return true;
        }
        return false;
    }

    // ── Selection ───────────────────────────────────────────────────────────

    private void Select(int index)
    {
        ResultsList.SelectedIndex = index;
        if (index < 0)
            return;

        if (_rows[index - 1] is GoToHeader header)
            ResultsList.ScrollIntoView(header);
        ResultsList.ScrollIntoView(_rows[index]);
    }

    private void ResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _previewTimer.Stop();
        _previewTimer.Start();
    }

    private void ResultsList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => FocusSearchBox();

    private void ResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(ResultsList, source) is ListBoxItem)
            Confirm();
    }

    /// <summary>Moves up or down, past the headings.</summary>
    private void MoveSelection(int delta)
    {
        if (_rows.Count == 0)
            return;

        var index = Math.Clamp(ResultsList.SelectedIndex + delta, 1, _rows.Count - 1);
        if (_rows[index] is GoToHeader)
            index += Math.Sign(delta);
        Select(index);
    }

    private void MoveToGroup(int delta)
    {
        if (_rows.Count == 0)
            return;

        var headers = Enumerable.Range(0, _rows.Count).Where(i => _rows[i] is GoToHeader).ToList();
        var active = headers.FindLastIndex(header => header < ResultsList.SelectedIndex);
        var next = (active + delta + headers.Count) % headers.Count;
        var last = next + 1 < headers.Count ? headers[next + 1] - 1 : _rows.Count - 1;

        // The heading goes to the top if the whole group can't be seen already. The list scrolls by rows.
        if (FindScrollViewer(ResultsList) is { } scroll
            && (headers[next] < scroll.VerticalOffset || last >= scroll.VerticalOffset + Math.Floor(scroll.ViewportHeight)))
        {
            scroll.ScrollToVerticalOffset(headers[next]);
            ResultsList.UpdateLayout();
        }
        Select(headers[next] + 1);
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as ScrollViewer ?? FindScrollViewer(child)) is { } found)
                return found;
        }
        return null;
    }

    private void PreviewSelected()
    {
        _previewTimer.Stop();
        if (ReferenceEquals(Selected, _previewed))
            return;

        _previewed = Selected;
        _preview(_previewed);
        FocusSearchBox();
    }

    private void Confirm()
    {
        if (Selected is not { } selected)
            return;

        Chosen = selected;
        DialogResult = true;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Tab when Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift:
                MoveToGroup(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1);
                break;
            case Key.Down:
                MoveSelection(1);
                break;
            case Key.Up:
                MoveSelection(-1);
                break;
            case Key.PageDown:
                MoveSelection(PageStep);
                break;
            case Key.PageUp:
                MoveSelection(-PageStep);
                break;
            case Key.Enter:
                Confirm();
                break;
            case Key.Escape:
                DialogResult = false;
                break;
            default:
                return;
        }
        e.Handled = true;
    }
}
