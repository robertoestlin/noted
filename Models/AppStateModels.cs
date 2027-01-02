using Noted.Services;

namespace Noted.Models;

public sealed class FileMetadata
{
    // Backward-compatible legacy field (single highlight).
    public int? HighlightLine { get; set; }

    // Current format supports multiple highlighted lines.
    public List<int>? HighlightLines { get; set; }

    // Optional critical highlight rows (rendered using a separate color).
    public List<int>? CriticalHighlightLines { get; set; }

    // Optional line ownership metadata.
    public List<FileLineAssignee>? Assignees { get; set; }

    // Optional bullet metadata (created timestamp per bullet line).
    public List<FileLineBullet>? Bullets { get; set; }

    // UTC timestamp for when this tab was last saved with changes.
    public DateTime? LastSavedUtc { get; set; }

    /// <summary>UTC when the tab text was last edited (optional).</summary>
    public DateTime? LastChangedUtc { get; set; }

    /// <summary>0-based caret offset in the tab text.</summary>
    public int? CaretOffset { get; set; }

    /// <summary>Stable tab identity (GUID string) for plain-text sync and reopen-from-history.</summary>
    public string? TabId { get; set; }
}

public sealed class FileLineAssignee
{
    public int Line { get; set; }
    public string Person { get; set; } = string.Empty;

    /// <summary>UTC timestamp when this line was assigned to the current person. Null for legacy entries.</summary>
    public DateTime? CreatedUtc { get; set; }
}

public sealed class FileLineBullet
{
    public int Line { get; set; }

    /// <summary>Bullet marker, e.g. '-' or '*'.</summary>
    public string Marker { get; set; } = string.Empty;

    /// <summary>UTC timestamp when this bullet line was first created (or first detected).</summary>
    public DateTime? CreatedUtc { get; set; }
}

public sealed class UserProfile
{
    public string Name { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;

    public override string ToString() => Name;
}

public sealed class TimeReportMonthRecord
{
    public string Month { get; set; } = string.Empty;
    public Dictionary<int, double>? DayHours { get; set; }
    public Dictionary<int, string>? DayValues { get; set; }
    public Dictionary<string, string>? WeekComments { get; set; }
}

public sealed class TimeReportMonthState
{
    public Dictionary<int, string> DayValues { get; } = [];
    public Dictionary<string, string> WeekComments { get; } = new(StringComparer.OrdinalIgnoreCase);
}

public enum TodoBucket
{
    Today = 0,
    ThisWeek = 1
}

public enum TodoStatus
{
    Queued = 0,
    Active = 1,
    Waiting = 2,
    Blocked = 3,
    Done = 4,
    Cancelled = 5,
}

public enum TodoLogEntryKind
{
    Note = 0,
    StatusChange = 1,
}

public sealed class TodoLogEntry
{
    public DateTime TimestampUtc { get; set; }
    public TodoLogEntryKind Kind { get; set; }
    public string? Text { get; set; }
    public TodoStatus? FromStatus { get; set; }
    public TodoStatus? ToStatus { get; set; }
}

public sealed class TodoItemState
{
    public string Id { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;

    /// <summary>Legacy bucket kept for backward compatibility. New items use <see cref="GroupId"/>.</summary>
    public TodoBucket Bucket { get; set; } = TodoBucket.Today;

    /// <summary>Owning area for this task. May be null/empty for legacy items.</summary>
    public string? AreaId { get; set; }

    /// <summary>Owning group for this task. May be null/empty for legacy items.</summary>
    public string? GroupId { get; set; }

    public int SortOrder { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }

    public TodoStatus Status { get; set; } = TodoStatus.Queued;
    public bool IsImportant { get; set; }
    public List<TodoLogEntry> Log { get; set; } = new();
}

public sealed class TaskGroupState
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? ShortcutKey { get; set; }
    public int SortOrder { get; set; }

    /// <summary>
    /// Number of days a completed task stays visible in the task panel for this group.
    /// 0 means never auto-hide (when combined with <see cref="CompletedRetentionHours"/> also being 0).
    /// Null falls back to per-group defaults for known built-in groups.
    /// Hidden items remain visible in Recently Completed.
    /// </summary>
    public int? CompletedRetentionDays { get; set; }

    /// <summary>
    /// Additional hours (0-23) on top of <see cref="CompletedRetentionDays"/>.
    /// Null is treated as 0.
    /// </summary>
    public int? CompletedRetentionHours { get; set; }

