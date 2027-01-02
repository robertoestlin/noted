using System.Diagnostics;
using System.IO;

namespace Noted.Services;

/// <summary>
/// Logs when Noted starts, closes and crashes. A run that logged neither a close nor a crash was killed or
/// lost power, and is reported the next time Noted starts.
/// </summary>
public static class RunLog
{
    public const string FileName = "noted.log";

    private const string StartupPrefix = "Noted startup:";
    private const string ClosedPrefix = "Noted closed:";
    private const string CrashedPrefix = "Noted crashed:";

    // Runs without it are from versions that didn't log when they closed.
    private const string ProcessIdField = " pid=";

    // "[yyyy-MM-dd HH:mm:ss.fff] "
    private const int MessageStart = 26;

    private static string? _startupFolder;
    private static bool _windowsIsEnding;

    public static void Started(string folder, string details)
    {
        if (FindUnfinishedRun(folder) is { } startedAt)
            AppLogAppendService.AppendLine(folder, FileName,
                $"Previous run ended unexpectedly: started {startedAt}, no close was logged");

        _startupFolder = folder;
        AppLogAppendService.AppendLine(folder, FileName,
            $"{StartupPrefix} {details}{ProcessIdField}{Environment.ProcessId}");
    }

    /// <summary>Windows is signing out or shutting down, so that is why Noted closes next.</summary>
    public static void WindowsIsEnding() => _windowsIsEnding = true;

    public static void Closed(string folder)
    {
        var reason = _windowsIsEnding ? "windows-shutdown" : "user";
        Append(folder, $"{ClosedPrefix} reason={reason} uptime={Uptime()}");
    }

    public static void Crashed(object error)
        => Append(_startupFolder ?? DataFolder.Current, $"{CrashedPrefix} uptime={Uptime()} {error}");

    /// <summary>The folder can be changed while Noted runs. The log that has the startup must have the end too.</summary>
    private static void Append(string folder, string message)
    {
        AppLogAppendService.AppendLine(folder, FileName, message);
        if (_startupFolder != null && !string.Equals(_startupFolder, folder, StringComparison.OrdinalIgnoreCase))
            AppLogAppendService.AppendLine(_startupFolder, FileName, message);
    }

    private static string Uptime()
    {
        using var process = Process.GetCurrentProcess();
        var uptime = DateTime.Now - process.StartTime;
        return $"{(int)uptime.TotalHours:00}:{uptime.Minutes:00}:{uptime.Seconds:00}";
    }

    /// <returns>When the last run started, if it logged no end.</returns>
    private static string? FindUnfinishedRun(string folder)
    {
        try
        {
            var path = Path.Combine(folder, FileName);
            if (!File.Exists(path))
                return null;

            string? startedAt = null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                if (line.Length <= MessageStart || line[0] != '[')
                    continue;

                var message = line.AsSpan(MessageStart);
                if (message.StartsWith(StartupPrefix))
                    startedAt = message.Contains(ProcessIdField, StringComparison.Ordinal) ? line[1..20] : null;
                else if (message.StartsWith(ClosedPrefix) || message.StartsWith(CrashedPrefix))
                    startedAt = null;
            }

            return startedAt;
        }
        catch
        {
            // Logging is best effort; never block startup.
            return null;
        }
    }
}
