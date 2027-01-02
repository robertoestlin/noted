using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Noted.Models;
using Noted.Services;

namespace Noted;

/// <summary>Saving, copying and reporting problems with the note files in the backup folder.</summary>
public partial class MainWindow
{
    /// <summary>Saves and, if that fails, tells the user and keeps the notes marked as changed so the next autosave tries again.</summary>
    private bool TrySaveNotes(string name, Action save)
    {
        try
        {
            save();
            return true;
        }
        catch (Exception ex)
        {
            AppendAppLog($"Could not save '{name}': {ex.Message}");
            StatusAutoSave.Text = $"Save failed: {name}: {ex.Message}";
            return false;
        }
    }

    private void ReportUnreadableBackup(string damagedPath, string? openedPath)
    {
        var damagedName = Path.GetFileName(damagedPath);
        AppendAppLog($"Could not read '{damagedPath}'. Opened '{openedPath ?? "(none)"}' instead.");
        var message = openedPath == null
            ? $"Your saved tabs could not be read, so Noted starts with an empty tab.\n\nThe files are still in {_backupFolder}."
            : $"The last saved file, {damagedName}, could not be read.\n\n"
              + $"Your tabs were opened from {Path.GetFileName(openedPath)} instead, saved {File.GetLastWriteTime(openedPath):yyyy-MM-dd HH:mm}. "
              + "Changes made after that are missing.";
        ShowWarningWhenIdle(message);
    }

    private void ReportUnreadableNotes(string kind, List<string> files)
    {
        if (files.Count == 0)
            return;
        AppendAppLog($"Could not read {kind}: {string.Join(", ", files)}");
        ShowWarningWhenIdle($"These files with {kind} could not be read, so they are not shown:\n\n{string.Join("\n", files)}\n\n"
                            + "The files have not been changed.");
    }

    private void ShowWarningWhenIdle(string message)
        => Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
            () => MessageBox.Show(this, message, "Noted", MessageBoxButton.OK, MessageBoxImage.Warning));

    /// <summary>Runs in the background. Returns a line for the log.</summary>
    private string CopyLongTermNotesAndDocumentationToCloud(string backupFolder, string cloudFolder)
    {
        var copied = new List<string>();
        void Copy(string name, Func<int> copy)
        {
            try
            {
                copied.Add($"{name}: {copy()}");
            }
            catch (Exception ex)
            {
                copied.Add($"{name}: failed ({ex.Message})");
            }
        }

        Copy("long-term notes", () => _longTermNotesService.CopyChanged(backupFolder, cloudFolder));
        Copy("documentation", () => _documentationService.CopyChanged(backupFolder, cloudFolder));
        Copy("closed tabs",
            () => _settingsService.CopyFileIfExistsIfNewer(backupFolder, cloudFolder, ClosedTabsFileName) ? 1 : 0);
        return $"Cloud copying notes - {string.Join("; ", copied)}";
    }

    /// <summary>Copies what the chosen extra files don't cover. The old folder is left as it is.</summary>
    private bool TryCopyNotesToNewBackupFolder(string newFolder, Window owner)
    {
        try
        {
            SaveDirtyLongTermNotebooks();
            SaveDirtyDocPackages();
            if (_ltDirtyNotebookIds.Count > 0 || _docDirtyPackageIds.Count > 0)
                throw new IOException("Some notes could not be saved first.");

            _longTermNotesService.CopyToNewFolder(_backupFolder, newFolder);
            _documentationService.CopyToNewFolder(_backupFolder, newFolder);
            CopyImageFolderToBackupFolder(_backupFolder, newFolder);
            _settingsService.CopyFileIfExistsIfNewer(_backupFolder, newFolder, StandupNotesFileName);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner,
                $"Your notes could not be copied to {newFolder}, so the backup folder has not been changed.\n\n{ex.Message}",
                "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    /// <summary>The new folder may already have notebooks and packages. They are added to the open ones.</summary>
    private void AddNotesFoundInNewBackupFolder()
    {
        // Views that haven't been opened yet read the new folder when they are.
        if (_ltViewBuilt)
        {
            var unreadable = new List<string>();
            var known = _ltNotebooks.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
            _ltNotebooks.AddRange(_longTermNotesService.LoadAllNotebooks(_backupFolder, unreadable)
                .Where(n => !known.Contains(n.Id)));
            ReportUnreadableNotes("long-term notes", unreadable);
            MarkLongTermIndexDirty();
            if (_ltNotebooks.Count != known.Count)
                RefreshLongTermView();
        }

        if (_docViewBuilt)
        {
            var unreadable = new List<string>();
            var known = _docPackages.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _docPackages.AddRange(_documentationService.LoadAllPackages(_backupFolder, unreadable)
                .Where(p => !known.Contains(p.Id)));
            ReportUnreadableNotes("documentation", unreadable);
            if (_docPackages.Count != known.Count)
                RefreshDocumentationView();
        }
    }

    /// <summary>Text of every long-term page, also when long-term notes haven't been opened yet.</summary>
    private IEnumerable<string> GetLongTermPageTexts()
    {
        var notebooks = _ltViewBuilt ? _ltNotebooks : _longTermNotesService.LoadAllNotebooks(_backupFolder);
        return notebooks.SelectMany(EnumerateLtPagesInNotebookOrdered)
            .Select(page => _ltPageDocs.TryGetValue(page.Id, out var doc) ? doc.Editor.Text : page.Content ?? string.Empty);
    }
}
