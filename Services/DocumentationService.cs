using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using Noted.Models;

namespace Noted.Services;

/// <summary>
/// Persists Documentation packages under <c>{BackupFolder}/doc-packages/</c> as <c>.docp</c> zip files
/// named <c>noted-{slug}.docp</c> (slug is derived from <see cref="DocPackage.Name"/>).
/// Each <c>.docp</c> is a zip that contains:
///   <list type="bullet">
///     <item><c>package.json</c> — the <see cref="DocPackage"/> tree (page <see cref="DocNode.Content"/> emptied; stored separately).</item>
///     <item><c>pages/{nodeId}.md</c> — one plain-text file per Page/SubPage node.</item>
///     <item><c>images/{filename}.png</c> — pasted images referenced by <c>^&lt;name.png&gt;</c> markers in page text.</item>
///   </list>
/// Legacy filenames (<c>doc-package-{Id}.docp</c>, <c>doc-package-{Id}.json</c>) are still read; they are
/// migrated to <c>noted-{slug}.docp</c> on the next save. The legacy <c>_index.json</c> file is no longer
/// written and is deleted opportunistically.
/// </summary>
public sealed class DocumentationService
{
    public const string SubfolderName = "doc-packages";
    public const string PackageFilePrefix = "noted-";
    public const string PackageFileExtension = ".docp";
    public const string LegacyPackageFileExtension = ".json";
    public const string LegacyPackageFilePrefix = "doc-package-";
    public const string LegacyIndexFileName = "_index.json";

    public const string ZipPackageEntryName = "package.json";
    public const string ZipPagesFolder = "pages/";
    public const string ZipImagesFolder = "images/";
    public const string ZipDrawingsFolder = "drawings/";

