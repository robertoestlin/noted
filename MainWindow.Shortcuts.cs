using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Noted.Services;

namespace Noted;

public partial class MainWindow
{
    private void MenuKeyboardShortcuts_Click(object sender, RoutedEventArgs e) => ShowKeyboardShortcutsDialog();

    /// <summary>The shortcuts in use, with those the user has changed in settings.</summary>
    private List<(string Group, (string Action, string Keys)[] Shortcuts)> GetKeyboardShortcuts() =>
    [
        ("Workspaces",
        [
            ("Short-term notes", "Win+1"),
            ("Long-term notes", "Win+2"),
            ("Documentation", "Win+3"),
            ("Go to a tab, note, setting or plugin", GestureDisplayText(_shortcutGoTo)),
            ("Next or previous group, in the Go To window", "Tab / Shift+Tab")
        ]),
        ("Tabs in short-term notes",
        [
            ("New tab", CombinedGestureDisplayText(_shortcutNewPrimary, _shortcutNewSecondary)),
            ("Close tab", GestureDisplayText(_shortcutCloseTab)),
            ("Reopen closed tab", DefaultShortcutReopenClosedTab),
            ("Rename tab", GestureDisplayText(_shortcutRenameTab)),
            ("Switch to the previous tab", DefaultShortcutSwitchToPreviousTab),
            ("Show or hide the task panel", DefaultShortcutToggleTodoPanel),
            ("Highlight line", GestureDisplayText(_shortcutToggleHighlight)),
            ("Highlight line as critical", GestureDisplayText(_shortcutToggleCriticalHighlight))
        ]),
        ("Text",
        [
            ("Undo", "Ctrl+Z"),
            ("Redo", "Ctrl+Y"),
            ("Find and replace", "Ctrl+F / Ctrl+H"),
            ("Change where to search, in the Find window", "Ctrl+E"),
            ("Go to the previous or next result, in the Find window", "Up / Down"),
            ("Go to line", GestureDisplayText(_shortcutGoToLine)),
            ("Insert date and time", "F5"),
            ("Check spelling", IsSpellCheckAvailable ? GestureDisplayText(_shortcutCheckSpelling) : "None"),
            ("Move line up or down", "Alt+Up / Alt+Down"),
            ($"Move the cursor {ControlArrowLineJump} lines", "Ctrl+Up / Ctrl+Down"),
            ("Add blank lines at the end", GestureDisplayText(_shortcutAddBlankLines)),
            ("Trim trailing empty lines", GestureDisplayText(_shortcutTrimTrailingEmptyLines)),
            ("Delete the image at the cursor", "D"),
            ("Open link", "Ctrl+click"),
            ("Change text size", "Ctrl+mouse wheel")
        ]),
        ("Plugins",
        [
            ("Message Overlay", "Ctrl+O"),
            ("Show or hide the clock", "Alt+W"),
            ("MIDI Player", GestureDisplayText(_shortcutMidiPlayer))
        ])
    ];

    private void ShowKeyboardShortcutsDialog()
    {
        var dlg = new Window
        {
            Title = "Keyboard Shortcuts",
            Width = 460,
            Height = 620,
            MinWidth = 380,
            MinHeight = 300,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this
        };

        var root = new DockPanel { Margin = new Thickness(16) };
        var close = new Button
        {
            Content = "Close",
            Width = 90,
            IsDefault = true,
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        DockPanel.SetDock(close, Dock.Bottom);
        root.Children.Add(close);

        var hint = new TextBlock
        {
            Text = "Many of these can be changed in Tools > Settings > Shortcuts.",
            Foreground = ThemeBrushes.DimGray,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0)
        };
        DockPanel.SetDock(hint, Dock.Bottom);
        root.Children.Add(hint);

        var grid = new Grid { Margin = new Thickness(0, 0, 12, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        void AddRow(string action, string keys, bool isGroup)
        {
            var row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            foreach (var (text, column) in new[] { (action, 0), (keys, 1) })
            {
                var block = new TextBlock
                {
                    Text = text,
                    FontWeight = isGroup ? FontWeights.SemiBold : FontWeights.Normal,
                    Margin = new Thickness(0, isGroup && row > 0 ? 14 : 0, column == 0 ? 16 : 0, 5)
                };
                Grid.SetRow(block, row);
                Grid.SetColumn(block, column);
                grid.Children.Add(block);
            }
        }

        foreach (var (group, shortcuts) in GetKeyboardShortcuts())
        {
            AddRow(group, string.Empty, isGroup: true);
            foreach (var (action, keys) in shortcuts.Where(s => s.Keys != "None"))
                AddRow(action, keys, isGroup: false);
        }

        root.Children.Add(new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dlg.Content = root;
        dlg.ShowDialog();
    }
}
