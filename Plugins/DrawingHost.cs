using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Windows;
using Noted.Models;
using Noted.Services;
using Path = System.IO.Path;

namespace Noted;

/// <summary>What a <see cref="DrawingWindow"/> needs from whoever opens it: the main window for drawings
/// in tabs, or <see cref="DrawingFileHost"/> for drawings in files of their own.</summary>
internal interface IDrawingHost
{
    DrawingSettings DrawingSettings { get; }

    DrawingTabChoices GetDrawingTabChoices(string? tabId);
    void UpdateDrawingTabChoices(string? tabId, Action<DrawingTabChoices> change);

    void PersistLastDrawingThemeName(string? themeName);
    void DrawingWindowClosed(string themeName, List<DrawingTheme> themes);

    /// <summary>Names of all saved versions, oldest first. Each ends in <c>-N</c> before the extension.</summary>
    List<string> EnumerateDrawingVersionImageNames(DrawingEditContext editContext);
    DrawingWorkspaceDto? LoadDrawingVersion(DrawingEditContext editContext, string versionName);

    /// <summary>Saves a new drawing, or a new version of the one in <paramref name="editContext"/>.
    /// Returns <c>false</c>, after telling the user why, when it wasn't saved.</summary>
    bool SaveDrawing(byte[] pngBytes, string workspaceJson, DrawingEditContext? editContext, DrawingInsertTarget? insertTarget);
}

/// <summary>The settings that affect how drawings look and behave.</summary>
/// <param name="ArrowHorizontalLabelAngleDeg">Text on arrows steeper than this is horizontal, unless the
/// theme or the arrow says otherwise.</param>
internal sealed record DrawingSettings(
    int PageWidthMm,
    int PageHeightMm,
    int ShapeSizeSnapThresholdPx,
    int ArrowClearanceMarginPx,
    int ArrowHorizontalLabelAngleDeg,
    DrawingDefaultSizes DefaultSizes)
{
    /// <summary>Reads the settings without the main window and without writing anything.</summary>
    public static (DrawingSettings Settings, string? ThemeName) Load()
    {
        // Noted may be writing one of the files right now, so a failed read is tried again.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var store = new WindowSettingsStore();
                var dataFolder = DataFolder.Current;
                var loaded = new WindowSettingsService().LoadWithFallback(
                    store, dataFolder, Path.Combine(dataFolder, "cloud"), MainWindow.SettingsFileName);
                var folder = loaded?.BootstrapBackupFolder ?? dataFolder;
                var session = store.Load<NotedSessionState>(Path.Combine(folder, MainWindow.SessionStateFileName));
                return (From(loaded?.EffectiveSettings ?? new WindowSettings(), folder), session?.LastDrawingThemeName);
            }
            catch (Exception ex) when (attempt < 4 && ex is IOException or JsonException)
            {
                Thread.Sleep(150);
            }
            catch (Exception)
            {
                return (From(new WindowSettings(), DataFolder.Current), null);
            }
        }
    }

    private static DrawingSettings From(WindowSettings s, string folder) => new(
        MainWindow.NormalizeDrawingPageMm(s.DrawingPageWidthMm, MainWindow.MaxDrawingPageWidthMm, MainWindow.DefaultDrawingPageWidthMm),
        MainWindow.NormalizeDrawingPageMm(s.DrawingPageHeightMm, MainWindow.MaxDrawingPageHeightMm, MainWindow.DefaultDrawingPageHeightMm),
        MainWindow.NormalizeDrawingShapeSnapThreshold(s.DrawingShapeSizeSnapThresholdPx),
        MainWindow.NormalizeDrawingArrowClearanceMargin(s.DrawingArrowClearanceMarginPx),
        MainWindow.NormalizeDrawingArrowHorizontalLabelAngle(s.DrawingArrowHorizontalLabelAngleDeg),
        DrawingDefaultSizesStore.Load(folder) ?? new DrawingDefaultSizes());
}

public partial class MainWindow : IDrawingHost
{
    DrawingSettings IDrawingHost.DrawingSettings => new(
        _drawingPageWidthMm,
        _drawingPageHeightMm,
        _drawingShapeSizeSnapThresholdPx,
        _drawingArrowClearanceMarginPx,
        _drawingArrowHorizontalLabelAngleDeg,
        GetDrawingDefaultSizesSnapshot());

    DrawingTabChoices IDrawingHost.GetDrawingTabChoices(string? tabId) => GetDrawingTabChoices(tabId);

    void IDrawingHost.UpdateDrawingTabChoices(string? tabId, Action<DrawingTabChoices> change)
        => UpdateDrawingTabChoices(tabId, change);

    void IDrawingHost.PersistLastDrawingThemeName(string? themeName) => PersistLastDrawingThemeName(themeName);

    void IDrawingHost.DrawingWindowClosed(string themeName, List<DrawingTheme> themes)
    {
        PersistLastDrawingThemeName(themeName);
        DrawingThemeStore.Save(themes);
    }

    List<string> IDrawingHost.EnumerateDrawingVersionImageNames(DrawingEditContext editContext)
        => EnumerateDrawingVersionImageNames(editContext);

    DrawingWorkspaceDto? IDrawingHost.LoadDrawingVersion(DrawingEditContext editContext, string versionName)
        => editContext.Doc == null ? null : TryLoadDrawingWorkspace(editContext.Doc.Editor, versionName);

    bool IDrawingHost.SaveDrawing(byte[] pngBytes, string workspaceJson, DrawingEditContext? editContext, DrawingInsertTarget? insertTarget)
        => InsertDrawingIntoActiveEditor(pngBytes, workspaceJson, editContext, insertTarget);
}

/// <summary>Host for drawings in files of their own, used without the main window. Settings are only read,
/// so a Noted that is open at the same time never loses any.</summary>
/// <param name="frameForNewDrawings">Whether a new drawing starts with the book frame on.</param>
internal sealed class DrawingFileHost(DrawingSettings settings, bool frameForNewDrawings) : IDrawingHost
{
    /// <summary>The drawing that is open for editing; <c>null</c> when the host is only used for exports.</summary>
    public DrawingFile? File { get; init; }

    /// <summary>Called with the version number and the content after each save.</summary>
    public Action<int, string>? Saved { get; init; }

    public DrawingSettings DrawingSettings { get; } = settings;

    public DrawingTabChoices GetDrawingTabChoices(string? tabId) => new() { BookFrame = frameForNewDrawings };
    public void UpdateDrawingTabChoices(string? tabId, Action<DrawingTabChoices> change) { }
    public void PersistLastDrawingThemeName(string? themeName) { }
    public void DrawingWindowClosed(string themeName, List<DrawingTheme> themes) { }

    public List<string> EnumerateDrawingVersionImageNames(DrawingEditContext editContext)
        => File?.ListVersions() ?? [];

    public DrawingWorkspaceDto? LoadDrawingVersion(DrawingEditContext editContext, string versionName)
        => DrawingWindow.TryDeserialize(File?.ReadVersion(versionName));

    public bool SaveDrawing(byte[] pngBytes, string workspaceJson, DrawingEditContext? editContext, DrawingInsertTarget? insertTarget)
    {
        if (File == null || editContext == null)
            return false;

        int version;
        try
        {
            version = File.Save(workspaceJson);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Could not save the drawing:\n" + ex.Message, "Save drawing",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        editContext.OriginalFileName = File.VersionName(version);
        Saved?.Invoke(version, workspaceJson);
        return true;
    }
}
