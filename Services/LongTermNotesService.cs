using System.IO;
using System.Text.Json;
using Noted.Models;

namespace Noted.Services;

/// <summary>
/// Persists Long-Term Notes notebooks to <c>{BackupFolder}/notebooks/</c> as one
/// JSON file per notebook plus an <c>_index.json</c> file holding ordering and the
/// last-selected notebook id.
/// </summary>
public sealed class LongTermNotesService
{
    public const string SubfolderName = "notebooks";
    public const string IndexFileName = "_index.json";
    public const string NotebookFilePrefix = "notebook-";
    public const string NotebookFileSuffix = ".json";
    public const string DeletedFolderName = "deleted";
    private const int MaxDeletedItems = 200;

    static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
    };

    public string GetSubfolderPath(string backupFolder)
        => Path.Combine(backupFolder, SubfolderName);

    public string GetIndexPath(string backupFolder)
        => Path.Combine(GetSubfolderPath(backupFolder), IndexFileName);

    public string GetNotebookPath(string backupFolder, string notebookId)
        => Path.Combine(GetSubfolderPath(backupFolder), NotebookFilePrefix + notebookId + NotebookFileSuffix);

    public void EnsureFolderExists(string backupFolder)
    {
        try { Directory.CreateDirectory(GetSubfolderPath(backupFolder)); }
        catch { /* best effort */ }
    }

    /// <summary>True when nothing has ever been saved here. Looks at the files and not at what could be
    /// loaded, so a notebook that can't be read doesn't count as a new user.</summary>
    public bool IsUnused(string backupFolder)
    {
        var folder = GetSubfolderPath(backupFolder);
        return !Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any();
    }

    /// <summary>The empty notebook new users start with.</summary>
    public static Notebook CreateDefaultNotebook()
    {
        var page = new LtPage { Id = Guid.NewGuid().ToString("N"), Name = "First page" };
        var section = new LtSection { Id = Guid.NewGuid().ToString("N"), Name = "General", Pages = { page } };
        return new Notebook
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = "Main",
            CurrentSectionId = section.Id,
            CurrentPageId = page.Id,
            Sections = { section }
        };
    }

    /// <summary>Loads every <c>notebook-*.json</c> file in the folder. Returns empty list if folder missing.
    /// Files that can't be read are left alone and added to <paramref name="unreadableFiles"/>.</summary>
    public List<Notebook> LoadAllNotebooks(string backupFolder, List<string>? unreadableFiles = null)
    {
        var result = new List<Notebook>();
        var folder = GetSubfolderPath(backupFolder);
        if (!Directory.Exists(folder))
            return result;

        foreach (var file in Directory.EnumerateFiles(folder, NotebookFilePrefix + "*" + NotebookFileSuffix))
        {
            try
            {
                var nb = JsonSerializer.Deserialize<Notebook>(File.ReadAllText(file));
                if (nb is null || string.IsNullOrEmpty(nb.Id))
                    unreadableFiles?.Add(file);
                else
                    result.Add(nb);
            }
            catch
            {
                unreadableFiles?.Add(file);
            }
        }
        return result;
    }

    public NotebooksIndex LoadIndex(string backupFolder)
    {
        var path = GetIndexPath(backupFolder);
        if (!File.Exists(path))
            return new NotebooksIndex();
        try
        {
            return JsonSerializer.Deserialize<NotebooksIndex>(File.ReadAllText(path)) ?? new NotebooksIndex();
        }
        catch
        {
            return new NotebooksIndex();
        }
    }

    /// <summary>
    /// Writes a single notebook to disk if the JSON differs from what's already there
    /// (semantic comparison — no needless writes when nothing changed).
    /// </summary>
    public void SaveNotebook(string backupFolder, Notebook notebook)
    {
        if (string.IsNullOrEmpty(notebook.Id))
            return;
        EnsureFolderExists(backupFolder);
        var path = GetNotebookPath(backupFolder, notebook.Id);
        var json = JsonSerializer.Serialize(notebook, WriteOptions);
        WindowSettingsStore.WriteUtf8IfSemanticJsonChanged(path, json);
    }

    public void SaveIndex(string backupFolder, NotebooksIndex index)
    {
        EnsureFolderExists(backupFolder);
        var path = GetIndexPath(backupFolder);
        var json = JsonSerializer.Serialize(index, WriteOptions);
        WindowSettingsStore.WriteUtf8IfSemanticJsonChanged(path, json);
    }

    /// <summary>Copies notebooks that are new or changed, for the cloud copy.</summary>
    /// <returns>Number of files copied.</returns>
    public int CopyChanged(string fromFolder, string toFolder)
    {
        var copied = 0;
        foreach (var file in NotebookFiles(fromFolder))
        {
            Directory.CreateDirectory(GetSubfolderPath(toFolder));
            var target = Path.Combine(GetSubfolderPath(toFolder), Path.GetFileName(file));
            // A damaged notebook must not replace the good copy.
            if (!IsReadableJson(file) || (File.Exists(target) && SafeFile.SameContent(file, target)))
                continue;
            SafeFile.Copy(file, target);
            copied++;
        }
        return copied;
    }

    /// <summary>Copies all notebooks to a new backup folder. A different version that is already there is
    /// kept in <c>replaced</c>, and notebooks that only exist there are left as they are.</summary>
    public void CopyToNewFolder(string fromFolder, string toFolder)
    {
        foreach (var file in NotebookFiles(fromFolder))
            ReplacedFiles.CopyKeepingReplaced(file, Path.Combine(GetSubfolderPath(toFolder), Path.GetFileName(file)));

        var deletedFolder = GetDeletedFolderPath(fromFolder);
        if (!Directory.Exists(deletedFolder))
            return;
        foreach (var file in Directory.EnumerateFiles(deletedFolder, "*.json"))
            ReplacedFiles.CopyKeepingReplaced(file, Path.Combine(GetDeletedFolderPath(toFolder), Path.GetFileName(file)));
    }

    private static bool IsReadableJson(string path)
    {
        try
        {
            using var _ = JsonDocument.Parse(File.ReadAllText(path));
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private IEnumerable<string> NotebookFiles(string backupFolder)
    {
        var folder = GetSubfolderPath(backupFolder);
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : [];
    }

    private string GetDeletedFolderPath(string backupFolder)
        => Path.Combine(GetSubfolderPath(backupFolder), DeletedFolderName);

    /// <summary>Saves a page or section that is about to be deleted. Throws when it can't be saved, and
    /// then it must not be deleted.</summary>
    public void SaveDeleted(string backupFolder, DeletedLtItem item)
    {
        var folder = GetDeletedFolderPath(backupFolder);
        Directory.CreateDirectory(folder);
        var name = $"{item.DeletedUtc:yyyyMMdd_HHmmss_fff}-{item.Id}.json";
        SafeFile.WriteAllText(Path.Combine(folder, name), JsonSerializer.Serialize(item, WriteOptions));

        try
        {
            foreach (var old in Directory.GetFiles(folder, "*.json")
                         .OrderByDescending(path => path, StringComparer.Ordinal).Skip(MaxDeletedItems))
                File.Delete(old);
        }
        catch
        {
            // Too many kept is harmless.
        }
    }

    /// <summary>Deleted pages and sections that can be restored, newest first.</summary>
    public List<(string Path, DeletedLtItem Item)> LoadDeleted(string backupFolder)
    {
        var folder = GetDeletedFolderPath(backupFolder);
        var result = new List<(string Path, DeletedLtItem Item)>();
        if (!Directory.Exists(folder))
            return result;

        foreach (var file in Directory.GetFiles(folder, "*.json").OrderByDescending(path => path, StringComparer.Ordinal))
        {
            try
            {
                var item = JsonSerializer.Deserialize<DeletedLtItem>(File.ReadAllText(file));
                if (item is { Page: not null } or { Section: not null })
                    result.Add((file, item));
            }
            catch
            {
                // Leave the file; the others can still be restored.
            }
        }
        return result;
    }

    public void DeleteNotebook(string backupFolder, string notebookId)
    {
        if (string.IsNullOrEmpty(notebookId))
            return;
        try
        {
            var path = GetNotebookPath(backupFolder, notebookId);
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Best effort; don't crash the app on a deletion error.
        }
    }
}