    /// <summary>
    /// When true, active (uncompleted) tasks older than <see cref="UndoneMarkDays"/> + <see cref="UndoneMarkHours"/>
    /// are visually marked. Marked items keep their position. Null/false means no marking.
    /// </summary>
    public bool? UndoneMarkEnabled { get; set; }

    /// <summary>
    /// Age in days component of the undone-mark threshold. Null is treated as 0 when marking is enabled.
    /// </summary>
    public int? UndoneMarkDays { get; set; }

    /// <summary>
    /// Additional hours component of the undone-mark threshold (1-23). Null is treated as 1 when marking is enabled.
    /// </summary>
    public int? UndoneMarkHours { get; set; }
}

public sealed class TaskAreaState
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public List<TaskGroupState> Groups { get; set; } = [];
}

public sealed class PluginAlarmSettings
{
    public string Name { get; set; } = string.Empty;
    public List<PluginAlarmTime>? Times { get; set; }
    /// <summary>Days of the week the alarm fires on. Null is treated as every day for backward compatibility.</summary>
    public List<DayOfWeek>? Days { get; set; }
}

public sealed class PluginAlarmTime
{
    public int Hour { get; set; }
    public int Minute { get; set; }
}

public sealed class ProjectLineCounterProject
{
    public string Name { get; set; } = string.Empty;
    public string FolderPath { get; set; } = string.Empty;
    public string TypeName { get; set; } = string.Empty;
    /// <summary>Project-only extensions counted in addition to the project type's file types.</summary>
    public List<string>? IncludedFileTypeOverrides { get; set; }
    /// <summary>Project-only extensions to skip in addition to global Ignore Files and the project type's ignored file types.</summary>
    public List<string>? ExcludedFileTypeOverrides { get; set; }
    /// <summary>True: the type follows what is found in the folder. False: the user chose the type.
    /// Null: saved before types were detected.</summary>
    public bool? AutoDetectType { get; set; }
}

public sealed class ProjectLineCounterType
{
    public string Name { get; set; } = string.Empty;
    public List<string>? FileTypes { get; set; }
    /// <summary>Extensions to skip when counting this type (merged with global Ignore Files and any project-only exclude extras).</summary>
    public List<string>? IgnoredFileTypes { get; set; }
    public List<string>? IgnoredFolders { get; set; }
}

/// <summary>Project Line Counter plugin state in <c>plugin-project-line-counter.json</c>.
/// The "Always ignored file types" list is no longer stored here — it lives in
/// <c>plugin-project-line-counter-ignored-files.json</c> (see <see cref="ProjectLineCounterIgnoredFilesState"/>).
/// The legacy <see cref="ProjectLineCounterIgnoredFileTypes"/> field is still read for one-time migration
/// from older installs and is written back as <c>null</c>.</summary>
public sealed class ProjectLineCounterPluginState
{
    public List<ProjectLineCounterProject>? ProjectLineCounterProjects { get; set; }
    public List<ProjectLineCounterType>? ProjectLineCounterTypes { get; set; }
    /// <summary>Which built-in types have been added to <see cref="ProjectLineCounterTypes"/>, so that
    /// a built-in type the user removes later stays removed.</summary>
    public int? ProjectLineCounterTypesVersion { get; set; }
    public List<string>? ProjectLineCounterIgnoredFileTypes { get; set; }
}

/// <summary>User customizations for the Project Line Counter's "Always ignored file types" list,
/// persisted to <c>plugin-project-line-counter-ignored-files.json</c>. The effective list is computed at
/// runtime as <c>(built-in defaults from <c>Plugins/resources/project-line-counter/ignored-file-types.json</c>
/// ∪ Added) − Removed</c>, so future changes to the shipped JSON automatically surface for existing users.</summary>
public sealed class ProjectLineCounterIgnoredFilesState
{
    /// <summary>User-added extensions appended on top of the built-in defaults.</summary>
    public List<string> Added { get; set; } = new();

    /// <summary>Built-in default extensions the user has explicitly removed.</summary>
    public List<string> Removed { get; set; } = new();

    /// <summary>User-added extensions that are counted in every project, on top of the built-in ones.</summary>
    public List<string>? AlwaysCountedAdded { get; set; }

