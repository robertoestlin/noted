using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shapes = System.Windows.Shapes;
using Noted.Models;
using Noted.Services;
using Ookii.Dialogs.Wpf;

namespace Noted;

public partial class MainWindow
{
    /// <summary>Minutes from 1–10 (1-minute steps) where 3600 seconds is evenly divisible by (minutes × 60).</summary>
    private static readonly int[] UptimeHeartbeatIntervalMinutes = [1, 2, 3, 4, 5, 6, 10];

    /// <summary>Shortcuts that are always the same, and can't be used for anything else.</summary>
    private static readonly (string Keys, string Action)[] FixedShortcuts =
    [
        (DefaultShortcutReopenClosedTab, "Reopens the last closed tab"),
        (DefaultShortcutSwitchToPreviousTab, "Switches to the previous tab"),
        (DefaultShortcutToggleTodoPanel, "Shows or hides the task panel"),
        ("F5", "Inserts the date and time"),
        ("Ctrl+O", "Opens Message Overlay"),
        ("Alt+W", "Shows or hides the clock"),
        (DefaultShortcutFakeSave, "Does not save your work")
    ];

    private static int SnapUptimeHeartbeatToIntervalMinute(int uptimeHeartbeatSeconds)
    {
        foreach (var m in UptimeHeartbeatIntervalMinutes)
        {
            if (uptimeHeartbeatSeconds == m * 60)
                return m;
        }

        return DefaultUptimeHeartbeatSeconds / 60;
    }

    private static List<TaskAreaState> CloneTaskAreas(IEnumerable<TaskAreaState>? source)
    {
        if (source == null)
            return [];
        return source.Select(area => new TaskAreaState
        {
            Id = area.Id,
            Name = area.Name,
            Groups = (area.Groups ?? []).Select(group => new TaskGroupState
            {
                Id = group.Id,
                Name = group.Name,
                ShortcutKey = group.ShortcutKey,
                SortOrder = group.SortOrder,
                CompletedRetentionDays = group.CompletedRetentionDays,
                CompletedRetentionHours = group.CompletedRetentionHours,
                UndoneMarkEnabled = group.UndoneMarkEnabled,
                UndoneMarkDays = group.UndoneMarkDays,
                UndoneMarkHours = group.UndoneMarkHours
            }).ToList()
        }).ToList();
    }

