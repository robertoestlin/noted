using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Noted.Services;

/// <summary>Deleted notes that can be restored, one <c>.json</c> file each in a folder named <c>deleted</c>.</summary>
public static class DeletedItems
{
    public const string FolderName = "deleted";
    private const int MaxItems = 200;

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>Saves an item that is about to be deleted. Throws when it can't be saved, and then it must
    /// not be deleted.</summary>
    public static void Save<T>(string folder, DateTime deletedUtc, string id, T item)
    {
        Directory.CreateDirectory(folder);
        SafeFile.WriteAllText(Path.Combine(folder, $"{deletedUtc:yyyyMMdd_HHmmss_fff}-{id}.json"),
            JsonSerializer.Serialize(item, WriteOptions));

        try
        {
            foreach (var old in Directory.GetFiles(folder, "*.json")
                         .OrderByDescending(path => path, StringComparer.Ordinal).Skip(MaxItems))
                File.Delete(old);
        }
        catch
        {
            // Too many kept is harmless.
        }
    }

    /// <summary>Items that can be restored, newest first.</summary>
    public static List<(string Path, T Item)> Load<T>(string folder, Func<T, bool> isUsable) where T : class
    {
        var result = new List<(string Path, T Item)>();
        if (!Directory.Exists(folder))
            return result;

        foreach (var file in Directory.GetFiles(folder, "*.json").OrderByDescending(path => path, StringComparer.Ordinal))
        {
            try
            {
                if (JsonSerializer.Deserialize<T>(File.ReadAllText(file)) is { } item && isUsable(item))
                    result.Add((file, item));
            }
            catch
            {
                // Leave the file; the others can still be restored.
            }
        }
        return result;
    }

    /// <summary>Copies them along to a new backup folder.</summary>
    public static void CopyToNewFolder(string fromFolder, string toFolder)
    {
        if (!Directory.Exists(fromFolder))
            return;
        foreach (var file in Directory.EnumerateFiles(fromFolder, "*.json"))
            ReplacedFiles.CopyKeepingReplaced(file, Path.Combine(toFolder, Path.GetFileName(file)));
    }
}
