using System.IO;
using System.Linq;
using System.Text.Json;
using Noted.Services;
using Path = System.IO.Path;

namespace Noted;

/// <summary>A drawing in a file of its own. The file always holds the latest version, and every version is
/// kept as <c>versions\{name}-N.json</c> beside it.</summary>
internal sealed class DrawingFile(string fullPath)
{
    public const string Extension = ".json";
    public const string VersionsFolderName = "versions";

    public string FullPath { get; } = fullPath;
    public string BaseName { get; } = Path.GetFileNameWithoutExtension(fullPath);
    public bool Exists => File.Exists(FullPath);

    private string VersionsFolder => Path.Combine(Path.GetDirectoryName(FullPath)!, VersionsFolderName);

    public string VersionName(int number) => $"{BaseName}-{number}{Extension}";

    /// <summary>Reads the drawing and throws <see cref="InvalidDataException"/> when the file holds something else.</summary>
    public DrawingWorkspaceDto Load()
    {
        var json = File.ReadAllText(FullPath);
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(nameof(DrawingWorkspaceDto.Items), out var items)
                && items.ValueKind == JsonValueKind.Array
                && DrawingWindow.TryDeserialize(json) is { } workspace)
            {
                return workspace;
            }
        }
        catch (JsonException)
        {
            // Reported below.
        }
        throw new InvalidDataException("The file is not a drawing made in Noted.");
    }

    /// <summary>Names of all versions, oldest first. When the file has never been saved as a version, or was
    /// changed by another program, its content is listed as the version it becomes at the next save.</summary>
    public List<string> ListVersions()
    {
        var versions = SavedVersions();
        var names = versions.Select(v => v.Name).ToList();
        if (Exists && !IsCurrent(versions))
            names.Add(VersionName(NextNumber(versions)));
        return names;
    }

    public string? ReadVersion(string name)
    {
        var path = Path.Combine(VersionsFolder, name);
        if (!File.Exists(path)) path = FullPath;
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    /// <summary>Saves a new version and makes it the latest. Returns its number.</summary>
    public int Save(string json)
    {
        Directory.CreateDirectory(VersionsFolder);
        var versions = SavedVersions();
        var number = NextNumber(versions);
        if (Exists && !IsCurrent(versions))
        {
            File.Copy(FullPath, Path.Combine(VersionsFolder, VersionName(number)));
            number++;
        }

        var versionPath = Path.Combine(VersionsFolder, VersionName(number));
        WriteWhole(versionPath, System.Text.Encoding.UTF8.GetBytes(json));
        try
        {
            WriteWhole(FullPath, System.Text.Encoding.UTF8.GetBytes(json));
        }
        catch
        {
            File.Delete(versionPath);
            throw;
        }
        return number;
    }

    /// <summary>Writes beside the file first, so other programs never see half a file.</summary>
    public static void WriteWhole(string path, byte[] bytes)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(temporary); } catch { /* the first error is the one to report */ }
            throw;
        }
    }

    private List<(int Number, string Name)> SavedVersions()
    {
        if (!Directory.Exists(VersionsFolder))
            return [];
        var result = new List<(int Number, string Name)>();
        foreach (var path in Directory.EnumerateFiles(VersionsFolder, "*" + Extension))
        {
            var name = Path.GetFileName(path);
            if (MainWindow.TryExtractDrawingVersionSuffix(name, BaseName, out var number))
                result.Add((number, name));
        }
        return result.OrderBy(v => v.Number).ToList();
    }

    private static int NextNumber(List<(int Number, string Name)> versions)
        => versions.Count == 0 ? 1 : versions[^1].Number + 1;

    /// <summary>Whether the file has the same content as the newest version.</summary>
    private bool IsCurrent(List<(int Number, string Name)> versions)
    {
        if (versions.Count == 0) return false;
        var current = File.ReadAllText(FullPath);
        var newest = File.ReadAllText(Path.Combine(VersionsFolder, versions[^1].Name));
        if (current == newest) return true;
        try
        {
            return JsonSemanticEquality.AreEqual(current, newest);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
