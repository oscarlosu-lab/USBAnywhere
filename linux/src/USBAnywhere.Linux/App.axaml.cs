using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Styling;
using USBAnywhere.Linux.ViewModels;
using USBAnywhere.Linux.Views;

namespace USBAnywhere.Linux;

public sealed class App : Application
{
    private MainWindow? _mainWindow;
    private MainViewModel? _viewModel;
    private TrayIcon? _trayIcon;
    private bool _isExiting;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _viewModel = new MainViewModel(onThemeChanged: ApplyTheme);
            ApplyTheme(_viewModel.IsDarkTheme);

            _mainWindow = new MainWindow(_viewModel);
            _mainWindow.Closing += OnMainWindowClosing;

            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.MainWindow = _mainWindow;

            SetupTrayIcon(desktop);

            if (!Program.StartMinimized)
            {
                _mainWindow.Show();
            }

            _ = _viewModel.InitializeAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ApplyTheme(bool isDark)
    {
        RequestedThemeVariant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;
    }

    private void OnMainWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!_isExiting && _viewModel?.MinimizeToTray == true && _mainWindow != null)
        {
            e.Cancel = true;
            _mainWindow.Hide();
            return;
        }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _viewModel?.Dispose();
            _trayIcon?.Dispose();
            desktop.Shutdown();
        }
    }

    private void SetupTrayIcon(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (_viewModel == null)
        {
            return;
        }

        try
        {
            var menu = new NativeMenu();

            var showItem = new NativeMenuItem(_viewModel.TrayShowLabel);
            showItem.Click += (_, _) => ToggleMainWindow();
            menu.Add(showItem);

            var scanItem = new NativeMenuItem(_viewModel.ScanLabel);
            scanItem.Click += async (_, _) => await _viewModel.ScanNetworkAsync();
            menu.Add(scanItem);

            var detachAllItem = new NativeMenuItem(_viewModel.DisconnectAllLabel);
            detachAllItem.Click += async (_, _) => await _viewModel.DetachAllAsync();
            menu.Add(detachAllItem);

            menu.Add(new NativeMenuItemSeparator());

            var quitItem = new NativeMenuItem(_viewModel.TrayQuitLabel);
            quitItem.Click += (_, _) =>
            {
                _isExiting = true;
                _viewModel?.Dispose();
                _trayIcon?.Dispose();
                _mainWindow?.Close();
                desktop.Shutdown();
            };
            menu.Add(quitItem);

            WindowIcon? icon = null;
            try
            {
                using var stream = AssetLoader.Open(new Uri("avares://USBAnywhere.Linux/Assets/icon.ico"));
                icon = new WindowIcon(stream);
            }
            catch
            {
                // Ignore missing icon in minimal headless setups
            }

            _trayIcon = new TrayIcon
            {
                Icon = icon,
                ToolTipText = "USBAnywhere",
                Menu = menu,
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) => ToggleMainWindow();
        }
        catch
        {
            // TrayIcon may be unavailable on minimal compositors without StatusNotifierItem
        }
    }

    private void ToggleMainWindow()
    {
        if (_mainWindow == null)
        {
            return;
        }

        if (_mainWindow.IsVisible)
        {
            _mainWindow.Hide();
        }
        else
        {
            _mainWindow.Show();
            _mainWindow.WindowState = WindowState.Normal;
            _mainWindow.Activate();
        }
    }
}
