using System.Windows;
using Wpf.Ui.Appearance;

namespace DefApps;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ApplicationThemeManager.ApplySystemTheme();

        bool startMinimized = e.Args.Any(a =>
            string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

        var mainWindow = new MainWindow(startMinimized);
        MainWindow = mainWindow;

        if (!startMinimized)
        {
            mainWindow.Show();
        }
        else
        {
            // Initialize background scanning and guard silently without showing the window
            mainWindow.InitializeInBackground();
        }
    }
}