    /// <summary>Built-in always counted extensions the user has removed.</summary>
    public List<string>? AlwaysCountedRemoved { get; set; }
}

/// <summary>Task panel / task areas configuration in <c>plugin-task-panel.json</c>.</summary>
public sealed class TaskPanelPluginState
{
    public string? TaskPanelTitle { get; set; }
    public List<TaskAreaState>? TaskAreas { get; set; }
    public string? CurrentTaskAreaId { get; set; }
    /// <summary>Minimum task panel width in pixels when open.</summary>
    public int? TaskPanelMinWidthPx { get; set; }
    /// <summary>Maximum task panel width in pixels when open.</summary>
    public int? TaskPanelMaxWidthPx { get; set; }
    /// <summary>Maximum length for a task name (title).</summary>
    public int? MaxTodoTaskNameLength { get; set; }
}

/// <summary>Alarms plugin configuration in <c>plugin-alarms.json</c>.</summary>
public sealed class AlarmsPluginState
{
    public List<PluginAlarmSettings>? PluginAlarms { get; set; }
    public bool PluginAlarmsEnabled { get; set; } = true;
}

/// <summary>Message overlay + quick-message presets in <c>plugin-msg-overlay.json</c>.</summary>
public sealed class MessageOverlayPluginState
{
    public int? MessageOverlayBlinkIntervalMs { get; set; }
    public int? MessageOverlayFadeMs { get; set; }
    public int? MessageOverlayBlinkPhaseMs { get; set; }
    public int? MessageOverlayHoldMs { get; set; }
    public string? MessageOverlayBlinkMode { get; set; }
    public int? MessageOverlayCountdownMinutes { get; set; }
    public int? MessageOverlayCountdownSeconds { get; set; }
    public bool? MessageOverlayEffectEnabled { get; set; }
    public string? MessageOverlayEffect { get; set; }
    public int? MessageOverlayGnomeProbabilityPercent { get; set; }
    public List<string>? QuickMessagePresets { get; set; }
    public string? QuickMessageColor { get; set; }
    public string? QuickMessageCustom { get; set; }
    /// <summary>Most recently shown overlay message (picker dialog Enter uses this).</summary>
    public string? QuickMessageLastUsed { get; set; }
    /// <summary>ARGB hex for <see cref="QuickMessageLastUsed"/> session (Enter replay).</summary>
    public string? QuickMessageLastUsedColorHex { get; set; }
    /// <summary>Countdown duration from last overlay session (0 = none).</summary>
    public int? QuickMessageLastUsedCountdownSeconds { get; set; }
    public bool? QuickMessageLastUsedEffectEnabled { get; set; }
    public string? QuickMessageLastUsedEffect { get; set; }
    public bool? QuickMessageLastUsedShowNowPlaying { get; set; }
}

public sealed class SearchFilesHistoryMatch
{
    public string RelativePath { get; set; } = string.Empty;
    public int LineNumber { get; set; }
    public string LinePreview { get; set; } = string.Empty;
}

public sealed class MongoSrvLookupHistoryEntry
{
    public DateTime CreatedUtc { get; set; }
    public string InputText { get; set; } = string.Empty;
    public string SrvQuery { get; set; } = string.Empty;
    public string ResponseText { get; set; } = string.Empty;
    public bool Success { get; set; }
}

public sealed class SearchFilesHistoryEntry
{
    public DateTime CreatedUtc { get; set; }
    public string FolderPath { get; set; } = string.Empty;
    public string SearchText { get; set; } = string.Empty;
    public string SearchInFiles { get; set; } = string.Empty;
    public int MatchCount { get; set; }
    public int MatchedFileCount { get; set; }
    public bool IsResultTruncated { get; set; }
    public List<SearchFilesHistoryMatch>? Matches { get; set; }
}

