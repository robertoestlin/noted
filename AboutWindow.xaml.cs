using System.Windows;
using Noted.Services;

namespace Noted;

public partial class AboutWindow : Window
{
    public AboutWindow(string backupFolder)
    {
        InitializeComponent();
        VersionText.Text = $"Version {NotedAppVersion.Current}";
        FolderText.Text = $"Your notes are saved in {backupFolder}";
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
