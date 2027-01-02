using System.Configuration;
using System.Data;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Noted.Services;

namespace Noted;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    private const int SwRestore = 9;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    private bool _mainWindowClosing;

    protected override void OnStartup(StartupEventArgs e)
    {
        if (DrawingCommand.IsRequested(e.Args))
        {
            base.OnStartup(e);
            DrawingCommandRunner.Run(this, e.Args);
            return;
        }

        if (DataFolder.Error != null)
        {
            MessageBox.Show(DataFolder.Error, "Noted", MessageBoxButton.OK, MessageBoxImage.Error);
            Environment.Exit(1);
        }

        switch (SingleInstance.Start(DataFolder.Current, ShowOpenWindow))
        {
            case SingleInstance.Result.ShownInOther:
                Environment.Exit(0);
                return;
            case SingleInstance.Result.OtherNotResponding:
                MessageBox.Show("Noted is already running with these notes, but it doesn't respond.\n\nClose it and try again.",
                    "Noted", MessageBoxButton.OK, MessageBoxImage.Warning);
                Environment.Exit(1);
                return;
        }

        // Only logged; Noted still ends.
        AppDomain.CurrentDomain.UnhandledException += (_, args) => RunLog.Crashed(args.ExceptionObject);
        SessionEnding += (_, _) => RunLog.WindowsIsEnding();

        AppTheme.Initialize();
        StartupUri = new Uri("MainWindow.xaml", UriKind.Relative);
        base.OnStartup(e);
    }

    /// <summary>From here on, starting Noted again waits for this one to end instead of showing its window.</summary>
    public void MainWindowIsClosing() => _mainWindowClosing = true;

    private void ShowOpenWindow(Action shown)
        => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (_mainWindowClosing)
                return;
            if (MainWindow is { } window)
            {
                var handle = new WindowInteropHelper(window).Handle;
                if (handle != IntPtr.Zero)
                {
                    if (IsIconic(handle))
                        ShowWindow(handle, SwRestore);
                    SetForegroundWindow(handle);
                }
            }
            shown();
        });
}

