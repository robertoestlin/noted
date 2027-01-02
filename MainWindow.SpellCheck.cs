using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Noted.Services;

namespace Noted;

/// <summary>Spellchecking, only when asked for: one check of the page or the selection, with a popup that goes through the mistakes.
/// The right-click menu also has suggestions for the word that was clicked.</summary>
public partial class MainWindow
{
    private const string DefaultShortcutCheckSpelling = "F7";
    private static readonly RoutedUICommand CheckSpellingCommand = new("Check Spelling", nameof(CheckSpellingCommand), typeof(MainWindow));

    private readonly Lazy<SpellCheckService?> _spellChecker = new(SpellCheckService.TryCreate);
    private string _shortcutCheckSpelling = DefaultShortcutCheckSpelling;
    /// <summary>Words the user has added. They are kept in Noted and not shared with Windows.</summary>
    private List<string> _spellingWords = [];

    private SpellingCheck? _spellingCheck;
    private Popup? _spellingPopup;
    private DispatcherTimer? _spellingMessageTimer;
    /// <summary>Popups stay on top of other programs, so it is closed while Noted is in the background.</summary>
    private bool _reopenSpellingPopup;

    private bool IsSpellCheckAvailable => _spellChecker.Value != null;

    private sealed class SpellingMistake : TextSegment
    {
        public required string Word { get; init; }
    }

    /// <summary>The mistakes that are left in the check that is going on.</summary>
    private sealed class SpellingCheck(TextEditor editor)
    {
        public TextEditor Editor { get; } = editor;
        public TextSegmentCollection<SpellingMistake> Mistakes { get; } = new(editor.Document);
        public SpellingMistake? Current { get; set; }
        /// <summary>How many have been corrected, skipped or added.</summary>
        public int Done { get; set; }
        /// <summary>Set while the check changes the text itself.</summary>
        public bool IsReplacing { get; set; }
        public SpellingRenderer? Renderer { get; set; }
    }

    private sealed class SpellingRenderer(SpellingCheck check) : IBackgroundRenderer
    {
        private static readonly Pen UnderlinePen = ThemeBrushes.Pen(Color.FromRgb(214, 40, 40), 1.3);
        private static readonly Brush CurrentBrush = ThemeBrushes.For(Color.FromArgb(70, 255, 150, 120));

        public KnownLayer Layer => KnownLayer.Selection;

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (!textView.VisualLinesValid || textView.VisualLines.Count == 0)
                return;

