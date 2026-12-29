using System;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Noted.Services;

namespace Noted;

public partial class MainWindow
{
    private void ShowJsonPrettyDialog()
    {
        var dlg = new Window
        {
            Title = "JSON Pretty",
            Width = 1340,
            Height = 720,
            MinWidth = 900,
            MinHeight = 480,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this
        };

        var root = new DockPanel { Margin = new Thickness(12) };

        var status = new TextBlock
        {
            Foreground = ThemeBrushes.DimGray,
            Margin = new Thickness(0, 8, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };

        var bottom = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var closeRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0)
        };
        var btnClose = new Button
        {
            Content = "Close",
            Width = 90,
            IsCancel = true,
            IsDefault = true
        };
        closeRow.Children.Add(btnClose);
        bottom.Children.Add(status);
        bottom.Children.Add(closeRow);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        var topPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        topPanel.Children.Add(new TextBlock
        {
            Text = "Paste JSON on the left. The pretty-printed result appears on the right. The last 50 are kept in the history, saved as plain text with your notes.",
            Foreground = ThemeBrushes.DimGray,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 4)
        });
        var btnSample = new Button
        {
            Content = "Paste sample JSON",
            Padding = new Thickness(10, 2, 10, 2),
            Margin = new Thickness(0, 4, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Replace the input with a sample. The sample is not added to the history."
        };
        topPanel.Children.Add(btnSample);
        DockPanel.SetDock(topPanel, Dock.Top);
        root.Children.Add(topPanel);

        var history = new JsonPrettyHistory(_backupFolder);
        var historyHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var btnClearHistory = new Button
        {
            Content = "Clear all",
            Padding = new Thickness(8, 0, 8, 0),
            ToolTip = "Remove everything from the history"
        };
        DockPanel.SetDock(btnClearHistory, Dock.Right);
        historyHeader.Children.Add(btnClearHistory);
        var lblHistory = new TextBlock
        {
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        historyHeader.Children.Add(lblHistory);
        var lstHistory = new ListBox { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        ScrollViewer.SetHorizontalScrollBarVisibility(lstHistory, ScrollBarVisibility.Disabled);
        var historyPane = new DockPanel { Width = 250, Margin = new Thickness(0, 0, 12, 0) };
        DockPanel.SetDock(historyHeader, Dock.Top);
        historyPane.Children.Add(historyHeader);
        historyPane.Children.Add(lstHistory);
        DockPanel.SetDock(historyPane, Dock.Left);
        root.Children.Add(historyPane);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var lblIn = new TextBlock
        {
            Text = "Input (raw JSON)",
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 4)
        };
        Grid.SetColumn(lblIn, 0);
        Grid.SetRow(lblIn, 0);
        grid.Children.Add(lblIn);

        var lblOut = new TextBlock
        {
            Text = "Output (pretty)",
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 4)
        };
        Grid.SetColumn(lblOut, 2);
        Grid.SetRow(lblOut, 0);
        grid.Children.Add(lblOut);

        var txtIn = new TextBox
        {
            AcceptsReturn = true,
            AcceptsTab = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Consolas, Courier New")
        };
        Grid.SetColumn(txtIn, 0);
        Grid.SetRow(txtIn, 1);
        grid.Children.Add(txtIn);

        var editorOut = new TextEditor
        {
            IsReadOnly = true,
            ShowLineNumbers = true,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas, Courier New"),
            Padding = new Thickness(4)
        };
        editorOut.Options.HighlightCurrentLine = false;
        editorOut.SyntaxHighlighting = JsonSyntaxHighlighting.Value;
        PlainTextClipboard.Attach(editorOut);
        var editorBorder = new Border
        {
            BorderBrush = ThemeBrushes.Gainsboro,
            BorderThickness = new Thickness(1),
            Child = editorOut
        };
        Grid.SetColumn(editorBorder, 2);
        Grid.SetRow(editorBorder, 1);
        grid.Children.Add(editorBorder);

        root.Children.Add(grid);

        var statusClearTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        statusClearTimer.Tick += (_, _) =>
        {
            statusClearTimer.Stop();
            status.Text = string.Empty;
        };

        void SetStatus(string message, Brush? brush = null, bool autoClear = false)
        {
            statusClearTimer.Stop();
            status.Text = message;
            status.Foreground = brush ?? ThemeBrushes.DimGray;
            if (autoClear)
                statusClearTimer.Start();
        }

        void Format()
        {
            var raw = txtIn.Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(raw))
            {
                editorOut.Text = string.Empty;
                SetStatus("Waiting for JSON input.");
                return;
            }

            try
            {
                using var doc = JsonDocument.Parse(raw, JsonPrettyHistory.ParseOptions);
                var options = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };
                editorOut.Text = JsonSerializer.Serialize(doc.RootElement, options);
                if (raw.Length > JsonPrettyHistory.MaxTextLength)
                    SetStatus("Formatted OK. Too large to keep in the history.");
                else
                    SetStatus("Formatted OK.", autoClear: true);
            }
            catch (JsonException ex)
            {
                editorOut.Text = string.Empty;
                var location = ex.LineNumber.HasValue
                    ? $" (line {ex.LineNumber + 1}, pos {ex.BytePositionInLine + 1})"
                    : string.Empty;
                SetStatus($"Invalid JSON{location}: {ex.Message}", ThemeBrushes.IndianRed);
            }
            catch (Exception ex)
            {
                editorOut.Text = string.Empty;
                SetStatus($"Error: {ex.Message}", ThemeBrushes.IndianRed);
            }
        }

        // The history entry that typing in the input updates. Null means the next valid JSON becomes a new entry.
        JsonPrettyHistoryEntry? currentEntry = null;
        var inputNotRecorded = false;
        var pasting = false;
        var updatingHistoryList = false;
        // Typing waits for a pause, so that half-typed JSON isn't kept. A paste is recorded at once.
        var recordTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };

        void RefreshHistoryList()
        {
            updatingHistoryList = true;
            lstHistory.Items.Clear();
            foreach (var entry in history.Entries)
            {
                var item = BuildJsonHistoryItem(entry, () => RemoveFromHistory(entry));
                lstHistory.Items.Add(item);
                if (ReferenceEquals(entry, currentEntry))
                    lstHistory.SelectedItem = item;
            }

            updatingHistoryList = false;
            UpdateHistoryHeader();
        }

        void UpdateHistoryHeader()
        {
            lblHistory.Text = $"History ({history.Entries.Count})";
            btnClearHistory.IsEnabled = history.Entries.Count > 0;
        }

        void RecordInput()
        {
            recordTimer.Stop();
            if (!inputNotRecorded)
                return;
            inputNotRecorded = false;
            var earlier = history.Entries.Select(e => e.Compact).ToHashSet();
            if (history.Record(txtIn.Text, currentEntry) is not { } recorded)
                return;
            if (earlier.Contains(recorded.Compact))
                SetStatus("Formatted OK. Already in the history, moved to the top.", autoClear: true);
            else if (currentEntry is null)
                SetStatus("Formatted OK. Added to the history.", autoClear: true);
            else
                SetStatus("Formatted OK. Updated in the history.", autoClear: true);
            currentEntry = recorded;
            RefreshHistoryList();
            if (lstHistory.SelectedItem is { } selected)
                lstHistory.ScrollIntoView(selected);
        }

        void ReplaceInput(string text)
        {
            RecordInput();
            currentEntry = null;
            // Through the selection instead of Text, so that Ctrl+Z brings back the earlier input.
            txtIn.SelectAll();
            txtIn.SelectedText = text;
            txtIn.Select(0, 0);
            txtIn.ScrollToHome();
            // Neither the sample nor an entry from the history is new input.
            recordTimer.Stop();
            inputNotRecorded = false;
        }

        void RemoveFromHistory(JsonPrettyHistoryEntry entry)
        {
            if (ReferenceEquals(entry, currentEntry))
            {
                // Otherwise the removed JSON would come back when the window closes.
                recordTimer.Stop();
                inputNotRecorded = false;
                currentEntry = null;
            }

            history.Remove(entry);
            // Only this row, since rebuilding the list would scroll it back to the top.
            updatingHistoryList = true;
            lstHistory.Items.Remove(lstHistory.Items.Cast<ListBoxItem>().FirstOrDefault(i => ReferenceEquals(i.Tag, entry)));
            updatingHistoryList = false;
            UpdateHistoryHeader();
            SetStatus("Removed from the history.", autoClear: true);
        }

        void ShowHistoryEntry(ListBoxItem item)
        {
            var entry = (JsonPrettyHistoryEntry)item.Tag;
            // Edits made since the last pause become their own entry, so they don't replace the one asked for.
            if (ReferenceEquals(entry, currentEntry))
                currentEntry = null;
            ReplaceInput(entry.Text);
            foreach (ListBoxItem candidate in lstHistory.Items)
            {
                if (!ReferenceEquals(candidate.Tag, entry))
                    continue;
                updatingHistoryList = true;
                lstHistory.SelectedItem = candidate;
                updatingHistoryList = false;
            }
        }

        recordTimer.Tick += (_, _) => RecordInput();
        DataObject.AddPastingHandler(txtIn, (_, _) =>
        {
            // What was there before the paste stays as its own entry.
            RecordInput();
            currentEntry = null;
            pasting = true;
        });
        txtIn.TextChanged += (_, _) =>
        {
            Format();
            if (string.IsNullOrWhiteSpace(txtIn.Text))
                currentEntry = null;
            inputNotRecorded = true;
            recordTimer.Stop();
            if (pasting)
            {
                pasting = false;
                RecordInput();
            }
            else
            {
                recordTimer.Start();
            }
        };
        lstHistory.SelectionChanged += (_, _) =>
        {
            if (!updatingHistoryList && lstHistory.SelectedItem is ListBoxItem item)
                ShowHistoryEntry(item);
        };
        lstHistory.PreviewMouseLeftButtonUp += (_, e) =>
        {
            // SelectionChanged isn't raised for the selected row, but clicking it should still bring its JSON back.
            if (lstHistory.SelectedItem is ListBoxItem { IsMouseOver: true, Tag: JsonPrettyHistoryEntry entry } item
                && e.OriginalSource is DependencyObject source
                && ItemsControl.ContainerFromElement(lstHistory, source) == item
                && !IsInsideButton(source)
                && txtIn.Text != entry.Text)
                ShowHistoryEntry(item);
        };
        lstHistory.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Delete || lstHistory.SelectedItem is not ListBoxItem { Tag: JsonPrettyHistoryEntry entry })
                return;
            e.Handled = true;
            var index = lstHistory.SelectedIndex;
            RemoveFromHistory(entry);
            if (lstHistory.Items.Count == 0)
                return;
            // Moves on to the next row, so that Delete can be pressed again. The input is left alone.
            updatingHistoryList = true;
            lstHistory.SelectedIndex = Math.Min(index, lstHistory.Items.Count - 1);
            updatingHistoryList = false;
            lstHistory.UpdateLayout();
            (lstHistory.SelectedItem as ListBoxItem)?.Focus();
        };
        btnClearHistory.Click += (_, _) =>
        {
            if (MessageBox.Show(dlg, $"Remove all {history.Entries.Count} from the history?", "JSON Pretty",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            recordTimer.Stop();
            inputNotRecorded = false;
            currentEntry = null;
            history.Clear();
            RefreshHistoryList();
            SetStatus("History cleared.", autoClear: true);
        };
        btnSample.Click += (_, _) =>
        {
            ReplaceInput(JsonPrettyHistory.SampleJson);
            RefreshHistoryList();
        };
        btnClose.Click += (_, _) => dlg.Close();
        dlg.Closed += (_, _) =>
        {
            RecordInput();
            statusClearTimer.Stop();
        };

        RefreshHistoryList();
        SetStatus("Waiting for JSON input.");
        dlg.Content = root;
        dlg.ShowDialog();
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source is Visual and not ListBoxItem)
        {
            if (source is Button)
                return true;
            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private static ListBoxItem BuildJsonHistoryItem(JsonPrettyHistoryEntry entry, Action remove)
    {
        const int previewLength = 200;
        const int toolTipLength = 1500;

        var btnRemove = new Button
        {
            Content = "\u00D7",
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Focusable = false,
            ToolTip = "Remove from the history"
        };
        btnRemove.Click += (_, _) => remove();

        var text = new StackPanel();
        text.Children.Add(new TextBlock
        {
            Text = entry.Compact.Length > previewLength ? entry.Compact[..previewLength] : entry.Compact,
            FontFamily = new FontFamily("Consolas, Courier New"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        var saved = entry.SavedUtc.ToLocalTime();
        text.Children.Add(new TextBlock
        {
            Text = saved.Date == DateTime.Today ? $"Today {saved:HH:mm}" : $"{saved:yyyy-MM-dd HH:mm}",
            FontSize = 11,
            Opacity = 0.7
        });

        var row = new DockPanel();
        DockPanel.SetDock(btnRemove, Dock.Right);
        row.Children.Add(btnRemove);
        row.Children.Add(text);

        return new ListBoxItem
        {
            Content = row,
            Tag = entry,
            Padding = new Thickness(6, 4, 4, 4),
            ToolTip = entry.Text.Length > toolTipLength ? entry.Text[..toolTipLength] + "\u2026" : entry.Text
        };
    }
}