    private string? PromptForText(string title, string label, string initialValue)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 420,
            Height = 170,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize
        };
        var root = new DockPanel { Margin = new Thickness(12) };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0)
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        var okBtn = new Button { Content = "OK", Width = 80, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancelBtn = new Button { Content = "Cancel", Width = 80, IsCancel = true };
        buttons.Children.Add(okBtn);
        buttons.Children.Add(cancelBtn);
        root.Children.Add(buttons);

        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 4) });
        var txt = new TextBox { Text = initialValue, Height = 28, VerticalContentAlignment = VerticalAlignment.Center };
        content.Children.Add(txt);
        root.Children.Add(content);

        string? result = null;
        okBtn.Click += (_, _) =>
        {
            result = txt.Text ?? string.Empty;
            dialog.DialogResult = true;
        };
        dialog.Content = root;
        dialog.Loaded += (_, _) =>
        {
            txt.Focus();
            System.Windows.Input.Keyboard.Focus(txt);
            txt.SelectAll();
        };

        return dialog.ShowDialog() == true ? result : null;
    }

    /// <param name="goTo">A setting to show when the window opens.</param>
    /// <param name="collectOnly">Is filled with all settings and their choices, and the window is not shown.</param>
    private void ShowSettingsDialog(SettingPlace? goTo = null, List<(SettingPlace Place, List<string> Choices)>? collectOnly = null)
    {
        bool originalFancyBulletsEnabled = _fancyBulletsEnabled;
        bool originalWrapLongLinesVisually = _wrapLongLinesVisually;
        int originalVisualLineWrapColumn = _visualLineWrapColumn;
        bool originalShowHorizontalRuler = _showHorizontalRuler;
        bool originalShowLineAssignments = _showLineAssignments;
        bool originalShowBulletHoverTooltips = _showBulletHoverTooltips;
        bool originalShowInlineImages = _showInlineImages;
        bool originalShowSmileys = _showSmileys;
        bool originalRenderStyledTags = _renderStyledTags;
        bool originalRenderSpreadsheet = _renderSpreadsheet;
        var originalExternalBrowserForLinks = _externalBrowserForLinks;
        var originalFancyBulletStyle = _fancyBulletStyle;
        bool originalFredagspartySessionEnabled = _isFredagspartySessionEnabled;
        bool originalFredagspartySuppressedUntilAppClose = _fredagspartySuppressedUntilAppClose;
        bool originalFredagspartyTemporarilyDisabled = _isFredagspartyTemporarilyDisabled;
        bool viewPreviewCommitted = false;

        var dlg = new Window
        {
            Title = "Settings",
            Width = 840,
            Height = 560,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize
        };

        var root = new DockPanel { Margin = new Thickness(16) };
        var tabControl = new TabControl { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(tabControl, Dock.Top);

        var generalPanel = new StackPanel { Margin = new Thickness(12) };
        generalPanel.Children.Add(new TextBlock { Text = "Auto-save interval (seconds):" });
        var txtAutoSave = new TextBox
        {
            Text = ((int)_autoSaveTimer.Interval.TotalSeconds).ToString(),
            Width = 100,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 4, 0, 12)
        };
        generalPanel.Children.Add(txtAutoSave);
        generalPanel.Children.Add(new TextBlock { Text = "Lines in a new tab:" });
        var txtLines = new TextBox
        {
            Text = _initialLines.ToString(),
            Width = 100,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 4, 0, 0)
        };
        generalPanel.Children.Add(txtLines);
        generalPanel.Children.Add(new TextBlock
        {
            Text = "Open web links in:",
            Margin = new Thickness(0, 12, 0, 4)
        });
        var cmbExternalBrowser = new ComboBox
        {
            Width = 280,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 6)
        };
        foreach (var (label, choice) in new (string Label, ExternalBrowserChoice Choice)[]
        {
            ("System default", ExternalBrowserChoice.Default),
            ("Chrome", ExternalBrowserChoice.Chrome),
            ("Edge", ExternalBrowserChoice.Edge),
            ("Firefox", ExternalBrowserChoice.Firefox)
        })
            cmbExternalBrowser.Items.Add(new ComboBoxItem { Content = label, Tag = choice });
        cmbExternalBrowser.SelectedIndex = 0;
        for (int i = 0; i < cmbExternalBrowser.Items.Count; i++)
        {
            if (cmbExternalBrowser.Items[i] is ComboBoxItem item && item.Tag is ExternalBrowserChoice c && c == _externalBrowserForLinks)
            {
                cmbExternalBrowser.SelectedIndex = i;
                break;
            }
        }

        generalPanel.Children.Add(cmbExternalBrowser);
        generalPanel.Children.Add(new TextBlock
        {
            Text = "Used for links in notes (Ctrl+click), the Useful menu and plugins.",
            Foreground = ThemeBrushes.DimGray,
            Margin = new Thickness(0, 0, 0, 10),
            TextWrapping = TextWrapping.Wrap
        });

        var backupPanel = new StackPanel { Margin = new Thickness(12) };
        backupPanel.Children.Add(new TextBlock { Text = "Backup folder (your notes are saved here):" });
        var backupRow = new Grid { Margin = new Thickness(0, 4, 0, 10) };
        backupRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        backupRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var txtBackup = new TextBox { Text = _backupFolder, Margin = new Thickness(0, 0, 8, 0) };
        var btnBrowseBackup = new Button { Content = "Browse...", Padding = new Thickness(10, 2, 10, 2) };
        Grid.SetColumn(txtBackup, 0);
        Grid.SetColumn(btnBrowseBackup, 1);
        backupRow.Children.Add(txtBackup);
        backupRow.Children.Add(btnBrowseBackup);
        backupPanel.Children.Add(backupRow);
        backupPanel.Children.Add(new TextBlock { Text = "Image folder:" });
        var txtImageFolder = new TextBox
        {
            IsReadOnly = true,
            Margin = new Thickness(0, 4, 0, 10),
            Background = ThemeBrushes.WhiteSmoke
        };
        backupPanel.Children.Add(txtImageFolder);

        void RefreshImageFolderPreview()
        {
            var backupText = (txtBackup.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(backupText))
            {
                txtImageFolder.Text = string.Empty;
                return;
            }

            try
            {
                txtImageFolder.Text = Path.Combine(Path.GetFullPath(backupText), BackupImagesFolderName);
            }
            catch
            {
                txtImageFolder.Text = Path.Combine(backupText, BackupImagesFolderName);
            }
        }
        RefreshImageFolderPreview();
        txtBackup.TextChanged += (_, _) => RefreshImageFolderPreview();

        backupPanel.Children.Add(new TextBlock { Text = "Cloud storage folder (an extra copy of your notes):" });
        var cloudRow = new Grid { Margin = new Thickness(0, 4, 0, 10) };
        cloudRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cloudRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var txtCloudBackup = new TextBox { Text = _cloudBackupFolder, Margin = new Thickness(0, 0, 8, 0) };
        var btnBrowseCloudBackup = new Button { Content = "Browse...", Padding = new Thickness(10, 2, 10, 2) };
        Grid.SetColumn(txtCloudBackup, 0);
        Grid.SetColumn(btnBrowseCloudBackup, 1);
        cloudRow.Children.Add(txtCloudBackup);
        cloudRow.Children.Add(btnBrowseCloudBackup);
        backupPanel.Children.Add(cloudRow);

        // Plain text tab sync controls live on the Sync tab (added below); they are declared here
        // because the Backup tab's "Save now" button references them when triggering a manual cloud save.
        var chkPlainTabsOut = new CheckBox
        {
            Content = "Save each tab as a text file",
            IsChecked = _cloudSyncTabsPlainTextEnabled,
            Margin = new Thickness(0, 2, 0, 4)
        };
        var chkPlainTabsAlsoCloudSave = new CheckBox
        {
            Content = "Also save the text files at every cloud save",
            IsChecked = _cloudSyncTabsPlainTextAlsoDuringCloudSave,
            Margin = new Thickness(0, 0, 0, 4)
        };
        var txtPlainTabsTo = new TextBox
        {
            Text = _cloudSyncTabsPlainTextFolder,
            Margin = new Thickness(0, 0, 8, 0),
            IsEnabled = _cloudSyncTabsPlainTextEnabled
        };
        var btnBrowsePlainTabsTo = new Button
        {
            Content = "Browse...",
            Padding = new Thickness(10, 2, 10, 2),
            IsEnabled = _cloudSyncTabsPlainTextEnabled
        };
        var txtPlainTabsFrom = new TextBox
        {
            Text = _cloudSyncTabsPlainTextInFolder,
            Margin = new Thickness(0, 0, 8, 0)
        };
        var btnBrowsePlainTabsFrom = new Button
        {
            Content = "Browse...",
            Padding = new Thickness(10, 2, 10, 2)
        };

        backupPanel.Children.Add(new TextBlock { Text = "Cloud save interval:" });
        var cloudIntervalRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
        var cmbCloudHours = new ComboBox { Width = 80, Margin = new Thickness(0, 0, 8, 0) };
        for (int h = 0; h <= 50; h++) cmbCloudHours.Items.Add(h);
        cmbCloudHours.SelectedItem = _cloudSaveIntervalHours;
        if (cmbCloudHours.SelectedItem == null) cmbCloudHours.SelectedItem = 0;
        var cmbCloudMinutes = new ComboBox { Width = 80, Margin = new Thickness(8, 0, 8, 0) };
        foreach (var m in CloudMinuteOptions) cmbCloudMinutes.Items.Add(m);
        cmbCloudMinutes.SelectedItem = _cloudSaveIntervalMinutes;
        if (cmbCloudMinutes.SelectedItem == null) cmbCloudMinutes.SelectedItem = 0;
        cloudIntervalRow.Children.Add(cmbCloudHours);
        cloudIntervalRow.Children.Add(new TextBlock { Text = "hours", VerticalAlignment = VerticalAlignment.Center });
        cloudIntervalRow.Children.Add(cmbCloudMinutes);
        cloudIntervalRow.Children.Add(new TextBlock { Text = "minutes", VerticalAlignment = VerticalAlignment.Center });
        backupPanel.Children.Add(cloudIntervalRow);
        var txtLastCloudCopy = new TextBlock
        {
            Text = $"Last cloud copy: {FormatCloudCopyTimestamp(_lastCloudSaveUtc)}",
            Foreground = ThemeBrushes.DimGray,
            Margin = new Thickness(0, 0, 0, 6)
        };
        backupPanel.Children.Add(txtLastCloudCopy);

        var btnCloudSaveNow = new Button
        {
            Content = "Save now",
            Padding = new Thickness(10, 2, 10, 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10)
        };
        btnCloudSaveNow.Click += (_, _) =>
        {
            var cloudBackupPath = (txtCloudBackup.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cloudBackupPath))
            {
                MessageBox.Show("Set a cloud storage folder first.", "Cloud save",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var alsoPlainOnCloudSave = chkPlainTabsAlsoCloudSave.IsChecked == true;
            var plainOutEnabled = chkPlainTabsOut.IsChecked == true;
            var plainFolder = (txtPlainTabsTo.Text ?? string.Empty).Trim();
            if (alsoPlainOnCloudSave && (!plainOutEnabled || string.IsNullOrWhiteSpace(plainFolder)))
            {
                MessageBox.Show(
                    "Choose a folder for the text files under Sync first, or turn off \"Also save the text files at every cloud save\".",
                    "Cloud save",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var plainThisSave = alsoPlainOnCloudSave && plainOutEnabled && !string.IsNullOrWhiteSpace(plainFolder);
            SaveSession(
                updateStatus: true,
                forceCloudBackup: true,
                cloudBackupFolderOverride: cloudBackupPath,
                persistCloudMetadata: false,
                cloudPlainTabsEnabledOverride: plainThisSave,
                cloudPlainTabsFolderOverride: plainThisSave ? plainFolder : null,
                waitForCloudCopy: true);
            txtLastCloudCopy.Text = $"Last cloud copy: {FormatCloudCopyTimestamp(_lastCloudSaveUtc)}";
            RefreshGlobalDirtyStatus();
        };
        backupPanel.Children.Add(btnCloudSaveNow);

        var expanderAdditionalBackup = new Expander
        {
            Header = "Backup additional files",
            IsExpanded = false,
            Margin = new Thickness(0, 4, 0, 10)
        };
        var additionalBackupPanel = new StackPanel { Margin = new Thickness(8, 4, 0, 4) };
        var chkBackupAddSettings = new CheckBox { Content = "Settings file (settings.json)", IsChecked = _backupAdditionalIncludeSettingsFile, Margin = new Thickness(0, 0, 0, 4) };
        var chkBackupAddLog = new CheckBox { Content = "Log file (noted.log)", IsChecked = _backupAdditionalIncludeAppLog, Margin = new Thickness(0, 0, 0, 4) };
        var chkBackupAddHeartbeat = new CheckBox { Content = "Heartbeat (uptime-heartbeat-*.log)", IsChecked = _backupAdditionalIncludeHeartbeatLogs, Margin = new Thickness(0, 0, 0, 4) };
        var chkBackupAddTodos = new CheckBox { Content = "Todo items (todo-items.json)", IsChecked = _backupAdditionalIncludeTodoItems, Margin = new Thickness(0, 0, 0, 4) };
        var chkBackupAddStateConfig = new CheckBox { Content = "UI state (state-config.json)", IsChecked = _backupAdditionalIncludeStateConfig, Margin = new Thickness(0, 0, 0, 4) };
        var chkBackupAddSessionState = new CheckBox { Content = "Session (session-state.json)", IsChecked = _backupAdditionalIncludeSessionState, Margin = new Thickness(0, 0, 0, 4) };
        var chkBackupAddTimeReports = new CheckBox { Content = "Time Reports (plugin-time-reports.json)", IsChecked = _backupAdditionalIncludeTimeReports, Margin = new Thickness(0, 0, 0, 4) };
        var chkBackupAddProjectLineCounter = new CheckBox { Content = "Project Line Counter (plugin-project-line-counter.json)", IsChecked = _backupAdditionalIncludeProjectLineCounter, Margin = new Thickness(0, 0, 0, 4) };
        var chkBackupAddTaskPanel = new CheckBox { Content = "Task panel (plugin-task-panel.json)", IsChecked = _backupAdditionalIncludeTaskPanel, Margin = new Thickness(0, 0, 0, 4) };
        var chkBackupAddAlarms = new CheckBox { Content = "Alarms (plugin-alarms.json)", IsChecked = _backupAdditionalIncludeAlarms, Margin = new Thickness(0, 0, 0, 4) };
        var chkBackupAddStandup = new CheckBox { Content = "Standup (plugin-standup.json, standup-notes.json)", IsChecked = _backupAdditionalIncludeStandup, Margin = new Thickness(0, 0, 0, 4) };
        var chkBackupAddMessageOverlay = new CheckBox { Content = "Message overlay (plugin-msg-overlay.json)", IsChecked = _backupAdditionalIncludeMessageOverlay, Margin = new Thickness(0, 0, 0, 4) };
        var chkBackupAddMidi = new CheckBox { Content = "MIDI custom songs (midi-custom-songs.json)", IsChecked = _backupAdditionalIncludeMidiCustomSongs, Margin = new Thickness(0, 0, 0, 4) };
        var chkBackupAddImages = new CheckBox { Content = "Images (images folder)", IsChecked = _backupAdditionalIncludeImages, Margin = new Thickness(0, 0, 0, 0) };
        additionalBackupPanel.Children.Add(new TextBlock
        {
            Text = "Tabs, closed tabs, long-term notes and documentation are always included.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6)
        });
        additionalBackupPanel.Children.Add(chkBackupAddSettings);
        additionalBackupPanel.Children.Add(chkBackupAddLog);
        additionalBackupPanel.Children.Add(chkBackupAddHeartbeat);
        additionalBackupPanel.Children.Add(chkBackupAddTodos);
        additionalBackupPanel.Children.Add(chkBackupAddStateConfig);
        additionalBackupPanel.Children.Add(chkBackupAddSessionState);
        additionalBackupPanel.Children.Add(chkBackupAddTimeReports);
        additionalBackupPanel.Children.Add(chkBackupAddProjectLineCounter);
        additionalBackupPanel.Children.Add(chkBackupAddTaskPanel);
        additionalBackupPanel.Children.Add(chkBackupAddAlarms);
        additionalBackupPanel.Children.Add(chkBackupAddStandup);
        additionalBackupPanel.Children.Add(chkBackupAddMessageOverlay);
        additionalBackupPanel.Children.Add(chkBackupAddMidi);
        additionalBackupPanel.Children.Add(chkBackupAddImages);
        expanderAdditionalBackup.Content = additionalBackupPanel;
        backupPanel.Children.Add(expanderAdditionalBackup);


        // ---- Sync tab ---------------------------------------------------------------
        var syncPanel = new StackPanel { Margin = new Thickness(12) };
        syncPanel.Children.Add(new TextBlock
        {
            Text = "Save a plain text copy of each tab in a folder, for example in OneDrive or Dropbox. Noted can also read back changes made to the files.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = ThemeBrushes.DimGray,
            Margin = new Thickness(0, 0, 0, 12)
        });

        syncPanel.Children.Add(chkPlainTabsOut);
        syncPanel.Children.Add(chkPlainTabsAlsoCloudSave);
        syncPanel.Children.Add(new TextBlock { Text = "Save to folder:" });
        var plainTabsToRow = new Grid { Margin = new Thickness(0, 4, 0, 6) };
        plainTabsToRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        plainTabsToRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(txtPlainTabsTo, 0);
        Grid.SetColumn(btnBrowsePlainTabsTo, 1);
        plainTabsToRow.Children.Add(txtPlainTabsTo);
        plainTabsToRow.Children.Add(btnBrowsePlainTabsTo);
        syncPanel.Children.Add(plainTabsToRow);

        var chkInstream = new CheckBox
        {
            Content = "Read changes in text files back into Noted",
            IsChecked = _cloudSyncTabsPlainTextInstreamEnabled,
            Margin = new Thickness(0, 4, 0, 4)
        };
        syncPanel.Children.Add(chkInstream);

        syncPanel.Children.Add(new TextBlock { Text = "Read from folder:" });
        var plainTabsFromRow = new Grid { Margin = new Thickness(0, 4, 0, 6) };
        plainTabsFromRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        plainTabsFromRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(txtPlainTabsFrom, 0);
        Grid.SetColumn(btnBrowsePlainTabsFrom, 1);
        plainTabsFromRow.Children.Add(txtPlainTabsFrom);
        plainTabsFromRow.Children.Add(btnBrowsePlainTabsFrom);
        syncPanel.Children.Add(plainTabsFromRow);

        syncPanel.Children.Add(new TextBlock
        {
            Text = "Sync every:",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        });
        var plainTabsSyncIntervalRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
        var cmbPlainTabsSyncHours = new ComboBox { Width = 80, Margin = new Thickness(0, 0, 8, 0) };
        for (int h = 0; h <= 50; h++) cmbPlainTabsSyncHours.Items.Add(h);
        cmbPlainTabsSyncHours.SelectedItem = _cloudSyncTabsPlainTextSyncHours;
        if (cmbPlainTabsSyncHours.SelectedItem == null) cmbPlainTabsSyncHours.SelectedItem = 0;
        var cmbPlainTabsSyncMinutes = new ComboBox { Width = 80, Margin = new Thickness(8, 0, 8, 0) };
        void RefreshPlainTabsSyncMinuteChoices()
        {
            var h = cmbPlainTabsSyncHours.SelectedItem is int hh ? hh : 0;
            var preferred = cmbPlainTabsSyncMinutes.SelectedItem is int pm ? pm : _cloudSyncTabsPlainTextSyncMinutes;
            cmbPlainTabsSyncMinutes.Items.Clear();
            foreach (var m in PlainTextTabSyncMinuteOptionsForHours(h))
                cmbPlainTabsSyncMinutes.Items.Add(m);
            if (cmbPlainTabsSyncMinutes.Items.Cast<int>().Contains(preferred))
                cmbPlainTabsSyncMinutes.SelectedItem = preferred;
            else
                cmbPlainTabsSyncMinutes.SelectedItem = cmbPlainTabsSyncMinutes.Items.Cast<int>().First();
        }

        cmbPlainTabsSyncHours.SelectionChanged += (_, _) => RefreshPlainTabsSyncMinuteChoices();
        RefreshPlainTabsSyncMinuteChoices();
        plainTabsSyncIntervalRow.Children.Add(cmbPlainTabsSyncHours);
        plainTabsSyncIntervalRow.Children.Add(new TextBlock { Text = "hours", VerticalAlignment = VerticalAlignment.Center });
        plainTabsSyncIntervalRow.Children.Add(cmbPlainTabsSyncMinutes);
        plainTabsSyncIntervalRow.Children.Add(new TextBlock { Text = "minutes", VerticalAlignment = VerticalAlignment.Center });
        syncPanel.Children.Add(plainTabsSyncIntervalRow);

        var txtLastPlainTabsFolderSync = new TextBlock
        {
            Text = $"Last sync: {FormatCloudCopyTimestamp(_lastPlainTabsFolderSyncDisplayUtc)}",
            Foreground = ThemeBrushes.DimGray,
            Margin = new Thickness(0, 0, 0, 6)
        };
        _settingsPlainTabsFolderSyncLabel = txtLastPlainTabsFolderSync;
        syncPanel.Children.Add(txtLastPlainTabsFolderSync);

        var btnPlainTabsSyncNow = new Button
        {
            Content = "Sync now",
            Padding = new Thickness(10, 2, 10, 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10)
        };
        syncPanel.Children.Add(btnPlainTabsSyncNow);

        void RefreshPlainTextTabSyncEditorsEnabled()
        {
            var outOn = chkPlainTabsOut.IsChecked == true;
            chkPlainTabsAlsoCloudSave.IsEnabled = outOn;
            if (!outOn)
                chkPlainTabsAlsoCloudSave.IsChecked = false;

            txtPlainTabsTo.IsEnabled = outOn;
            btnBrowsePlainTabsTo.IsEnabled = outOn;

            var toFolderSet = !string.IsNullOrWhiteSpace(txtPlainTabsTo.Text);
            var fromFolderSet = !string.IsNullOrWhiteSpace(txtPlainTabsFrom.Text);
            txtPlainTabsFrom.IsEnabled = chkInstream.IsChecked == true;
            btnBrowsePlainTabsFrom.IsEnabled = chkInstream.IsChecked == true;

            var instreamOn = chkInstream.IsChecked == true && fromFolderSet;
            var pushOn = outOn && toFolderSet;
            var syncPassConfigured = instreamOn || pushOn;
            cmbPlainTabsSyncHours.IsEnabled = syncPassConfigured;
            cmbPlainTabsSyncMinutes.IsEnabled = syncPassConfigured;
            btnPlainTabsSyncNow.IsEnabled = syncPassConfigured;
        }

        chkPlainTabsOut.Checked += (_, _) => RefreshPlainTextTabSyncEditorsEnabled();
        chkPlainTabsOut.Unchecked += (_, _) => RefreshPlainTextTabSyncEditorsEnabled();
        chkInstream.Checked += (_, _) => RefreshPlainTextTabSyncEditorsEnabled();
        chkInstream.Unchecked += (_, _) => RefreshPlainTextTabSyncEditorsEnabled();
        txtPlainTabsTo.TextChanged += (_, _) => RefreshPlainTextTabSyncEditorsEnabled();
        txtPlainTabsFrom.TextChanged += (_, _) => RefreshPlainTextTabSyncEditorsEnabled();
        RefreshPlainTextTabSyncEditorsEnabled();

        btnPlainTabsSyncNow.Click += (_, _) =>
        {
            var toFolder = (txtPlainTabsTo.Text ?? string.Empty).Trim();
            var fromFolder = (txtPlainTabsFrom.Text ?? string.Empty).Trim();
            var pushOn = chkPlainTabsOut.IsChecked == true && !string.IsNullOrWhiteSpace(toFolder);
            var pullOn = chkInstream.IsChecked == true && !string.IsNullOrWhiteSpace(fromFolder);
            if (!pushOn && !pullOn)
            {
                MessageBox.Show(
                    "Choose a folder to save to or read from first.",
                    "Tab Sync", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var prevOutEnabled = _cloudSyncTabsPlainTextEnabled;
            var prevToFolder = _cloudSyncTabsPlainTextFolder;
            var prevInEnabled = _cloudSyncTabsPlainTextInstreamEnabled;
            var prevFromFolder = _cloudSyncTabsPlainTextInFolder;
            var prevLastPass = _lastPlainTabsFolderSyncPassUtc;
            try
            {
                _cloudSyncTabsPlainTextEnabled = chkPlainTabsOut.IsChecked == true;
                _cloudSyncTabsPlainTextFolder = toFolder;
                _cloudSyncTabsPlainTextInstreamEnabled = chkInstream.IsChecked == true;
                _cloudSyncTabsPlainTextInFolder = fromFolder;
                RunPlainTextTabFolderSyncPass(advanceSchedulerThrottle: false);
                txtLastPlainTabsFolderSync.Text =
                    $"Last sync: {FormatCloudCopyTimestamp(_lastPlainTabsFolderSyncDisplayUtc)}";
            }
            finally
            {
                _cloudSyncTabsPlainTextEnabled = prevOutEnabled;
                _cloudSyncTabsPlainTextFolder = prevToFolder;
                _cloudSyncTabsPlainTextInstreamEnabled = prevInEnabled;
                _cloudSyncTabsPlainTextInFolder = prevFromFolder;
                _lastPlainTabsFolderSyncPassUtc = prevLastPass;
            }
        };


        var heartbeatPanel = new StackPanel { Margin = new Thickness(12) };
        heartbeatPanel.Children.Add(new TextBlock
        {
            Text = "The heartbeat log shows when the computer was on. It is saved in the backup folder, one file per month. Noted can write it, and so can the separate Heartbeat app.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = ThemeBrushes.DimGray,
            Margin = new Thickness(0, 0, 0, 12)
        });
        var chkWriteUptimeHeartbeatInNoted = new CheckBox
        {
            Content = "Write the heartbeat log from Noted",
            IsChecked = _writeUptimeHeartbeatInNoted,
            Margin = new Thickness(0, 0, 0, 10)
        };
        var chkUseStandaloneHeartbeatApp = new CheckBox
        {
            Content = "I use the separate Heartbeat app",
            IsChecked = _useStandaloneHeartbeatApp,
            Margin = new Thickness(0, 0, 0, 12)
        };
        heartbeatPanel.Children.Add(chkWriteUptimeHeartbeatInNoted);
        heartbeatPanel.Children.Add(chkUseStandaloneHeartbeatApp);
        heartbeatPanel.Children.Add(new TextBlock { Text = "Write every:" });
        var cmbUptimeHeartbeatMinutes = new ComboBox { Margin = new Thickness(0, 4, 0, 8) };
        foreach (var m in UptimeHeartbeatIntervalMinutes)
        {
            cmbUptimeHeartbeatMinutes.Items.Add(new ComboBoxItem
            {
                Content = m == 1 ? "1 minute" : $"{m} minutes",
                Tag = m
            });
        }

        var intervalMinute = SnapUptimeHeartbeatToIntervalMinute(_uptimeHeartbeatSeconds);
        foreach (ComboBoxItem item in cmbUptimeHeartbeatMinutes.Items)
        {
            if (item.Tag is int tag && tag == intervalMinute)
            {
                cmbUptimeHeartbeatMinutes.SelectedItem = item;
                break;
            }
        }

        heartbeatPanel.Children.Add(cmbUptimeHeartbeatMinutes);

        var fontPanel = new StackPanel { Margin = new Thickness(12) };
        fontPanel.Children.Add(new TextBlock { Text = "Font family:" });
        var cmbFont = new ComboBox { IsEditable = true, Margin = new Thickness(0, 4, 0, 10) };
        string[] popularFonts =
        {
            "Consolas", "Courier New", "Source Code Pro", "Cascadia Code", "Cascadia Mono", "Fira Code",
            "JetBrains Mono", "Lucida Console", "Menlo", "Monaco", "Roboto Mono", "Ubuntu Mono"
        };
        foreach (var f in popularFonts)
            cmbFont.Items.Add(f);
        cmbFont.Text = _fontFamily;
        fontPanel.Children.Add(cmbFont);

        fontPanel.Children.Add(new TextBlock { Text = "Font size:" });
        var txtFontSize = new TextBox { Text = _fontSize.ToString(), Margin = new Thickness(0, 4, 0, 10) };
        fontPanel.Children.Add(txtFontSize);

        fontPanel.Children.Add(new TextBlock { Text = "Font weight:" });
        var cmbFontWeight = new ComboBox { Margin = new Thickness(0, 4, 0, 0) };
        var weights = new (string Name, int Value)[]
        {
            ("Thin (100)", 100),
            ("ExtraLight (200)", 200),
            ("Light (300)", 300),
            ("Normal (400)", 400),
            ("Medium (500)", 500),
            ("SemiBold (600)", 600),
            ("Bold (700)", 700),
            ("ExtraBold (800)", 800),
            ("Black (900)", 900)
        };
        int selectedIdx = 3;
        for (int i = 0; i < weights.Length; i++)
        {
            cmbFontWeight.Items.Add(weights[i].Name);
            if (weights[i].Value == _fontWeight) selectedIdx = i;
        }
        cmbFontWeight.SelectedIndex = selectedIdx;
        fontPanel.Children.Add(cmbFontWeight);

        var colorsPanel = new Grid { Margin = new Thickness(12) };
        colorsPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        colorsPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        colorsPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        colorsPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        colorsPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        colorsPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        colorsPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        colorsPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        string[] colorOptions =
        [
            "Orange",
            "Goldenrod",
            "Tomato",
            "SkyBlue",
            "LightSkyBlue",
            "Khaki",
            "LightGreen",
            "LightCoral",
            "IndianRed",
            "PaleVioletRed",
            "#FFE1F0FF",
            "#FFFFF4B3",
            "#FFFFEA80",
            "#FFFFCDD2",
            "#FFFFB3BA"
        ];

        // Chosen themes are shown at once and undone when the dialog is cancelled.
        var themeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 12, 12, 0) };
        themeRow.Children.Add(new TextBlock { Text = "Theme:", Width = 220, VerticalAlignment = VerticalAlignment.Center });
        var cmbTheme = new ComboBox { Width = 160 };
        cmbTheme.Items.Add(AppTheme.Light);
        cmbTheme.Items.Add(AppTheme.Dark);
        cmbTheme.SelectedItem = _theme;
        themeRow.Children.Add(cmbTheme);
        Action refreshColorPreviews = () => { };
        cmbTheme.SelectionChanged += (_, _) =>
        {
            AppTheme.Apply(cmbTheme.SelectedItem as string);
            refreshColorPreviews();
        };

        (ComboBox combo, Border preview) CreateColorPicker(Color initial)
        {
            var combo = new ComboBox { IsEditable = true, Margin = new Thickness(0, 0, 8, 8) };
            foreach (var option in colorOptions)
                combo.Items.Add(option);
            combo.Text = ColorToHex(initial);

            var preview = new Border
            {
                Width = 54,
                Height = 22,
                BorderBrush = ThemeBrushes.Gray,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 8)
            };

            void RefreshPreview()
            {
                if (TryParseColor(combo.Text, out var color))
                    preview.Background = new SolidColorBrush(AppTheme.AdaptBackground(color));
            }

            combo.LostFocus += (_, _) => RefreshPreview();
            combo.SelectionChanged += (_, _) => RefreshPreview();
            refreshColorPreviews += RefreshPreview;
            RefreshPreview();
            return (combo, preview);
        }

        var (cmbSelectedLineColor, selectedLinePreview) = CreateColorPicker(_selectedLineColor);
        var (cmbHighlightedLineColor, highlightedLinePreview) = CreateColorPicker(_highlightedLineColor);
        var (cmbSelectedHighlightedLineColor, selectedHighlightedLinePreview) = CreateColorPicker(_selectedHighlightedLineColor);
        var (cmbCriticalHighlightedLineColor, criticalHighlightedLinePreview) = CreateColorPicker(_criticalHighlightedLineColor);
        var (cmbSelectedCriticalHighlightedLineColor, selectedCriticalHighlightedLinePreview) = CreateColorPicker(_selectedCriticalHighlightedLineColor);

        var lblSelectedLineColor = new TextBlock { Text = "Selected line color:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 8) };
        Grid.SetRow(lblSelectedLineColor, 0);
        colorsPanel.Children.Add(lblSelectedLineColor);
        Grid.SetRow(cmbSelectedLineColor, 0);
        Grid.SetColumn(cmbSelectedLineColor, 1);
        colorsPanel.Children.Add(cmbSelectedLineColor);
        Grid.SetRow(selectedLinePreview, 0);
        Grid.SetColumn(selectedLinePreview, 2);
        colorsPanel.Children.Add(selectedLinePreview);

        var lblHighlightedLineColor = new TextBlock { Text = "Highlighted line color:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 8) };
        Grid.SetRow(lblHighlightedLineColor, 1);
        colorsPanel.Children.Add(lblHighlightedLineColor);
        Grid.SetRow(cmbHighlightedLineColor, 1);
        Grid.SetColumn(cmbHighlightedLineColor, 1);
        colorsPanel.Children.Add(cmbHighlightedLineColor);
        Grid.SetRow(highlightedLinePreview, 1);
        Grid.SetColumn(highlightedLinePreview, 2);
        colorsPanel.Children.Add(highlightedLinePreview);

        var lblSelectedHighlightedLineColor = new TextBlock { Text = "Selected highlighted line color:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 8) };
        Grid.SetRow(lblSelectedHighlightedLineColor, 2);
        colorsPanel.Children.Add(lblSelectedHighlightedLineColor);
        Grid.SetRow(cmbSelectedHighlightedLineColor, 2);
        Grid.SetColumn(cmbSelectedHighlightedLineColor, 1);
        colorsPanel.Children.Add(cmbSelectedHighlightedLineColor);
        Grid.SetRow(selectedHighlightedLinePreview, 2);
        Grid.SetColumn(selectedHighlightedLinePreview, 2);
        colorsPanel.Children.Add(selectedHighlightedLinePreview);

        var lblCriticalHighlightedLineColor = new TextBlock { Text = "Critical highlighted line color:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 8) };
        Grid.SetRow(lblCriticalHighlightedLineColor, 3);
        colorsPanel.Children.Add(lblCriticalHighlightedLineColor);
        Grid.SetRow(cmbCriticalHighlightedLineColor, 3);
        Grid.SetColumn(cmbCriticalHighlightedLineColor, 1);
        colorsPanel.Children.Add(cmbCriticalHighlightedLineColor);
        Grid.SetRow(criticalHighlightedLinePreview, 3);
        Grid.SetColumn(criticalHighlightedLinePreview, 2);
        colorsPanel.Children.Add(criticalHighlightedLinePreview);

        var lblSelectedCriticalHighlightedLineColor = new TextBlock { Text = "Selected critical highlighted line color:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 8) };
        Grid.SetRow(lblSelectedCriticalHighlightedLineColor, 4);
        colorsPanel.Children.Add(lblSelectedCriticalHighlightedLineColor);
        Grid.SetRow(cmbSelectedCriticalHighlightedLineColor, 4);
        Grid.SetColumn(cmbSelectedCriticalHighlightedLineColor, 1);
        colorsPanel.Children.Add(cmbSelectedCriticalHighlightedLineColor);
        Grid.SetRow(selectedCriticalHighlightedLinePreview, 4);
        Grid.SetColumn(selectedCriticalHighlightedLinePreview, 2);
        colorsPanel.Children.Add(selectedCriticalHighlightedLinePreview);

        var colorsContent = new StackPanel();
        colorsContent.Children.Add(themeRow);
        colorsContent.Children.Add(colorsPanel);
        colorsContent.Children.Add(new TextBlock
        {
            Text = "The dark theme shows light line colors in a darker shade, so the text stays readable.",
            Foreground = ThemeBrushes.DimGray,
            Margin = new Thickness(12, 0, 12, 12),
            TextWrapping = TextWrapping.Wrap
        });

        var shortkeysPanel = new StackPanel { Margin = new Thickness(12) };
        shortkeysPanel.Children.Add(new TextBlock
        {
            Text = "Write shortcuts like Ctrl+N, Ctrl+Shift+N or F2.",
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 10)
        });
        shortkeysPanel.Children.Add(new TextBlock { Text = "New tab:" });
        var txtShortcutNewPrimary = new TextBox { Text = _shortcutNewPrimary, Margin = new Thickness(0, 4, 0, 8) };
        shortkeysPanel.Children.Add(txtShortcutNewPrimary);

        shortkeysPanel.Children.Add(new TextBlock { Text = "New tab, second shortcut (can be empty):" });
        var txtShortcutNewSecondary = new TextBox { Text = _shortcutNewSecondary, Margin = new Thickness(0, 4, 0, 8) };
        shortkeysPanel.Children.Add(txtShortcutNewSecondary);

        shortkeysPanel.Children.Add(new TextBlock { Text = "Close tab:" });
        var txtShortcutClose = new TextBox { Text = _shortcutCloseTab, Margin = new Thickness(0, 4, 0, 8) };
        shortkeysPanel.Children.Add(txtShortcutClose);

        shortkeysPanel.Children.Add(new TextBlock { Text = "Rename tab:" });
        var txtShortcutRename = new TextBox { Text = _shortcutRenameTab, Margin = new Thickness(0, 4, 0, 8) };
        shortkeysPanel.Children.Add(txtShortcutRename);

        shortkeysPanel.Children.Add(new TextBlock { Text = "Add 10 blank lines at the end:" });
        var txtShortcutAddBlankLines = new TextBox { Text = _shortcutAddBlankLines, Margin = new Thickness(0, 4, 0, 8) };
        shortkeysPanel.Children.Add(txtShortcutAddBlankLines);

        shortkeysPanel.Children.Add(new TextBlock { Text = "Trim trailing empty lines:" });
        var txtShortcutTrimTrailingEmptyLines = new TextBox { Text = _shortcutTrimTrailingEmptyLines, Margin = new Thickness(0, 4, 0, 8) };
        shortkeysPanel.Children.Add(txtShortcutTrimTrailingEmptyLines);

        shortkeysPanel.Children.Add(new TextBlock { Text = "Highlight line:" });
        var txtShortcutToggleHighlight = new TextBox { Text = _shortcutToggleHighlight, Margin = new Thickness(0, 4, 0, 8) };
        shortkeysPanel.Children.Add(txtShortcutToggleHighlight);

        shortkeysPanel.Children.Add(new TextBlock { Text = "Highlight line as critical:" });
        var txtShortcutToggleCriticalHighlight = new TextBox { Text = _shortcutToggleCriticalHighlight, Margin = new Thickness(0, 4, 0, 8) };
        shortkeysPanel.Children.Add(txtShortcutToggleCriticalHighlight);

        shortkeysPanel.Children.Add(new TextBlock { Text = "Go to line:" });
        var txtShortcutGoToLine = new TextBox { Text = _shortcutGoToLine, Margin = new Thickness(0, 4, 0, 8) };
        shortkeysPanel.Children.Add(txtShortcutGoToLine);

        shortkeysPanel.Children.Add(new TextBlock { Text = "Go to a tab, note, setting or plugin:" });
        var txtShortcutGoTo = new TextBox { Text = _shortcutGoTo, Margin = new Thickness(0, 4, 0, 8) };
        shortkeysPanel.Children.Add(txtShortcutGoTo);

        shortkeysPanel.Children.Add(new TextBlock { Text = "MIDI Player:" });
        var txtShortcutMidiPlayer = new TextBox { Text = _shortcutMidiPlayer, Margin = new Thickness(0, 4, 0, 8) };
        shortkeysPanel.Children.Add(txtShortcutMidiPlayer);

        var txtShortcutCheckSpelling = new TextBox { Text = _shortcutCheckSpelling, Margin = new Thickness(0, 4, 0, 8) };
        if (IsSpellCheckAvailable)
        {
            shortkeysPanel.Children.Add(new TextBlock { Text = "Check spelling:" });
            shortkeysPanel.Children.Add(txtShortcutCheckSpelling);
        }

        shortkeysPanel.Children.Add(new TextBlock
        {
            Text = "These can't be changed:",
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 6, 0, 6)
        });
        foreach (var (keys, action) in FixedShortcuts)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            row.Children.Add(new TextBlock { Text = keys, Width = 130 });
            row.Children.Add(new TextBlock { Text = action, Foreground = ThemeBrushes.DimGray });
            shortkeysPanel.Children.Add(row);
        }

        var viewPanel = new StackPanel { Margin = new Thickness(12) };
        var chkStyledBullets = new CheckBox
        {
            Content = "Show bullet symbols instead of - and *",
            IsChecked = _fancyBulletsEnabled,
            Margin = new Thickness(0, 0, 0, 10)
        };
        var chkWrapLongLinesVisually = new CheckBox
        {
            Content = "Wrap long lines",
            IsChecked = _wrapLongLinesVisually,
            Margin = new Thickness(0, 0, 0, 6)
        };
        var visualWrapColumnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(24, 0, 0, 10),
            VerticalAlignment = VerticalAlignment.Center
        };
        visualWrapColumnRow.Children.Add(new TextBlock
        {
            Text = "Line length (characters):",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        });
        var txtVisualWrapColumn = new TextBox
        {
            Text = _visualLineWrapColumn.ToString(),
            Width = 80,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        visualWrapColumnRow.Children.Add(txtVisualWrapColumn);
        var chkShowHorizontalRuler = new CheckBox
        {
            Content = "Show horizontal dividers (lines with ---)",
            IsChecked = _showHorizontalRuler,
            Margin = new Thickness(0, 0, 0, 10)
        };
        var chkShowInlineImages = new CheckBox
        {
            Content = "Show inline images",
            IsChecked = _showInlineImages,
            Margin = new Thickness(0, 0, 0, 10)
        };
        var chkShowLineAssignments = new CheckBox
        {
            Content = "Show line assignments (Tools > Users)",
            IsChecked = _showLineAssignments,
            Margin = new Thickness(0, 0, 0, 10)
        };
        var chkShowSmileys = new CheckBox
        {
            Content = "Show smileys",
            IsChecked = _showSmileys,
            Margin = new Thickness(0, 0, 0, 10)
        };
        var chkRenderStyledTags = new CheckBox
        {
            Content = "Show styled tags (Tools > Tags)",
            IsChecked = _renderStyledTags,
            Margin = new Thickness(0, 0, 0, 10)
        };
        var chkRenderSpreadsheet = new CheckBox
        {
            Content = "Show spreadsheets",
            IsChecked = _renderSpreadsheet,
            Margin = new Thickness(0, 0, 0, 10)
        };
        void AddViewHeader(string text) => viewPanel.Children.Add(new TextBlock
        {
            Text = text,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 8, 0, 8)
        });
        viewPanel.Children.Add(chkWrapLongLinesVisually);
        viewPanel.Children.Add(visualWrapColumnRow);
        viewPanel.Children.Add(chkShowSmileys);
        viewPanel.Children.Add(chkRenderStyledTags);
        viewPanel.Children.Add(chkShowLineAssignments);
        viewPanel.Children.Add(chkShowHorizontalRuler);
        viewPanel.Children.Add(chkShowInlineImages);
        viewPanel.Children.Add(chkRenderSpreadsheet);
        AddViewHeader("Bullets");
        viewPanel.Children.Add(chkStyledBullets);
        viewPanel.Children.Add(new TextBlock { Text = "Bullet symbol:", Margin = new Thickness(0, 0, 0, 4) });
        var cmbBulletStyle = new ComboBox
        {
            Width = 220,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 8)
        };
        foreach (var option in FancyBulletStyleOptions)
        {
            cmbBulletStyle.Items.Add(new ComboBoxItem
            {
                Content = option.Label,
                Tag = option.Style
            });
        }
        for (int i = 0; i < cmbBulletStyle.Items.Count; i++)
        {
            if (cmbBulletStyle.Items[i] is ComboBoxItem item
                && item.Tag is FancyBulletStyle style
                && style == _fancyBulletStyle)
            {
                cmbBulletStyle.SelectedIndex = i;
                break;
            }
        }
        if (cmbBulletStyle.SelectedIndex < 0)
            cmbBulletStyle.SelectedIndex = 0;
        cmbBulletStyle.IsEnabled = chkStyledBullets.IsChecked == true;
        viewPanel.Children.Add(cmbBulletStyle);
        var bulletPreviewBorder = new Border
        {
            BorderBrush = ThemeBrushes.Gainsboro,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 0, 6),
            Background = ThemeBrushes.WhiteSmoke
        };
        var bulletPreviewStack = new StackPanel();
        bulletPreviewBorder.Child = bulletPreviewStack;
        viewPanel.Children.Add(bulletPreviewBorder);
        viewPanel.Children.Add(new TextBlock
        {
            Text = "Save bullets as:",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 4)
        });
        var cmbSaveBulletsAs = new ComboBox
        {
            Width = 120,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 0)
        };
        cmbSaveBulletsAs.Items.Add(new ComboBoxItem { Content = "-", Tag = '-' });
        cmbSaveBulletsAs.Items.Add(new ComboBoxItem { Content = "*", Tag = '*' });
        cmbSaveBulletsAs.SelectedItem = _saveBulletsAsMarker == '*'
            ? cmbSaveBulletsAs.Items[1]
            : cmbSaveBulletsAs.Items[0];
        viewPanel.Children.Add(cmbSaveBulletsAs);

        var chkBulletHoverTooltips = new CheckBox
        {
            Content = "Point at a bullet to see when it was written",
            IsChecked = _showBulletHoverTooltips,
            Margin = new Thickness(0, 12, 0, 10)
        };
        viewPanel.Children.Add(chkBulletHoverTooltips);

        static FrameworkElement BuildBulletMarker(FancyBulletStyle style)
        {
            const double markerSize = 8;
            var brush = ThemeBrushes.For(SystemColors.ControlTextColor);
            var strokeBrush = brush;

            return style switch
            {
                FancyBulletStyle.HollowCircle => new Shapes.Ellipse
                {
                    Width = markerSize,
                    Height = markerSize,
                    Stroke = strokeBrush,
                    StrokeThickness = 1.25
                },
                FancyBulletStyle.Square => new Shapes.Rectangle
                {
                    Width = markerSize,
                    Height = markerSize,
                    Fill = brush
                },
                FancyBulletStyle.Diamond => new Shapes.Polygon
                {
                    Fill = brush,
                    Points = new PointCollection
                    {
                        new(markerSize / 2, 0),
                        new(markerSize, markerSize / 2),
                        new(markerSize / 2, markerSize),
                        new(0, markerSize / 2)
                    },
                    Width = markerSize,
                    Height = markerSize,
                    Stretch = Stretch.Fill
                },
                FancyBulletStyle.Dash => new Shapes.Line
                {
                    X1 = 0,
                    Y1 = markerSize / 2,
                    X2 = markerSize + 4,
                    Y2 = markerSize / 2,
                    Stroke = strokeBrush,
                    StrokeThickness = 1.5,
                    Width = markerSize + 4,
                    Height = markerSize
                },
                _ => new Shapes.Ellipse
                {
                    Width = markerSize,
                    Height = markerSize,
                    Fill = brush
                }
            };
        }

        void RefreshBulletPreview()
        {
            bulletPreviewStack.Children.Clear();

            var selectedStyle = FancyBulletStyle.Dot;
            if (cmbBulletStyle.SelectedItem is ComboBoxItem selectedStyleItem
                && selectedStyleItem.Tag is FancyBulletStyle style)
            {
                selectedStyle = style;
            }

            string[] sampleLines =
            [
                "First task item",
                "Secondary point",
                "Something to remember"
            ];

            foreach (var line in sampleLines)
            {
                var row = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(0, 2, 0, 2),
                    VerticalAlignment = VerticalAlignment.Center
                };
                row.Children.Add(new Border
                {
                    Width = 16,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = BuildBulletMarker(selectedStyle)
                });
                row.Children.Add(new TextBlock
                {
                    Text = line,
                    VerticalAlignment = VerticalAlignment.Center
                });
                bulletPreviewStack.Children.Add(row);
            }
        }

        void ApplyLiveViewPreviewFromSettingsControls()
        {
            cmbBulletStyle.IsEnabled = chkStyledBullets.IsChecked == true;
            txtVisualWrapColumn.IsEnabled = chkWrapLongLinesVisually.IsChecked == true;

            _fancyBulletsEnabled = chkStyledBullets.IsChecked == true;
            _wrapLongLinesVisually = chkWrapLongLinesVisually.IsChecked == true;
            if (int.TryParse(txtVisualWrapColumn.Text, out var visualWrapColumn))
                _visualLineWrapColumn = NormalizeVisualLineWrapColumn(visualWrapColumn);
            _showHorizontalRuler = chkShowHorizontalRuler.IsChecked == true;
            _showLineAssignments = chkShowLineAssignments.IsChecked == true;
            _showInlineImages = chkShowInlineImages.IsChecked == true;
            _showSmileys = chkShowSmileys.IsChecked == true;
            _renderStyledTags = chkRenderStyledTags.IsChecked == true;
            _renderSpreadsheet = chkRenderSpreadsheet.IsChecked == true;
            if (cmbBulletStyle.SelectedItem is ComboBoxItem selectedStyleItem
                && selectedStyleItem.Tag is FancyBulletStyle selectedStyle)
            {
                _fancyBulletStyle = selectedStyle;
            }

            ApplyViewRenderingSettings();
            RefreshBulletPreview();
        }

        txtVisualWrapColumn.IsEnabled = chkWrapLongLinesVisually.IsChecked == true;
        foreach (var box in new[]
        {
            chkStyledBullets, chkWrapLongLinesVisually, chkShowHorizontalRuler, chkShowLineAssignments,
            chkShowInlineImages, chkShowSmileys, chkRenderStyledTags, chkRenderSpreadsheet
        })
        {
            box.Checked += (_, _) => ApplyLiveViewPreviewFromSettingsControls();
            box.Unchecked += (_, _) => ApplyLiveViewPreviewFromSettingsControls();
        }
        txtVisualWrapColumn.TextChanged += (_, _) => ApplyLiveViewPreviewFromSettingsControls();
        cmbBulletStyle.SelectionChanged += (_, _) => ApplyLiveViewPreviewFromSettingsControls();
        RefreshBulletPreview();


        AddViewHeader("Fredagsparty");
        var chkFridayFeeling = new CheckBox
        {
            Content = "Show the Fredagsparty background on Fridays",
            IsChecked = _isFridayFeelingEnabled,
            Margin = new Thickness(0, 0, 0, 10)
        };
        var btnFredagspartyUntilAppCloses = new Button
        {
            Padding = new Thickness(10, 2, 10, 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10),
            ToolTip = "Right-click to turn it off until Noted restarts."
        };
        var miFredagspartyUntilRestart = new MenuItem { Header = "Turn off Fredagsparty until restart" };
        btnFredagspartyUntilAppCloses.ContextMenu = new ContextMenu { Items = { miFredagspartyUntilRestart } };
        void RefreshFredagspartyUntilCloseButtonLabel()
        {
            miFredagspartyUntilRestart.IsEnabled = !_isFredagspartyTemporarilyDisabled;
            if (_isFredagspartyTemporarilyDisabled)
            {
                btnFredagspartyUntilAppCloses.Content = "Fredagsparty off until Noted restarts";
                btnFredagspartyUntilAppCloses.IsEnabled = false;
                return;
            }

            btnFredagspartyUntilAppCloses.IsEnabled = true;
            var on = FredagspartyWouldBeActive(chkFridayFeeling.IsChecked == true);
            btnFredagspartyUntilAppCloses.Content = on
                ? "Turn off Fredagsparty until Noted closes"
                : "Turn on Fredagsparty until Noted closes";
        }
        chkFridayFeeling.Checked += (_, _) => RefreshFredagspartyUntilCloseButtonLabel();
        chkFridayFeeling.Unchecked += (_, _) => RefreshFredagspartyUntilCloseButtonLabel();
        RefreshFredagspartyUntilCloseButtonLabel();
        btnFredagspartyUntilAppCloses.Click += (_, _) =>
        {
            if (FredagspartyWouldBeActive(chkFridayFeeling.IsChecked == true))
            {
                _isFredagspartySessionEnabled = false;
                if (chkFridayFeeling.IsChecked == true && IsFredagspartyAutomaticDay())
                    _fredagspartySuppressedUntilAppClose = true;
            }
            else
            {
                _fredagspartySuppressedUntilAppClose = false;
                _isFredagspartySessionEnabled = true;
            }

            RefreshFredagspartyUntilCloseButtonLabel();
            ApplyFridayFeelingToOpenEditors();
        };
        miFredagspartyUntilRestart.Click += (_, _) =>
        {
            _isFredagspartyTemporarilyDisabled = true;
            ApplyFridayFeelingToOpenEditors();
            RefreshFredagspartyUntilCloseButtonLabel();
        };
        viewPanel.Children.Add(chkFridayFeeling);
        viewPanel.Children.Add(btnFredagspartyUntilAppCloses);

        var tabsSettingsPanel = new StackPanel { Margin = new Thickness(12) };
        tabsSettingsPanel.Children.Add(new TextBlock
        {
            Text = "Tab Cleanup marks tabs in red when they have not been edited for this many days:",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        });
        var txtTabStaleDays = new TextBox
        {
            Text = _tabCleanupStaleDays.ToString(),
            Width = 100,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 0)
        };
        tabsSettingsPanel.Children.Add(txtTabStaleDays);
        tabsSettingsPanel.Children.Add(new TextBlock
        {
            Text = "Closed tabs to keep:",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 8)
        });
        var txtClosedTabsMaxCount = new TextBox
        {
            Text = _closedTabsMaxCount.ToString(),
            Width = 100,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 0)
        };
        tabsSettingsPanel.Children.Add(txtClosedTabsMaxCount);
        tabsSettingsPanel.Children.Add(new TextBlock
        {
            Text = "Delete closed tabs after this many days (0 = never):",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 8)
        });
        var txtClosedTabsRetentionDays = new TextBox
        {
            Text = _closedTabsRetentionDays.ToString(),
            Width = 100,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 0)
        };
        tabsSettingsPanel.Children.Add(txtClosedTabsRetentionDays);

        // --- Documentation tab ---
        var documentationPanel = new StackPanel { Margin = new Thickness(12) };
        documentationPanel.Children.Add(new TextBlock
        {
            Text = "Documentation is saved in the backup folder, with one .docp file per package. It is also saved when Noted closes.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        });
        documentationPanel.Children.Add(new TextBlock
        {
            Text = "Save changes every (minutes):",
            Margin = new Thickness(0, 0, 0, 4)
        });
        var cmbDocSaveMinutes = new ComboBox
        {
            Width = 100,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        for (int m = MinDocumentationSaveIntervalMinutes; m <= MaxDocumentationSaveIntervalMinutes; m++)
            cmbDocSaveMinutes.Items.Add(new ComboBoxItem { Content = m.ToString(), Tag = m });
        var currentDocSaveMinutes = _documentationSaveIntervalMinutes;
        foreach (ComboBoxItem item in cmbDocSaveMinutes.Items)
        {
            if (item.Tag is int tag && tag == currentDocSaveMinutes)
            {
                cmbDocSaveMinutes.SelectedItem = item;
                break;
            }
        }
        if (cmbDocSaveMinutes.SelectedItem == null && cmbDocSaveMinutes.Items.Count > 0)
            cmbDocSaveMinutes.SelectedIndex = 0;
        documentationPanel.Children.Add(cmbDocSaveMinutes);

        // --- Task Panel tab ---
        var workingTaskAreas = CloneTaskAreas(_taskAreas);
        if (workingTaskAreas.Count == 0)
            workingTaskAreas = BuildDefaultTaskAreas();

        var workingTaskPanelMinWidthPx = _taskPanelMinWidthPx;
        var workingTaskPanelMaxWidthPx = _taskPanelMaxWidthPx;
        var workingMaxTodoTaskNameLength = _maxTodoTaskNameLength;

        var taskPanelTab = new Grid { Margin = new Thickness(12) };
        taskPanelTab.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        taskPanelTab.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        taskPanelTab.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var titleRow = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var txtTaskPanelTitle = new TextBox { Text = _taskPanelTitle };
        var btnTaskPanelLayout = new Button
        {
            Width = 30,
            Height = 30,
            Padding = new Thickness(0),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Bottom,
            ToolTip = "Panel width and task name length limits",
            Cursor = System.Windows.Input.Cursors.Hand,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Content = new TextBlock
            {
                Text = "\u2699",
                FontSize = 18,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = ThemeBrushes.Rgb(0x57, 0x60, 0x6A)
            }
        };
        DockPanel.SetDock(btnTaskPanelLayout, Dock.Right);
        titleRow.Children.Add(btnTaskPanelLayout);
        var titleStack = new StackPanel();
        titleStack.Children.Add(new TextBlock { Text = "Task Panel title:", Margin = new Thickness(0, 0, 0, 4) });
        titleStack.Children.Add(txtTaskPanelTitle);
        titleRow.Children.Add(titleStack);
        btnTaskPanelLayout.Click += (_, _) =>
            TryEditTaskPanelLayoutLimits(dlg, ref workingTaskPanelMinWidthPx, ref workingTaskPanelMaxWidthPx, ref workingMaxTodoTaskNameLength);
        Grid.SetRow(titleRow, 0);
        taskPanelTab.Children.Add(titleRow);

        var bodyGrid = new Grid { Margin = new Thickness(0, 0, 0, 0) };
        Grid.SetRow(bodyGrid, 2);
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        taskPanelTab.Children.Add(bodyGrid);

        var areasPanel = new DockPanel { Margin = new Thickness(0, 0, 8, 0) };
        Grid.SetColumn(areasPanel, 0);
        bodyGrid.Children.Add(areasPanel);
        var areasHeader = new TextBlock { Text = "Areas", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(areasHeader, Dock.Top);
        areasPanel.Children.Add(areasHeader);
        var areasButtonRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(areasButtonRow, Dock.Bottom);
        var btnAddArea = new Button { Content = "Add", Width = 70, Margin = new Thickness(0, 0, 6, 0) };
        var btnRenameArea = new Button { Content = "Rename", Width = 80, Margin = new Thickness(0, 0, 6, 0) };
        var btnRemoveArea = new Button { Content = "Remove", Width = 80 };
        areasButtonRow.Children.Add(btnAddArea);
        areasButtonRow.Children.Add(btnRenameArea);
        areasButtonRow.Children.Add(btnRemoveArea);
        areasPanel.Children.Add(areasButtonRow);
        var areasList = new ListBox();
        areasPanel.Children.Add(areasList);

        var groupsPanel = new DockPanel { Margin = new Thickness(8, 0, 0, 0) };
        Grid.SetColumn(groupsPanel, 1);
        bodyGrid.Children.Add(groupsPanel);
        var groupsHeader = new TextBlock { Text = "Groups", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(groupsHeader, Dock.Top);
        groupsPanel.Children.Add(groupsHeader);
        var groupsButtonRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(groupsButtonRow, Dock.Bottom);
        var btnAddGroup = new Button { Content = "Add", Width = 60, Margin = new Thickness(0, 0, 6, 0) };
        var btnRenameGroup = new Button { Content = "Rename", Width = 70, Margin = new Thickness(0, 0, 6, 0) };
        var btnRemoveGroup = new Button { Content = "Remove", Width = 70, Margin = new Thickness(0, 0, 6, 0) };
        var btnMoveGroupUp = new Button { Content = "Up", Width = 50, Margin = new Thickness(0, 0, 6, 0) };
        var btnMoveGroupDown = new Button { Content = "Down", Width = 60 };
        groupsButtonRow.Children.Add(btnAddGroup);
        groupsButtonRow.Children.Add(btnRenameGroup);
        groupsButtonRow.Children.Add(btnRemoveGroup);
        groupsButtonRow.Children.Add(btnMoveGroupUp);
        groupsButtonRow.Children.Add(btnMoveGroupDown);
        groupsPanel.Children.Add(groupsButtonRow);

        var groupRetentionRow = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        groupRetentionRow.Children.Add(new TextBlock
        {
            Text = "Hide completed tasks after (0 days and 0 hours = never):",
            Margin = new Thickness(0, 0, 0, 6),
            TextWrapping = TextWrapping.Wrap
        });
        var retentionInputRow = new StackPanel { Orientation = Orientation.Horizontal };
        var txtGroupRetentionDays = new TextBox { IsEnabled = false, Width = 60, VerticalContentAlignment = VerticalAlignment.Center };
        retentionInputRow.Children.Add(txtGroupRetentionDays);
        retentionInputRow.Children.Add(new TextBlock { Text = " days", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 0) });
        var cmbGroupRetentionHours = new ComboBox { IsEnabled = false, Width = 70 };
        for (int h = MinCompletedRetentionHours; h <= MaxCompletedRetentionHours; h++)
            cmbGroupRetentionHours.Items.Add(new ComboBoxItem { Content = h.ToString(), Tag = h });
        retentionInputRow.Children.Add(cmbGroupRetentionHours);
        retentionInputRow.Children.Add(new TextBlock { Text = " hours", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) });
        groupRetentionRow.Children.Add(retentionInputRow);
        groupRetentionRow.Children.Add(new TextBlock
        {
            Text = "Hidden tasks are still in Recently Completed.",
            Margin = new Thickness(0, 4, 0, 0),
            FontStyle = FontStyles.Italic,
            TextWrapping = TextWrapping.Wrap
        });
        DockPanel.SetDock(groupRetentionRow, Dock.Bottom);
        groupsPanel.Children.Add(groupRetentionRow);

        var groupUndoneMarkRow = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var chkGroupUndoneMark = new CheckBox
        {
            Content = "Mark uncompleted tasks as overdue after:",
            IsEnabled = false,
            Margin = new Thickness(0, 0, 0, 6)
        };
        groupUndoneMarkRow.Children.Add(chkGroupUndoneMark);
        var undoneInputRow = new StackPanel { Orientation = Orientation.Horizontal };
        var txtGroupUndoneMarkDays = new TextBox { IsEnabled = false, Width = 60, VerticalContentAlignment = VerticalAlignment.Center };
        undoneInputRow.Children.Add(txtGroupUndoneMarkDays);
        undoneInputRow.Children.Add(new TextBlock { Text = " days", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 0) });
        var cmbGroupUndoneMarkHours = new ComboBox { IsEnabled = false, Width = 70 };
        for (int h = MinUndoneMarkHours; h <= MaxUndoneMarkHours; h++)
            cmbGroupUndoneMarkHours.Items.Add(new ComboBoxItem { Content = h.ToString(), Tag = h });
        undoneInputRow.Children.Add(cmbGroupUndoneMarkHours);
        undoneInputRow.Children.Add(new TextBlock { Text = " hours", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) });
        groupUndoneMarkRow.Children.Add(undoneInputRow);
        DockPanel.SetDock(groupUndoneMarkRow, Dock.Bottom);
        groupsPanel.Children.Add(groupUndoneMarkRow);

        var groupShortcutRow = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        groupShortcutRow.Children.Add(new TextBlock
        {
            Text = "Shortcut key for the group (one key, such as +, W or M):",
            Margin = new Thickness(0, 0, 0, 4)
        });
        var txtGroupShortcut = new TextBox { IsEnabled = false };
        groupShortcutRow.Children.Add(txtGroupShortcut);
        DockPanel.SetDock(groupShortcutRow, Dock.Bottom);
        groupsPanel.Children.Add(groupShortcutRow);

        var groupsList = new ListBox();
        groupsPanel.Children.Add(groupsList);

        void RefreshAreasList(string? selectedAreaId = null)
        {
            areasList.Items.Clear();
            foreach (var area in workingTaskAreas)
                areasList.Items.Add(area);

            TaskAreaState? toSelect = null;
            if (!string.IsNullOrWhiteSpace(selectedAreaId))
                toSelect = workingTaskAreas.FirstOrDefault(a => string.Equals(a.Id, selectedAreaId, StringComparison.OrdinalIgnoreCase));
            toSelect ??= workingTaskAreas.FirstOrDefault();
            if (toSelect != null)
                areasList.SelectedItem = toSelect;
        }

        void RefreshGroupsList(string? selectedGroupId = null)
        {
            groupsList.Items.Clear();
            if (areasList.SelectedItem is not TaskAreaState area)
            {
                txtGroupShortcut.Text = string.Empty;
                txtGroupShortcut.IsEnabled = false;
                txtGroupRetentionDays.Text = string.Empty;
                txtGroupRetentionDays.IsEnabled = false;
                cmbGroupRetentionHours.SelectedIndex = 0;
                cmbGroupRetentionHours.IsEnabled = false;
                chkGroupUndoneMark.IsChecked = false;
                chkGroupUndoneMark.IsEnabled = false;
                txtGroupUndoneMarkDays.Text = string.Empty;
                txtGroupUndoneMarkDays.IsEnabled = false;
                cmbGroupUndoneMarkHours.SelectedIndex = 0;
                cmbGroupUndoneMarkHours.IsEnabled = false;
                return;
            }
            foreach (var group in area.Groups.OrderBy(g => g.SortOrder))
                groupsList.Items.Add(group);

            TaskGroupState? toSelect = null;
            if (!string.IsNullOrWhiteSpace(selectedGroupId))
                toSelect = area.Groups.FirstOrDefault(g => string.Equals(g.Id, selectedGroupId, StringComparison.OrdinalIgnoreCase));
            toSelect ??= area.Groups.OrderBy(g => g.SortOrder).FirstOrDefault();
            if (toSelect != null)
                groupsList.SelectedItem = toSelect;
        }

        void UpdateGroupEditors()
        {
            if (groupsList.SelectedItem is not TaskGroupState group)
            {
                txtGroupShortcut.Text = string.Empty;
                txtGroupShortcut.IsEnabled = false;
                txtGroupRetentionDays.Text = string.Empty;
                txtGroupRetentionDays.IsEnabled = false;
                cmbGroupRetentionHours.SelectedIndex = 0;
                cmbGroupRetentionHours.IsEnabled = false;
                chkGroupUndoneMark.IsChecked = false;
                chkGroupUndoneMark.IsEnabled = false;
                txtGroupUndoneMarkDays.Text = string.Empty;
                txtGroupUndoneMarkDays.IsEnabled = false;
                cmbGroupUndoneMarkHours.SelectedIndex = 0;
                cmbGroupUndoneMarkHours.IsEnabled = false;
                return;
            }

            txtGroupShortcut.IsEnabled = true;
            txtGroupShortcut.Text = group.ShortcutKey ?? string.Empty;

            txtGroupRetentionDays.IsEnabled = true;
            txtGroupRetentionDays.Text = NormalizeCompletedRetentionDays(group.CompletedRetentionDays, group.Id)
                .ToString(System.Globalization.CultureInfo.InvariantCulture);

            cmbGroupRetentionHours.IsEnabled = true;
            cmbGroupRetentionHours.SelectedIndex = NormalizeCompletedRetentionHours(group.CompletedRetentionHours);

            bool undoneEnabled = group.UndoneMarkEnabled == true;
            chkGroupUndoneMark.IsEnabled = true;
            chkGroupUndoneMark.IsChecked = undoneEnabled;
            txtGroupUndoneMarkDays.IsEnabled = undoneEnabled;
            txtGroupUndoneMarkDays.Text = NormalizeUndoneMarkDays(group.UndoneMarkDays)
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
            cmbGroupUndoneMarkHours.IsEnabled = undoneEnabled;
            cmbGroupUndoneMarkHours.SelectedIndex = NormalizeUndoneMarkHours(group.UndoneMarkHours) - MinUndoneMarkHours;
        }

        bool ApplySelectedGroupShortcut()
        {
            if (areasList.SelectedItem is not TaskAreaState area || groupsList.SelectedItem is not TaskGroupState group)
                return true;

            var normalizedShortcut = NormalizeTaskGroupShortcutKey(txtGroupShortcut.Text);
            var raw = (txtGroupShortcut.Text ?? string.Empty).Trim();
            if (raw.Length > 0 && normalizedShortcut.Length == 0)
            {
                MessageBox.Show("Shortcut must be a single key (for example: +, W, M) or blank.", "Task Panel",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                txtGroupShortcut.Text = group.ShortcutKey ?? string.Empty;
                return false;
            }

            if (normalizedShortcut.Length > 0
                && area.Groups.Any(other => !ReferenceEquals(other, group)
                    && string.Equals(other.ShortcutKey, normalizedShortcut, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show($"Shortcut '{normalizedShortcut}' is already used by another group in this area.", "Task Panel",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                txtGroupShortcut.Text = group.ShortcutKey ?? string.Empty;
                return false;
            }

            group.ShortcutKey = normalizedShortcut;
            txtGroupShortcut.Text = normalizedShortcut;
            return true;
        }

        bool ApplySelectedGroupRetentionDays()
        {
            if (groupsList.SelectedItem is not TaskGroupState group)
                return true;

            var raw = (txtGroupRetentionDays.Text ?? string.Empty).Trim();
            if (!int.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var days)
                || days < MinCompletedRetentionDays
                || days > MaxCompletedRetentionDays)
            {
                MessageBox.Show($"Days must be a whole number between {MinCompletedRetentionDays} and {MaxCompletedRetentionDays}.",
                    "Task Panel", MessageBoxButton.OK, MessageBoxImage.Warning);
                txtGroupRetentionDays.Text = NormalizeCompletedRetentionDays(group.CompletedRetentionDays, group.Id)
                    .ToString(System.Globalization.CultureInfo.InvariantCulture);
                return false;
            }

            group.CompletedRetentionDays = days;
            txtGroupRetentionDays.Text = days.ToString(System.Globalization.CultureInfo.InvariantCulture);

            var hours = cmbGroupRetentionHours.SelectedIndex >= 0 ? cmbGroupRetentionHours.SelectedIndex : 0;
            group.CompletedRetentionHours = hours;
            return true;
        }

        bool ApplySelectedGroupUndoneMark()
        {
            if (groupsList.SelectedItem is not TaskGroupState group)
                return true;

            bool enabled = chkGroupUndoneMark.IsChecked == true;
            group.UndoneMarkEnabled = enabled;
            if (!enabled)
                return true;

            var raw = (txtGroupUndoneMarkDays.Text ?? string.Empty).Trim();
            if (!int.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var days)
                || days < MinUndoneMarkDays
                || days > MaxUndoneMarkDays)
            {
                MessageBox.Show($"Days must be a whole number between {MinUndoneMarkDays} and {MaxUndoneMarkDays}.",
                    "Task Panel", MessageBoxButton.OK, MessageBoxImage.Warning);
                txtGroupUndoneMarkDays.Text = NormalizeUndoneMarkDays(group.UndoneMarkDays)
                    .ToString(System.Globalization.CultureInfo.InvariantCulture);
                return false;
            }

            group.UndoneMarkDays = days;
            txtGroupUndoneMarkDays.Text = days.ToString(System.Globalization.CultureInfo.InvariantCulture);

            var hours = cmbGroupUndoneMarkHours.SelectedItem is ComboBoxItem item && item.Tag is int tag
                ? tag
                : MinUndoneMarkHours;
            group.UndoneMarkHours = hours;
            return true;
        }

        areasList.DisplayMemberPath = nameof(TaskAreaState.Name);
        groupsList.DisplayMemberPath = nameof(TaskGroupState.Name);
        areasList.SelectionChanged += (_, _) =>
        {
            RefreshGroupsList();
            UpdateGroupEditors();
        };
        groupsList.SelectionChanged += (_, _) => UpdateGroupEditors();

        btnAddArea.Click += (_, _) =>
        {
            var name = PromptForText("Add Area", "Area name:", string.Empty);
            if (string.IsNullOrWhiteSpace(name))
                return;
            var newArea = new TaskAreaState
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name.Trim(),
                Groups = []
            };
            workingTaskAreas.Add(newArea);
            RefreshAreasList(newArea.Id);
            RefreshGroupsList();
        };
        btnRenameArea.Click += (_, _) =>
        {
            if (areasList.SelectedItem is not TaskAreaState area)
                return;
            var name = PromptForText("Rename Area", "Area name:", area.Name);
            if (string.IsNullOrWhiteSpace(name))
                return;
            area.Name = name.Trim();
            RefreshAreasList(area.Id);
        };
        btnRemoveArea.Click += (_, _) =>
        {
            if (areasList.SelectedItem is not TaskAreaState area)
                return;
            if (workingTaskAreas.Count <= 1)
            {
                MessageBox.Show("At least one area must exist.", "Task Panel", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var confirm = MessageBox.Show($"Remove area '{area.Name}'? All tasks in this area will be moved to the '{DefaultTaskAreaName}' area.",
                "Remove Area", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.OK)
                return;
            workingTaskAreas.Remove(area);
            RefreshAreasList();
            RefreshGroupsList();
        };

        btnAddGroup.Click += (_, _) =>
        {
            if (areasList.SelectedItem is not TaskAreaState area)
                return;
            var name = PromptForText("Add Group", "Group name:", string.Empty);
            if (string.IsNullOrWhiteSpace(name))
                return;
            var newGroup = new TaskGroupState
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name.Trim(),
                SortOrder = (area.Groups.Count == 0 ? 0 : area.Groups.Max(g => g.SortOrder)) + 1,
                CompletedRetentionDays = DefaultCompletedRetentionDays
            };
            area.Groups.Add(newGroup);
            RefreshGroupsList(newGroup.Id);
        };
        btnRenameGroup.Click += (_, _) =>
        {
            if (groupsList.SelectedItem is not TaskGroupState group)
                return;
            var name = PromptForText("Rename Group", "Group name:", group.Name);
            if (string.IsNullOrWhiteSpace(name))
                return;
            group.Name = name.Trim();
            RefreshGroupsList(group.Id);
        };
        btnRemoveGroup.Click += (_, _) =>
        {
            if (areasList.SelectedItem is not TaskAreaState area || groupsList.SelectedItem is not TaskGroupState group)
                return;
            if (area.Groups.Count <= 1)
            {
                MessageBox.Show("An area must contain at least one group.", "Task Panel", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var confirm = MessageBox.Show($"Remove group '{group.Name}'? Tasks in it will be moved to the first remaining group in this area.",
                "Remove Group", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.OK)
                return;
            area.Groups.Remove(group);
            int i = 1;
            foreach (var g in area.Groups.OrderBy(g => g.SortOrder))
                g.SortOrder = i++;
            RefreshGroupsList();
        };
        btnMoveGroupUp.Click += (_, _) =>
        {
            if (areasList.SelectedItem is not TaskAreaState area || groupsList.SelectedItem is not TaskGroupState group)
                return;
            var ordered = area.Groups.OrderBy(g => g.SortOrder).ToList();
            int idx = ordered.IndexOf(group);
            if (idx <= 0)
                return;
            ordered.RemoveAt(idx);
            ordered.Insert(idx - 1, group);
            for (int i = 0; i < ordered.Count; i++)
                ordered[i].SortOrder = i + 1;
            RefreshGroupsList(group.Id);
        };
        btnMoveGroupDown.Click += (_, _) =>
        {
            if (areasList.SelectedItem is not TaskAreaState area || groupsList.SelectedItem is not TaskGroupState group)
                return;
            var ordered = area.Groups.OrderBy(g => g.SortOrder).ToList();
            int idx = ordered.IndexOf(group);
            if (idx < 0 || idx >= ordered.Count - 1)
                return;
            ordered.RemoveAt(idx);
            ordered.Insert(idx + 1, group);
            for (int i = 0; i < ordered.Count; i++)
                ordered[i].SortOrder = i + 1;
            RefreshGroupsList(group.Id);
        };
        txtGroupShortcut.LostFocus += (_, _) => ApplySelectedGroupShortcut();
        txtGroupShortcut.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                e.Handled = true;
                ApplySelectedGroupShortcut();
            }
        };
        txtGroupRetentionDays.LostFocus += (_, _) => ApplySelectedGroupRetentionDays();
        txtGroupRetentionDays.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                e.Handled = true;
                ApplySelectedGroupRetentionDays();
            }
        };
        cmbGroupRetentionHours.SelectionChanged += (_, _) =>
        {
            if (groupsList.SelectedItem is TaskGroupState group && cmbGroupRetentionHours.SelectedIndex >= 0)
                group.CompletedRetentionHours = cmbGroupRetentionHours.SelectedIndex;
        };

        chkGroupUndoneMark.Checked += (_, _) =>
        {
            if (groupsList.SelectedItem is not TaskGroupState group)
                return;
            group.UndoneMarkEnabled = true;
            txtGroupUndoneMarkDays.IsEnabled = true;
            cmbGroupUndoneMarkHours.IsEnabled = true;
            txtGroupUndoneMarkDays.Text = NormalizeUndoneMarkDays(group.UndoneMarkDays)
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
            cmbGroupUndoneMarkHours.SelectedIndex = NormalizeUndoneMarkHours(group.UndoneMarkHours) - MinUndoneMarkHours;
        };
        chkGroupUndoneMark.Unchecked += (_, _) =>
        {
            if (groupsList.SelectedItem is not TaskGroupState group)
                return;
            group.UndoneMarkEnabled = false;
            txtGroupUndoneMarkDays.IsEnabled = false;
            cmbGroupUndoneMarkHours.IsEnabled = false;
        };
        txtGroupUndoneMarkDays.LostFocus += (_, _) => ApplySelectedGroupUndoneMark();
        txtGroupUndoneMarkDays.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                e.Handled = true;
                ApplySelectedGroupUndoneMark();
            }
        };
        cmbGroupUndoneMarkHours.SelectionChanged += (_, _) =>
        {
            if (groupsList.SelectedItem is not TaskGroupState group)
                return;
            if (cmbGroupUndoneMarkHours.SelectedItem is ComboBoxItem item && item.Tag is int tag)
                group.UndoneMarkHours = tag;
        };

        RefreshAreasList(_currentTaskAreaId);

        var drawingPanel = new StackPanel { Margin = new Thickness(12) };
        drawingPanel.Children.Add(new TextBlock
        {
            Text = "Sizes for new shapes. While you drag out a shape it snaps to these sizes when it is close to them. A drawing theme can have its own sizes, under Drawing themes > Custom size.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = ThemeBrushes.DimGray,
            Margin = new Thickness(0, 0, 0, 12),
        });
        var drawingGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        drawingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        drawingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        for (var i = 0; i < 11; i++)
            drawingGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        static void AddDrawingRow(Grid grid, int row, string label, TextBox box)
        {
            var lbl = new TextBlock
            {
                Text = label,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 8),
            };
            box.Margin = new Thickness(0, 0, 0, 8);
            box.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(lbl, row);
            Grid.SetColumn(lbl, 0);
            Grid.SetRow(box, row);
            Grid.SetColumn(box, 1);
            grid.Children.Add(lbl);
            grid.Children.Add(box);
        }

        var txtDrawingRectWidth = new TextBox { Text = _drawingDefaultRectangleWidth.ToString() };
        var txtDrawingRectHeight = new TextBox { Text = _drawingDefaultRectangleHeight.ToString() };
        var txtDrawingEllipseWidth = new TextBox { Text = _drawingDefaultEllipseWidth.ToString() };
        var txtDrawingEllipseHeight = new TextBox { Text = _drawingDefaultEllipseHeight.ToString() };
        var txtDrawingDiamondWidth = new TextBox { Text = _drawingDefaultDiamondWidth.ToString() };
        var txtDrawingDiamondHeight = new TextBox { Text = _drawingDefaultDiamondHeight.ToString() };
        var txtDrawingSnapThreshold = new TextBox { Text = _drawingShapeSizeSnapThresholdPx.ToString() };
        var txtDrawingArrowMargin = new TextBox { Text = _drawingArrowClearanceMarginPx.ToString() };
        var txtDrawingArrowHorizLabelAngle = new TextBox
        {
            Text = _drawingArrowHorizontalLabelAngleDeg.ToString(),
            ToolTip = "Text on arrows steeper than this is horizontal instead of following the arrow. "
                + "Only for arrows with automatic text direction. "
                + "A drawing theme can have its own angle, under Drawing themes > Arrow.",
        };
        AddDrawingRow(drawingGrid, 0, "Rectangle width (px):", txtDrawingRectWidth);
        AddDrawingRow(drawingGrid, 1, "Rectangle height (px):", txtDrawingRectHeight);
        AddDrawingRow(drawingGrid, 2, "Circle width (px):", txtDrawingEllipseWidth);
        AddDrawingRow(drawingGrid, 3, "Circle height (px):", txtDrawingEllipseHeight);
        AddDrawingRow(drawingGrid, 4, "Diamond width (px):", txtDrawingDiamondWidth);
        AddDrawingRow(drawingGrid, 5, "Diamond height (px):", txtDrawingDiamondHeight);
        AddDrawingRow(drawingGrid, 6, "Snap distance (px):", txtDrawingSnapThreshold);
        AddDrawingRow(drawingGrid, 7, "Arrow margin (px):", txtDrawingArrowMargin);
        AddDrawingRow(drawingGrid, 8, "Horizontal arrow text from (degrees):", txtDrawingArrowHorizLabelAngle);
        const string drawingPageToolTip = "Sets how much room the book frame gives in a drawing. "
            + "Text and lines still print at the same size.";
        var txtDrawingPageWidth = new TextBox { Text = _drawingPageWidthMm.ToString(), ToolTip = drawingPageToolTip };
        var txtDrawingPageHeight = new TextBox { Text = _drawingPageHeightMm.ToString(), ToolTip = drawingPageToolTip };
        AddDrawingRow(drawingGrid, 9, "Book page width (mm):", txtDrawingPageWidth);
        AddDrawingRow(drawingGrid, 10, "Book page height (mm):", txtDrawingPageHeight);
        drawingPanel.Children.Add(drawingGrid);


        var spellingPanel = new StackPanel { Margin = new Thickness(12) };
        var txtSpellingWords = new TextBox
        {
            Text = string.Join(Environment.NewLine, _spellingWords),
            AcceptsReturn = true,
            Height = 260,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        spellingPanel.Children.Add(new TextBlock
        {
            Text = IsSpellCheckAvailable
                ? $"Press {GestureDisplayText(_shortcutCheckSpelling)} or right-click > Check Spelling to check the selected text, or the whole page if nothing is selected. Nothing is checked while you type."
                : "English spellchecking isn't installed in Windows, so Noted can't check spelling.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        });
        if (IsSpellCheckAvailable)
        {
            spellingPanel.Children.Add(new TextBlock { Text = "Your words, one on each line. They are never marked as mistakes:", Margin = new Thickness(0, 0, 0, 4) });
            spellingPanel.Children.Add(txtSpellingWords);
        }

        void AddTab(string header, UIElement content) => tabControl.Items.Add(new TabItem
        {
            Header = header,
            Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        });
        AddTab("General", generalPanel);
        AddTab("View", viewPanel);
        AddTab("Fonts", fontPanel);
        AddTab("Colors", colorsContent);
        AddTab("Shortcuts", shortkeysPanel);
        AddTab("Tabs", tabsSettingsPanel);
        AddTab("Task Panel", taskPanelTab);
        AddTab("Documentation", documentationPanel);
        AddTab("Drawing", drawingPanel);
        AddTab("Spelling", spellingPanel);
        AddTab("Backup", backupPanel);
        AddTab("Sync", syncPanel);
        AddTab("Heartbeat", heartbeatPanel);

        var btnOk = new Button { Content = "OK", Width = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var btnCancel = new Button { Content = "Cancel", Width = 80, IsCancel = true };
        var buttonPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttonPanel.Children.Add(btnOk);
        buttonPanel.Children.Add(btnCancel);
        DockPanel.SetDock(buttonPanel, Dock.Bottom);

        root.Children.Add(buttonPanel);
        root.Children.Add(tabControl);
        dlg.Content = root;

        btnBrowseBackup.Click += (_, _) =>
        {
            var fbd = new VistaFolderBrowserDialog
            {
                Description = "Choose backup folder",
                UseDescriptionForTitle = true
            };
            var cur = txtBackup.Text.Trim();
            try
            {
                if (!string.IsNullOrEmpty(cur))
                {
                    var full = Path.GetFullPath(cur);
                    if (Directory.Exists(full))
                        fbd.SelectedPath = full;
                    else
                    {
                        var parent = Path.GetDirectoryName(full);
                        if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                            fbd.SelectedPath = parent;
                    }
                }
            }
            catch
            {
                /* ignore */
            }

            if (fbd.ShowDialog(dlg) == true)
                txtBackup.Text = fbd.SelectedPath;
        };

        btnBrowseCloudBackup.Click += (_, _) =>
        {
            var fbd = new VistaFolderBrowserDialog
            {
                Description = "Choose cloud storage folder",
                UseDescriptionForTitle = true
            };
            var cur = txtCloudBackup.Text.Trim();
            try
            {
                if (!string.IsNullOrEmpty(cur))
                {
                    var full = Path.GetFullPath(cur);
                    if (Directory.Exists(full))
                        fbd.SelectedPath = full;
                    else
                    {
                        var parent = Path.GetDirectoryName(full);
                        if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                            fbd.SelectedPath = parent;
                    }
                }
            }
            catch
            {
                /* ignore */
            }

            if (fbd.ShowDialog(dlg) == true)
                txtCloudBackup.Text = fbd.SelectedPath;
        };

        btnBrowsePlainTabsTo.Click += (_, _) =>
        {
            var fbd = new VistaFolderBrowserDialog
            {
                Description = "Choose folder to save the text files to",
                UseDescriptionForTitle = true
            };
            var cur = txtPlainTabsTo.Text.Trim();
            try
            {
                if (!string.IsNullOrEmpty(cur))
                {
                    var full = Path.GetFullPath(cur);
                    if (Directory.Exists(full))
                        fbd.SelectedPath = full;
                    else
                    {
                        var parent = Path.GetDirectoryName(full);
                        if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                            fbd.SelectedPath = parent;
                    }
                }
            }
            catch
            {
                /* ignore */
            }

            if (fbd.ShowDialog(dlg) == true)
                txtPlainTabsTo.Text = fbd.SelectedPath;
        };

        btnBrowsePlainTabsFrom.Click += (_, _) =>
        {
            var fbd = new VistaFolderBrowserDialog
            {
                Description = "Choose folder to read the text files from",
                UseDescriptionForTitle = true
            };
            var cur = txtPlainTabsFrom.Text.Trim();
            try
            {
                if (!string.IsNullOrEmpty(cur))
                {
                    var full = Path.GetFullPath(cur);
                    if (Directory.Exists(full))
                        fbd.SelectedPath = full;
                    else
                    {
                        var parent = Path.GetDirectoryName(full);
                        if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                            fbd.SelectedPath = parent;
                    }
                }
            }
            catch
            {
                /* ignore */
            }

            if (fbd.ShowDialog(dlg) == true)
                txtPlainTabsFrom.Text = fbd.SelectedPath;
        };

        // Shows what is wrong with one setting, on the tab where it is.
        void ShowProblem(Control field, string message)
        {
            DependencyObject? parent = field;
            while (parent != null && parent is not TabItem)
                parent = LogicalTreeHelper.GetParent(parent);
            if (parent is TabItem tab)
                tab.IsSelected = true;
            dlg.UpdateLayout();
            field.BringIntoView();
            MessageBox.Show(dlg, message, "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            field.Focus();
            if (field is TextBox box)
                box.SelectAll();
        }

        bool TryReadNumber(TextBox box, string name, int min, int max, out int value)
        {
            if (int.TryParse(box.Text, out value) && value >= min && value <= max)
                return true;
            ShowProblem(box, $"{name} must be a whole number from {min} to {max}.");
            return false;
        }

        bool TryReadColor(ComboBox box, string name, out Color color)
        {
            if (TryParseColor(box.Text, out color))
                return true;
            ShowProblem(box, $"{name} must be a color name such as Orange, or a code such as #FFE1F0FF.");
            return false;
        }

        bool TryReadFolder(TextBox box, string name, out string path)
        {
            path = string.Empty;
            if (string.IsNullOrWhiteSpace(box.Text))
            {
                ShowProblem(box, $"Choose a {name}.");
                return false;
            }
            try
            {
                path = Path.GetFullPath(box.Text.Trim());
                return true;
            }
            catch
            {
                ShowProblem(box, $"The {name} isn't a valid path.");
                return false;
            }
        }

        btnOk.Click += (_, _) =>
        {
            if (!TryReadNumber(txtAutoSave, "Auto-save interval", 5, 86400, out var secs)) return;
            if (!TryReadNumber(txtLines, "Lines in a new tab", 1, 10000, out var lines)) return;
            // The line length is greyed out when lines aren't wrapped, so a wrong value there is ignored.
            var visualWrapColumn = originalVisualLineWrapColumn;
            if (chkWrapLongLinesVisually.IsChecked == true
                && !TryReadNumber(txtVisualWrapColumn, "Line length", MinVisualLineWrapColumn, MaxVisualLineWrapColumn, out visualWrapColumn))
                return;
            if (string.IsNullOrWhiteSpace(cmbFont.Text))
            {
                ShowProblem(cmbFont, "Choose a font family.");
                return;
            }
            if (!double.TryParse(txtFontSize.Text, out var fsize) || fsize is not (>= 6 and <= 72))
            {
                ShowProblem(txtFontSize, "Font size must be a number from 6 to 72.");
                return;
            }
            if (!TryReadColor(cmbSelectedLineColor, "Selected line color", out var selectedLineColor)) return;
            if (!TryReadColor(cmbHighlightedLineColor, "Highlighted line color", out var highlightedLineColor)) return;
            if (!TryReadColor(cmbSelectedHighlightedLineColor, "Selected highlighted line color", out var selectedHighlightedLineColor)) return;
            if (!TryReadColor(cmbCriticalHighlightedLineColor, "Critical highlighted line color", out var criticalHighlightedLineColor)) return;
            if (!TryReadColor(cmbSelectedCriticalHighlightedLineColor, "Selected critical highlighted line color", out var selectedCriticalHighlightedLineColor)) return;

            (string Name, TextBox Box)[] shortcutFields =
            [
                ("New tab", txtShortcutNewPrimary),
                ("New tab, second shortcut", txtShortcutNewSecondary),
                ("Close tab", txtShortcutClose),
                ("Rename tab", txtShortcutRename),
                ("Add 10 blank lines at the end", txtShortcutAddBlankLines),
                ("Trim trailing empty lines", txtShortcutTrimTrailingEmptyLines),
                ("Highlight line", txtShortcutToggleHighlight),
                ("Highlight line as critical", txtShortcutToggleCriticalHighlight),
                ("Go to line", txtShortcutGoToLine),
                ("Go to", txtShortcutGoTo),
                ("MIDI Player", txtShortcutMidiPlayer),
                .. IsSpellCheckAvailable ? [("Check spelling", txtShortcutCheckSpelling)] : Array.Empty<(string, TextBox)>()
            ];
            var usedKeys = new Dictionary<(System.Windows.Input.Key, System.Windows.Input.ModifierKeys), string>();
            foreach (var (keys, _) in FixedShortcuts)
            {
                if (TryParseKeyGesture(keys, out var gesture))
                    usedKeys[(gesture.Key, gesture.Modifiers)] = string.Empty;
            }
            foreach (var (name, box) in shortcutFields)
            {
                var text = box.Text.Trim();
                if (text.Length == 0 && box == txtShortcutNewSecondary)
                    continue;
                if (!TryParseKeyGesture(text, out var gesture))
                {
                    ShowProblem(box, text.Length == 0
                        ? $"{name} needs a shortcut."
                        : $"{name}: {text} isn't a shortcut. Write it like Ctrl+N, Ctrl+Shift+N or F2.");
                    return;
                }
                if (!usedKeys.TryAdd((gesture.Key, gesture.Modifiers), name))
                {
                    var other = usedKeys[(gesture.Key, gesture.Modifiers)];
                    ShowProblem(box, other.Length == 0
                        ? $"{name} can't use {text}. It is one of the shortcuts that can't be changed."
                        : $"{other} and {name} both use {text}. Change one of them.");
                    return;
                }
            }

            if (!TryReadNumber(txtTabStaleDays, "Days before Tab Cleanup marks a tab", 1, 3650, out var staleDays)) return;
            if (!TryReadNumber(txtClosedTabsMaxCount, "Closed tabs to keep", MinClosedTabsMaxCount, MaxClosedTabsMaxCount, out var closedTabsMaxCount)) return;
            if (!TryReadNumber(txtClosedTabsRetentionDays, "Days before closed tabs are deleted", MinClosedTabsRetentionDays, MaxClosedTabsRetentionDays, out var closedTabsRetentionDays)) return;

            if (!ApplySelectedGroupShortcut())
                return;
            if (!ApplySelectedGroupRetentionDays())
                return;
            if (!ApplySelectedGroupUndoneMark())
                return;

            foreach (var area in workingTaskAreas)
            {
                foreach (var group in area.Groups)
                {
                    group.ShortcutKey = NormalizeTaskGroupShortcutKey(group.ShortcutKey);
                    group.CompletedRetentionDays = NormalizeCompletedRetentionDays(group.CompletedRetentionDays, group.Id);
                    group.CompletedRetentionHours = NormalizeCompletedRetentionHours(group.CompletedRetentionHours);
                    group.UndoneMarkEnabled = group.UndoneMarkEnabled == true;
                    group.UndoneMarkDays = NormalizeUndoneMarkDays(group.UndoneMarkDays);
                    group.UndoneMarkHours = NormalizeUndoneMarkHours(group.UndoneMarkHours);
                }

                var usedShortcuts = area.Groups
                    .Select(group => group.ShortcutKey ?? string.Empty)
                    .Where(shortcut => shortcut.Length > 0)
                    .ToList();
                var repeated = usedShortcuts.GroupBy(s => s, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
                if (repeated != null)
                {
                    areasList.SelectedItem = area;
                    ShowProblem(txtGroupShortcut, $"Two groups in the area {area.Name} use the shortcut key {repeated.Key}. Change one of them.");
                    return;
                }
            }

            if (!TryReadNumber(txtDrawingRectWidth, "Rectangle width", MinDrawingShapeSizePx, MaxDrawingShapeSizePx, out var drawingRectWidth)) return;
            if (!TryReadNumber(txtDrawingRectHeight, "Rectangle height", MinDrawingShapeSizePx, MaxDrawingShapeSizePx, out var drawingRectHeight)) return;
            if (!TryReadNumber(txtDrawingEllipseWidth, "Circle width", MinDrawingShapeSizePx, MaxDrawingShapeSizePx, out var drawingEllipseWidth)) return;
            if (!TryReadNumber(txtDrawingEllipseHeight, "Circle height", MinDrawingShapeSizePx, MaxDrawingShapeSizePx, out var drawingEllipseHeight)) return;
            if (!TryReadNumber(txtDrawingDiamondWidth, "Diamond width", MinDrawingShapeSizePx, MaxDrawingShapeSizePx, out var drawingDiamondWidth)) return;
            if (!TryReadNumber(txtDrawingDiamondHeight, "Diamond height", MinDrawingShapeSizePx, MaxDrawingShapeSizePx, out var drawingDiamondHeight)) return;
            if (!TryReadNumber(txtDrawingSnapThreshold, "Snap distance", 2, 80, out var drawingSnapThreshold)) return;
            if (!TryReadNumber(txtDrawingArrowMargin, "Arrow margin", MinDrawingArrowClearanceMarginPx, MaxDrawingArrowClearanceMarginPx, out var drawingArrowMargin)) return;
            if (!TryReadNumber(txtDrawingArrowHorizLabelAngle, "Horizontal arrow text", MinDrawingArrowHorizontalLabelAngleDeg, MaxDrawingArrowHorizontalLabelAngleDeg, out var drawingArrowHorizLabelAngle)) return;
            if (!TryReadNumber(txtDrawingPageWidth, "Book page width", MinDrawingPageMm, MaxDrawingPageWidthMm, out var drawingPageWidth)) return;
            if (!TryReadNumber(txtDrawingPageHeight, "Book page height", MinDrawingPageMm, MaxDrawingPageHeightMm, out var drawingPageHeight)) return;

            if (!TryReadFolder(txtBackup, "backup folder", out var backupPath)) return;
            if (!TryReadFolder(txtCloudBackup, "cloud storage folder", out var cloudBackupPath)) return;
            var cloudHours = cmbCloudHours.SelectedItem is int hours ? hours : 0;
            var cloudMinutes = cmbCloudMinutes.SelectedItem is int minutes ? minutes : 0;
            if (cloudHours == 0 && cloudMinutes == 0)
            {
                ShowProblem(cmbCloudMinutes, "Cloud save interval must be at least 5 minutes.");
                return;
            }

            // The sync folders are only needed when that direction is turned on.
            var cloudPlainTabsToFolderValue = string.Empty;
            if ((chkPlainTabsOut.IsChecked == true || !string.IsNullOrWhiteSpace(txtPlainTabsTo.Text))
                && !TryReadFolder(txtPlainTabsTo, "folder to save text files to", out cloudPlainTabsToFolderValue))
                return;
            var cloudPlainTabsFromFolderValue = string.Empty;
            if ((chkInstream.IsChecked == true || !string.IsNullOrWhiteSpace(txtPlainTabsFrom.Text))
                && !TryReadFolder(txtPlainTabsFrom, "folder to read text files from", out cloudPlainTabsFromFolderValue))
                return;

            if (cmbUptimeHeartbeatMinutes.SelectedItem is not ComboBoxItem { Tag: int uptimeMinutes })
            {
                ShowProblem(cmbUptimeHeartbeatMinutes, "Choose how often to write the heartbeat log.");
                return;
            }
            var uptimeHeartbeatSeconds = uptimeMinutes * 60;

            var selectedFancyBulletStyle = FancyBulletStyle.Dot;
            if (cmbBulletStyle.SelectedItem is ComboBoxItem selectedStyleItem
                && selectedStyleItem.Tag is FancyBulletStyle selectedStyle)
            {
                selectedFancyBulletStyle = selectedStyle;
            }

            var backupFolderChanges = !string.Equals(Path.GetFullPath(_backupFolder), Path.GetFullPath(backupPath),
                StringComparison.OrdinalIgnoreCase);
            if (backupFolderChanges && !TryCopyNotesToNewBackupFolder(backupPath, dlg))
                return;

            _backupAdditionalIncludeSettingsFile = chkBackupAddSettings.IsChecked == true;
            _backupAdditionalIncludeAppLog = chkBackupAddLog.IsChecked == true;
            _backupAdditionalIncludeHeartbeatLogs = chkBackupAddHeartbeat.IsChecked == true;
            _backupAdditionalIncludeTodoItems = chkBackupAddTodos.IsChecked == true;
            _backupAdditionalIncludeStateConfig = chkBackupAddStateConfig.IsChecked == true;
            _backupAdditionalIncludeSessionState = chkBackupAddSessionState.IsChecked == true;
            _backupAdditionalIncludeTimeReports = chkBackupAddTimeReports.IsChecked == true;
            _backupAdditionalIncludeProjectLineCounter = chkBackupAddProjectLineCounter.IsChecked == true;
            _backupAdditionalIncludeTaskPanel = chkBackupAddTaskPanel.IsChecked == true;
            _backupAdditionalIncludeAlarms = chkBackupAddAlarms.IsChecked == true;
            _backupAdditionalIncludeStandup = chkBackupAddStandup.IsChecked == true;
            _backupAdditionalIncludeMessageOverlay = chkBackupAddMessageOverlay.IsChecked == true;
            _backupAdditionalIncludeMidiCustomSongs = chkBackupAddMidi.IsChecked == true;
            _backupAdditionalIncludeImages = chkBackupAddImages.IsChecked == true;

            var previousBackupFolder = _backupFolder;
            if (backupFolderChanges)
            {
                CopyClosedTabsFileToBackupFolder(previousBackupFolder, backupPath);
                CopySearchFilesHistoryFileToBackupFolder(previousBackupFolder, backupPath);
                CopyMongoSrvLookupHistoryFileToBackupFolder(previousBackupFolder, backupPath);
                CopyJsonPrettyHistoryFileToBackupFolder(previousBackupFolder, backupPath);
                CopySelectedAdditionalBackupArtifacts(previousBackupFolder, backupPath);
            }

            _backupFolder = backupPath;
            ColorPaletteService.SharedBackupFolder = _backupFolder;
            EnsureBackupImagesFolderExists();
            _inlineImageCache.Clear();
            if (backupFolderChanges)
                AddNotesFoundInNewBackupFolder();
            _cloudBackupFolder = cloudBackupPath;
            _cloudSyncTabsPlainTextEnabled = chkPlainTabsOut.IsChecked == true;
            _cloudSyncTabsPlainTextFolder = cloudPlainTabsToFolderValue;
            _cloudSyncTabsPlainTextAlsoDuringCloudSave = chkPlainTabsAlsoCloudSave.IsChecked == true;
            _cloudSaveIntervalHours = cloudHours;
            _cloudSaveIntervalMinutes = cloudMinutes;
            if (cmbPlainTabsSyncHours.SelectedItem is int plainSyncHoursValue && plainSyncHoursValue >= 0 && plainSyncHoursValue <= 50)
                _cloudSyncTabsPlainTextSyncHours = plainSyncHoursValue;
            if (cmbPlainTabsSyncMinutes.SelectedItem is int plainSyncMinutesValue
                && _windowSettingsService.TryGetValidPlainTextTabSyncMinutes(
                    plainSyncMinutesValue, _cloudSyncTabsPlainTextSyncHours, out var plainSyncM))
                _cloudSyncTabsPlainTextSyncMinutes = plainSyncM;
            _cloudSyncTabsPlainTextInFolder = cloudPlainTabsFromFolderValue;
            _cloudSyncTabsPlainTextInstreamEnabled = chkInstream.IsChecked == true
                && !string.IsNullOrWhiteSpace(_cloudSyncTabsPlainTextInFolder);
            _lastCloudSaveUtc = GetLatestBackupWriteUtcOrMin(_cloudBackupFolder);
            _autoSaveTimer.Interval = TimeSpan.FromSeconds(secs);
            if (cmbDocSaveMinutes.SelectedItem is ComboBoxItem docSaveItem && docSaveItem.Tag is int docSaveMinutes)
                ApplyDocumentationSaveIntervalFromSettings(docSaveMinutes);
            _uptimeHeartbeatSeconds = uptimeHeartbeatSeconds;
            _writeUptimeHeartbeatInNoted = chkWriteUptimeHeartbeatInNoted.IsChecked == true;
            _useStandaloneHeartbeatApp = chkUseStandaloneHeartbeatApp.IsChecked == true;
            StartBackupHeartbeatTimer();
            _initialLines = lines;
            _fontFamily = cmbFont.Text.Trim();
            _fontSize = fsize;
            _fontWeight = weights[cmbFontWeight.SelectedIndex].Value;
            _shortcutNewPrimary = txtShortcutNewPrimary.Text.Trim();
            _shortcutNewSecondary = txtShortcutNewSecondary.Text.Trim();
            _shortcutCloseTab = txtShortcutClose.Text.Trim();
            _shortcutRenameTab = txtShortcutRename.Text.Trim();
            _shortcutAddBlankLines = txtShortcutAddBlankLines.Text.Trim();
            _shortcutTrimTrailingEmptyLines = txtShortcutTrimTrailingEmptyLines.Text.Trim();
            _shortcutToggleHighlight = txtShortcutToggleHighlight.Text.Trim();
            _shortcutToggleCriticalHighlight = txtShortcutToggleCriticalHighlight.Text.Trim();
            _shortcutGoToLine = txtShortcutGoToLine.Text.Trim();
            _shortcutGoTo = txtShortcutGoTo.Text.Trim();
            _shortcutMidiPlayer = txtShortcutMidiPlayer.Text.Trim();
            _shortcutCheckSpelling = txtShortcutCheckSpelling.Text.Trim();
            _spellingWords = NormalizeSpellingWords(txtSpellingWords.Text.Split('\n'));
            _theme = AppTheme.Normalize(cmbTheme.SelectedItem as string);
            _selectedLineColor = selectedLineColor;
            _highlightedLineColor = highlightedLineColor;
            _selectedHighlightedLineColor = selectedHighlightedLineColor;
            _criticalHighlightedLineColor = criticalHighlightedLineColor;
            _selectedCriticalHighlightedLineColor = selectedCriticalHighlightedLineColor;
            _isFridayFeelingEnabled = chkFridayFeeling.IsChecked == true;
            _fancyBulletsEnabled = chkStyledBullets.IsChecked == true;
            _wrapLongLinesVisually = chkWrapLongLinesVisually.IsChecked == true;
            _visualLineWrapColumn = NormalizeVisualLineWrapColumn(visualWrapColumn);
            _showHorizontalRuler = chkShowHorizontalRuler.IsChecked == true;
            _showLineAssignments = chkShowLineAssignments.IsChecked == true;
            _showInlineImages = chkShowInlineImages.IsChecked == true;
            _showSmileys = chkShowSmileys.IsChecked == true;
            _renderStyledTags = chkRenderStyledTags.IsChecked == true;
            _renderSpreadsheet = chkRenderSpreadsheet.IsChecked == true;
            _fancyBulletStyle = selectedFancyBulletStyle;
            _externalBrowserForLinks = NormalizeExternalBrowserChoice(
                cmbExternalBrowser.SelectedItem is ComboBoxItem browserItem && browserItem.Tag is ExternalBrowserChoice eb
                    ? eb
                    : ExternalBrowserChoice.Default);
            SyncExternalBrowserLauncherPreference();

            // Task Panel settings
            var newTitle = (txtTaskPanelTitle.Text ?? string.Empty).Trim();
            _taskPanelTitle = string.IsNullOrWhiteSpace(newTitle) ? DefaultTaskPanelTitle : newTitle;
            _taskPanelMinWidthPx = NormalizeTaskPanelMinWidthPx(workingTaskPanelMinWidthPx);
            _taskPanelMaxWidthPx = NormalizeTaskPanelMaxWidthPx(_taskPanelMinWidthPx, workingTaskPanelMaxWidthPx);
            _maxTodoTaskNameLength = NormalizeMaxTodoTaskNameLength(workingMaxTodoTaskNameLength);
            _taskAreas = workingTaskAreas;
            if (!_taskAreas.Any(a => string.Equals(a.Id, _currentTaskAreaId, StringComparison.OrdinalIgnoreCase)))
                _currentTaskAreaId = _taskAreas.Count > 0 ? _taskAreas[0].Id : DefaultTaskAreaId;
            MigrateLegacyTodoItemsToGroups();
            ClampAllTodoItemTextsToMaxLength();
            UpdateTodoPanelTitleText();
            RefreshTodoAreaSelector();
            UpdateTodoPanelVisibility();
            RenderTodoLists();

            _tabCleanupStaleDays = staleDays;
            _closedTabsMaxCount = closedTabsMaxCount;
            _closedTabsRetentionDays = closedTabsRetentionDays;
            _showBulletHoverTooltips = chkBulletHoverTooltips.IsChecked == true;
            _saveBulletsAsMarker = cmbSaveBulletsAs.SelectedItem is ComboBoxItem saveBulletItem
                && saveBulletItem.Tag is char saveBulletTag
                && saveBulletTag == '*'
                ? '*'
                : '-';
            _drawingDefaultRectangleWidth = drawingRectWidth;
            _drawingDefaultRectangleHeight = drawingRectHeight;
            _drawingDefaultEllipseWidth = drawingEllipseWidth;
            _drawingDefaultEllipseHeight = drawingEllipseHeight;
            _drawingDefaultDiamondWidth = drawingDiamondWidth;
            _drawingDefaultDiamondHeight = drawingDiamondHeight;
            _drawingShapeSizeSnapThresholdPx = drawingSnapThreshold;
            _drawingArrowClearanceMarginPx = drawingArrowMargin;
            _drawingArrowHorizontalLabelAngleDeg = drawingArrowHorizLabelAngle;
            _drawingPageWidthMm = drawingPageWidth;
            _drawingPageHeightMm = drawingPageHeight;
            SaveDrawingDefaultSizes();
            SaveClosedTabHistory();

            // Apply font to all open editors
            var family = EditorFont.Resolve(_fontFamily);
            var weight = FontWeight.FromOpenTypeWeight(_fontWeight);
            foreach (var doc in _docs.Values)
            {
                doc.Editor.FontFamily = family;
                doc.Editor.FontSize = ClampedEditorDisplayFontSize();
                doc.Editor.FontWeight = weight;
                doc.Editor.TextArea.TextView.Redraw();
            }
            ApplyShortcutBindings();
            ApplyColorThemeToOpenEditors();
            ApplyFridayFeelingToOpenEditors();
            ApplyViewRenderingSettings();
            if (_renderSpreadsheet && !originalRenderSpreadsheet)
                NormalizeSpreadsheetBlocksInOpenDocuments();

            viewPreviewCommitted = true;
            SaveWindowSettings();
            dlg.DialogResult = true;
        };

        dlg.Closed += (_, _) => _settingsPlainTabsFolderSyncLabel = null;
        if (collectOnly != null)
        {
            collectOnly.AddRange(FindSettings(tabControl)
                .Select(setting => (setting.Place, GetSettingChoices(setting.Field))));
            dlg.Close();
            return;
        }
        if (goTo != null)
            dlg.ContentRendered += (_, _) => ShowSetting(tabControl, goTo);
        dlg.ShowDialog();
        if (!viewPreviewCommitted)
        {
            AppTheme.Apply(_theme);
            _fancyBulletsEnabled = originalFancyBulletsEnabled;
            _wrapLongLinesVisually = originalWrapLongLinesVisually;
            _visualLineWrapColumn = originalVisualLineWrapColumn;
            _showHorizontalRuler = originalShowHorizontalRuler;
            _showLineAssignments = originalShowLineAssignments;
            _showBulletHoverTooltips = originalShowBulletHoverTooltips;
            _showInlineImages = originalShowInlineImages;
            _showSmileys = originalShowSmileys;
            _renderStyledTags = originalRenderStyledTags;
            _renderSpreadsheet = originalRenderSpreadsheet;
            _fancyBulletStyle = originalFancyBulletStyle;
            _externalBrowserForLinks = originalExternalBrowserForLinks;
            SyncExternalBrowserLauncherPreference();
            _isFredagspartySessionEnabled = originalFredagspartySessionEnabled;
            _fredagspartySuppressedUntilAppClose = originalFredagspartySuppressedUntilAppClose;
            _isFredagspartyTemporarilyDisabled = originalFredagspartyTemporarilyDisabled;
            ApplyFridayFeelingToOpenEditors();
            ApplyViewRenderingSettings();
        }
    }

    private bool TryEditTaskPanelLayoutLimits(Window owner, ref int minWidthPx, ref int maxWidthPx, ref int maxTodoNameLength)
    {
        var localMin = minWidthPx;
        var localMax = maxWidthPx;
        var localNameLen = maxTodoNameLength;

        var w = new Window
        {
            Title = "Task panel layout",
            Width = 400,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false
        };

        var root = new StackPanel { Margin = new Thickness(14) };
        root.Children.Add(new TextBlock { Text = "Minimum panel width (pixels)", Margin = new Thickness(0, 0, 0, 4) });
        var txtMin = new TextBox
        {
            Text = localMin.ToString(CultureInfo.InvariantCulture),
            Margin = new Thickness(0, 0, 0, 10)
        };
        root.Children.Add(txtMin);

        root.Children.Add(new TextBlock { Text = "Maximum panel width (pixels)", Margin = new Thickness(0, 0, 0, 4) });
        var txtMax = new TextBox
        {
            Text = localMax.ToString(CultureInfo.InvariantCulture),
            Margin = new Thickness(0, 0, 0, 10)
        };
        root.Children.Add(txtMax);

        root.Children.Add(new TextBlock { Text = "Maximum task name length (characters)", Margin = new Thickness(0, 0, 0, 4) });
        var txtName = new TextBox
        {
            Text = localNameLen.ToString(CultureInfo.InvariantCulture),
            Margin = new Thickness(0, 0, 0, 14)
        };
        root.Children.Add(txtName);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "OK", Width = 80, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", Width = 80, IsCancel = true };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        root.Children.Add(buttons);
        w.Content = root;

        ok.Click += (_, _) =>
        {
            if (!int.TryParse((txtMin.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var pMin)
                || pMin < MinTaskPanelWidthSettingPx
                || pMin > MaxTaskPanelWidthSettingPx)
            {
                MessageBox.Show($"Minimum width must be {MinTaskPanelWidthSettingPx}–{MaxTaskPanelWidthSettingPx}.", "Task panel layout",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse((txtMax.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var pMax)
                || pMax < MinTaskPanelWidthSettingPx
                || pMax > MaxTaskPanelWidthSettingPx)
            {
                MessageBox.Show($"Maximum width must be {MinTaskPanelWidthSettingPx}–{MaxTaskPanelWidthSettingPx}.", "Task panel layout",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (pMax < pMin)
            {
                MessageBox.Show("Maximum width must be greater than or equal to minimum width.", "Task panel layout",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse((txtName.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var pName)
                || pName < MinTodoTaskNameLengthSetting
                || pName > MaxTodoTaskNameLengthSetting)
            {
                MessageBox.Show($"Task name length must be {MinTodoTaskNameLengthSetting}–{MaxTodoTaskNameLengthSetting}.", "Task panel layout",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            localMin = pMin;
            localMax = pMax;
            localNameLen = pName;
            w.DialogResult = true;
        };

        if (w.ShowDialog() != true)
            return false;

        minWidthPx = localMin;
        maxWidthPx = localMax;
        maxTodoNameLength = localNameLen;
        return true;
    }
}
