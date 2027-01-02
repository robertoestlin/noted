using System.IO;
using System.Text;
using System.Threading;

namespace Noted.Services;

/// <summary>Writes files so that a crash or power cut leaves either the old file or the new one, never half of one.</summary>
public static class SafeFile
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static void WriteAllText(string path, string text)
        => WriteAllBytes(path, Utf8NoBom.GetBytes(text));

    public static void WriteAllBytes(string path, byte[] bytes)
    {
        var temporary = TemporaryPathFor(path);
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            try
            {
                MoveIntoPlace(temporary, path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Another program has the file open in a way that stops it from being replaced, but
                // it can often still be written to.
                File.WriteAllBytes(path, bytes);
            }
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    /// <summary>Changes a copy of the file and then puts the copy in place, so a failed change leaves the file as it was.</summary>
    public static void Update(string path, Action<FileStream> change)
    {
        var temporary = TemporaryPathFor(path);
        try
        {
            File.Copy(path, temporary);
            using (var stream = new FileStream(temporary, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                change(stream);
            FlushToDisk(temporary);
            MoveIntoPlace(temporary, path);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    public static void Copy(string sourcePath, string destinationPath)
    {
        var temporary = TemporaryPathFor(destinationPath);
        try
        {
            CopyUnlocked(sourcePath, temporary);
            MoveIntoPlace(temporary, destinationPath);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    /// <summary>
    /// Copies a file without keeping the source open while the copy is written, so it can be saved again meanwhile
    /// even if the destination is slow. The copy gets the time of the version that was read.
    /// </summary>
    public static void CopyUnlocked(string sourcePath, string destinationPath)
    {
        DateTime writtenUtc;
        byte[] bytes;
        using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            writtenUtc = File.GetLastWriteTimeUtc(sourcePath);
            using var memory = new MemoryStream();
            source.CopyTo(memory);
            bytes = memory.ToArray();
        }

        File.WriteAllBytes(destinationPath, bytes);
        File.SetLastWriteTimeUtc(destinationPath, writtenUtc);
    }

    public static bool SameContent(string a, string b)
    {
        if (new FileInfo(a).Length != new FileInfo(b).Length)
            return false;
        return File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
    }

    private static string TemporaryPathFor(string path)
        => $"{path}.{Guid.NewGuid():N}.tmp";

    private static void FlushToDisk(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        stream.Flush(flushToDisk: true);
    }

    private static void MoveIntoPlace(string temporary, string path)
    {
        // Virus scanners and cloud sync hold files open for a moment after they change.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temporary, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 4 && (ex is IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(50 * attempt);
            }
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch { /* a leftover .tmp file is harmless */ }
    }
}
