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
        if (DataFolder.Error != null)
        {
            MessageBox.Show(DataFolder.Error, "Noted", MessageBoxButton.OK, MessageBoxImage.Error);
            Environment.Exit(1);
        }

        AppTheme.Initialize();
        base.OnStartup(e);
    }
}