public sealed class ClosedTabEntry
{
    public string Header { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public bool IsDirty { get; set; }
    public FileMetadata? Metadata { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
}

public sealed class SafePasteKeyRecord
{
    public string Identifier { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
}

public sealed class StandupWeekdayTime
{
    /// <summary>0 = Sunday … 6 = Saturday, matching <see cref="System.DayOfWeek"/>.</summary>
    public int DayOfWeek { get; set; }
    public bool Enabled { get; set; }
    public int Hour { get; set; }
    public int Minute { get; set; }
}

/// <summary>Standup weekday schedule and retention; persisted to <c>plugin-standup.json</c> (window bounds live in <c>session-state.json</c>).</summary>
public class StandupSettings
{
    public List<StandupWeekdayTime>? WeekdayTimes { get; set; }

    /// <summary>0 means never delete; otherwise the number of days to keep.</summary>
    public int RetentionDays { get; set; }
}

/// <summary>Serialized payload for <c>plugin-standup.json</c> (same shape as <see cref="StandupSettings"/>).</summary>
public sealed class StandupPluginState : StandupSettings
{
}

/// <summary>Computer Statistics plugin configuration in <c>plugin-computer-statistics.json</c>.</summary>
public sealed class ComputerStatisticsPluginState
{
    /// <summary>Idle threshold in seconds — above this a slot is Passive (with sound) or Away (without).</summary>
    public int? IdleThresholdSeconds { get; set; }

    /// <summary>Process-name keys (case-insensitive) whose audio counts as "Passive" sound.</summary>
    public List<string>? PassiveProgramKeys { get; set; }

    /// <summary>Clock hour (0-24) a typical waking day starts — drawn as a guide line on the timelines.</summary>
    public int? AwakeStartHour { get; set; }

    /// <summary>Clock hour (0-24) a typical waking day ends — drawn as a guide line on the timelines.</summary>
    public int? AwakeEndHour { get; set; }

    /// <summary>Target work time per day, in minutes. Used by the Week view to forecast the week
    /// and to mark the moment cumulative Active time hit a full working day. Stored with 5-minute
    /// accuracy.</summary>
    public int? WorkMinutesPerDay { get; set; }

    /// <summary>If false, the daily work target is ignored: the Week/Month summaries hide the
    /// Target/Remaining stats and no per-day "Full day @" marker is drawn. Defaults to true.</summary>
    public bool? WorkTargetEnabled { get; set; }

    /// <summary>If true, the Week view forecast/target/totals span Mon–Sun (7 days). If false (default),
    /// they span only the business week Mon–Fri (5 days).</summary>
    public bool? ForecastFullWeek { get; set; }

    /// <summary>If true, Passive slots (idle but tracked audio playing) are counted as "work" alongside
    /// Active. Used by the Week view's top-right total, the weekly summary, and the per-day "Full day @"
    /// marker. Defaults to false (Active-only).</summary>
    public bool? WorkTimeIncludesPassive { get; set; }

    /// <summary>If true (default), the blue per-day duration chip shows "Time on" — Active + Passive
    /// + Away. If false, the chip shows only Active + Passive (matches the work-time totals).</summary>
    public bool? ChipIncludesAway { get; set; }
}

/// <summary>Session-only UI state in <c>session-state.json</c>.</summary>
public sealed class NotedSessionState
{
    public double Left { get; set; } = 100;
    public double Top { get; set; } = 100;
    public double Width { get; set; } = 1100;
    public double Height { get; set; } = 700;
    public bool Maximized { get; set; }
    public int ActiveTabIndex { get; set; }
    public DateTime? LastCloudCopyUtc { get; set; }

    /// <summary>UTC of the last plain-text folder sync pass (pull/push), for Settings display and restart.</summary>
    public DateTime? LastPlainTabsFolderSyncUtc { get; set; }
    public double? AlarmPopupLeft { get; set; }
    public double? AlarmPopupTop { get; set; }
    public DateTime? PluginAlarmsSnoozedUntilLocal { get; set; }

    public double? StandupWindowLeft { get; set; }
    public double? StandupWindowTop { get; set; }
    public double? StandupWindowWidth { get; set; }
    public double? StandupWindowHeight { get; set; }
    public bool StandupWindowMaximized { get; set; }

    /// <summary>Id of the last-selected DocPackage in Documentation mode (restored when re-entering the mode after a restart).</summary>
    public string? CurrentDocPackageId { get; set; }

    /// <summary>Name of the drawing plugin theme last used (restored when opening Drawing after restart).</summary>
    public string? LastDrawingThemeName { get; set; }
}

public sealed class StandupNoteEntry
{
    /// <summary>Local-date key in <c>yyyy-MM-dd</c>.</summary>
    public string Date { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
}

/// <summary>Persisted UI/session state stored in <c>state-config.json</c> (separate from <c>settings.json</c>).</summary>
/// <summary>Which browser opens http(s) links (Useful menu, editor hyperlinks, plugins).</summary>
public enum ExternalBrowserChoice
{
    Default = 0,
    Chrome = 1,
    Edge = 2,
    Firefox = 3
}

public sealed class NotedStateConfig
{
    /// <summary>Whether the task panel is visible.</summary>
    public bool TaskPanelOpen { get; set; }

    /// <summary>How many times each user name has been picked in the Add Assignment dialog. Drives the most-used quick-pick buttons.</summary>
    public Dictionary<string, int>? LineAssigneeUsageCounts { get; set; }

    /// <summary>Most recently picked user in the Add Assignment dialog. Used as the default selection.</summary>
    public string? LastLineAssignee { get; set; }
}

/// <summary>User-added color in a built-in palette (persisted in <c>settings.json</c>).</summary>
public sealed class PaletteColorEntry
{
    public string Name { get; set; } = "";
    public string Hex { get; set; } = "#000000";
}

/// <summary>
/// Per built-in palette (Main, Diagrams, …): applied after all code defaults — user additions, then removals.
/// Stored in <c>settings.json</c> as <see cref="WindowSettings.ColorPaletteCustomizations"/>.
/// </summary>
public sealed class PaletteCustomization
{
    /// <summary>Appended after the built-in default colors when the palette is loaded.</summary>
    public List<PaletteColorEntry> Added { get; set; } = new();
    /// <summary>Hex values removed after defaults and <see cref="Added"/> are merged.</summary>
    public List<string> RemovedHexes { get; set; } = new();
    /// <summary>When set, reorders the merged built-in palette (hex values, normalized with leading #).</summary>
    public List<string>? HexOrder { get; set; }
}

public sealed class WindowSettings
{
    /// <summary>Assembly version last written by startup handshake (not bumped on routine saves).</summary>
    public string? LastNotedVersion { get; set; }

    public int AutoSaveSeconds { get; set; } = 30;
    public int UptimeHeartbeatSeconds { get; set; } = 300;
    public bool WriteUptimeHeartbeatInNoted { get; set; } = true;
    public bool UseStandaloneHeartbeatApp { get; set; } = false;
    public int InitialLines { get; set; } = 50;
    public string FontFamily { get; set; } = EditorFont.DefaultFamily;
    public double FontSize { get; set; } = EditorFont.DefaultSize;
    public int FontWeight { get; set; } = EditorFont.DefaultWeight;
    public string ShortcutNewPrimary { get; set; } = "Ctrl+N";
    public string ShortcutNewSecondary { get; set; } = "Ctrl+T";
    public string ShortcutCloseTab { get; set; } = "Ctrl+W";
    public string ShortcutRenameTab { get; set; } = "F2";
    public string ShortcutAddBlankLines { get; set; } = "Ctrl+Space";
    public string ShortcutTrimTrailingEmptyLines { get; set; } = "Ctrl+Shift+Space";
    public string ShortcutToggleHighlight { get; set; } = "Ctrl+J";
    public string ShortcutToggleCriticalHighlight { get; set; } = "Ctrl+K";
    public string ShortcutGoToLine { get; set; } = "Ctrl+G";
    public string ShortcutGoToTab { get; set; } = "Ctrl+P";
    public string ShortcutMidiPlayer { get; set; } = "Ctrl+M";
    public string ShortcutCheckSpelling { get; set; } = "F7";
    /// <summary>Words the spellcheck should accept, added by the user.</summary>
    public List<string>? SpellingWords { get; set; }
    /// <summary>0–100; null means default (full).</summary>
    public int? MidiPlayerVolumePercent { get; set; }
    /// <summary>"Light" or "Dark". Missing in older settings, which means light.</summary>
    public string? Theme { get; set; }
    public string? SelectedLineColor { get; set; }
    public string? HighlightedLineColor { get; set; }
    public string? SelectedHighlightedLineColor { get; set; }
    public string? CriticalHighlightedLineColor { get; set; }
    public string? SelectedCriticalHighlightedLineColor { get; set; }
    public string? BackupFolder { get; set; }
    public string? CloudBackupFolder { get; set; }

    /// <summary>Periodically write each open tab as a UTF-8 plain text file (default off).</summary>
    public bool? CloudSyncTabsPlainTextEnabled { get; set; }

    /// <summary>Destination folder for per-tab plain text files when <see cref="CloudSyncTabsPlainTextEnabled"/> is true.</summary>
    public string? CloudSyncTabsPlainTextFolder { get; set; }

    /// <summary>Also write plain text tab files when a cloud backup runs (default off).</summary>
    public bool? CloudSyncTabsPlainTextAlsoDuringCloudSave { get; set; }

    /// <summary>Hours component of the combined plain-text folder sync interval (instream then outstream when both enabled).</summary>
    public int? CloudSyncTabsPlainTextSyncHours { get; set; }

    /// <summary>Minutes component (5-minute steps) of the combined plain-text folder sync interval.</summary>
    public int? CloudSyncTabsPlainTextSyncMinutes { get; set; }

    /// <summary>Pull edits from this folder back into Noted when instream is enabled.</summary>
    public string? CloudSyncTabsPlainTextInFolder { get; set; }

    /// <summary>Pull edits from the plain text tabs folder back into Noted (default off).</summary>
    public bool? CloudSyncTabsPlainTextInstreamEnabled { get; set; }

    /// <summary>Legacy — superseded by <see cref="CloudSyncTabsPlainTextSyncHours"/>; still read when migrating old settings.json.</summary>
    public int? CloudSyncTabsPlainTextOutstreamHours { get; set; }

    /// <summary>Legacy — superseded by <see cref="CloudSyncTabsPlainTextSyncMinutes"/>.</summary>
    public int? CloudSyncTabsPlainTextOutstreamMinutes { get; set; }

    /// <summary>Legacy — superseded by <see cref="CloudSyncTabsPlainTextSyncHours"/>.</summary>
    public int? CloudSyncTabsPlainTextInstreamHours { get; set; }

    /// <summary>Legacy — superseded by <see cref="CloudSyncTabsPlainTextSyncMinutes"/>.</summary>
    public int? CloudSyncTabsPlainTextInstreamMinutes { get; set; }

    /// <summary>When backing up or syncing to cloud, include <c>settings.json</c> (default true).</summary>
    public bool? BackupAdditionalSettingsFile { get; set; }

    /// <summary>Include <c>noted.log</c> (default true).</summary>
    public bool? BackupAdditionalAppLog { get; set; }

    /// <summary>Include <c>uptime-heartbeat-*.log</c> files (default true).</summary>
    public bool? BackupAdditionalHeartbeatLogs { get; set; }

    /// <summary>Include <c>todo-items.json</c> (default true).</summary>
    public bool? BackupAdditionalTodoItems { get; set; }

    /// <summary>Include <c>state-config.json</c> (default true).</summary>
    public bool? BackupAdditionalStateConfig { get; set; }

    /// <summary>Include <c>session-state.json</c> (default true).</summary>
    public bool? BackupAdditionalSessionState { get; set; }

    /// <summary>Include <c>safe-paste.dat</c> (default false).</summary>
    public bool? BackupAdditionalSafePaste { get; set; }

    /// <summary>Include <c>plugin-time-reports.json</c> (default true).</summary>
    public bool? BackupAdditionalTimeReports { get; set; }

    /// <summary>Include <c>plugin-project-line-counter.json</c> (default true).</summary>
    public bool? BackupAdditionalProjectLineCounter { get; set; }

    /// <summary>Include <c>plugin-task-panel.json</c> (default true).</summary>
    public bool? BackupAdditionalTaskPanel { get; set; }

    /// <summary>Include <c>plugin-alarms.json</c> (default true).</summary>
    public bool? BackupAdditionalAlarms { get; set; }

    /// <summary>Include <c>plugin-standup.json</c> (default true).</summary>
    public bool? BackupAdditionalStandup { get; set; }

    /// <summary>Include <c>plugin-msg-overlay.json</c> (default true).</summary>
    public bool? BackupAdditionalMessageOverlay { get; set; }

    /// <summary>Include <c>midi-custom-songs.json</c> (default false).</summary>
    public bool? BackupAdditionalMidiCustomSongs { get; set; }

    /// <summary>Include the <c>images</c> folder (default true).</summary>
    public bool? BackupAdditionalImages { get; set; }

    public int? CloudSaveHours { get; set; }
    public int? CloudSaveMinutes { get; set; }
    public bool FridayFeelingEnabled { get; set; }
    public bool FancyBulletsEnabled { get; set; }
    public bool WrapLongLinesVisually { get; set; } = true;
    public int VisualLineWrapColumn { get; set; } = 150;
    public bool ShowSmileys { get; set; } = true;
    /// <summary>When null (older settings files), styled tag badges stay enabled.</summary>
    public bool? RenderStyledTags { get; set; }
    /// <summary>When null (older settings files), line assignment badges stay enabled.</summary>
    public bool? ShowLineAssignments { get; set; }
    /// <summary>When null (older settings files), bullet hover tooltips stay enabled.</summary>
    public bool? ShowBulletHoverTooltips { get; set; }
    public bool ShowHorizontalRuler { get; set; } = true;
    public bool ShowInlineImages { get; set; } = true;
    /// <summary>When null (older settings), spreadsheet chrome stays enabled.</summary>
    public bool? RenderSpreadsheet { get; set; }
    public string FancyBulletStyle { get; set; } = "dot";
    public List<string>? Users { get; set; }
    public List<UserProfile>? UserProfiles { get; set; }
    public int SearchFilesHistoryLimit { get; set; } = 20;
    public int TabCleanupStaleDays { get; set; } = 30;
    public int ClosedTabsMaxCount { get; set; } = 10;
    public int ClosedTabsRetentionDays { get; set; }
    /// <summary>Unify <c>* </c> / <c>- </c> list markers on backup save: <c>"-"</c> (default) or <c>"*"</c>.</summary>
    public string SaveBulletsAs { get; set; } = "-";

    /// <summary>Browser for http(s) links; <see cref="ExternalBrowserChoice.Default"/> uses the system default handler.</summary>
    public ExternalBrowserChoice ExternalBrowserForLinks { get; set; } = ExternalBrowserChoice.Default;

    /// <summary>Include all <c>notebooks/*.json</c> files in cloud backup bundles (default true).</summary>
    public bool? BackupAdditionalNotebooks { get; set; }

    /// <summary>Include all <c>doc-packages/*.docp</c> (and legacy <c>*.json</c>) files in cloud backup bundles (default true).</summary>
    public bool? BackupAdditionalDocPackages { get; set; }

    /// <summary>How often (in minutes) to write dirty Documentation packages to the backup folder. Default 1; 0 disables interval saves (still saved on exit).</summary>
    public int? DocumentationSaveIntervalMinutes { get; set; }

    /// <summary>Default rectangle width (px) when drawing; also used for size snap while dragging.</summary>
    public int? DrawingDefaultRectangleWidth { get; set; }

    /// <summary>Default rectangle height (px) when drawing; also used for size snap while dragging.</summary>
    public int? DrawingDefaultRectangleHeight { get; set; }

    /// <summary>Default ellipse width (px) when drawing; also used for size snap while dragging.</summary>
    public int? DrawingDefaultEllipseWidth { get; set; }

    /// <summary>Default ellipse height (px) when drawing; also used for size snap while dragging.</summary>
    public int? DrawingDefaultEllipseHeight { get; set; }

    /// <summary>While drawing, width/height snap to defaults when within this many pixels (default 12).</summary>
    public int? DrawingShapeSizeSnapThresholdPx { get; set; }

    /// <summary>Default perpendicular margin (px) for new non-direct arrows. Drives the stub length
    /// between an anchored shape and the first bend. Per-arrow overrides are stored on each arrow.</summary>
    public int? DrawingArrowClearanceMarginPx { get; set; }

    /// <summary>Global default for the angle (deg) at which an arrow's text label flips to horizontal
    /// instead of rotating along the line, for arrows with automatic text direction. <c>0</c> from
    /// older versions is read as the default. Per-variant theme overrides take precedence when non-zero.</summary>
    public int? DrawingArrowHorizontalLabelAngleDeg { get; set; }

    /// <summary>Text width (mm) of the printed book page; width of the book frame in drawings.</summary>
    public int? DrawingPageWidthMm { get; set; }

    /// <summary>Maximum height (mm) of a drawing on the printed book page.</summary>
    public int? DrawingPageHeightMm { get; set; }

    /// <summary>User additions/removals/reorder for built-in color palettes (Main, Diagrams, …).</summary>
    public Dictionary<string, PaletteCustomization>? ColorPaletteCustomizations { get; set; }
}

// ---------------------------------------------------------------------------
// Long-Term Notes (one file per notebook)
// ---------------------------------------------------------------------------

/// <summary>Persisted under <c>{BackupFolder}/notebooks/notebook-{Id}.json</c>.</summary>
public sealed class Notebook
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>Last-opened section id within this notebook (for restoring state when the notebook is reopened).</summary>
    public string? CurrentSectionId { get; set; }

    /// <summary>Last-opened page id within this notebook.</summary>
    public string? CurrentPageId { get; set; }

    public List<LtSection> Sections { get; set; } = new();
}

public sealed class LtSection
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    /// <summary>2-level cap: sub-sections do not contain further sub-sections.</summary>
    public List<LtSection> SubSections { get; set; } = new();
    public List<LtPage> Pages { get; set; } = new();
}

public sealed class LtPage
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public FileMetadata? Metadata { get; set; }
    /// <summary>2-level cap: sub-pages do not contain further sub-pages.</summary>
    public List<LtPage> SubPages { get; set; } = new();
}

/// <summary>A deleted page or section, kept in <c>{BackupFolder}/notebooks/deleted</c> so it can be restored.</summary>
public sealed class DeletedLtItem
{
    public DateTime DeletedUtc { get; set; }
    public string NotebookId { get; set; } = string.Empty;
    public string NotebookName { get; set; } = string.Empty;

