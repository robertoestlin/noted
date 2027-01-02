using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Noted;

/// <summary>Copies the saved notes to the cloud folder in the background, since that folder can be slow.</summary>
public partial class MainWindow
{
    private sealed record CloudCopyRequest(
        string BackupPath,
        string BackupFolder,
        string CloudFolder,
        bool IsManual,
        bool UsesOtherFolder,
        bool PersistCloudMetadata,
        bool? PlainTabsEnabledOverride,
        string? PlainTabsFolderOverride);

    private sealed record CloudCopyResult(bool Succeeded, string? Error, long SizeBytes, TimeSpan Elapsed, List<string> LogLines);

    private (CloudCopyRequest Request, Task<CloudCopyResult> Task)? _cloudCopy;

    private void StartCloudCopy(CloudCopyRequest request, bool wait)
    {
        // Open pages are read from the editors, so this can't be done in the background.
        SaveDirtyLongTermNotebooks();
        SaveDirtyDocPackages();

        var task = Task.Run(() => CopyToCloud(request));
        _cloudCopy = (request, task);
        if (wait)
        {
            WaitForCloudCopy();
            return;
        }

        // Background priority: typing goes first.
        task.ContinueWith(_ => Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (_cloudCopy?.Task == task)
                FinishCloudCopy(waited: false);
        }), TaskScheduler.Default);
    }

    /// <summary>Waits for a cloud copy that is still running, such as when Noted is closed.</summary>
    private void WaitForCloudCopy()
    {
        if (_cloudCopy is not { } copy)
            return;
        copy.Task.Wait();
        FinishCloudCopy(waited: true);
    }

    /// <summary>Runs in the background, so it must not touch the window, the tabs or the log.</summary>
    private CloudCopyResult CopyToCloud(CloudCopyRequest request)
    {
        var size = GetFileSizeBytesOrZero(request.BackupPath);
        var stopwatch = Stopwatch.StartNew();
        var logLines = new List<string>();
        try
        {
            if (!_backupService.TryCopyBackupToFolder(request.BackupPath, request.CloudFolder))
                return new CloudCopyResult(false, null, size, stopwatch.Elapsed, logLines);

            logLines.Add(CopyLongTermNotesAndDocumentationToCloud(request.BackupFolder, request.CloudFolder));
            var extraArtifacts = CopySelectedAdditionalBackupArtifacts(request.BackupFolder, request.CloudFolder);
            logLines.Add($"Cloud copying additional files - {extraArtifacts.ToLogLine()}");
            return new CloudCopyResult(true, null, size, stopwatch.Elapsed, logLines);
        }
        catch (Exception ex)
        {
            return new CloudCopyResult(false, ex.Message, size, stopwatch.Elapsed, logLines);
        }
    }

    private void FinishCloudCopy(bool waited)
    {
        if (_cloudCopy is not { } copy)
            return;
        _cloudCopy = null;

        var (request, task) = copy;
        var result = task.Result;
        var details = $"in {(long)result.Elapsed.TotalMilliseconds} ms. size={FormatSizeForLog(result.SizeBytes)}, "
                      + $"throughput={FormatThroughputForLog(result.SizeBytes, result.Elapsed)}. "
                      + $"source='{request.BackupPath}', target='{request.CloudFolder}', manualCloudSave={request.IsManual}";
        foreach (var line in result.LogLines)
            AppendAppLog(line);

        if (!result.Succeeded)
        {
            AppendAppLog($"Cloud copy completed with failure {details}{(result.Error == null ? "" : $": {result.Error}")}");
            if (result.Error != null)
                StatusAutoSave.Text = $"Cloud save failed: {result.Error}";
            return;
        }

        AppendAppLog($"Cloud copy completed successfully {details}");

        // The cloud folder may have been changed in Settings meanwhile, and the new one still needs its copy.
        if (request.UsesOtherFolder || string.Equals(request.CloudFolder, _cloudBackupFolder, StringComparison.OrdinalIgnoreCase))
        {
            _lastCloudSaveUtc = DateTime.UtcNow;
            // A save that waits for the copy marks the tabs as saved afterwards.
            _lastSaveIncludedCloudCopy = waited || !_docs.Values.Any(doc => doc.IsDirty);
            RefreshGlobalDirtyStatus();
            if (request.PersistCloudMetadata)
                SaveWindowSettings();
        }

        var plainEnabled = request.PlainTabsEnabledOverride
            ?? (_cloudSyncTabsPlainTextAlsoDuringCloudSave && _cloudSyncTabsPlainTextEnabled);
        var plainFolder = request.PlainTabsFolderOverride ?? _cloudSyncTabsPlainTextFolder;
        if (plainEnabled && !string.IsNullOrWhiteSpace(plainFolder) && TrySyncPlainTextTabsOutstreamCore(plainFolder))
            AppendAppLog($"Cloud plain-text tab sync completed. target='{plainFolder.Trim()}'");
    }
}