    static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
    };

    public string GetSubfolderPath(string backupFolder)
        => Path.Combine(backupFolder, SubfolderName);

    /// <summary>Resolves the canonical <c>noted-{slug}.docp</c> path for <paramref name="package"/>, picking a numeric
    /// suffix if a different package already occupies the slug.</summary>
    public string GetPackagePath(string backupFolder, DocPackage package)
    {
        var folder = GetSubfolderPath(backupFolder);
        var slug = SlugifyPackageName(package.Name);
        var defaultPath = Path.Combine(folder, PackageFilePrefix + slug + PackageFileExtension);

        if (!Directory.Exists(folder))
            return defaultPath;

        if (!File.Exists(defaultPath) || PathOccupiedByPackage(defaultPath, package.Id))
            return defaultPath;

        for (int suffix = 2; suffix < 10000; suffix++)
        {
            var candidate = Path.Combine(folder, $"{PackageFilePrefix}{slug}-{suffix}{PackageFileExtension}");
            if (!File.Exists(candidate) || PathOccupiedByPackage(candidate, package.Id))
                return candidate;
        }
        return defaultPath;
    }

    /// <summary>Finds the existing <c>.docp</c> (or legacy <c>.json</c>) file whose <c>package.json</c> id matches
    /// <paramref name="packageId"/>. Returns null when no file owns that id.</summary>
    public string? FindPackagePath(string backupFolder, string packageId)
    {
        var folder = GetSubfolderPath(backupFolder);
        if (string.IsNullOrEmpty(packageId) || !Directory.Exists(folder))
            return null;

        foreach (var file in Directory.EnumerateFiles(folder, "*" + PackageFileExtension))
        {
            if (string.Equals(TryReadPackageIdFromZip(file), packageId, StringComparison.OrdinalIgnoreCase))
                return file;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*" + LegacyPackageFileExtension))
        {
            if (IsLegacyIndexFile(file))
                continue;
            var pkg = TryLoadLegacyJsonPackage(file);
            if (pkg != null && string.Equals(pkg.Id, packageId, StringComparison.OrdinalIgnoreCase))
                return file;
        }
        return null;
    }

    public void EnsureFolderExists(string backupFolder)
    {
        try { Directory.CreateDirectory(GetSubfolderPath(backupFolder)); }
        catch { /* best effort */ }
    }

    /// <summary>Loads all packages. Files that can't be read are left alone and added to
    /// <paramref name="unreadableFiles"/>.</summary>
    public List<DocPackage> LoadAllPackages(string backupFolder, List<string>? unreadableFiles = null)
    {
        var result = new List<DocPackage>();
        var folder = GetSubfolderPath(backupFolder);
        if (!Directory.Exists(folder))
            return result;

        var byId = new Dictionary<string, DocPackage>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(folder, "*" + PackageFileExtension)
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            var pkg = TryLoadDocPackageZip(file);
            if (pkg is null || string.IsNullOrEmpty(pkg.Id))
            {
                unreadableFiles?.Add(file);
                continue;
            }
            if (!byId.ContainsKey(pkg.Id))
                byId[pkg.Id] = pkg;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*" + LegacyPackageFileExtension)
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            if (IsLegacyIndexFile(file))
                continue;
            var pkg = TryLoadLegacyJsonPackage(file);
            if (pkg is null || string.IsNullOrEmpty(pkg.Id))
                continue;
            if (!byId.ContainsKey(pkg.Id))
                byId[pkg.Id] = pkg;
        }

        foreach (var pkg in byId.Values)
            result.Add(pkg);
        return result;
    }

    public void SavePackage(string backupFolder, DocPackage package)
    {
        if (string.IsNullOrEmpty(package.Id))
            return;
        EnsureFolderExists(backupFolder);

        var existingPath = FindPackagePath(backupFolder, package.Id);
        var desiredPath = GetPackagePath(backupFolder, package);

        bool isLegacyJsonExisting = existingPath != null
            && existingPath.EndsWith(LegacyPackageFileExtension, StringComparison.OrdinalIgnoreCase);

        if (existingPath != null
            && !isLegacyJsonExisting
            && !PathEquals(existingPath, desiredPath))
        {
            try
            {
                File.Move(existingPath, desiredPath, overwrite: false);
                existingPath = desiredPath;
            }
            catch
            {
                // Fall through; WritePackageZip will create at desiredPath and we'll delete existingPath after.
            }
        }

        WritePackageZip(desiredPath, package);

        if (existingPath != null
            && !PathEquals(existingPath, desiredPath)
            && File.Exists(existingPath))
        {
            try { File.Delete(existingPath); }
            catch { /* best effort */ }
        }

        DeleteLegacyIndexFileIfPresent(backupFolder);
    }

    public void DeletePackage(string backupFolder, string packageId)
    {
        if (string.IsNullOrEmpty(packageId))
            return;
        var path = FindPackagePath(backupFolder, packageId);
        if (path == null)
            return;
        try { File.Delete(path); }
        catch { /* best effort */ }
    }

    /// <summary>Reads an image entry stored under <c>images/{fileName}</c> inside the package's <c>.docp</c> zip.</summary>
    public byte[]? TryReadImage(string backupFolder, string packageId, string fileName)
    {
        if (string.IsNullOrEmpty(packageId) || string.IsNullOrEmpty(fileName))
            return null;
        var path = FindPackagePath(backupFolder, packageId);
        if (path == null || !path.EndsWith(PackageFileExtension, StringComparison.OrdinalIgnoreCase))
            return null;
        try
        {
            using var fs = File.OpenRead(path);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
            var entry = zip.GetEntry(ZipImagesFolder + fileName);
            if (entry == null)
                return null;
            using var entryStream = entry.Open();
            using var ms = new MemoryStream();
            entryStream.CopyTo(ms);
            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Returns true when the package zip contains an image entry with the given filename.</summary>
    public bool ImageExists(string backupFolder, string packageId, string fileName)
    {
        if (string.IsNullOrEmpty(packageId) || string.IsNullOrEmpty(fileName))
            return false;
        var path = FindPackagePath(backupFolder, packageId);
        if (path == null || !path.EndsWith(PackageFileExtension, StringComparison.OrdinalIgnoreCase))
            return false;
        try
        {
            using var fs = File.OpenRead(path);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
            return zip.GetEntry(ZipImagesFolder + fileName) != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Picks an image filename that doesn't yet exist inside the package zip.</summary>
    public string EnsureUniqueImageName(string backupFolder, string packageId, string desiredFileName)
    {
        if (string.IsNullOrEmpty(desiredFileName))
            return desiredFileName;

        var path = FindPackagePath(backupFolder, packageId);
        if (path == null || !path.EndsWith(PackageFileExtension, StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
            return desiredFileName;

        try
        {
            using var fs = File.OpenRead(path);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
            return ChooseUniqueImageName(zip, desiredFileName);
        }
        catch
        {
            return desiredFileName;
        }
    }

    /// <summary>Writes (or overwrites) <paramref name="bytes"/> as <c>images/{fileName}</c> inside the package zip.
    /// The zip must already exist (call <see cref="SavePackage"/> first if it doesn't).</summary>
    public void WriteImage(string backupFolder, string packageId, string fileName, byte[] bytes)
    {
        if (string.IsNullOrEmpty(packageId) || string.IsNullOrEmpty(fileName))
            return;
        var path = FindPackagePath(backupFolder, packageId);
        if (path == null || !path.EndsWith(PackageFileExtension, StringComparison.OrdinalIgnoreCase))
            return;

        UpdateZip(path, zip =>
        {
            zip.GetEntry(ZipImagesFolder + fileName)?.Delete();
            WriteZipEntryBytes(zip, ZipImagesFolder + fileName, bytes);
        });
    }

    /// <summary>Reads a drawing workspace JSON stored under <c>drawings/{fileName}</c> inside the package zip.</summary>
    public string? TryReadDrawing(string backupFolder, string packageId, string fileName)
    {
        if (string.IsNullOrEmpty(packageId) || string.IsNullOrEmpty(fileName))
            return null;
        var path = FindPackagePath(backupFolder, packageId);
        if (path == null || !path.EndsWith(PackageFileExtension, StringComparison.OrdinalIgnoreCase))
            return null;
        try
        {
            using var fs = File.OpenRead(path);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
            var entry = zip.GetEntry(ZipDrawingsFolder + fileName);
            if (entry == null)
                return null;
            using var entryStream = entry.Open();
            using var reader = new StreamReader(entryStream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Enumerates the names of every entry under the <c>drawings/</c> folder inside the
    /// package zip (without the folder prefix). Used by the drawing window's "time machine" to
    /// discover all saved versions sharing a base name. Returns an empty list on any failure.</summary>
    public List<string> EnumerateDrawingFileNames(string backupFolder, string packageId)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(packageId))
            return result;
        var path = FindPackagePath(backupFolder, packageId);
        if (path == null || !path.EndsWith(PackageFileExtension, StringComparison.OrdinalIgnoreCase))
            return result;
        try
        {
            using var fs = File.OpenRead(path);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
            foreach (var entry in zip.Entries)
            {
                if (entry.FullName.StartsWith(ZipDrawingsFolder, StringComparison.OrdinalIgnoreCase)
                    && entry.FullName.Length > ZipDrawingsFolder.Length)
                {
                    result.Add(entry.FullName.Substring(ZipDrawingsFolder.Length));
                }
            }
        }
        catch
        {
            // Defensive: a corrupt zip shouldn't crash the drawing window.
        }
        return result;
    }

    /// <summary>True when the package zip contains a drawing entry with the given filename.</summary>
    public bool DrawingExists(string backupFolder, string packageId, string fileName)
    {
        if (string.IsNullOrEmpty(packageId) || string.IsNullOrEmpty(fileName))
            return false;
        var path = FindPackagePath(backupFolder, packageId);
        if (path == null || !path.EndsWith(PackageFileExtension, StringComparison.OrdinalIgnoreCase))
            return false;
        try
        {
            using var fs = File.OpenRead(path);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
            return zip.GetEntry(ZipDrawingsFolder + fileName) != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Writes (or overwrites) <paramref name="json"/> as <c>drawings/{fileName}</c> inside the package zip.</summary>
    public void WriteDrawing(string backupFolder, string packageId, string fileName, string json)
    {
        if (string.IsNullOrEmpty(packageId) || string.IsNullOrEmpty(fileName))
            return;
        var path = FindPackagePath(backupFolder, packageId);
        if (path == null || !path.EndsWith(PackageFileExtension, StringComparison.OrdinalIgnoreCase))
            return;

        UpdateZip(path, zip =>
        {
            zip.GetEntry(ZipDrawingsFolder + fileName)?.Delete();
            WriteZipEntryText(zip, ZipDrawingsFolder + fileName, json);
        });
    }

    static void UpdateZip(string path, Action<ZipArchive> change)
        => SafeFile.Update(path, stream =>
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Update);
            change(zip);
        });

    /// <summary>Copies packages that are new or changed, for the cloud copy.</summary>
    /// <returns>Number of files copied.</returns>
    public int CopyChanged(string fromFolder, string toFolder)
        => CopyPackages(fromFolder, toFolder, keepReplaced: false);

    /// <summary>Copies all packages to a new backup folder. A different version that is already there is kept
    /// in <c>replaced</c>, and packages that only exist there are left as they are.</summary>
    public void CopyToNewFolder(string fromFolder, string toFolder)
    {
        CopyPackages(fromFolder, toFolder, keepReplaced: true);
        DeletedItems.CopyToNewFolder(GetDeletedFolderPath(fromFolder), GetDeletedFolderPath(toFolder));
    }

    string GetDeletedFolderPath(string backupFolder)
        => Path.Combine(GetSubfolderPath(backupFolder), DeletedItems.FolderName);

    /// <summary>Saves a page or section that is about to be deleted. Its images stay in the package. Throws
    /// when it can't be saved, and then it must not be deleted.</summary>
    public void SaveDeleted(string backupFolder, DeletedDocItem item)
        => DeletedItems.Save(GetDeletedFolderPath(backupFolder), item.DeletedUtc, item.Node.Id, item);

    /// <summary>Deleted pages and sections that can be restored, newest first.</summary>
    public List<(string Path, DeletedDocItem Item)> LoadDeleted(string backupFolder)
        => DeletedItems.Load<DeletedDocItem>(GetDeletedFolderPath(backupFolder), item => !string.IsNullOrEmpty(item.Node?.Id));

    int CopyPackages(string fromFolder, string toFolder, bool keepReplaced)
    {
        var source = GetSubfolderPath(fromFolder);
        if (!Directory.Exists(source))
            return 0;

        var target = GetSubfolderPath(toFolder);
        Directory.CreateDirectory(target);

        // File names follow the package names, so find the same package by its id: it may have been renamed,
        // and another package may have the name.
        var targetPathById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in PackageFiles(target))
        {
            if (TryReadPackageId(file) is { Length: > 0 } id)
                targetPathById.TryAdd(id, file);
        }

        var copied = 0;
        foreach (var file in PackageFiles(source))
        {
            var id = TryReadPackageId(file);
            string destination;
            if (!string.IsNullOrEmpty(id) && targetPathById.TryGetValue(id, out var existing)
                && string.Equals(Path.GetExtension(existing), Path.GetExtension(file), StringComparison.OrdinalIgnoreCase))
            {
                destination = existing;
            }
            else
            {
                destination = FreePath(target, Path.GetFileName(file), file);
            }

            if (File.Exists(destination) && SafeFile.SameContent(file, destination))
                continue;
            if (keepReplaced)
                ReplacedFiles.CopyKeepingReplaced(file, destination);
            else
                SafeFile.Copy(file, destination);
            copied++;
        }
        return copied;
    }

    static List<string> PackageFiles(string folder)
        => Directory.EnumerateFiles(folder, "*" + PackageFileExtension)
            .Concat(Directory.EnumerateFiles(folder, "*" + LegacyPackageFileExtension).Where(file => !IsLegacyIndexFile(file)))
            .OrderBy(file => file, StringComparer.Ordinal)
            .ToList();

    static string? TryReadPackageId(string file)
        => file.EndsWith(PackageFileExtension, StringComparison.OrdinalIgnoreCase)
            ? TryReadPackageIdFromZip(file)
            : TryLoadLegacyJsonPackage(file)?.Id;

    /// <summary>The path for the file name, with a number added when another file has it. A file with the same
    /// content counts as free, so a package that can't be read isn't copied again every time.</summary>
    static string FreePath(string folder, string fileName, string sourcePath)
    {
        var path = Path.Combine(folder, fileName);
        for (var suffix = 2; File.Exists(path) && !SafeFile.SameContent(sourcePath, path); suffix++)
        {
            path = Path.Combine(folder,
                $"{Path.GetFileNameWithoutExtension(fileName)}-{suffix}{Path.GetExtension(fileName)}");
        }
        return path;
    }

    static bool IsLegacyIndexFile(string filePath)
        => string.Equals(Path.GetFileName(filePath), LegacyIndexFileName, StringComparison.OrdinalIgnoreCase);

    static bool PathEquals(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }

    bool PathOccupiedByPackage(string filePath, string packageId)
    {
        var occupantId = TryReadPackageIdFromZip(filePath);
        return string.Equals(occupantId, packageId, StringComparison.OrdinalIgnoreCase);
    }

    static string? TryReadPackageIdFromZip(string filePath)
    {
        try
        {
            using var fs = File.OpenRead(filePath);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
            var entry = zip.GetEntry(ZipPackageEntryName);
            if (entry == null)
                return null;
            using var stream = entry.Open();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            using var doc = JsonDocument.Parse(reader.ReadToEnd());
            if (doc.RootElement.TryGetProperty("Id", out var idElement)
                && idElement.ValueKind == JsonValueKind.String)
            {
                return idElement.GetString();
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    static DocPackage? TryLoadLegacyJsonPackage(string filePath)
    {
        try
        {
            var pkg = JsonSerializer.Deserialize<DocPackage>(File.ReadAllText(filePath));
            if (pkg is null || string.IsNullOrEmpty(pkg.Id))
                return null;
            return pkg;
        }
        catch
        {
            return null;
        }
    }

    static DocPackage? TryLoadDocPackageZip(string filePath)
    {
        try
        {
            using var fs = File.OpenRead(filePath);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);

            var packageEntry = zip.GetEntry(ZipPackageEntryName);
            if (packageEntry == null)
                return null;

            DocPackage? pkg;
            using (var stream = packageEntry.Open())
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                pkg = JsonSerializer.Deserialize<DocPackage>(reader.ReadToEnd());
            }
            if (pkg == null || string.IsNullOrEmpty(pkg.Id))
                return null;

            FillNodeContentFromZip(pkg.Nodes, zip);
            return pkg;
        }
        catch
        {
            return null;
        }
    }

    static void FillNodeContentFromZip(IEnumerable<DocNode> nodes, ZipArchive zip)
    {
        foreach (var node in nodes)
        {
            if (node.Kind is DocNodeKind.Page or DocNodeKind.SubPage)
            {
                var pageEntry = zip.GetEntry(ZipPagesFolder + node.Id + ".md");
                if (pageEntry != null)
                {
                    using var s = pageEntry.Open();
                    using var r = new StreamReader(s, Encoding.UTF8);
                    node.Content = r.ReadToEnd();
                }
            }
            FillNodeContentFromZip(node.Children, zip);
        }
    }

    static void WritePackageZip(string path, DocPackage package)
    {
        var packageJson = JsonSerializer.Serialize(BuildSkeletonPackage(package), WriteOptions);

        var pageContents = new Dictionary<string, string>(StringComparer.Ordinal);
        CollectPageContents(package.Nodes, pageContents);

        if (!File.Exists(path))
        {
            WriteFreshZip(path, packageJson, pageContents);
            return;
        }

        try
        {
            UpdateZip(path, zip =>
            {
                zip.GetEntry(ZipPackageEntryName)?.Delete();
                WriteZipEntryText(zip, ZipPackageEntryName, packageJson);

                var orphanedPageEntries = zip.Entries
                    .Where(e => e.FullName.StartsWith(ZipPagesFolder, StringComparison.Ordinal))
                    .ToList();
                foreach (var orphan in orphanedPageEntries)
                    orphan.Delete();

                foreach (var (pageId, content) in pageContents)
                    WriteZipEntryText(zip, ZipPagesFolder + pageId + ".md", content ?? string.Empty);
            });
        }
        catch (InvalidDataException)
        {
            // The package is damaged. Its images may still be possible to get out, so keep it.
            File.Move(path, $"{path}.{DateTime.Now:yyyyMMdd_HHmmss_fff}.damaged");
            WriteFreshZip(path, packageJson, pageContents);
        }
    }

    static void WriteFreshZip(string path, string packageJson, Dictionary<string, string> pageContents)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteZipEntryText(zip, ZipPackageEntryName, packageJson);
            foreach (var (pageId, content) in pageContents)
                WriteZipEntryText(zip, ZipPagesFolder + pageId + ".md", content ?? string.Empty);
        }
        SafeFile.WriteAllBytes(path, ms.ToArray());
    }

    static void WriteZipEntryText(ZipArchive zip, string entryName, string text)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var s = entry.Open();
        using var w = new StreamWriter(s, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        w.Write(text);
    }

    static void WriteZipEntryBytes(ZipArchive zip, string entryName, byte[] bytes)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var s = entry.Open();
        s.Write(bytes, 0, bytes.Length);
    }

    static string ChooseUniqueImageName(ZipArchive zip, string desiredFileName)
    {
        if (zip.GetEntry(ZipImagesFolder + desiredFileName) == null)
            return desiredFileName;

        var baseName = Path.GetFileNameWithoutExtension(desiredFileName);
        var extension = Path.GetExtension(desiredFileName);
        for (int suffix = 1; suffix < 10000; suffix++)
        {
            var candidate = $"{baseName}-{suffix:00}{extension}";
            if (zip.GetEntry(ZipImagesFolder + candidate) == null)
                return candidate;
        }
        return desiredFileName;
    }

    static void CollectPageContents(IEnumerable<DocNode> nodes, Dictionary<string, string> contents)
    {
        foreach (var node in nodes)
        {
            if (node.Kind is DocNodeKind.Page or DocNodeKind.SubPage)
                contents[node.Id] = node.Content ?? string.Empty;
            CollectPageContents(node.Children, contents);
        }
    }

    /// <summary>Returns a copy of <paramref name="package"/> where Page/SubPage <c>Content</c> is cleared (stored separately).</summary>
    static DocPackage BuildSkeletonPackage(DocPackage package)
        => new()
        {
            Id = package.Id,
            Name = package.Name,
            CurrentNodeId = package.CurrentNodeId,
            Nodes = package.Nodes.Select(BuildSkeletonNode).ToList()
        };

    static DocNode BuildSkeletonNode(DocNode source)
        => new()
        {
            Id = source.Id,
            Name = source.Name,
            Kind = source.Kind,
            Content = source.Kind is DocNodeKind.Page or DocNodeKind.SubPage ? null : source.Content,
            Metadata = source.Metadata,
            Children = source.Children.Select(BuildSkeletonNode).ToList()
        };

    /// <summary>Filename-safe lowercase slug: invalid characters and whitespace collapse to single dashes; empty → "untitled".</summary>
    public static string SlugifyPackageName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "untitled";

        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (var c in name.Trim().ToLowerInvariant())
        {
            if (Array.IndexOf(invalid, c) >= 0 || char.IsWhiteSpace(c) || c == '.')
                sb.Append('-');
            else
                sb.Append(c);
        }
        var slug = sb.ToString();
        while (slug.Contains("--"))
            slug = slug.Replace("--", "-");
        slug = slug.Trim('-');
        return slug.Length == 0 ? "untitled" : slug;
    }

    void DeleteLegacyIndexFileIfPresent(string backupFolder)
    {
        var folder = GetSubfolderPath(backupFolder);
        var indexPath = Path.Combine(folder, LegacyIndexFileName);
        if (!File.Exists(indexPath))
            return;
        try { File.Delete(indexPath); }
        catch { /* best effort */ }
    }
}