    /// <summary>The section it was in. Null for a top-level section.</summary>
    public string? SectionId { get; set; }
    public string? SectionName { get; set; }

    /// <summary>The page it was under, for a sub-page.</summary>
    public string? ParentPageId { get; set; }

    /// <summary>Its place in the list it was in.</summary>
    public int Index { get; set; }

    public LtSection? Section { get; set; }
    public LtPage? Page { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string Id => Section?.Id ?? Page?.Id ?? string.Empty;

    [System.Text.Json.Serialization.JsonIgnore]
    public string Name => Section?.Name ?? Page?.Name ?? string.Empty;
}

/// <summary>Persisted at <c>{BackupFolder}/notebooks/_index.json</c>.</summary>
public sealed class NotebooksIndex
{
    /// <summary>Notebook ids in user-chosen order.</summary>
    public List<string> Order { get; set; } = new();

    /// <summary>Last selected notebook id (for convenient restore on next launch).</summary>
    public string? CurrentId { get; set; }
}

// ---------------------------------------------------------------------------
// Documentation (one file per doc package)
// ---------------------------------------------------------------------------

public enum DocNodeKind
{
    Section = 0,
    SubSection = 1,
    Page = 2,
    SubPage = 3
}

/// <summary>Persisted as <c>{BackupFolder}/doc-packages/doc-package-{Id}.docp</c> — a zip containing
/// <c>package.json</c> (this tree, with page <c>Content</c> emptied), <c>pages/{nodeId}.md</c> per page,
/// and <c>images/{filename}.png</c> for inline images. Legacy <c>.json</c> files are still read and migrated on save.</summary>
public sealed class DocPackage
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>Id of the last-selected node within this package.</summary>
    public string? CurrentNodeId { get; set; }

