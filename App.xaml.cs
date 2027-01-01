using System.Configuration;
using System.Data;
using System.Windows;
using Noted.Services;

namespace Noted;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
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

        AppTheme.Initialize();
        StartupUri = new Uri("MainWindow.xaml", UriKind.Relative);
        base.OnStartup(e);
    }
}

