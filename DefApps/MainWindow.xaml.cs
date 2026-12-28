using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using DefApps.Models;
using DefApps.Services;
using DefApps.ViewModels;
using Wpf.Ui.Controls;

namespace DefApps;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    private readonly TrayService _trayService;
    private bool _isExplicitExit;
    private bool _initialized;
    private bool _shownMinimizeHint;

    public MainWindow() : this(startMinimized: false)
    {
    }

    public MainWindow(bool startMinimized)
    {
        InitializeComponent();
        _viewModel = new MainViewModel();
        DataContext = _viewModel;

        _trayService = new TrayService(_viewModel.GuardEnabled);
        _trayService.OpenRequested += () => Dispatcher.Invoke(RestoreFromTray);
        _trayService.GuardToggleRequested += enabled => Dispatcher.Invoke(() => _viewModel.GuardEnabled = enabled);
        _trayService.ExitRequested += () => Dispatcher.Invoke(ExitApplication);

        _viewModel.GuardStateChanged += enabled => Dispatcher.Invoke(() => _trayService.UpdateGuardState(enabled));
        _viewModel.NotificationRequested += (title, msg, warn) =>
            Dispatcher.Invoke(() => _trayService.ShowNotification(title, msg, warn));

        if (!startMinimized)
            Loaded += MainWindow_Loaded;
    }

    public async void InitializeInBackground()
    {
        if (_initialized) return;
        _initialized = true;
        await _viewModel.RefreshCommand.ExecuteAsync(null);
        _viewModel.StartGuardIfEnabled();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= MainWindow_Loaded;
        if (_initialized) return;
        _initialized = true;
        await _viewModel.RefreshCommand.ExecuteAsync(null);
        _viewModel.StartGuardIfEnabled();
    }

    private void RestoreFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        if (!_initialized)
            InitializeInBackground();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_isExplicitExit && _viewModel.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            Hide();
            if (!_shownMinimizeHint)
            {
                _shownMinimizeHint = true;
                _trayService.ShowNotification(
                    "DefApps 已在后台守护",
                    "软件已最小化到右下角系统托盘，右键图标可随时暂停守护或退出。");
            }
            return;
        }

        base.OnClosing(e);
    }

    private void ExitApplication()
    {
        _isExplicitExit = true;
        _viewModel.Dispose();
        _trayService.Dispose();
        Application.Current.Shutdown();
    }

    private void CandidateComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox combo &&
            combo.Tag is FileAssociationItem item &&
            !item.SuppressSelectionChanged &&
            !item.IsBusy &&
            e.AddedItems.Count > 0 &&
            (combo.IsDropDownOpen || combo.IsKeyboardFocusWithin))
        {
            _viewModel.ApplyCandidateCommand.Execute(item);
        }
    }
}