    public List<DocNode> Nodes { get; set; } = new();
}

/// <summary>Recursive tree node. Section→SubSection→Page→SubPage.</summary>
public sealed class DocNode
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DocNodeKind Kind { get; set; }

    /// <summary>Null/empty for Section/SubSection nodes; set for Page/SubPage nodes.</summary>
    public string? Content { get; set; }

    public FileMetadata? Metadata { get; set; }

    public List<DocNode> Children { get; set; } = new();
}

/// <summary>A deleted page or section, kept in <c>{BackupFolder}/doc-packages/deleted</c> so it can be restored.</summary>
public sealed class DeletedDocItem
{
    public DateTime DeletedUtc { get; set; }
    public string PackageId { get; set; } = string.Empty;
    public string PackageName { get; set; } = string.Empty;

    /// <summary>The section or page it was in. Null at the top level.</summary>
    public string? ParentId { get; set; }
    public string? ParentName { get; set; }

    public DocNode Node { get; set; } = new();
}


// ---------------------------------------------------------------------------
// Script packs (one file per pack, plain text format)
// ---------------------------------------------------------------------------

/// <summary>Persisted at <c>{BackupFolder}/script-packages/{name}.script-pack</c>.</summary>
public sealed class ScriptPack
{
    public int Version { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<ScriptItem> Scripts { get; set; } = new();
}

public sealed class ScriptItem
{
    public string Title { get; set; } = string.Empty;
    public string Language { get; set; } = string.Empty;
    public string Filename { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
}