            var start = textView.VisualLines[0].FirstDocumentLine.Offset;
            var end = textView.VisualLines[^1].LastDocumentLine.EndOffset;
            foreach (var mistake in check.Mistakes.FindOverlappingSegments(start, end - start))
            foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, mistake))
            {
                if (ReferenceEquals(mistake, check.Current))
                    drawingContext.DrawRoundedRectangle(CurrentBrush, null, rect, 2, 2);
                drawingContext.DrawGeometry(null, UnderlinePen, CreateWave(rect));
            }
        }

        private static StreamGeometry CreateWave(Rect rect)
        {
            const double step = 2.5;
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                var low = rect.Bottom - 0.5;
                context.BeginFigure(new Point(rect.Left, low), isFilled: false, isClosed: false);
                var up = true;
                for (var x = rect.Left + step; x <= rect.Right; x += step, up = !up)
                    context.LineTo(new Point(x, up ? low - 2.5 : low), isStroked: true, isSmoothJoin: true);
            }
            geometry.Freeze();
            return geometry;
        }
    }

    private void InitializeSpellCheck()
    {
        CommandBindings.Add(new CommandBinding(CheckSpellingCommand, (_, _) => CheckSpelling(GetActiveEditorTabDocument()?.Editor)));
        PreviewKeyDown += SpellCheck_PreviewKeyDown;
        PreviewTextInput += (_, e) => e.Handled |= IsChoosingSpelling();
        PreviewMouseDown += (_, e) =>
        {
            if (!IsInSpellingPopup(e.OriginalSource))
                CloseSpellingPopup();
        };
        LocationChanged += (_, _) => PositionSpellingPopup();
        SizeChanged += (_, _) => PositionSpellingPopup();
        Deactivated += (_, _) =>
        {
            _reopenSpellingPopup = IsSpellingWordPopupOpen();
            if (_spellingPopup != null)
                _spellingPopup.IsOpen = false;
        };
        Activated += (_, _) =>
        {
            if (!_reopenSpellingPopup)
                return;
            _reopenSpellingPopup = false;
            OpenSpellingWordPopup();
        };
    }

    // -- The check ---------------------------------------------------------------------

    /// <summary>Checks the selection, or the whole page when nothing is selected.</summary>
    private void CheckSpelling(TextEditor? editor)
    {
        if (_spellChecker.Value is not { } checker || editor?.Document == null || !editor.IsVisible)
            return;

        EndSpellCheck();
        var selection = editor.TextArea.Selection;
        var ranges = selection.IsEmpty
            ? null
            : selection.Segments.Select(segment => (segment.StartOffset, segment.EndOffset)).ToList();

        List<SpellWord> words;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            words = checker.FindMistakes(editor.Document.Text, ranges, GetKnownSpellingWords().Contains);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }

        editor.Focus();
        if (words.Count == 0)
        {
            ShowSpellingMessage(editor, "No spelling mistakes found");
            return;
        }

        var check = new SpellingCheck(editor);
        foreach (var word in words)
            check.Mistakes.Add(new SpellingMistake { StartOffset = word.Start, Length = word.Length, Word = word.Text });
        check.Renderer = new SpellingRenderer(check);
        _spellingCheck = check;
        editor.TextArea.TextView.BackgroundRenderers.Add(check.Renderer);
        editor.TextArea.TextView.ScrollOffsetChanged += SpellCheck_ScrollOffsetChanged;
        editor.TextChanged += SpellCheck_TextChanged;
        editor.IsVisibleChanged += SpellCheck_EditorIsVisibleChanged;

        // Without a selection left behind, F7 checks the whole page next time.
        editor.TextArea.ClearSelection();
        GoToNextMistake(0);
    }

    /// <summary>The user's own words, and the names of the people in Tools > Users.</summary>
    private HashSet<string> GetKnownSpellingWords()
    {
        var known = new HashSet<string>(_spellingWords, StringComparer.OrdinalIgnoreCase);
        foreach (var user in _users)
            known.UnionWith(user.Name.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries));
        return known;
    }

    private void EndSpellCheck()
    {
        CloseSpellingPopup();
        if (_spellingCheck is not { } check)
            return;

        _spellingCheck = null;
        check.Editor.TextArea.TextView.BackgroundRenderers.Remove(check.Renderer!);
        check.Editor.TextArea.TextView.ScrollOffsetChanged -= SpellCheck_ScrollOffsetChanged;
        check.Editor.TextChanged -= SpellCheck_TextChanged;
        check.Editor.IsVisibleChanged -= SpellCheck_EditorIsVisibleChanged;
        RedrawMistakes(check);
    }

    private static void RedrawMistakes(SpellingCheck check)
        => check.Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);

    private void GoToNextMistake(int offset)
    {
        if (_spellingCheck is not { } check)
            return;

        CloseSpellingPopup();
        var next = check.Mistakes.FindFirstSegmentWithStartAfter(offset) ?? check.Mistakes.FirstSegment;
        if (next == null)
        {
            FinishSpellCheck(check);
            return;
        }

        check.Current = next;
        check.Editor.TextArea.Caret.Offset = next.EndOffset;
        var location = check.Editor.Document.GetLocation(next.StartOffset);
        check.Editor.ScrollTo(location.Line, location.Column);
        RedrawMistakes(check);
        // After the layout, when the word has its place on the screen.
        Dispatcher.BeginInvoke(() =>
        {
            if (ReferenceEquals(_spellingCheck, check) && ReferenceEquals(check.Current, next))
                OpenSpellingWordPopup();
        }, DispatcherPriority.Background);
    }

    private void FinishSpellCheck(SpellingCheck check)
    {
        EndSpellCheck();
        ShowSpellingMessage(check.Editor, "Spelling check finished");
    }

    /// <summary>Removes the underline of each of these mistakes, and goes on with the next if the popup was open.</summary>
    private void SettleMistakes(SpellingCheck check, IReadOnlyCollection<SpellingMistake> settled, Action? changeText = null)
    {
        var goOn = IsSpellingWordPopupOpen();
        var offset = settled.Min(mistake => mistake.StartOffset);
        foreach (var mistake in settled)
            check.Mistakes.Remove(mistake);
        check.Done += settled.Count;

        check.IsReplacing = true;
        try
        {
            changeText?.Invoke();
        }
        finally
        {
            check.IsReplacing = false;
        }

        RemoveChangedMistakes(check);
        if (goOn)
            GoToNextMistake(offset);
        else if (check.Mistakes.Count == 0)
            FinishSpellCheck(check);
        else
            RedrawMistakes(check);
    }

    private void CorrectMistake(SpellingCheck check, SpellingMistake mistake, string correction)
    {
        var (start, length) = (mistake.StartOffset, mistake.Length);
        SettleMistakes(check, [mistake], () =>
        {
            check.Editor.Document.Replace(start, length, correction);
            check.Editor.TextArea.Caret.Offset = start + correction.Length;
        });
    }

    private void AddSpellingWord(string word)
    {
        _spellingWords = NormalizeSpellingWords([.. _spellingWords, word]);
        SaveWindowSettings();
        if (_spellingCheck is not { } check)
            return;

        var added = check.Mistakes
            .Where(mistake => string.Equals(mistake.Word, word, StringComparison.OrdinalIgnoreCase)).ToList();
        if (added.Count > 0)
            SettleMistakes(check, added);
    }

    private static List<string> NormalizeSpellingWords(IEnumerable<string>? words)
        => (words ?? [])
            .Select(word => word.Trim().Replace('’', '\''))
            .Where(word => word.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>A word that has been edited is no longer marked. It isn't checked again.</summary>
    private static void RemoveChangedMistakes(SpellingCheck check)
    {
        var document = check.Editor.Document;
        foreach (var mistake in check.Mistakes.ToList())
        {
            var (start, end) = (mistake.StartOffset, mistake.EndOffset);
            if (mistake.Length == mistake.Word.Length
                && document.GetText(start, mistake.Length) == mistake.Word
                && (start == 0 || !SpellCheckText.IsWordChar(document.GetCharAt(start - 1)))
                && (end == document.TextLength || !SpellCheckText.IsWordChar(document.GetCharAt(end))))
                continue;
            check.Mistakes.Remove(mistake);
        }
    }

    private void SpellCheck_TextChanged(object? sender, EventArgs e)
    {
        if (_spellingCheck is not { IsReplacing: false } check)
            return;

        RemoveChangedMistakes(check);
        if (check.Mistakes.Count == 0)
            EndSpellCheck();
        else if (check.Current != null && !check.Mistakes.Contains(check.Current))
            CloseSpellingPopup();
        else
            PositionSpellingPopup();
    }

    private void SpellCheck_ScrollOffsetChanged(object? sender, EventArgs e) => PositionSpellingPopup();

    /// <summary>Another tab, page or workspace is shown.</summary>
    private void SpellCheck_EditorIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false)
            EndSpellCheck();
    }

    // -- Keys --------------------------------------------------------------------------

    /// <summary>Whether keys go to the popup instead of the text.</summary>
    private bool IsChoosingSpelling()
        => IsSpellingWordPopupOpen() && _spellingCheck!.Editor.IsKeyboardFocusWithin;

    private void SpellCheck_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_spellingCheck == null)
            CloseSpellingPopup(); // a message
        if (e.Handled || _spellingCheck is not { } check || !check.Editor.IsKeyboardFocusWithin)
            return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            return;

        if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None && _tagCompletionWindow == null)
        {
            EndSpellCheck();
            e.Handled = true;
            return;
        }
        if (!IsSpellingWordPopupOpen() || check.Current is not { } mistake)
            return;

        // Ctrl+Z, arrows, Backspace and so on work in the text as usual.
        if ((Keyboard.Modifiers & ~ModifierKeys.Shift) != 0 || !(IsTypingKey(key) || key == Key.Enter))
        {
            CloseSpellingPopup();
            return;
        }

        e.Handled = true;
        if (e.IsRepeat)
            return;
        switch (key)
        {
            case Key.Enter:
                SettleMistakes(check, [mistake]);
                break;
            case Key.A:
                AddSpellingWord(mistake.Word);
                break;
            case >= Key.D1 and <= Key.D9:
                ChooseSuggestion(check, mistake, key - Key.D1);
                break;
            case >= Key.NumPad1 and <= Key.NumPad9:
                ChooseSuggestion(check, mistake, key - Key.NumPad1);
                break;
        }
    }

    private static bool IsTypingKey(Key key)
        => key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or >= Key.NumPad0 and <= Key.Divide
            or >= Key.Oem1 and <= Key.Oem102 or Key.Space or Key.Tab;

    private void ChooseSuggestion(SpellingCheck check, SpellingMistake mistake, int index)
    {
        var suggestions = _spellChecker.Value!.Suggest(mistake.Word);
        if (index < suggestions.Count)
            CorrectMistake(check, mistake, suggestions[index]);
    }

    // -- Popup -------------------------------------------------------------------------

    private bool IsSpellingWordPopupOpen()
        => _spellingPopup is { IsOpen: true, Tag: SpellingMistake };

    private bool IsInSpellingPopup(object source)
        => _spellingPopup?.Child is { } child && source is Visual visual
            && (ReferenceEquals(visual, child) || child.IsAncestorOf(visual));

    private void CloseSpellingPopup()
    {
        _spellingMessageTimer?.Stop();
        _reopenSpellingPopup = false;
        if (_spellingPopup != null)
            _spellingPopup.IsOpen = false;
        if (_spellingCheck is { Current: not null } check)
        {
            check.Current = null;
            RedrawMistakes(check);
        }
    }

    private void OpenSpellingWordPopup()
    {
        if (_spellingCheck is not { Current: { } mistake } check || !check.Mistakes.Contains(mistake))
            return;
        if (!IsActive)
        {
            _reopenSpellingPopup = true;
            return;
        }
        if (GetMistakeBounds(check, mistake) is not { } bounds)
            return;

        ShowSpellingPopup(BuildSpellingWordPanel(check, mistake), mistake, bounds, PlacementMode.Bottom);
    }

    private void ShowSpellingPopup(UIElement content, object? tag, Rect bounds, PlacementMode placement)
    {
        _spellingPopup ??= new Popup { StaysOpen = true, AllowsTransparency = true, Focusable = false };
        _spellingPopup.IsOpen = false;
        var border = new Border
        {
            Background = ThemeBrushes.White,
            BorderBrush = ThemeBrushes.Rgb(0xA0, 0xA0, 0xA0),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(4),
            Child = content
        };
        TextElement.SetForeground(border, ThemeBrushes.Black);
        TextElement.SetFontFamily(border, FontFamily);
        TextElement.SetFontSize(border, FontSize);
        _spellingPopup.Child = border;
        _spellingPopup.Tag = tag;
        _spellingPopup.PlacementTarget = (UIElement)Content;
        _spellingPopup.Placement = placement;
        _spellingPopup.PlacementRectangle = bounds;
        _spellingPopup.IsOpen = true;
    }

    /// <summary>Keeps the popup at its word when the text or the window moves.</summary>
    private void PositionSpellingPopup()
    {
        if (_spellingPopup is not { IsOpen: true } popup)
            return;
        if (popup.Tag is not SpellingMistake mistake || _spellingCheck is not { } check
            || GetMistakeBounds(check, mistake) is not { } bounds)
        {
            CloseSpellingPopup();
            return;
        }

        popup.PlacementRectangle = bounds;
        // The place on the screen is only worked out again when something changes.
        popup.HorizontalOffset = popup.HorizontalOffset == 0 ? 0.01 : 0;
    }

    /// <summary>Where the word is in the window, or null when it is scrolled out of view.</summary>
    private Rect? GetMistakeBounds(SpellingCheck check, SpellingMistake mistake)
    {
        var textView = check.Editor.TextArea.TextView;
        if (!textView.IsVisible || Content is not Visual root || !root.IsAncestorOf(textView))
            return null;

        textView.EnsureVisualLines();
        var document = check.Editor.Document;
        var topLeft = textView.GetVisualPosition(
            new TextViewPosition(document.GetLocation(mistake.StartOffset)), VisualYPosition.LineTop) - textView.ScrollOffset;
        var bottomRight = textView.GetVisualPosition(
            new TextViewPosition(document.GetLocation(mistake.EndOffset)), VisualYPosition.LineBottom) - textView.ScrollOffset;
        if (topLeft.Y < -1 || bottomRight.Y > textView.ActualHeight + 1)
            return null;
        return textView.TransformToAncestor(root).TransformBounds(new Rect(topLeft, bottomRight));
    }

    private UIElement BuildSpellingWordPanel(SpellingCheck check, SpellingMistake mistake)
    {
        var panel = new StackPanel { MinWidth = 250 };
        var header = new DockPanel { Margin = new Thickness(6, 2, 6, 4) };
        var count = new TextBlock
        {
            Text = $"{check.Done + 1} of {check.Done + check.Mistakes.Count}",
            Foreground = ThemeBrushes.DimGray,
            Margin = new Thickness(24, 0, 0, 0)
        };
        DockPanel.SetDock(count, Dock.Right);
        header.Children.Add(count);
        header.Children.Add(new TextBlock { Text = mistake.Word, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(header);
        panel.Children.Add(CreateSpellingDivider());

        var suggestions = _spellChecker.Value!.Suggest(mistake.Word);
        for (var i = 0; i < suggestions.Count; i++)
        {
            var suggestion = suggestions[i];
            panel.Children.Add(CreateSpellingChoice($"{i + 1}", suggestion, () => CorrectMistake(check, mistake, suggestion)));
        }
        if (suggestions.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "No suggestions",
                Foreground = ThemeBrushes.DimGray,
                Margin = new Thickness(6, 3, 6, 3)
            });
        }

        panel.Children.Add(CreateSpellingDivider());
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(CreateSpellingChoice("Enter", "Skip", () => SettleMistakes(check, [mistake])));
        actions.Children.Add(CreateSpellingChoice("A", "Add", () => AddSpellingWord(mistake.Word),
            "Add to your word list, in Tools > Settings > Spelling"));
        actions.Children.Add(CreateSpellingChoice("Esc", "Close", EndSpellCheck));
        panel.Children.Add(actions);
        return panel;
    }

    private static Border CreateSpellingDivider()
        => new() { Height = 1, Background = ThemeBrushes.Rgb(0xDD, 0xDD, 0xDD), Margin = new Thickness(0, 3, 0, 3) };

    /// <summary>Not a button, since the cursor must stay in the text.</summary>
    private static Border CreateSpellingChoice(string key, string text, Action choose, string? toolTip = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = key, Foreground = ThemeBrushes.DimGray, MinWidth = 10, Margin = new Thickness(0, 0, 6, 0) });
        row.Children.Add(new TextBlock { Text = text });
        var choice = new Border
        {
            Child = row,
            Padding = new Thickness(6, 3, 8, 3),
            CornerRadius = new CornerRadius(3),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = toolTip
        };
        choice.MouseEnter += (_, _) => choice.Background = ThemeBrushes.Rgb(0xDC, 0xEB, 0xF8);
        choice.MouseLeave += (_, _) => choice.Background = Brushes.Transparent;
        choice.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            choose();
        };
        return choice;
    }

    /// <summary>A short message at the bottom of the text, which goes away by itself.</summary>
    private void ShowSpellingMessage(TextEditor editor, string message)
    {
        var textView = editor.TextArea.TextView;
        // After the right-click menu has closed.
        Dispatcher.BeginInvoke(() =>
        {
            if (_spellingCheck != null || !IsActive || !textView.IsVisible || Content is not Visual root || !root.IsAncestorOf(textView))
                return;

            CloseSpellingPopup();
            var bounds = textView.TransformToAncestor(root).TransformBounds(
                new Rect(0, Math.Max(0, textView.ActualHeight - 60), textView.ActualWidth, 1));
            ShowSpellingPopup(new TextBlock { Text = message, Margin = new Thickness(10, 5, 10, 5) }, null, bounds, PlacementMode.Center);
            _spellingMessageTimer ??= CreateSpellingMessageTimer();
            _spellingMessageTimer.Start();
        }, DispatcherPriority.Background);
    }

    private DispatcherTimer CreateSpellingMessageTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        timer.Tick += (_, _) => CloseSpellingPopup();
        return timer;
    }

    // -- Right-click menu --------------------------------------------------------------

    /// <summary>Puts suggestions first in the menu when the word at the cursor is misspelled, also when no check is going on.</summary>
    private void UpdateSpellingSuggestionItems(ContextMenu menu, TextEditor editor, List<Control> items, bool clickedBelowText)
    {
        foreach (var item in items)
            menu.Items.Remove(item);
        items.Clear();

        if (clickedBelowText || _spellChecker.Value is not { } checker || editor.Document is not { } document)
            return;
        // With more than a word selected, the menu is about the selection.
        if (editor.SelectionLength > 0 && editor.SelectedText.Trim().Any(char.IsWhiteSpace))
            return;

        var offset = editor.SelectionLength > 0 ? editor.SelectionStart : editor.CaretOffset;
        // A word selected by itself can be one that a check normally skips, so it may be underlined without being found here.
        var check = ReferenceEquals(_spellingCheck?.Editor, editor) ? _spellingCheck : null;
        var underlined = check?.Mistakes.FindSegmentsContaining(offset).FirstOrDefault();
        SpellWord? found = underlined != null
            ? new SpellWord(underlined.StartOffset, underlined.Length, underlined.Word)
            : checker.FindMistakeAt(document.Text, offset, GetKnownSpellingWords().Contains);
        if (found is not { } word)
            return;

        // In a TextBlock, so that an underscore isn't taken for an access key.
        void AddItem(string header, FontWeight weight, Action? action)
        {
            var item = new MenuItem { Header = new TextBlock { Text = header, FontWeight = weight }, IsEnabled = action != null };
            item.Click += (_, _) => action?.Invoke();
            items.Add(item);
        }

        var suggestions = checker.Suggest(word.Text);
        foreach (var suggestion in suggestions)
            AddItem(suggestion, FontWeights.SemiBold, () => CorrectWord(editor, word, suggestion));
        if (suggestions.Count == 0)
            AddItem("No spelling suggestions", FontWeights.Normal, null);
        AddItem($"Add \"{word.Text}\" to Word List", FontWeights.Normal, () => AddSpellingWord(word.Text));
        // In short-term notes the next items already begin with one.
        if (_appMode != AppMode.ShortTerm)
            items.Add(new Separator());
        for (var i = 0; i < items.Count; i++)
            menu.Items.Insert(i, items[i]);
    }

    private void CorrectWord(TextEditor editor, SpellWord word, string correction)
    {
        var document = editor.Document;
        if (word.End > document.TextLength || document.GetText(word.Start, word.Length) != word.Text)
            return;

        if (_spellingCheck is { } check && ReferenceEquals(check.Editor, editor)
            && check.Mistakes.FirstOrDefault(mistake => mistake.StartOffset == word.Start) is { } underlined)
        {
            CorrectMistake(check, underlined, correction);
            return;
        }

        document.Replace(word.Start, word.Length, correction);
        editor.Select(word.Start + correction.Length, 0);
    }
}
