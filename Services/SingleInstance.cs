using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Noted.Services;

/// <summary>
/// Lets one Noted at a time use a notes folder, since two would overwrite each other's notes. Starting it
/// again shows the window that is already open. Copies with other folders (<c>--data</c>) are not affected.
/// </summary>
public static class SingleInstance
{
    public enum Result { Started, ShownInOther, OtherNotResponding }

    private const int AnyProcess = -1;

    // Kept until the program ends; Windows releases them then.
    private static Mutex? _mutex;
    private static EventWaitHandle? _showRequested;
    private static EventWaitHandle? _shown;

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    /// <param name="showWindow">Called on another thread when Noted is started again with the same folder.
    /// Call the action it is given when the window is shown. Leave it out when Noted is closing, and the new
    /// one starts as soon as this one has ended.</param>
    public static Result Start(string folder, Action<Action> showWindow)
    {
        var name = @"Local\Noted-" + FolderKey(folder);
        _mutex = new Mutex(initiallyOwned: false, name);
        _showRequested = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-show");
        _shown = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-shown");

        if (!TryTakeOver(TimeSpan.Zero))
        {
            _shown.Reset();
            AllowSetForegroundWindow(AnyProcess);
            _showRequested.Set();

            switch (WaitForOther(TimeSpan.FromSeconds(15)))
            {
                case 1: return Result.ShownInOther;
                case WaitHandle.WaitTimeout: return Result.OtherNotResponding;
            }

            // The other one closed while we waited. The request was meant for it.
            _showRequested.Reset();
        }

        ThreadPool.RegisterWaitForSingleObject(_showRequested, (_, _) => showWindow(() => _shown.Set()),
            null, Timeout.Infinite, executeOnlyOnce: false);
        return Result.Started;
    }

    private static bool TryTakeOver(TimeSpan timeout)
    {
        try { return _mutex!.WaitOne(timeout); }
        catch (AbandonedMutexException) { return true; }
    }

    /// <returns>0 when the other Noted has ended, 1 when it has shown its window.</returns>
    private static int WaitForOther(TimeSpan timeout)
    {
        try { return WaitHandle.WaitAny([_mutex!, _shown!], timeout); }
        catch (AbandonedMutexException) { return 0; }
    }

    private static string FolderKey(string folder)
    {
        var normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).ToUpperInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];
    }
}
