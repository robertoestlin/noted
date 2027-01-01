using System.IO;

namespace Noted.Services;

/// <summary>Used when notes move to another backup folder that may already have notes in it.</summary>
public static class ReplacedFiles
{
    public const string FolderName = "replaced";

    /// <summary>Copies a file. If another version is already there, it is first moved to <c>replaced</c> beside it.</summary>
    public static void CopyKeepingReplaced(string sourcePath, string destinationPath)
    {
        var folder = Path.GetDirectoryName(destinationPath)!;
        Directory.CreateDirectory(folder);
        if (File.Exists(destinationPath))
        {
            if (SafeFile.SameContent(sourcePath, destinationPath))
                return;

            var replacedFolder = Path.Combine(folder, FolderName);
            Directory.CreateDirectory(replacedFolder);
            var name = $"{DateTime.Now:yyyyMMdd_HHmmss_fff}-{Path.GetFileName(destinationPath)}";
            File.Copy(destinationPath, Path.Combine(replacedFolder, name));
        }
        SafeFile.Copy(sourcePath, destinationPath);
    }
}
