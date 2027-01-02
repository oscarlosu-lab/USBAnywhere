// ═══════════════════════════════════════════════════════════════════════════════
// USBAnywhere - USB/IP Client for Windows
// Copyright (c) 2025-2026 SnakeFoxu (OscarLosu) - https://github.com/oscarlosu-lab/USBAnywhere
// Licensed under GPL v3 - See LICENSE file
// ═══════════════════════════════════════════════════════════════════════════════

using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using Forms = System.Windows.Forms;

namespace USBAnywhere;

/// <summary>
/// MainWindow - USB/IP Manager
/// Created by SnakeFoxu (OscarLosu) (OscarLosu) (OscarLosu) - github.com/oscarlosu-lab
/// </summary>
public partial class MainWindow : Window
{
    // Services — injected via DI constructor
    private readonly ILocalizationService _localization;
    private readonly IConfigService _config;
    private readonly INetworkScanner _networkScanner;
    private readonly IUsbipService _usbip;
    private readonly IDriverService _drivers;
    private readonly IFavoritesService _favorites;
    private readonly IUpdateService _updates;
    private readonly IVpnService _vpn;
    private readonly IUsbIdsService _usbIds;
    private readonly IConnectionMonitorService _connectionMonitor;
    private readonly INotificationService _notificationService;
    private readonly IEnvironmentService? _env;

    // TrayIcon
    private Forms.NotifyIcon? _trayIcon;

    // State
    private string _currentLanguage = "es";
    private string _currentTheme = "dark";
    private string _currentReceiveMode = "low-latency";
    private record LogEntry(DateTime Timestamp, string Type, string? Key, object[] Args, string? RawMessage);
    private record SuspendedDeviceState(string ServerIP, string BusId, string Description, string VendorId, string ProductId, string ReceiveMode);
    private readonly List<LogEntry> _logEntries = new();
    private readonly List<SuspendedDeviceState> _suspendedDevices = new();
    private readonly object _resumeLock = new();
    private CancellationTokenSource? _resumeCts;
    private Task _resumeTask = Task.CompletedTask;
    private Forms.ToolStripMenuItem? _trayScanItem;
    private Forms.ToolStripMenuItem? _trayDisconnectAllItem;
    private Forms.ToolStripMenuItem? _trayStartMinimizedItem;
    private Forms.ToolStripMenuItem? _trayStartWithWindowsItem;
    private Forms.ToolStripMenuItem? _trayNotificationsItem;
    private Forms.ToolStripMenuItem? _trayAutoDetachOnSleepItem;
    private Forms.ToolStripMenuItem? _trayAutoCheckUpdatesItem;
    private Forms.ToolStripMenuItem? _trayShowItem;
    private Forms.ToolStripMenuItem? _trayExitItem;
    private UpdateInfo? _pendingUpdate;
    private System.Windows.Threading.DispatcherTimer? _updateCheckTimer;
    private bool _autoScanStarted;
    private bool _isFirstStartup = true;
    private CancellationTokenSource? _vhciListenerCts;
    private Task? _vhciListenerTask;
    private bool _driverInstalledThisSession;
    private int _shutdownStarted;
    private readonly SemaphoreSlim _driverOpLock = new(1, 1);
    private long _vhciRefreshVersion;
    private readonly List<string> _availableSubnets = new();
    private readonly SemaphoreSlim _disconnectAllLock = new(1, 1);
    private readonly StreamingSessionMonitor _streamMonitor = new();
    private readonly SessionIsolationService _sessionIsolation = new();
    private readonly HashSet<int> _streamAttachedPorts = new();
    private System.Windows.Threading.DispatcherTimer? _streamPollTimer;
    private int _releasePollTickCounter;
    private int _releasePollRunning;
    private int _outgoingReleasePollRunning;
    private readonly CancellationTokenSource _windowClosingCts = new();
    private readonly ReleaseRequestTracker _outgoingReleaseTracker = new();
    private readonly HashSet<string> _handledReleaseRequestIds = new(StringComparer.OrdinalIgnoreCase);
    private LocalControlApiService? _localApi;

    // IPC Events & Global Win32 Hotkey (Ctrl+Alt+D / CLI --disconnect-all)
    private EventWaitHandle? _disconnectAllEvent;
    private EventWaitHandle? _gracefulExitEvent;
    private RegisteredWaitHandle? _disconnectAllWaitHandle;
    private RegisteredWaitHandle? _gracefulExitWaitHandle;
    private CancellationTokenSource? _ipcPipeCts;
    private HwndSource? _hwndSource;
    private bool _hotkeyRegistered;
    private const int HOTKEY_ID_DISCONNECT_ALL = 0x534B;
    private const int WM_HOTKEY = 0x0312;
    private const int WM_POWERBROADCAST = 0x0218;
    private const int PBT_APMRESUMEAUTOMATIC = 0x0012;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public MainWindow(
        ILocalizationService localization,
        IConfigService config,
        INetworkScanner networkScanner,
        IUsbipService usbip,
        IDriverService drivers,
        IFavoritesService favorites,
        IUpdateService updates,
        IVpnService vpn,
        IUsbIdsService usbIds,
        IConnectionMonitorService connectionMonitor,
        INotificationService? notificationService = null,
        IEnvironmentService? env = null)
    {
        _localization = localization;
        _config = config;
        _networkScanner = networkScanner;
        _usbip = usbip;
        _drivers = drivers;
        _favorites = favorites;
        _updates = updates;
        _vpn = vpn;
        _usbIds = usbIds;
        _connectionMonitor = connectionMonitor;
        _notificationService = notificationService ?? new NotificationService(_config);
        _env = env;

        InitializeComponent();

        // Subscribe to connection events
        _connectionMonitor.ConnectionLost += OnConnectionLost;
        _connectionMonitor.ConnectionRestored += OnConnectionRestored;
        _connectionMonitor.DisconnectedByOwner += OnDisconnectedByOwner;
        _connectionMonitor.StreamActiveProvider = () => _streamMonitor.IsStreamActive;
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnSystemPowerModeChanged;

        // Load config and apply language + theme
        LoadConfiguration();
        ApplyTheme(_currentTheme);
        UpdateUITexts();

        // Check driver status asynchronously
        CheckDriverStatus();

        // Initialize system tray icon
        InitializeTrayIcon();

        // Register TreeView double-click event for connect/disconnect
        treeDevices.MouseDoubleClick += TreeDevices_MouseDoubleClick;

        // Log startup
        AddLocalizedLog("Info", "log_app_start");
        WarnAboutUsbConflicts();

        // Load favorites on startup
        LoadFavorites();

        // Start local HTTP control API if enabled
        InitializeLocalControlApi();

        // Initialize IPC events and global Win32 hotkey (works even when started minimized)
        InitializeIpcAndHotkey();

        // Keyboard fallback when window has focus (Ctrl+Shift+D / Ctrl+Alt+D)
        PreviewKeyDown += MainWindow_PreviewKeyDown;

        // Auto-scan network on startup
        Loaded += async (s, e) => await EnsureStartedAsync();
    }

    /// <summary>
    /// Ensure right-clicking a TreeViewItem selects it before opening ContextMenu.
    /// </summary>
    private void TreeDevices_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        while (source != null && source is not TreeViewItem)
        {
            source = VisualTreeHelper.GetParent(source);
        }

        if (source is TreeViewItem item)
        {
            item.IsSelected = true;
            item.Focus();
        }
    }

    private void TreeDevices_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        while (source != null && source is not TreeViewItem)
        {
            source = VisualTreeHelper.GetParent(source);
        }

        if (source is TreeViewItem clickedItem)
        {
            clickedItem.IsSelected = true;
        }

        var node = treeDevices.SelectedItem as TreeViewItem;
        var kind = TreeNodeKind.RootOrEmpty;
        bool isConnected = false;
        bool isFavorite = false;
        string? attachMode = null;

        if (node != null)
        {
            if (node.Tag is UsbDevice dev)
            {
                kind = TreeNodeKind.AvailableDevice;
                var resolvedIp = ResolveNodeServerIp(node, dev.ServerIP);
                isConnected = IsDeviceInConnectedNode(resolvedIp, dev.BusId);
                var fav = _favorites.GetFavorites().FirstOrDefault(f =>
                    string.Equals(f.ServerIP, resolvedIp, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(f.BusId, dev.BusId, StringComparison.OrdinalIgnoreCase));
                isFavorite = fav != null;
                attachMode = fav?.AttachMode;
            }
            else if (node.Tag is ConnectedDevice cd)
            {
                kind = TreeNodeKind.ConnectedDevice;
                isConnected = true;
                var fav = _favorites.GetFavorites().FirstOrDefault(f =>
                    string.Equals(f.ServerIP, cd.ServerIP, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(f.BusId, cd.BusId, StringComparison.OrdinalIgnoreCase));
                isFavorite = fav != null;
                attachMode = fav?.AttachMode;
            }
            else if (node.Tag is FavoriteDevice fav)
            {
                kind = TreeNodeKind.FavoriteDevice;
                isConnected = IsDeviceInConnectedNode(fav.ServerIP, fav.BusId);
                isFavorite = true;
                attachMode = fav.AttachMode;
            }
            else if (node.Parent == nodeHubs)
            {
                kind = TreeNodeKind.Server;
            }
        }

        bool isInUseByOther = (treeDevices.SelectedItem as TreeViewItem)?.Tag is UsbDevice uDevOcc && uDevOcc.InUseByOther && !isConnected;
        var vis = ContextMenuVisibilityResolver.Resolve(kind, isConnected, isFavorite, attachMode, isInUseByOther);
        menuConnect.Visibility = vis.ShowConnect ? Visibility.Visible : Visibility.Collapsed;
        menuDisconnect.Visibility = vis.ShowDisconnect ? Visibility.Visible : Visibility.Collapsed;
        menuRequestRelease.Visibility = vis.ShowRequestRelease ? Visibility.Visible : Visibility.Collapsed;
        menuAddFavorite.Visibility = vis.ShowAddFavorite ? Visibility.Visible : Visibility.Collapsed;
        menuRemoveFavorite.Visibility = vis.ShowRemoveFavorite ? Visibility.Visible : Visibility.Collapsed;
        menuAttachMode.Visibility = vis.ShowAttachMode ? Visibility.Visible : Visibility.Collapsed;
        menuRemoveServer.Visibility = vis.ShowRemoveServer ? Visibility.Visible : Visibility.Collapsed;
        menuProperties.Visibility = vis.ShowProperties ? Visibility.Visible : Visibility.Collapsed;
        menuRename.Visibility = vis.ShowRename ? Visibility.Visible : Visibility.Collapsed;
        menuSetSerial.Visibility = vis.ShowSetSerial ? Visibility.Visible : Visibility.Collapsed;
        menuToggleKernelPersist.Visibility = vis.ShowToggleKernelPersist ? Visibility.Visible : Visibility.Collapsed;
        menuStopAttachRetries.Visibility = vis.ShowStopAttachRetries ? Visibility.Visible : Visibility.Collapsed;
        menuConfigureHubPorts.Visibility = vis.ShowConfigureHubPorts ? Visibility.Visible : Visibility.Collapsed;
        menuExportDiagnostics.Visibility = vis.ShowExportDiagnostics ? Visibility.Visible : Visibility.Collapsed;

        sepConnect.Visibility = vis.ShowSepConnect ? Visibility.Visible : Visibility.Collapsed;
        sepFavorite.Visibility = vis.ShowSepFavorite ? Visibility.Visible : Visibility.Collapsed;
        sepTools.Visibility = vis.ShowSepTools ? Visibility.Visible : Visibility.Collapsed;

        menuAttachAlways.IsChecked = string.Equals(vis.CheckedAttachMode, "always", StringComparison.OrdinalIgnoreCase);
        menuAttachStream.IsChecked = string.Equals(vis.CheckedAttachMode, "only-during-stream", StringComparison.OrdinalIgnoreCase);
        menuAttachManual.IsChecked = string.Equals(vis.CheckedAttachMode, "manual", StringComparison.OrdinalIgnoreCase);

        FavoriteDevice? selectedFav = (treeDevices.SelectedItem as TreeViewItem)?.Tag as FavoriteDevice;
        if (selectedFav == null && (treeDevices.SelectedItem as TreeViewItem)?.Tag is UsbDevice selDev)
        {
            selectedFav = _favorites.GetFavorites().FirstOrDefault(f =>
                string.Equals(f.ServerIP, selDev.ServerIP, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(f.BusId, selDev.BusId, StringComparison.OrdinalIgnoreCase));
        }
        else if (selectedFav == null && (treeDevices.SelectedItem as TreeViewItem)?.Tag is ConnectedDevice selCd)
        {
            selectedFav = _favorites.GetFavorites().FirstOrDefault(f =>
                string.Equals(f.ServerIP, selCd.ServerIP, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(f.BusId, selCd.BusId, StringComparison.OrdinalIgnoreCase));
        }
        menuMatchVidPid.Visibility = (vis.ShowAttachMode && selectedFav != null && !string.IsNullOrWhiteSpace(selectedFav.HardwareId))
            ? Visibility.Visible
            : Visibility.Collapsed;
        menuMatchVidPid.IsChecked = selectedFav?.MatchByHardwareId == true;
    }

    /// <summary>
    /// Initialize system tray icon with context menu
    /// </summary>
    private void InitializeTrayIcon()
    {
        try
        {
            _trayIcon = new Forms.NotifyIcon
            {
                Text = "USBAnywhere - Virtual USB over IP",
                Visible = true
            };

            Icon? loadedIcon = null;

            // 1. Try embedded WPF pack resource first (works in single-file publish & installer)
            try
            {
                var resInfo = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/icon.ico"));
                if (resInfo?.Stream != null)
                {
                    using var s = resInfo.Stream;
                    loadedIcon = new Icon(s, Forms.SystemInformation.SmallIconSize);
                }
            }
            catch (Exception ignoreEx) { System.Diagnostics.Debug.WriteLine($"[MainWindow.xaml.cs] {ignoreEx.Message}"); }

            // 2. Fallback to Assets/icon.ico on disk
            if (loadedIcon == null)
            {
                var iconPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "icon.ico");
                if (System.IO.File.Exists(iconPath))
                {
                    using var iconStream = new System.IO.FileStream(iconPath, System.IO.FileMode.Open, System.IO.FileAccess.Read);
                    loadedIcon = new Icon(iconStream, Forms.SystemInformation.SmallIconSize);
                }
            }

            // 3. Fallback to executable's associated Win32 icon
            if (loadedIcon == null && !string.IsNullOrEmpty(Environment.ProcessPath) && File.Exists(Environment.ProcessPath))
            {
                try { loadedIcon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath); } catch (Exception ignoreEx) { System.Diagnostics.Debug.WriteLine($"[MainWindow.xaml.cs] {ignoreEx.Message}"); }
            }

            _trayIcon.Icon = loadedIcon ?? System.Drawing.SystemIcons.Application;

            // Create context menu
            var trayMenu = new Forms.ContextMenuStrip();

            _trayScanItem = new Forms.ToolStripMenuItem(_localization.GetText("tray_scan", _currentLanguage));
            _trayScanItem.Click += (s, e) => Dispatcher.Invoke(() => BtnScan_Click(this, new RoutedEventArgs()));
            trayMenu.Items.Add(_trayScanItem);

            _trayDisconnectAllItem = new Forms.ToolStripMenuItem(_localization.GetText("tray_disconnect_all", _currentLanguage));
            _trayDisconnectAllItem.Click += async (s, e) => await Dispatcher.InvokeAsync(() => DisconnectAllDevicesFromHotkeyOrCliAsync("Tray"));
            trayMenu.Items.Add(_trayDisconnectAllItem);

            trayMenu.Items.Add(new Forms.ToolStripSeparator());

            _trayStartMinimizedItem = new Forms.ToolStripMenuItem(_localization.GetText("tray_start_minimized", _currentLanguage))
            {
                CheckOnClick = true,
                Checked = _config.Load().StartMinimized
            };
            _trayStartMinimizedItem.Click += (s, e) =>
            {
                var cfg = _config.Load();
                cfg.StartMinimized = _trayStartMinimizedItem.Checked;
                _config.Save(cfg);
                Dispatcher.Invoke(() => chkStartMinimized.IsChecked = cfg.StartMinimized);
            };
            trayMenu.Items.Add(_trayStartMinimizedItem);

            _trayStartWithWindowsItem = new Forms.ToolStripMenuItem(_localization.GetText("tray_start_windows", _currentLanguage))
            {
                CheckOnClick = true,
                Checked = _config.Load().StartWithWindows || ClientStartupService.IsRegistered()
            };
            _trayStartWithWindowsItem.Click += (s, e) =>
            {
                bool enable = _trayStartWithWindowsItem.Checked;
                bool ok = enable ? ClientStartupService.Register() : ClientStartupService.Unregister();
                if (!ok)
                {
                    _trayStartWithWindowsItem.Checked = !enable;
                    return;
                }
                var cfg = _config.Load();
                cfg.StartWithWindows = enable;
                _config.Save(cfg);
            };
            trayMenu.Items.Add(_trayStartWithWindowsItem);

            _trayNotificationsItem = new Forms.ToolStripMenuItem(_localization.GetText("tray_notifications", _currentLanguage))
            {
                CheckOnClick = true,
                Checked = _config.Load().ShowNotifications
            };
            _trayNotificationsItem.Click += (s, e) =>
            {
                var cfg = _config.Load();
                cfg.ShowNotifications = _trayNotificationsItem.Checked;
                _config.Save(cfg);
            };
            trayMenu.Items.Add(_trayNotificationsItem);

            _trayAutoDetachOnSleepItem = new Forms.ToolStripMenuItem(_localization.GetText("tray_auto_detach_sleep", _currentLanguage))
            {
                CheckOnClick = true,
                Checked = _config.Load().AutoDetachOnSleep
            };
            _trayAutoDetachOnSleepItem.Click += (s, e) =>
            {
                var cfg = _config.Load();
                cfg.AutoDetachOnSleep = _trayAutoDetachOnSleepItem.Checked;
                _config.Save(cfg);
                Dispatcher.Invoke(() => chkAutoDetachOnSleep.IsChecked = cfg.AutoDetachOnSleep);
            };
            trayMenu.Items.Add(_trayAutoDetachOnSleepItem);

            _trayAutoCheckUpdatesItem = new Forms.ToolStripMenuItem(_localization.GetText("chk_auto_check_updates", _currentLanguage))
            {
                CheckOnClick = true,
                Checked = _config.Load().AutoCheckUpdates
            };
            _trayAutoCheckUpdatesItem.Click += (s, e) =>
            {
                var cfg = _config.Load();
                cfg.AutoCheckUpdates = _trayAutoCheckUpdatesItem.Checked;
                _config.Save(cfg);
            };
            trayMenu.Items.Add(_trayAutoCheckUpdatesItem);

            trayMenu.Items.Add(new Forms.ToolStripSeparator());

            _trayShowItem = new Forms.ToolStripMenuItem(_localization.GetText("tray_show", _currentLanguage));
            _trayShowItem.Click += (s, e) => Dispatcher.Invoke(() => ShowWindow());
            trayMenu.Items.Add(_trayShowItem);

            trayMenu.Items.Add(new Forms.ToolStripSeparator());

            _trayExitItem = new Forms.ToolStripMenuItem(_localization.GetText("tray_exit", _currentLanguage));
            _trayExitItem.Click += async (s, e) => await Dispatcher.InvokeAsync(GracefulShutdownAsync);
            trayMenu.Items.Add(_trayExitItem);

            _trayIcon.ContextMenuStrip = trayMenu;

            if (_notificationService is NotificationService ns)
            {
                ns.SetFallbackIcon(_trayIcon);
            }

            // Double-click to show window
            _trayIcon.DoubleClick += (s, e) => Dispatcher.Invoke(() => ShowWindow());
        }
        catch (Exception ex)
        {
            AddLocalizedLog("Warning", "log_tray_init_error", ex.Message);
        }
    }

    /// <summary>
    /// Show the main window from tray
    /// </summary>
    private void ShowWindow()
    {
        _isFirstStartup = false;
        Show();
        WindowState = WindowState.Normal;
        Activate();

        if (nodeHubs.Items.Count == 0)
        {
            if (!string.IsNullOrEmpty(txtServerIP.Text))
            {
                Dispatcher.InvokeAsync(() => BtnList_Click(this, new RoutedEventArgs()));
            }
            else
            {
                Dispatcher.InvokeAsync(() => BtnScan_Click(this, new RoutedEventArgs()));
            }
        }
    }

    /// <summary>
    /// Override minimize to minimize to tray instead
    /// </summary>
    protected override void OnStateChanged(EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
        {
            var config = _config.Load();
            if (config.MinimizeToTray)
            {
                Hide();
                if (!_isFirstStartup)
                {
                    ShowNotification(_localization.GetText("title_main", _currentLanguage),
                                   _localization.GetText("tray_minimized", _currentLanguage),
                                   Forms.ToolTipIcon.Info);
                }
                _isFirstStartup = false;
            }
        }
        base.OnStateChanged(e);
    }

    /// <summary>
    /// Show notification - uses native Windows Toast via NotificationService with fallback to BalloonTip/Popup
    /// </summary>
    private void ShowNotification(string title, string message, Forms.ToolTipIcon icon = Forms.ToolTipIcon.Info)
    {
        var notifType = icon switch
        {
            Forms.ToolTipIcon.Error => NotificationType.Error,
            Forms.ToolTipIcon.Warning => NotificationType.Warning,
            _ => NotificationType.Info
        };

        _notificationService.ShowNotification(title, message, notifType);

        if (WindowState == WindowState.Minimized || !IsVisible)
        {
            return;
        }

        toastTitle.Text = icon switch
        {
            Forms.ToolTipIcon.Error => $"❌ {title}",
            Forms.ToolTipIcon.Warning => $"⚠️ {title}",
            _ => $"✅ {title}"
        };
        toastMessage.Text = message;

        toastPopup.Visibility = Visibility.Visible;
        var fadeIn = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150));
        toastPopup.BeginAnimation(OpacityProperty, fadeIn);

        var timer = new System.Timers.Timer(1500) { AutoReset = false };
        timer.Elapsed += (s, e) =>
        {
            Dispatcher.Invoke(() =>
            {
                var fadeOut = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200));
                fadeOut.Completed += (s2, e2) => toastPopup.Visibility = Visibility.Collapsed;
                toastPopup.BeginAnimation(OpacityProperty, fadeOut);
            });
            timer.Dispose();
        };
        timer.Start();
    }

    /// <summary>
    /// Load favorites from config on startup
    /// </summary>
    private void LoadFavorites()
    {
        var favorites = _favorites.GetFavorites();
        nodeFavorites.Items.Clear();
        foreach (var fav in favorites)
        {
            var label = (fav.MatchByHardwareId && !string.IsNullOrWhiteSpace(fav.HardwareId))
                ? $"{fav.Description} ({fav.ServerIP}/{fav.BusId} • {fav.HardwareId})"
                : $"{fav.Description} ({fav.ServerIP}/{fav.BusId})";
            var favNode = new TreeViewItem
            {
                Header = $"⭐ {LtrIsolate(label)}",
                Tag = fav
            };
            nodeFavorites.Items.Add(favNode);
        }
        nodeFavorites.Header = $"⭐ {_localization.GetText("node_favorites", _currentLanguage).Replace("⭐ ", "")} ({favorites.Count})";
    }

    /// <summary>
    /// Auto-scan network on startup
    /// </summary>
    public async Task EnsureStartedAsync()
    {
        if (_autoScanStarted) return;
        _autoScanStarted = true;
        await InstallTemporaryDriverIfNeededAsync();
        StartVhciDeviceStateListener();
        var config = _config.Load();
        if (config.AutoScanOnStart)
        {
            await AutoScanOnStartup();
        }
        else
        {
            await LoadConnectedDevicesAsync();
            if (config.AutoConnectFavorites)
            {
                await AutoConnectFavorites();
            }
            await HandleStartupCliConnectAsync();
        }
        StartAutoUpdateMonitor();
    }

    private async Task AutoScanOnStartup()
    {
        AddLocalizedLog("Info", "log_scan_start");
        lblStatus.Text = _localization.GetText("status_scanning", _currentLanguage);
        lblStatus.Foreground = (SolidColorBrush)FindResource("StatusInfo");

        try
        {
            var subnet = GetLocalSubnet();
            AddLocalizedLog("Info", "log_scanning_subnet", NetworkScanner.FormatCidrDisplay(subnet));

            var servers = await _networkScanner.ScanNetworkAsync(subnet);

            AddLocalizedLog("Info", "log_scan_complete", servers.Count);
            foreach (var srv in servers)
            {
                AddLocalizedLog("Info", "log_server_found", srv);
            }

            if (servers.Count > 0)
            {
                nodeHubs.Items.Clear();
                foreach (var server in servers)
                {
                    var serverNode = new TreeViewItem { Header = $"🖥️ {server}" };
                    nodeHubs.Items.Add(serverNode);
                }
                nodeHubs.Header = $"{_localization.GetText("node_hubs", _currentLanguage)} ({servers.Count})";
            UpdateEmptyHintVisibility();

                txtServerIP.Text = servers[0];

                AddLog("Success", _localization.GetText("log_scan_found", _currentLanguage, servers.Count));
                lblStatus.Text = $"✓ {servers.Count} {_localization.GetText("status_servers_found", _currentLanguage)}";
                lblStatus.Foreground = (SolidColorBrush)FindResource("StatusSuccess");

                foreach (var server in servers)
                {
                    await ListDevicesOnServer(server);
                }

                await LoadConnectedDevicesAsync();
            }
            else
            {
                lblStatus.Text = _localization.GetText("status_no_server", _currentLanguage);
                lblStatus.Foreground = (SolidColorBrush)FindResource("StatusWarning");
                AddLocalizedLog("Warning", "log_scan_none");
                await LoadConnectedDevicesAsync();
            }
        }
        catch (Exception ex)
        {
            AddLog("Error", ex.Message);
            try { await LoadConnectedDevicesAsync(); } catch (Exception ignoreEx) { System.Diagnostics.Debug.WriteLine($"[MainWindow.xaml.cs] {ignoreEx.Message}"); }
        }

        // Always auto-connect saved favorites using their persisted ServerIP even if subnet scan found 0 servers
        var config = _config.Load();
        if (config.AutoConnectFavorites)
        {
            await AutoConnectFavorites();
        }

        await HandleStartupCliConnectAsync();
    }

    private async Task HandleStartupCliConnectAsync()
    {
        try
        {
            if (App.TryParseConnectArgs(Environment.GetCommandLineArgs(), out string cliIp, out string cliBusId))
            {
                await ConnectCliDeviceAsync(cliIp, cliBusId);
            }
        }
        catch (Exception ex)
        {
            AddLog("Error", ex.Message);
        }
    }

    private async Task ConnectCliDeviceAsync(string cliServerTarget, string cliDeviceTarget)
    {
        var config = _config.Load();
        string? resolvedIp = await CliTargetResolver.ResolveServerAddressAsync(cliServerTarget, config);
        if (string.IsNullOrWhiteSpace(resolvedIp))
        {
            AddLog("Error", $"Could not resolve server target '{cliServerTarget}'");
            return;
        }

        string? resolvedBusId;
        UsbDevice? matchedRemote = null;
        if (USBAnywhere.Utils.InputValidator.IsValidBusId(cliDeviceTarget))
        {
            resolvedBusId = cliDeviceTarget.Trim();
        }
        else
        {
            var remoteDevices = await _usbip.ListDevicesAsync(resolvedIp);
            resolvedBusId = CliTargetResolver.ResolveDeviceBusId(cliDeviceTarget, remoteDevices);
            if (resolvedBusId != null)
            {
                matchedRemote = remoteDevices.FirstOrDefault(d =>
                    string.Equals(d.BusId, resolvedBusId, StringComparison.OrdinalIgnoreCase));
            }
        }

        if (string.IsNullOrWhiteSpace(resolvedBusId))
        {
            AddLog("Error", $"Could not find device '{cliDeviceTarget}' on {resolvedIp}");
            return;
        }

        string? normalizedTargetVidPid = USBAnywhere.Utils.InputValidator.IsValidVidPid(cliDeviceTarget)
            ? USBAnywhere.Utils.InputValidator.NormalizeVidPid(cliDeviceTarget)
            : null;
        var fav = _favorites.GetFavorites().FirstOrDefault(f =>
            (string.Equals(f.ServerIP, resolvedIp, StringComparison.OrdinalIgnoreCase) ||
             (!string.IsNullOrWhiteSpace(f.ServerHostname) &&
              string.Equals(f.ServerHostname, cliServerTarget, StringComparison.OrdinalIgnoreCase))) &&
            (string.Equals(f.BusId, resolvedBusId, StringComparison.OrdinalIgnoreCase) ||
             (normalizedTargetVidPid != null &&
              string.Equals(f.HardwareId, normalizedTargetVidPid, StringComparison.OrdinalIgnoreCase))));
        var requestedMode = config.DefaultReceiveMode;
        var mode = UsbipService.ResolveEffectiveReceiveMode(requestedMode, fav?.Description ?? matchedRemote?.Description, matchedRemote?.HardwareId ?? fav?.HardwareId);
        string? customSerial = GetCustomSerialForDevice(matchedRemote?.HardwareId ?? fav?.HardwareId, resolvedIp, resolvedBusId);
        await _usbip.AttachDeviceAsync(resolvedIp, resolvedBusId, mode, serial: customSerial);
        await LoadConnectedDevicesAsync();
    }

    /// <summary>
    /// List devices on a specific server and add to tree
    /// </summary>
    private async Task ListDevicesOnServer(string serverIP)
    {
        try
        {
            var devices = await _usbip.ListDevicesAsync(serverIP);

            TreeViewItem? serverNode = null;
            foreach (TreeViewItem item in nodeHubs.Items)
            {
                if (item.Header?.ToString()?.Contains(serverIP, StringComparison.OrdinalIgnoreCase) == true)
                {
                    serverNode = item;
                    break;
                }
            }

            if (serverNode == null)
            {
                serverNode = new TreeViewItem { Header = $"🖥️ {serverIP}" };
                nodeHubs.Items.Add(serverNode);
            }

            serverNode.Items.Clear();
            var localConfig = _config.Load();
            var customNames = localConfig.CustomDeviceNames;
            foreach (var device in devices)
            {
                string displayName = device.Description;
                string? resolvedCustom = null;

                if (customNames != null && customNames.Count > 0)
                {
                    if (!string.IsNullOrWhiteSpace(device.VendorId) &&
                        !string.IsNullOrWhiteSpace(device.ProductId) &&
                        !string.IsNullOrWhiteSpace(device.Serial) &&
                        !device.Serial.Contains('&'))
                    {
                        var serKey = $"{device.VendorId.ToLowerInvariant()}:{device.ProductId.ToLowerInvariant()}:{device.Serial.ToLowerInvariant()}";
                        if (customNames.TryGetValue(serKey, out var sn) && !string.IsNullOrWhiteSpace(sn))
                            resolvedCustom = sn;
                    }
                    if (string.IsNullOrWhiteSpace(resolvedCustom))
                    {
                        var busKey = $"bus:{serverIP}|{device.BusId}";
                        if (customNames.TryGetValue(busKey, out var bn) && !string.IsNullOrWhiteSpace(bn))
                            resolvedCustom = bn;
                    }
                }

                if (!string.IsNullOrWhiteSpace(resolvedCustom))
                {
                    displayName = resolvedCustom;
                    device.Description = displayName;
                }
                else if (!string.IsNullOrEmpty(device.VendorId) && !string.IsNullOrEmpty(device.ProductId))
                {
                    var customName = _usbIds.GetCustomName(device.VendorId, device.ProductId);
                    if (!string.IsNullOrWhiteSpace(customName))
                    {
                        displayName = customName;
                        device.Description = displayName;
                    }
                    else if (!string.IsNullOrWhiteSpace(device.ServerNickname))
                    {
                        displayName = device.ServerNickname;
                        device.Description = displayName;
                    }
                    else if (string.IsNullOrWhiteSpace(displayName) ||
                             displayName.Contains("unknown", StringComparison.OrdinalIgnoreCase) ||
                             displayName.StartsWith("USB Device", StringComparison.OrdinalIgnoreCase))
                    {
                        // usb.ids -> usb.ids.extra -> iManufacturer/iProduct from the server -> Unknown
                        var usbIdsName = _usbIds.ResolveDeviceName(device.VendorId, device.ProductId,
                            device.DescriptorManufacturer, device.DescriptorProduct);
                        if (!usbIdsName.StartsWith("Unknown") && !usbIdsName.StartsWith("USB Device"))
                        {
                            displayName = usbIdsName;
                            device.Description = displayName;
                        }
                    }
                }
                else if (!string.IsNullOrWhiteSpace(device.ServerNickname))
                {
                    displayName = device.ServerNickname;
                    device.Description = displayName;
                }

                bool isConnected = IsDeviceInConnectedNode(serverIP, device.BusId);
                string icon;
                string occSuffix = string.Empty;
                if (isConnected)
                {
                    icon = "☑️";
                }
                else if (device.InUseByOther)
                {
                    icon = "🔒";
                    var holder = string.IsNullOrWhiteSpace(device.HolderName) ? device.HolderIp : device.HolderName;
                    var dur = UsbipService.FormatOccupiedDuration(device.OccupiedDurationSeconds);
                    occSuffix = "  •  " + _localization.GetText("status_in_use_by", _currentLanguage, holder, dur);
                }
                else
                {
                    icon = "🔌";
                }

                var deviceNode = new TreeViewItem
                {
                    Header = $"{icon} {LtrIsolate($"{device.BusId}: {displayName}")}{occSuffix}",
                    Tag = device
                };
                serverNode.Items.Add(deviceNode);
            }

            var latencyMs = await MeasureServerLatencyMsAsync(serverIP);
            serverNode.Header = latencyMs >= 0 ? $"🖥️ {serverIP} ({devices.Count})  •  ⚡ {latencyMs:F1} ms" : $"🖥️ {serverIP} ({devices.Count})";
            serverNode.IsExpanded = true;
            nodeHubs.Header = $"{_localization.GetText("node_hubs", _currentLanguage)} ({nodeHubs.Items.Count})";
            UpdateEmptyHintVisibility();

            AddLocalizedLog("Info", "log_devices_on_server", devices.Count, serverIP);
        }
        catch (Exception ex)
        {
            AddLog("Error", ex.Message);
        }
    }

    private static async Task<double> MeasureServerLatencyMsAsync(string serverIP)
    {
        if (!Utils.InputValidator.TryParseHostAndPort(serverIP, out var targetHost, out var targetPort))
            return -1;

        var probePorts = targetPort == 3241 || UsbipService.IsLocalTunnel(serverIP) ? new[] { targetPort } : new[] { targetPort, 3241 };
        foreach (var port in probePorts)
        {
            try
            {
                var sw = Stopwatch.StartNew();
                using var client = new TcpClient();
                using var cts = new CancellationTokenSource(450);
                await client.ConnectAsync(targetHost, port, cts.Token);
                sw.Stop();
                return sw.Elapsed.TotalMilliseconds;
            }
            catch
            {
                // Try fallback port
            }
        }
        return -1;
    }

    // Wraps technical text (bus IDs, device names, IPs) in left-to-right marks so brackets
    // and separators keep their order when the window flows right-to-left (Arabic).
    internal static string LtrIsolate(string text) => "\u200E" + text + "\u200E";

    private static string ResolveNodeServerIp(TreeViewItem node, string? currentIp)
    {
        var parentHub = node.Parent as TreeViewItem;
        return ConnectedDeviceMatcher.ResolveServerIp(
            currentIp,
            parentHub?.Header?.ToString(),
            parentHub?.Tag as string);
    }

    private bool IsDeviceInConnectedNode(string? serverIP, string? busId)
    {
        var candidates = nodeConnected.Items
            .OfType<TreeViewItem>()
            .Select(i => i.Tag as ConnectedDevice)
            .Where(cd => cd != null)!;
        return ConnectedDeviceMatcher.FindMatch(candidates!, serverIP, busId) != null;
    }

    private void AddDeviceToConnectedTree(ConnectedDevice device)
    {
        if (IsDeviceInConnectedNode(device.ServerIP, device.BusId))
            return;

        var deviceName = string.IsNullOrEmpty(device.Description)
            ? $"{device.ServerIP}/{device.BusId}"
            : (!string.IsNullOrEmpty(device.VendorId) && !string.IsNullOrEmpty(device.ProductId)
                ? $"{device.BusId}: {device.Description} ({device.VendorId}:{device.ProductId})"
                : $"{device.BusId}: {device.Description}");

        var connNode = new TreeViewItem
        {
            Header = $"☑️ {LtrIsolate(deviceName)}",
            Tag = device
        };
        nodeConnected.Items.Add(connNode);
        UpdateConnectedCount();

        // Also update the icon in nodeHubs if present
        foreach (TreeViewItem hubNode in nodeHubs.Items)
        {
            foreach (TreeViewItem deviceNode in hubNode.Items)
            {
                if (deviceNode.Tag is UsbDevice dev &&
                    string.Equals(dev.ServerIP, device.ServerIP, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(dev.BusId, device.BusId, StringComparison.OrdinalIgnoreCase))
                {
                    deviceNode.Header = $"☑️ {LtrIsolate($"{dev.BusId}: {dev.Description}")}";
                    break;
                }
            }
        }
    }

    private async Task LoadConnectedDevicesAsync()
    {
        try
        {
            var connectedDevices = await _usbip.GetConnectedDevicesAsync();

            if (connectedDevices.Count > 0)
            {
                AddLocalizedLog("Info", "log_devices_already_connected", connectedDevices.Count);

                foreach (var device in connectedDevices)
                {
                    AddDeviceToConnectedTree(device);
                    var devHwId = (!string.IsNullOrWhiteSpace(device.VendorId) && !string.IsNullOrWhiteSpace(device.ProductId))
                        ? $"{device.VendorId}:{device.ProductId}"
                        : null;
                    _connectionMonitor.AddDevice(device.ServerIP, device.BusId, autoReconnect: true, hardwareId: devHwId);
                }

                _connectionMonitor.Start();
            }
        }
        catch (Exception ex)
        {
            AddLocalizedLog("Warning", "log_load_connected_error", ex.Message);
        }
    }

    private bool HasServerNode(string serverIP)
    {
        foreach (TreeViewItem item in nodeHubs.Items)
        {
            if (item.Header?.ToString()?.Contains(serverIP, StringComparison.OrdinalIgnoreCase) == true)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Auto-connect favorites with AutoConnect=true, resolving effective receive mode
    /// and registering offline favorites in ConnectionMonitorService for automatic plug-in attach.
    /// </summary>
    private async Task AutoConnectFavorites()
    {
        var favorites = _favorites.GetFavorites()
            .Where(f => StreamingSessionMonitor.ShouldAutoConnectFavorite(f, _streamMonitor.IsStreamActive))
            .ToList();
        if (favorites.Count == 0) return;

        AddLocalizedLog("Info", "log_auto_connecting", favorites.Count);

        foreach (var fav in favorites)
        {
            var rawMode = !string.IsNullOrWhiteSpace(fav.ReceiveMode) ? fav.ReceiveMode : _currentReceiveMode;
            var effectiveMode = UsbipService.ResolveEffectiveReceiveMode(rawMode, fav.Description, fav.HardwareId);

            if (IsDeviceInConnectedNode(fav.ServerIP, fav.BusId))
            {
                _connectionMonitor.AddDevice(fav.ServerIP, fav.BusId, autoReconnect: true, receiveMode: effectiveMode, initiallyConnected: true, hardwareId: fav.HardwareId, matchByHardwareId: fav.MatchByHardwareId);
                _connectionMonitor.Start();
                continue;
            }

            try
            {
                string? favSerial = !string.IsNullOrWhiteSpace(fav.CustomSerial) ? fav.CustomSerial : GetCustomSerialForDevice(null, fav.ServerIP, fav.BusId);
                var result = await _usbip.ConnectAsync(fav.ServerIP, fav.BusId, effectiveMode, serial: favSerial);
                string activeIp = fav.ServerIP;
                string activeBusId = fav.BusId;

                if (!result.Success)
                {
                    var (resolvedIp, resolvedBusId, resolvedChanged) = await _favorites.ResolveFavoriteTargetAsync(fav);
                    if (resolvedChanged)
                    {
                        activeIp = resolvedIp;
                        activeBusId = resolvedBusId;
                        LoadFavorites();
                        favSerial = !string.IsNullOrWhiteSpace(fav.CustomSerial) ? fav.CustomSerial : GetCustomSerialForDevice(null, activeIp, activeBusId);
                        result = await _usbip.ConnectAsync(activeIp, activeBusId, effectiveMode, serial: favSerial);
                    }
                }

                if (result.Success)
                {
                    AddLocalizedLog("Success", "log_connected_favorite", fav.Description, activeBusId);
                    AddDeviceToConnectedTree(new ConnectedDevice
                    {
                        ServerIP = activeIp,
                        BusId = activeBusId,
                        Description = fav.Description
                    });

                    if (!HasServerNode(activeIp))
                    {
                        if (string.IsNullOrWhiteSpace(txtServerIP.Text))
                            txtServerIP.Text = activeIp;
                        await ListDevicesOnServer(activeIp);
                    }

                    _connectionMonitor.AddDevice(activeIp, activeBusId, autoReconnect: true, receiveMode: effectiveMode, initiallyConnected: true, hardwareId: fav.HardwareId, matchByHardwareId: fav.MatchByHardwareId);
                    _connectionMonitor.Start();
                }
                else
                {
                    AddLocalizedLog("Warning", "log_connection_failed", activeBusId, DescribeConnectFailure(result, activeBusId));
                    _connectionMonitor.AddDevice(activeIp, activeBusId, autoReconnect: true, receiveMode: effectiveMode, initiallyConnected: false, hardwareId: fav.HardwareId, matchByHardwareId: fav.MatchByHardwareId);
                    _connectionMonitor.Start();
                }
            }
            catch (Exception ex)
            {
                AddLocalizedLog("Error", "log_connection_error", fav.BusId, ex.Message);
                _connectionMonitor.AddDevice(fav.ServerIP, fav.BusId, autoReconnect: true, receiveMode: effectiveMode, initiallyConnected: false, hardwareId: fav.HardwareId, matchByHardwareId: fav.MatchByHardwareId);
                _connectionMonitor.Start();
            }
        }
    }

    private async Task ConnectFavoriteAsync(FavoriteDevice fav)
    {
        var (resolvedIp, resolvedBusId, resolvedChanged) = await _favorites.ResolveFavoriteTargetAsync(fav);
        if (resolvedChanged)
            LoadFavorites();

        string vendorId = string.Empty;
        string productId = string.Empty;
        if (!string.IsNullOrWhiteSpace(fav.HardwareId))
        {
            var parts = fav.HardwareId.Split(':', 2);
            if (parts.Length == 2)
            {
                vendorId = parts[0];
                productId = parts[1];
            }
        }

        await ConnectDeviceCoreAsync(resolvedIp, resolvedBusId, fav.Description, vendorId, productId, receiveMode: fav.ReceiveMode, matchByHardwareId: fav.MatchByHardwareId);
    }

    private async Task<bool> ConnectDeviceCoreAsync(string serverIP, string busId, string description, string vendorId = "", string productId = "", string? receiveMode = null, bool matchByHardwareId = true, bool startMonitor = true)
    {
        var requested = !string.IsNullOrWhiteSpace(receiveMode) ? receiveMode : _currentReceiveMode;
        var hwId = (!string.IsNullOrWhiteSpace(vendorId) && !string.IsNullOrWhiteSpace(productId))
            ? $"{vendorId}:{productId}"
            : null;
        var mode = UsbipService.ResolveEffectiveReceiveMode(requested, description, hwId);
        AddLocalizedLog("Info", "log_connecting_device", busId, serverIP);
        lblStatus.Text = $"{_localization.GetText("status_connecting", _currentLanguage)} {busId}...";
        lblStatus.Foreground = (SolidColorBrush)FindResource("StatusInfo");

        string? customSerial = GetCustomSerialForDevice(hwId, serverIP, busId);
        var result = await _usbip.ConnectAsync(serverIP, busId, mode, serial: customSerial);

        if (result.Success)
        {
            AddLocalizedLog("Success", "log_connection_success", busId);
            lblStatus.Text = $"✓ {_localization.GetText("log_connected", _currentLanguage)}: {busId}";
            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusSuccess");

            AddDeviceToConnectedTree(new ConnectedDevice
            {
                ServerIP = serverIP,
                BusId = busId,
                Description = description,
                VendorId = vendorId,
                ProductId = productId
            });

            _connectionMonitor.AddDevice(serverIP, busId, autoReconnect: true, receiveMode: mode, hardwareId: hwId, matchByHardwareId: matchByHardwareId);
            if (startMonitor)
                _connectionMonitor.Start();

            ShowNotification(
                _localization.GetText("notify_connected", _currentLanguage),
                $"{busId}: {description}",
                Forms.ToolTipIcon.Info);
        }
        else
        {
            var failure = DescribeConnectFailure(result, busId);
            AddLog("Error", failure);
            lblStatus.Text = $"Error: {failure}";
            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusError");
        }
        return result.Success;
    }

    private string DescribeConnectFailure(OperationResult result, string busId)
    {
        if (result.Reason == UsbipService.ReasonDeviceBusy)
            return string.Format(_localization.GetText("error_device_busy", _currentLanguage), busId);
        return result.Error ?? _localization.GetText("log_connection_general_failed", _currentLanguage);
    }

    private async Task DisconnectDeviceCoreAsync(ConnectedDevice connectedDevice, TreeViewItem? selectedNode)
    {
        AddLocalizedLog("Info", "log_disconnecting", connectedDevice.BusId);
        lblStatus.Text = $"{_localization.GetText("status_disconnecting", _currentLanguage)} {connectedDevice.BusId}...";
        lblStatus.Foreground = (SolidColorBrush)FindResource("StatusInfo");

        var connectedDevices = await _usbip.GetConnectedDevicesAsync();

        var portDevice = ConnectedDeviceMatcher.FindMatch(connectedDevices, connectedDevice.ServerIP, connectedDevice.BusId);
        if (portDevice == null && !string.IsNullOrWhiteSpace(connectedDevice.ServerIP))
        {
            var sameServer = connectedDevices.Where(d =>
                string.Equals(d.ServerIP?.Trim(), connectedDevice.ServerIP.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (sameServer.Count == 1)
                portDevice = sameServer[0];
        }

        if (portDevice != null)
        {
            // Remove from monitor before detaching to prevent auto-reconnect race during detach
            _connectionMonitor.RemoveDevice(connectedDevice.ServerIP, connectedDevice.BusId);
            if (!string.Equals(portDevice.ServerIP, connectedDevice.ServerIP, StringComparison.OrdinalIgnoreCase))
                _connectionMonitor.RemoveDevice(portDevice.ServerIP, portDevice.BusId);
            var result = await _usbip.DisconnectAsync(portDevice.Port);

            if (result.Success)
            {
                AddLocalizedLog("Success", "log_disconnected_port", portDevice.Port);
                lblStatus.Text = $"✓ {_localization.GetText("log_disconnected", _currentLanguage)}";
                lblStatus.Foreground = (SolidColorBrush)FindResource("StatusSuccess");
                if (selectedNode != null)
                {
                    nodeConnected.Items.Remove(selectedNode);
                }
                else
                {
                    var matchingNodes = nodeConnected.Items
                        .OfType<TreeViewItem>()
                        .Where(n => n.Tag is ConnectedDevice cd &&
                            (ConnectedDeviceMatcher.IsMatch(cd, connectedDevice.ServerIP, connectedDevice.BusId) ||
                             ConnectedDeviceMatcher.IsMatch(cd, portDevice.ServerIP, portDevice.BusId)))
                        .ToList();
                    foreach (var n in matchingNodes)
                        nodeConnected.Items.Remove(n);
                }
                UpdateConnectedCount();

                foreach (TreeViewItem hubNode in nodeHubs.Items)
                {
                    foreach (TreeViewItem deviceNode in hubNode.Items)
                    {
                        if (deviceNode.Tag is UsbDevice dev &&
                            string.Equals(dev.BusId, connectedDevice.BusId, StringComparison.OrdinalIgnoreCase))
                        {
                            var resolvedIp = ResolveNodeServerIp(deviceNode, dev.ServerIP);
                            if (string.Equals(resolvedIp, connectedDevice.ServerIP, StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(resolvedIp, portDevice.ServerIP, StringComparison.OrdinalIgnoreCase))
                            {
                                deviceNode.Header = $"🔌 {LtrIsolate($"{dev.BusId}: {dev.Description}")}";
                                break;
                            }
                        }
                    }
                }

                ShowNotification(
                    _localization.GetText("log_disconnected", _currentLanguage),
                    $"{connectedDevice.BusId}",
                    Forms.ToolTipIcon.Info);
            }
            else
            {
                AddLog("Error", result.Error ?? _localization.GetText("log_disconnect_failed", _currentLanguage));
            }
        }
        else
        {
            AddLocalizedLog("Warning", "log_device_not_found");
            if (selectedNode != null) nodeConnected.Items.Remove(selectedNode);
            _connectionMonitor.RemoveDevice(connectedDevice.ServerIP, connectedDevice.BusId);
            UpdateConnectedCount();
        }
    }

    /// <summary>
    /// TreeView double-click handler for connect/disconnect
    /// </summary>
    private async void TreeDevices_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (treeDevices.SelectedItem is not TreeViewItem selectedNode)
            return;

        if (selectedNode.Tag is UsbDevice device)
        {
            await ConnectDeviceCoreAsync(device.ServerIP, device.BusId, device.Description, device.VendorId, device.ProductId);
        }
        else if (selectedNode.Tag is FavoriteDevice fav)
        {
            await ConnectFavoriteAsync(fav);
        }
        else if (selectedNode.Tag is ConnectedDevice connectedDevice)
        {
            await DisconnectDeviceCoreAsync(connectedDevice, selectedNode);
        }
    }

    private void UpdateEmptyHintVisibility()
    {
        if (emptyHintBanner != null)
            emptyHintBanner.Visibility = (nodeHubs.Items.Count == 0 && nodeConnected.Items.Count == 0)
                ? Visibility.Visible
                : Visibility.Collapsed;
    }

    private void UpdateConnectedCount()
    {
        nodeConnected.Header = $"☑️ {_localization.GetText("node_connected", _currentLanguage).Replace("☑️ ", "")} ({nodeConnected.Items.Count})";
        UpdateEmptyHintVisibility();
    }

    private volatile bool _isShuttingDown = false;

    protected override async void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_isShuttingDown)
        {
            e.Cancel = true;
            await GracefulShutdownAsync();
            return;
        }

        if (_trayIcon != null)
        {
            try
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            catch (Exception ignoreEx) { System.Diagnostics.Debug.WriteLine($"[MainWindow.xaml.cs] {ignoreEx.Message}"); }
            _trayIcon = null;
        }

        _connectionMonitor?.Stop();

        base.OnClosing(e);
    }

    #region Window Controls

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        else if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch (Exception ignoreEx) { System.Diagnostics.Debug.WriteLine($"[MainWindow.xaml.cs] {ignoreEx.Message}"); }
        }
    }

    private void BtnMinimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void BtnMaximize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private async void BtnClose_Click(object sender, RoutedEventArgs e) => await GracefulShutdownAsync();

    private void ChkStartMinimized_Click(object sender, RoutedEventArgs e)
    {
        bool isChecked = chkStartMinimized.IsChecked == true;
        var cfg = _config.Load();
        cfg.StartMinimized = isChecked;
        _config.Save(cfg);
        if (_trayStartMinimizedItem != null)
        {
            _trayStartMinimizedItem.Checked = isChecked;
        }
    }

    private void ChkAutoDetachOnSleep_Click(object sender, RoutedEventArgs e)
    {
        bool isChecked = chkAutoDetachOnSleep.IsChecked == true;
        var cfg = _config.Load();
        cfg.AutoDetachOnSleep = isChecked;
        _config.Save(cfg);
        if (_trayAutoDetachOnSleepItem != null)
        {
            _trayAutoDetachOnSleepItem.Checked = isChecked;
        }
    }

    private void ChkTempDriver_Click(object sender, RoutedEventArgs e)
    {
        var cfg = _config.Load();
        cfg.TemporaryDriverMode = chkTempDriver.IsChecked == true;
        if (!cfg.TemporaryDriverMode)
        {
            cfg.TemporaryDriverOwnedByApp = false;
            _driverInstalledThisSession = false;
        }
        _config.Save(cfg);
    }

    private void BtnPair_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.PairServerDialog(_config, txtServerIP.Text, _localization, _currentLanguage, _usbip) { Owner = this };
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.PairedHost))
        {
            txtServerIP.Text = dlg.PairedHost;
            AddLocalizedLog("Success", "log_paired_success", dlg.PairedHost);
        }
    }

    private void ChkLocalApi_Click(object sender, RoutedEventArgs e)
    {
        bool enabled = chkLocalApi.IsChecked == true;
        var cfg = _config.Load();
        cfg.LocalApiEnabled = enabled;
        if (enabled && string.IsNullOrWhiteSpace(cfg.LocalApiToken))
        {
            cfg.LocalApiToken = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        }
        _config.Save(cfg);

        if (enabled && _localApi == null)
        {
            try
            {
                _localApi = new LocalControlApiService(_config, _usbip, _drivers, _favorites, _streamMonitor, cfg.LocalApiPort);
                _localApi.Start();
            }
            catch (Exception ex) { AddLog("Warning", $"Local API error: {ex.Message}"); }
        }
        else if (!enabled && _localApi != null)
        {
            try { _localApi.Dispose(); } catch { }
            _localApi = null;
        }
    }

    private void BtnCopyApiToken_Click(object sender, RoutedEventArgs e)
    {
        var cfg = _config.Load();
        if (string.IsNullOrWhiteSpace(cfg.LocalApiToken))
        {
            cfg.LocalApiToken = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            _config.Save(cfg);
        }
        System.Windows.Clipboard.SetText(cfg.LocalApiToken);
        AddLocalizedLog("Success", "log_api_token_copied");
    }

    private void ChkSessionIsolation_Click(object sender, RoutedEventArgs e)
    {
        var cfg = _config.Load();
        cfg.EnforceSessionIsolation = chkSessionIsolation.IsChecked == true;
        _config.Save(cfg);
    }

    private void MenuSetAttachMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem mi || mi.Tag is not string mode) return;
        if (treeDevices.SelectedItem is TreeViewItem node)
        {
            FavoriteDevice? fav = node.Tag as FavoriteDevice;
            if (fav == null && node.Tag is UsbDevice dev)
            {
                fav = _favorites.GetFavorites().FirstOrDefault(f =>
                    string.Equals(f.ServerIP, dev.ServerIP, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(f.BusId, dev.BusId, StringComparison.OrdinalIgnoreCase));
            }
            else if (fav == null && node.Tag is ConnectedDevice cd)
            {
                fav = _favorites.GetFavorites().FirstOrDefault(f =>
                    string.Equals(f.ServerIP, cd.ServerIP, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(f.BusId, cd.BusId, StringComparison.OrdinalIgnoreCase));
            }
            if (fav != null)
            {
                fav.AttachMode = mode;
                var cfg = _config.Load();
                var target = cfg.Favorites.FirstOrDefault(f =>
                    string.Equals(f.ServerIP, fav.ServerIP, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(f.BusId, fav.BusId, StringComparison.OrdinalIgnoreCase));
                if (target != null)
                {
                    target.AttachMode = mode;
                    _config.Save(cfg);
                }
                AddLocalizedLog("Info", "log_attach_mode_updated", fav.Description, mode);

                if (string.Equals(mode, "manual", StringComparison.OrdinalIgnoreCase) ||
                    (string.Equals(mode, "only-during-stream", StringComparison.OrdinalIgnoreCase) && !_streamMonitor.IsStreamActive))
                {
                    _connectionMonitor.RemoveDevice(fav.ServerIP, fav.BusId);
                }
                else if (string.Equals(mode, "only-during-stream", StringComparison.OrdinalIgnoreCase) &&
                         _streamMonitor.IsStreamActive &&
                         !IsDeviceInConnectedNode(fav.ServerIP, fav.BusId))
                {
                    OnStreamStartedAsync(_streamMonitor, _streamMonitor.ActiveProvider);
                }
            }
        }
    }

    private void MenuToggleMatchVidPid_Click(object sender, RoutedEventArgs e)
    {
        if (treeDevices.SelectedItem is TreeViewItem node)
        {
            FavoriteDevice? fav = node.Tag as FavoriteDevice;
            if (fav == null && node.Tag is UsbDevice dev)
            {
                fav = _favorites.GetFavorites().FirstOrDefault(f =>
                    string.Equals(f.ServerIP, dev.ServerIP, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(f.BusId, dev.BusId, StringComparison.OrdinalIgnoreCase));
            }
            else if (fav == null && node.Tag is ConnectedDevice cd)
            {
                fav = _favorites.GetFavorites().FirstOrDefault(f =>
                    string.Equals(f.ServerIP, cd.ServerIP, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(f.BusId, cd.BusId, StringComparison.OrdinalIgnoreCase));
            }
            if (fav != null)
            {
                fav.MatchByHardwareId = !fav.MatchByHardwareId;
                var cfg = _config.Load();
                var target = cfg.Favorites.FirstOrDefault(f =>
                    string.Equals(f.ServerIP, fav.ServerIP, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(f.BusId, fav.BusId, StringComparison.OrdinalIgnoreCase));
                if (target != null)
                {
                    target.MatchByHardwareId = fav.MatchByHardwareId;
                    _config.Save(cfg);
                }
                LoadFavorites();
                if (IsDeviceInConnectedNode(fav.ServerIP, fav.BusId))
                {
                    _connectionMonitor.AddDevice(fav.ServerIP, fav.BusId, autoReconnect: true, receiveMode: fav.ReceiveMode, initiallyConnected: true, hardwareId: fav.HardwareId, matchByHardwareId: fav.MatchByHardwareId);
                }
                AddLocalizedLog("Info", "log_match_vid_pid_updated", fav.Description, fav.MatchByHardwareId ? "ON" : "OFF");
            }
        }
    }

    private async Task GracefulShutdownAsync()
    {
        if (Interlocked.Exchange(ref _shutdownStarted, 1) != 0)
            return;

        _isShuttingDown = true;
        bool removeTemporaryDriver = false;
        bool detachSucceeded = true;
        try
        {
            try { _streamPollTimer?.Stop(); _streamPollTimer = null; } catch { }
            try { _localApi?.Dispose(); _localApi = null; } catch { }
            CleanupIpcAndHotkey();
            _connectionMonitor.Stop();
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged;
            CancelResume();
            // A device being restored after sleep must finish first, or it would stay attached after exit.
            await Task.WhenAny(_resumeTask, Task.Delay(5000));
            var config = _config.Load();
            config.Language = _currentLanguage;
            config.Theme = _currentTheme;
            config.DefaultReceiveMode = _currentReceiveMode;
            config.LastServerIP = txtServerIP.Text;
            config.Favorites = _favorites.GetFavorites().ToList();
            _config.Save(config);
            bool wantsTempUninstall = config.TemporaryDriverMode && _driverInstalledThisSession;
            if (config.AutoDetachOnExit || wantsTempUninstall)
            {
                AddLocalizedLog("Info", "log_detaching_on_exit");
                try
                {
                    await _usbip.DetachAllConnectedDevicesAsync();
                }
                catch (Exception detachEx)
                {
                    detachSucceeded = false;
                    Debug.WriteLine($"[Shutdown] Error al desconectar dispositivos: {detachEx.Message}");
                }
            }
            removeTemporaryDriver = TemporaryDriverPolicy.ShouldUninstallOnExit(
                config.TemporaryDriverMode,
                _driverInstalledThisSession,
                detachSucceeded);
        }
        catch (Exception ex)
        {
            detachSucceeded = false;
            Debug.WriteLine($"[Shutdown] Error al desconectar dispositivos: {ex.Message}");
        }
        finally
        {
            if (removeTemporaryDriver)
            {
                lblStatus.Text = _localization.GetText("log_temp_driver_uninstalling", _currentLanguage);
                lblStatus.Foreground = (SolidColorBrush)FindResource("StatusInfo");
                await RemoveTemporaryDriverAsync();
            }
            _trayIcon?.Dispose();
            System.Windows.Application.Current.Shutdown();
        }
    }

    #endregion

    #region Language, Theme & Receive Mode

    private void BtnLanguage_Click(object sender, RoutedEventArgs e)
    {
        if (LocalizationService.IsSystemEnglish() &&
            string.Equals(_currentLanguage, "en", StringComparison.OrdinalIgnoreCase))
        {
            ShowLanguageMenu();
            return;
        }

        _currentLanguage = LocalizationService.ToggleLanguage(_currentLanguage);
        _config.SetLanguage(_currentLanguage);
        UpdateUITexts();
        CheckDriverStatus();
    }

    private void BtnLanguageMenu_Click(object sender, RoutedEventArgs e) => ShowLanguageMenu();

    private void BtnLanguage_MouseRightButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        ShowLanguageMenu();
    }

    private void ShowLanguageMenu()
    {
        var menu = new System.Windows.Controls.ContextMenu();
        foreach (var (code, nativeName) in LocalizationService.LanguageMenuItems)
        {
            var item = new System.Windows.Controls.MenuItem
            {
                Header = $"{nativeName} ({code})",
                IsChecked = string.Equals(_currentLanguage, code, StringComparison.OrdinalIgnoreCase)
            };
            item.Click += (_, _) =>
            {
                _currentLanguage = code;
                _config.SetLanguage(_currentLanguage);
                UpdateUITexts();
                CheckDriverStatus();
            };
            menu.Items.Add(item);
        }
        menu.PlacementTarget = btnLanguageMenu ?? btnLanguage;
        menu.IsOpen = true;
    }

    private async void BtnDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        if (btnDiagnostics != null) btnDiagnostics.IsEnabled = false;
        try
        {
            var connected = await _usbip.GetConnectedDevicesAsync();
            var persistent = await _usbip.GetKernelPersistentDevicesAsync();
            var cfg = _config.Load();
            string[] recentLogs = txtLog.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var extraLines = new[]
            {
                $"ReceiveMode: {cfg.DefaultReceiveMode}",
                $"AutoDetachOnSleep: {cfg.AutoDetachOnSleep}",
                $"TemporaryDriverMode: {cfg.TemporaryDriverMode}",
                $"LocalApiEnabled: {cfg.LocalApiEnabled}",
                $"EnforceSessionIsolation: {cfg.EnforceSessionIsolation}",
                $"FavoritesCount: {cfg.Favorites?.Count ?? 0}",
                $"PairedServersCount: {cfg.PairedServers?.Count ?? 0}"
            };
            string ver = _updates.CurrentVersion;
            string markdown = KernelDiagnosticsService.BuildRedactedMarkdownReport(
                appName: "USBAnywhere",
                appVersion: ver,
                isPortableMode: _env?.IsPortableMode ?? false,
                driverStatusText: _drivers.GetDriverStatus(),
                connectedDevices: connected,
                persistentDevices: persistent,
                recentUiLogs: recentLogs,
                extraSummaryLines: extraLines);

            string baseAppData = _env?.AppDataPath ?? System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "USBAnywhere");
            string diagDir = System.IO.Path.Combine(baseAppData, "diagnostics");
            string savedPath = KernelDiagnosticsService.SaveRedactedMarkdownReport(markdown, "USBAnywhere", diagDir);
            try { System.Windows.Clipboard.SetText(markdown); } catch { }

            string issueUrl = KernelDiagnosticsService.BuildGitHubIssueUrl(
                "oscarlosu-lab/USBAnywhere", "USBAnywhere", ver, markdown);
            ShowOneClickDiagnosticsDialog(markdown, savedPath, issueUrl);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "USBAnywhere", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            if (btnDiagnostics != null) btnDiagnostics.IsEnabled = true;
        }
    }

    private void ShowOneClickDiagnosticsDialog(string markdown, string savedPath, string issueUrl)
    {
        var win = new Window
        {
            Title = _localization.GetText("diag_ready_title", _currentLanguage),
            Width = 620,
            Height = 460,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            FlowDirection = LocalizationService.GetFlowDirection(_currentLanguage),
            Background = TryFindResource("BackgroundDark") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.Black
        };

        var root = new System.Windows.Controls.Grid { Margin = new Thickness(16) };
        root.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = GridLength.Auto });

        var header = new System.Windows.Controls.TextBlock
        {
            Text = _localization.GetText("diag_ready_summary", _currentLanguage, savedPath),
            TextWrapping = TextWrapping.Wrap,
            Foreground = TryFindResource("ForegroundPrimary") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.White,
            Margin = new Thickness(0, 0, 0, 10)
        };
        System.Windows.Controls.Grid.SetRow(header, 0);
        root.Children.Add(header);

        var preview = new System.Windows.Controls.TextBox
        {
            Text = markdown,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
            FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"),
            FontSize = 11.5,
            Padding = new Thickness(10),
            Background = TryFindResource("BackgroundInput") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.DimGray,
            Foreground = TryFindResource("ForegroundPrimary") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.White,
            FlowDirection = System.Windows.FlowDirection.LeftToRight
        };
        System.Windows.Controls.Grid.SetRow(preview, 1);
        root.Children.Add(preview);

        var actions = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var btnZip = new System.Windows.Controls.Button
        {
            Content = _localization.GetText("diag_export_zip", _currentLanguage),
            Style = TryFindResource("FlatButton") as Style,
            Height = 32,
            Margin = new Thickness(0, 0, 8, 0)
        };
        btnZip.Click += async (_, _) => await ExportDiagnosticsAsync();
        var btnIssue = new System.Windows.Controls.Button
        {
            Content = _localization.GetText("diag_open_issue", _currentLanguage),
            Style = TryFindResource("AccentButton") as Style,
            Height = 32,
            Margin = new Thickness(0, 0, 8, 0)
        };
        btnIssue.Click += (_, _) =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = issueUrl,
                    UseShellExecute = true
                });
            }
            catch { }
        };
        var btnCloseDlg = new System.Windows.Controls.Button
        {
            Content = _localization.GetText("diag_close", _currentLanguage),
            Style = TryFindResource("FlatButton") as Style,
            Height = 32,
            IsCancel = true
        };
        btnCloseDlg.Click += (_, _) => win.Close();

        actions.Children.Add(btnZip);
        actions.Children.Add(btnIssue);
        actions.Children.Add(btnCloseDlg);
        System.Windows.Controls.Grid.SetRow(actions, 2);
        root.Children.Add(actions);

        win.Content = root;
        win.ShowDialog();
    }

    private void BtnTheme_Click(object sender, RoutedEventArgs e)
    {
        _currentTheme = _currentTheme == "dark" ? "light" : "dark";
        ApplyTheme(_currentTheme);
        var config = _config.Load();
        config.Theme = _currentTheme;
        _config.Save(config);
    }

    private void BtnReceiveMode_Click(object sender, RoutedEventArgs e)
    {
        _currentReceiveMode = string.Equals(_currentReceiveMode, "low-latency", StringComparison.OrdinalIgnoreCase)
            ? "zero-copy"
            : "low-latency";

        UpdateReceiveModeButton();

        var config = _config.Load();
        config.DefaultReceiveMode = _currentReceiveMode;
        _config.Save(config);

        AddLocalizedLog("Info", _currentReceiveMode == "low-latency" ? "log_mode_lowlatency" : "log_mode_zerocopy");
    }

    private void UpdateReceiveModeButton()
    {
        bool isLowLatency = string.Equals(_currentReceiveMode, "low-latency", StringComparison.OrdinalIgnoreCase);
        btnReceiveMode.Content = isLowLatency
            ? _localization.GetText("mode_lowlatency", _currentLanguage)
            : _localization.GetText("mode_zerocopy", _currentLanguage);
        btnReceiveMode.SetResourceReference(BackgroundProperty, "BackgroundButton");
        btnReceiveMode.SetResourceReference(ForegroundProperty, isLowLatency ? "StatusWarning" : "StatusSuccess");
    }

    private static SolidColorBrush BrushFromHex(string hex) =>
        new((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));

    private void ApplyTheme(string theme)
    {
        btnTheme.Content = theme == "dark" ? "🌙" : "☀️";
        var resources = System.Windows.Application.Current.Resources;

        if (theme == "light")
        {
            // Obsidian Precision Light Theme (v1.0.0)
            resources["BackgroundDark"] = BrushFromHex("#F4F4F6");
            resources["BackgroundPanel"] = BrushFromHex("#FFFFFF");
            resources["BackgroundTitleBar"] = BrushFromHex("#EAEAEF");
            resources["BackgroundButton"] = BrushFromHex("#E5E7EB");
            resources["BackgroundButtonHover"] = BrushFromHex("#D1D5DB");
            resources["BackgroundInput"] = BrushFromHex("#FFFFFF");
            resources["ForegroundPrimary"] = BrushFromHex("#111827");
            resources["ForegroundSecondary"] = BrushFromHex("#4B5563");
            resources["ForegroundAccent"] = BrushFromHex("#111827");
            resources["AccentButtonForeground"] = BrushFromHex("#FFFFFF");
            resources["BorderSubtle"] = BrushFromHex("#D1D5DB");
            resources["AccentOrange"] = BrushFromHex("#111827");
            resources["AccentBlue"] = BrushFromHex("#111827");
            resources["AccentGreen"] = BrushFromHex("#15803D");
            resources["AccentRed"] = BrushFromHex("#DC2626");
            resources["AccentTeal"] = BrushFromHex("#0284C7");
            resources["StatusSuccess"] = BrushFromHex("#15803D");
            resources["StatusWarning"] = BrushFromHex("#B45309");
            resources["StatusError"] = BrushFromHex("#DC2626");
            resources["StatusInfo"] = BrushFromHex("#0284C7");
        }
        else
        {
            // Obsidian Precision Dark Theme (v1.0.0)
            resources["BackgroundDark"] = BrushFromHex("#0B0C0E");
            resources["BackgroundPanel"] = BrushFromHex("#131417");
            resources["BackgroundTitleBar"] = BrushFromHex("#16171B");
            resources["BackgroundButton"] = BrushFromHex("#18191E");
            resources["BackgroundButtonHover"] = BrushFromHex("#22242A");
            resources["BackgroundInput"] = BrushFromHex("#141518");
            resources["ForegroundPrimary"] = BrushFromHex("#EDEDED");
            resources["ForegroundSecondary"] = BrushFromHex("#8E919A");
            resources["ForegroundAccent"] = BrushFromHex("#D2F800");
            resources["AccentButtonForeground"] = BrushFromHex("#0B0C0E");
            resources["BorderSubtle"] = BrushFromHex("#22242A");
            resources["AccentOrange"] = BrushFromHex("#D2F800");
            resources["AccentBlue"] = BrushFromHex("#D2F800");
            resources["AccentGreen"] = BrushFromHex("#22C55E");
            resources["AccentRed"] = BrushFromHex("#EF4444");
            resources["AccentTeal"] = BrushFromHex("#00E5FF");
            resources["StatusSuccess"] = BrushFromHex("#D2F800");
            resources["StatusWarning"] = BrushFromHex("#F59E0B");
            resources["StatusError"] = BrushFromHex("#EF4444");
            resources["StatusInfo"] = BrushFromHex("#00E5FF");
        }

        Background = (SolidColorBrush)resources["BackgroundDark"];
    }

    private void UpdateUITexts()
    {
        var appTitle = $"{_localization.GetText("title_main", _currentLanguage)} v{_updates.CurrentVersion}";
        var subtitle = _localization.GetText("subtitle_main", _currentLanguage);
        Title = $"{appTitle} - {subtitle}";
        if (txtAppTitle != null) txtAppTitle.Text = $"🌐 {appTitle}";
        if (txtTitleSubtitle != null) txtTitleSubtitle.Text = _localization.GetText("subtitle_main", _currentLanguage);
        FlowDirection = LocalizationService.GetFlowDirection(_currentLanguage);
        btnLanguage.Content = LocalizationService.GetLanguageBadge(_currentLanguage);
        btnLanguage.ToolTip = _localization.GetText("tooltip_lang", _currentLanguage);
        if (btnLanguageMenu != null) btnLanguageMenu.ToolTip = _localization.GetText("tooltip_lang_menu", _currentLanguage);
        if (btnDiagnostics != null)
        {
            btnDiagnostics.Content = _localization.GetText("btn_diagnostics", _currentLanguage);
            btnDiagnostics.ToolTip = _localization.GetText("tooltip_diagnostics", _currentLanguage);
        }
        if (txtAdvancedHeader != null) txtAdvancedHeader.Text = _localization.GetText("exp_advanced", _currentLanguage);
        if (txtEmptyHint != null) txtEmptyHint.Text = _localization.GetText("empty_devices_hint", _currentLanguage);
        UpdateEmptyHintVisibility();
        btnTheme.ToolTip = _localization.GetText("tooltip_theme", _currentLanguage);
        btnUpdate.ToolTip = _localization.GetText("tooltip_update", _currentLanguage);
        btnMinimize.ToolTip = _localization.GetText("tooltip_minimize", _currentLanguage);
        btnMaximize.ToolTip = _localization.GetText("tooltip_maximize", _currentLanguage);
        btnClose.ToolTip = _localization.GetText("tooltip_close", _currentLanguage);
        btnUpdate.Content = _localization.GetText("btn_update", _currentLanguage);
        lblServer.Content = _localization.GetText("lbl_server", _currentLanguage);
        lblDriverStatus.Text = _localization.GetText("lbl_drivers", _currentLanguage);
        btnScan.Content = _localization.GetText("btn_scan", _currentLanguage);
        btnList.Content = _localization.GetText("btn_refresh", _currentLanguage);
        btnSSH.Content = _localization.GetText("btn_ssh", _currentLanguage);
        btnVPN.Content = _localization.GetText("btn_vpn", _currentLanguage);
        btnPair.Content = _localization.GetText("btn_pair", _currentLanguage);
        nodeHubs.Header = $"{_localization.GetText("node_hubs", _currentLanguage)} ({nodeHubs.Items.Count})";
        UpdateConnectedCount();
        nodeFavorites.Header = $"⭐ {_localization.GetText("node_favorites", _currentLanguage).Replace("⭐ ", "")} ({nodeFavorites.Items.Count})";
        lblLogTitle.Text = _localization.GetText("log_title", _currentLanguage);
        btnExportLog.Content = _localization.GetText("btn_export_log", _currentLanguage);
        btnExportLog.ToolTip = _localization.GetText("tooltip_export_log", _currentLanguage);
        btnClearLog.Content = _localization.GetText("log_clear", _currentLanguage);
        btnInstallDrivers.Content = _localization.GetText("btn_install_drivers", _currentLanguage);
        btnUninstallDrivers.Content = _localization.GetText("btn_uninstall_drivers", _currentLanguage);
        lblStatus.Text = _localization.GetText("status_ready", _currentLanguage);

        // Localize ContextMenu
        menuConnect.Header = _localization.GetText("menu_connect", _currentLanguage);
        menuDisconnect.Header = _localization.GetText("menu_disconnect", _currentLanguage);
        menuRequestRelease.Header = _localization.GetText("menu_request_release", _currentLanguage);
        menuAddFavorite.Header = _localization.GetText("menu_add_favorite", _currentLanguage);
        menuRemoveFavorite.Header = _localization.GetText("menu_remove_favorite", _currentLanguage);
        menuRemoveServer.Header = _localization.GetText("menu_remove_server", _currentLanguage);
        menuProperties.Header = _localization.GetText("menu_properties", _currentLanguage);
        menuRename.Header = _localization.GetText("menu_rename", _currentLanguage);
        menuSetSerial.Header = _localization.GetText("menu_set_serial", _currentLanguage);
        menuToggleKernelPersist.Header = _localization.GetText("menu_kernel_persist", _currentLanguage);
        menuStopAttachRetries.Header = _localization.GetText("menu_stop_attach_retries", _currentLanguage);
        menuConfigureHubPorts.Header = _localization.GetText("menu_hub_ports", _currentLanguage);
        menuExportDiagnostics.Header = _localization.GetText("menu_export_diagnostics", _currentLanguage);
        menuAttachMode.Header = _localization.GetText("menu_attach_mode", _currentLanguage);
        menuAttachAlways.Header = _localization.GetText("menu_attach_always", _currentLanguage);
        menuAttachStream.Header = _localization.GetText("menu_attach_stream", _currentLanguage);
        menuAttachManual.Header = _localization.GetText("menu_attach_manual", _currentLanguage);
        menuMatchVidPid.Header = _localization.GetText("menu_match_vid_pid", _currentLanguage);

        chkStartMinimized.Content = _localization.GetText("chk_start_minimized", _currentLanguage);
        chkAutoDetachOnSleep.Content = _localization.GetText("chk_auto_detach_sleep", _currentLanguage);
        chkTempDriver.Content = _localization.GetText("chk_temp_driver", _currentLanguage);
        chkTempDriver.ToolTip = _localization.GetText("tooltip_temp_driver", _currentLanguage);
        chkLocalApi.Content = _localization.GetText("chk_local_api", _currentLanguage);
        btnCopyApiToken.Content = _localization.GetText("btn_copy_token", _currentLanguage);
        chkSessionIsolation.Content = _localization.GetText("chk_session_isolation", _currentLanguage);

        // Localize Tray Menu
        if (_trayScanItem != null) _trayScanItem.Text = _localization.GetText("tray_scan", _currentLanguage);
        if (_trayDisconnectAllItem != null) _trayDisconnectAllItem.Text = _localization.GetText("tray_disconnect_all", _currentLanguage);
        if (_trayStartMinimizedItem != null) _trayStartMinimizedItem.Text = _localization.GetText("tray_start_minimized", _currentLanguage);
        if (_trayStartWithWindowsItem != null) _trayStartWithWindowsItem.Text = _localization.GetText("tray_start_windows", _currentLanguage);
        if (_trayNotificationsItem != null) _trayNotificationsItem.Text = _localization.GetText("tray_notifications", _currentLanguage);
        if (_trayAutoDetachOnSleepItem != null) _trayAutoDetachOnSleepItem.Text = _localization.GetText("tray_auto_detach_sleep", _currentLanguage);
        if (_trayAutoCheckUpdatesItem != null) _trayAutoCheckUpdatesItem.Text = _localization.GetText("chk_auto_check_updates", _currentLanguage);
        if (_trayShowItem != null) _trayShowItem.Text = _localization.GetText("tray_show", _currentLanguage);
        if (_trayExitItem != null) _trayExitItem.Text = _localization.GetText("tray_exit", _currentLanguage);
        RefreshUpdateBannerTexts();

        UpdateReceiveModeButton();
        RenderLogs();
    }

    #endregion

    #region Network Scanning

    private async void BtnScan_Click(object sender, RoutedEventArgs e)
    {
        lblStatus.Text = _localization.GetText("status_scanning", _currentLanguage);
        lblStatus.Foreground = (SolidColorBrush)FindResource("StatusInfo");
        progressBar.Visibility = Visibility.Visible;
        progressBar.IsIndeterminate = true;

        AddLocalizedLog("Info", "log_scan_start");

        try
        {
            var subnet = GetLocalSubnet();
            AddLocalizedLog("Info", "log_scanning_subnet", NetworkScanner.FormatCidrDisplay(subnet));
            var servers = await _networkScanner.ScanNetworkAsync(subnet);

            nodeHubs.Items.Clear();
            foreach (var server in servers)
            {
                var serverNode = new TreeViewItem { Header = $"🖥️ {server}" };
                nodeHubs.Items.Add(serverNode);
            }
            nodeHubs.Header = $"{_localization.GetText("node_hubs", _currentLanguage)} ({servers.Count})";
            UpdateEmptyHintVisibility();

            if (servers.Count > 0)
            {
                lblStatus.Text = $"✓ {servers.Count} {_localization.GetText("status_servers_found", _currentLanguage)}";
                lblStatus.Foreground = (SolidColorBrush)FindResource("StatusSuccess");
                AddLog("Success", _localization.GetText("log_scan_found", _currentLanguage, servers.Count));

                txtServerIP.Text = servers[0];

                foreach (var server in servers)
                {
                    await ListDevicesOnServer(server);
                }
            }
            else
            {
                lblStatus.Text = _localization.GetText("status_no_server", _currentLanguage);
                lblStatus.Foreground = (SolidColorBrush)FindResource("StatusWarning");
                AddLocalizedLog("Warning", "log_scan_none");
            }
        }
        catch (Exception ex)
        {
            lblStatus.Text = $"Error: {ex.Message}";
            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusError");
            AddLog("Error", ex.Message);
        }
        finally
        {
            progressBar.Visibility = Visibility.Hidden;
            progressBar.IsIndeterminate = false;
        }
    }

    private string GetLocalSubnet()
    {
        try
        {
            string? fallbackSubnet = null;
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    ni.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                    ni.Description.Contains("VMware", StringComparison.OrdinalIgnoreCase) ||
                    ni.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) ||
                    ni.Description.Contains("WSL", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var props = ni.GetIPProperties();
                bool hasGateway = props.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !g.Address.Equals(System.Net.IPAddress.Any));

                foreach (var ip in props.UnicastAddresses)
                {
                    if (ip.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        var addrStr = ip.Address.ToString();
                        if (addrStr.StartsWith("169.254.", StringComparison.Ordinal))
                            continue;

                        var subnet = NetworkScanner.BuildCidrFromInterface(ip.Address, ip.IPv4Mask);
                        if (hasGateway)
                            return subnet;
                        fallbackSubnet ??= subnet;
                    }
                }
            }
            if (fallbackSubnet != null)
                return fallbackSubnet;
        }
        catch (Exception dbgEx) { System.Diagnostics.Debug.WriteLine($"[MainWindow.xaml] {dbgEx.Message}"); }
        return "192.168.1.0/24";
    }

    #endregion

    #region USBIP Operations

    private void TxtServerIP_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            e.Handled = true;
            BtnList_Click(sender, new RoutedEventArgs());
        }
    }

    private async void BtnList_Click(object sender, RoutedEventArgs e)
    {
        var servers = new List<string>();

        foreach (TreeViewItem item in nodeHubs.Items)
        {
            var header = item.Header?.ToString();
            if (header != null)
            {
                var match = System.Text.RegularExpressions.Regex.Match(header, @"🖥️\s+(\[[0-9a-fA-F:]+\](?::\d+)?|[a-zA-Z0-9\.\-:]+)");
                if (match.Success)
                {
                    var host = match.Groups[1].Value;
                    if (!servers.Contains(host, StringComparer.OrdinalIgnoreCase))
                        servers.Add(host);
                }
            }
        }

        // Also include the IP/host typed in txtServerIP even if other hubs are already in the tree
        var typedIP = txtServerIP.Text.Trim();
        if (!string.IsNullOrEmpty(typedIP) && !servers.Contains(typedIP, StringComparer.OrdinalIgnoreCase))
        {
            servers.Add(typedIP);
        }

        if (servers.Count == 0)
        {
            lblStatus.Text = _localization.GetText("enter_ip", _currentLanguage);
            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusWarning");
            return;
        }

        lblStatus.Text = $"{_localization.GetText("status_listing", _currentLanguage)} {servers.Count} server(s)...";
        lblStatus.Foreground = (SolidColorBrush)FindResource("StatusInfo");

        AddLocalizedLog("Info", "log_listing_devices", servers.Count);

        int totalDevices = 0;

        try
        {
            foreach (var serverIP in servers)
            {
                await ListDevicesOnServer(serverIP);

                foreach (TreeViewItem item in nodeHubs.Items)
                {
                    if (item.Header?.ToString()?.Contains(serverIP, StringComparison.OrdinalIgnoreCase) == true)
                    {
                        totalDevices += item.Items.Count;
                        break;
                    }
                }
            }

            lblStatus.Text = $"✓ {totalDevices} {_localization.GetText("status_devices_found", _currentLanguage)} on {servers.Count} server(s)";
            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusSuccess");
            AddLocalizedLog("Success", "log_listed_devices", totalDevices, servers.Count);
        }
        catch (Exception ex)
        {
            lblStatus.Text = $"Error: {ex.Message}";
            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusError");
            AddLog("Error", ex.Message);
        }
    }

    #endregion

    #region SSH & VPN

    private void BtnSSH_Click(object sender, RoutedEventArgs e)
    {
        var serverIP = txtServerIP.Text.Trim();
        if (string.IsNullOrEmpty(serverIP))
        {
            foreach (TreeViewItem item in nodeHubs.Items)
            {
                var header = item.Header?.ToString();
                if (header != null)
                {
                    var match = System.Text.RegularExpressions.Regex.Match(header, @"(?:🖥️\s+|🖧\s+)?([0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}|[a-zA-Z0-9\.\-]+)");
                    if (match.Success)
                    {
                        serverIP = match.Groups[1].Value;
                        break;
                    }
                }
            }
        }

        var sshTarget = USBAnywhere.Utils.InputValidator.TryParseHostAndPort(serverIP, out var sshHost, out _)
            ? sshHost
            : serverIP;
        var sshDialog = new Views.SshDialog(_localization, _currentLanguage, sshTarget)
        {
            Owner = this
        };
        sshDialog.ShowDialog();
    }

    private async void BtnVPN_Click(object sender, RoutedEventArgs e)
    {
        var vpnDialog = new Views.VpnDialog(_localization, _currentLanguage, _vpn)
        {
            Owner = this
        };
        vpnDialog.ShowDialog();

        if (vpnDialog.SelectedPeerIPs.Count > 0)
        {
            txtServerIP.Text = vpnDialog.SelectedPeerIPs[0];
            foreach (var peerIp in vpnDialog.SelectedPeerIPs)
            {
                if (USBAnywhere.Utils.InputValidator.IsValidHost(peerIp))
                {
                    await ListDevicesOnServer(peerIp);
                }
            }
        }
    }

    #endregion

    #region Update

    private void StartAutoUpdateMonitor()
    {
        if (_updateCheckTimer == null)
        {
            _updateCheckTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromHours(24)
            };
            _updateCheckTimer.Tick += (_, _) => _ = CheckUpdatesAutomaticallyAsync();
            _updateCheckTimer.Start();
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(2500);
                await CheckUpdatesAutomaticallyAsync();
            }
            catch { }
        });
    }

    private void RefreshUpdateBannerTexts()
    {
        if (_pendingUpdate != null)
        {
            txtUpdateBanner.Text = $"⬆️ {_localization.GetText("update_banner_title", _currentLanguage, UpdatePromptPolicy.NormalizeVersion(_pendingUpdate.LatestVersion))}";
        }
        btnUpdateNow.Content = _localization.GetText("update_btn_now", _currentLanguage);
        btnUpdatePostpone.Content = _localization.GetText("update_btn_postpone", _currentLanguage);
        btnUpdateSkip.Content = _localization.GetText("update_btn_skip", _currentLanguage);
    }

    private void ShowUpdateBanner(UpdateInfo info)
    {
        _pendingUpdate = info;
        RefreshUpdateBannerTexts();
        updateBanner.Visibility = Visibility.Visible;
        btnUpdateNow.IsEnabled = true;
    }

    private void HideUpdateBanner()
    {
        updateBanner.Visibility = Visibility.Collapsed;
        _pendingUpdate = null;
    }

    private async Task CheckUpdatesAutomaticallyAsync()
    {
        var cfg = _config.Load();
        var now = DateTime.UtcNow;
        if (!UpdatePromptPolicy.ShouldRunAutomaticCheck(cfg.AutoCheckUpdates, cfg.LastUpdateCheckUtc, now))
            return;

        try
        {
            var updateInfo = await _updates.CheckForUpdatesAsync();
            if (!string.IsNullOrEmpty(updateInfo.Error))
                return;

            cfg = _config.Load();
            cfg.LastUpdateCheckUtc = now;
            _config.Save(cfg);

            if (UpdatePromptPolicy.ShouldPromptForUpdate(
                updateInfo.CurrentVersion,
                updateInfo.LatestVersion,
                cfg.AutoCheckUpdates,
                cfg.SkippedUpdateVersion,
                cfg.UpdateSnoozeUntilUtc,
                now,
                isManualCheck: false))
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    AddLocalizedLog("Info", "log_update_available", updateInfo.LatestVersion ?? "");
                    ShowUpdateBanner(updateInfo);
                });
            }
        }
        catch
        {
            // Silent automatic checks never surface error dialogs.
        }
    }

    private async void BtnUpdateNow_Click(object sender, RoutedEventArgs e)
    {
        var info = _pendingUpdate;
        if (info == null || string.IsNullOrWhiteSpace(info.DownloadUrl) || string.IsNullOrWhiteSpace(info.InstallerName))
            return;

        var cfg = _config.Load();
        cfg.UpdateSnoozeUntilUtc = null;
        cfg.SkippedUpdateVersion = string.Empty;
        _config.Save(cfg);

        btnUpdateNow.IsEnabled = false;
        AddLocalizedLog("Info", "log_downloading_update");
        lblStatus.Text = _localization.GetText("update_downloading", _currentLanguage);
        lblStatus.Foreground = (SolidColorBrush)FindResource("StatusInfo");

        try
        {
            var installResult = await _updates.StartUpdateAsync(info.DownloadUrl, info.InstallerName, info.HashUrl);
            if (!installResult.Success)
            {
                btnUpdateNow.IsEnabled = true;
                AddLog("Error", installResult.Error ?? _localization.GetText("log_update_failed", _currentLanguage));
                lblStatus.Text = $"❌ {_localization.GetText("log_update_failed", _currentLanguage)}";
                lblStatus.Foreground = (SolidColorBrush)FindResource("StatusError");
            }
            else
            {
                HideUpdateBanner();
            }
        }
        catch (Exception ex)
        {
            btnUpdateNow.IsEnabled = true;
            AddLog("Error", ex.Message);
        }
    }

    private void BtnUpdatePostpone_Click(object sender, RoutedEventArgs e)
    {
        var cfg = _config.Load();
        cfg.UpdateSnoozeUntilUtc = UpdatePromptPolicy.CreateSnoozeUntil(DateTime.UtcNow);
        _config.Save(cfg);
        HideUpdateBanner();
    }

    private void BtnUpdateSkip_Click(object sender, RoutedEventArgs e)
    {
        var cfg = _config.Load();
        cfg.SkippedUpdateVersion = UpdatePromptPolicy.NormalizeVersion(_pendingUpdate?.LatestVersion);
        cfg.UpdateSnoozeUntilUtc = null;
        _config.Save(cfg);
        HideUpdateBanner();
    }

    private async void BtnUpdate_Click(object sender, RoutedEventArgs e)
    {
        lblStatus.Text = _localization.GetText("update_checking", _currentLanguage);
        lblStatus.Foreground = (SolidColorBrush)FindResource("StatusInfo");
        AddLocalizedLog("Info", "log_checking_updates");

        try
        {
            var updateInfo = await _updates.CheckForUpdatesAsync();

            AddLog("Debug", $"Current: v{updateInfo.CurrentVersion} | Latest: v{updateInfo.LatestVersion} | Update: {updateInfo.UpdateAvailable}");

            if (string.IsNullOrEmpty(updateInfo.Error))
            {
                var cfg = _config.Load();
                cfg.LastUpdateCheckUtc = DateTime.UtcNow;
                _config.Save(cfg);
            }

            if (UpdatePromptPolicy.ShouldPromptForUpdate(
                updateInfo.CurrentVersion,
                updateInfo.LatestVersion,
                autoCheckEnabled: true,
                skippedVersion: null,
                snoozeUntilUtc: null,
                nowUtc: DateTime.UtcNow,
                isManualCheck: true) || updateInfo.UpdateAvailable)
            {
                AddLocalizedLog("Info", "log_update_available", updateInfo.LatestVersion ?? "");
                lblStatus.Text = $"⬆️ {_localization.GetText("update_available", _currentLanguage)}: v{updateInfo.LatestVersion}";
                lblStatus.Foreground = (SolidColorBrush)FindResource("StatusWarning");
                ShowUpdateBanner(updateInfo);
            }
            else if (!string.IsNullOrEmpty(updateInfo.Error))
            {
                lblStatus.Text = $"❌ {_localization.GetText("log_update_failed", _currentLanguage)}: {updateInfo.Error}";
                lblStatus.Foreground = (SolidColorBrush)FindResource("StatusError");
                AddLog("Error", $"Update check failed: {updateInfo.Error}");
            }
            else
            {
                HideUpdateBanner();
                lblStatus.Text = _localization.GetText("update_current", _currentLanguage);
                lblStatus.Foreground = (SolidColorBrush)FindResource("StatusSuccess");
                AddLocalizedLog("Success", "log_latest_version", updateInfo.CurrentVersion ?? "");
            }
        }
        catch (Exception ex)
        {
            AddLog("Error", ex.Message);
            lblStatus.Text = _localization.GetText("ui_update_check_error", _currentLanguage);
            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusError");
        }
    }

    #endregion

    #region Drivers

    private async void WarnAboutUsbConflicts()
    {
        foreach (string program in await Task.Run(UsbConflictDetector.Detect))
            AddLocalizedLog("Warning", "log_usb_conflict", program);
    }

    private async void CheckDriverStatus()
    {
        try
        {
            var status = await Task.Run(() => _drivers.GetDriverStatus());
            var installed = string.Equals(status, "INSTALADO", StringComparison.OrdinalIgnoreCase);
            lblDriverValue.Text = installed
                ? _localization.GetText("driver_installed", _currentLanguage)
                : (string.Equals(status, "NO_INSTANCIADO", StringComparison.OrdinalIgnoreCase)
                    ? _localization.GetText("driver_not_instantiated", _currentLanguage)
                    : _localization.GetText("driver_not_installed", _currentLanguage));
            lblDriverValue.Foreground = installed
                ? (SolidColorBrush)FindResource("StatusSuccess")
                : (string.Equals(status, "NO_INSTANCIADO", StringComparison.OrdinalIgnoreCase)
                    ? (SolidColorBrush)FindResource("StatusWarning")
                    : (SolidColorBrush)FindResource("StatusError"));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[CheckDriverStatus] {ex.Message}");
        }
    }

    private async void BtnInstallDrivers_Click(object sender, RoutedEventArgs e)
    {
        await _driverOpLock.WaitAsync();
        btnInstallDrivers.IsEnabled = false;
        btnUninstallDrivers.IsEnabled = false;
        try
        {
            AddLocalizedLog("Info", "log_installing_drivers");
            var success = await _drivers.InstallDriverAsync();
            if (success)
            {
                _driverInstalledThisSession = false;
                var cfg = _config.Load();
                if (cfg.TemporaryDriverOwnedByApp)
                {
                    cfg.TemporaryDriverOwnedByApp = false;
                    _config.Save(cfg);
                }
                AddLocalizedLog("Success", "log_drivers_installed");
                StartVhciDeviceStateListener();
                CheckDriverStatus();
            }
            else
            {
                AddLocalizedLog("Error", "log_install_drivers_failed");
            }
        }
        finally
        {
            btnInstallDrivers.IsEnabled = true;
            btnUninstallDrivers.IsEnabled = true;
            _driverOpLock.Release();
        }
    }

    private async void BtnUninstallDrivers_Click(object sender, RoutedEventArgs e)
    {
        await _driverOpLock.WaitAsync();
        btnInstallDrivers.IsEnabled = false;
        btnUninstallDrivers.IsEnabled = false;
        try
        {
            AddLocalizedLog("Info", "log_uninstalling_drivers");
            try
            {
                await _usbip.DetachAllConnectedDevicesAsync();
                nodeConnected.Items.Clear();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[UninstallDrivers] Detach warning: {ex.Message}");
            }

            await StopVhciDeviceStateListenerAsync();
            var success = await _drivers.UninstallDriverAsync();
            if (success)
            {
                _driverInstalledThisSession = false;
                var cfg = _config.Load();
                if (cfg.TemporaryDriverOwnedByApp)
                {
                    cfg.TemporaryDriverOwnedByApp = false;
                    _config.Save(cfg);
                }
                AddLocalizedLog("Success", "log_drivers_uninstalled");
                CheckDriverStatus();
            }
            else
            {
                AddLocalizedLog("Error", "log_uninstall_drivers_failed");
            }
        }
        finally
        {
            btnInstallDrivers.IsEnabled = true;
            btnUninstallDrivers.IsEnabled = true;
            _driverOpLock.Release();
        }
    }

    private async Task InstallTemporaryDriverIfNeededAsync()
    {
        await _driverOpLock.WaitAsync();
        bool disabledButtons = false;
        try
        {
            var cfg = _config.Load();
            var status = await Task.Run(() => _drivers.GetDriverStatus());

            if (TemporaryDriverPolicy.ShouldRecoverOwnershipOnStartup(cfg.TemporaryDriverMode, cfg.TemporaryDriverOwnedByApp, status))
            {
                _driverInstalledThisSession = true;
                return;
            }

            if (!TemporaryDriverPolicy.ShouldInstallOnStartup(cfg.TemporaryDriverMode, status))
            {
                if (cfg.TemporaryDriverOwnedByApp && string.Equals(status?.Trim(), "FALTANTE", StringComparison.OrdinalIgnoreCase))
                {
                    cfg.TemporaryDriverOwnedByApp = false;
                    _config.Save(cfg);
                }
                return;
            }

            btnInstallDrivers.IsEnabled = false;
            btnUninstallDrivers.IsEnabled = false;
            disabledButtons = true;

            // Flag ownership before installing so a crash or partial install can be cleaned up on the next run.
            _driverInstalledThisSession = true;
            cfg.TemporaryDriverOwnedByApp = true;
            _config.Save(cfg);

            AddLocalizedLog("Info", "log_temp_driver_installing");
            if (await _drivers.InstallDriverAsync())
                AddLocalizedLog("Success", "log_drivers_installed");
            else
                AddLocalizedLog("Error", "log_install_drivers_failed");
            CheckDriverStatus();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TemporaryDriver] Install error: {ex.Message}");
        }
        finally
        {
            if (disabledButtons)
            {
                btnInstallDrivers.IsEnabled = true;
                btnUninstallDrivers.IsEnabled = true;
            }
            _driverOpLock.Release();
        }
    }

    private async Task RemoveTemporaryDriverAsync()
    {
        await _driverOpLock.WaitAsync();
        try
        {
            // The device-state listener keeps a handle open on the VHCI device; release it before removing the node.
            await StopVhciDeviceStateListenerAsync();
            AddLocalizedLog("Info", "log_temp_driver_uninstalling");
            if (await _drivers.UninstallDriverAsync())
            {
                _driverInstalledThisSession = false;
                var cfg = _config.Load();
                if (cfg.TemporaryDriverOwnedByApp)
                {
                    cfg.TemporaryDriverOwnedByApp = false;
                    _config.Save(cfg);
                }
            }
            else
            {
                AddLocalizedLog("Error", "log_uninstall_drivers_failed");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TemporaryDriver] Uninstall error: {ex.Message}");
        }
        finally
        {
            _driverOpLock.Release();
        }
    }

    #endregion

    #region Log

    private void BtnClearLog_Click(object sender, RoutedEventArgs e)
    {
        _logEntries.Clear();
        txtLog.Text = "";
    }

    private void AddLocalizedLog(string type, string key, params object[] args)
    {
        var item = new LogEntry(DateTime.Now, type, key, args, null);
        _logEntries.Insert(0, item);
        if (_logEntries.Count > 100)
            _logEntries.RemoveAt(_logEntries.Count - 1);
        RenderLogs();
    }

    private void AddLog(string type, string message)
    {
        var item = new LogEntry(DateTime.Now, type, null, Array.Empty<object>(), message);
        _logEntries.Insert(0, item);
        if (_logEntries.Count > 100)
            _logEntries.RemoveAt(_logEntries.Count - 1);
        RenderLogs();
    }

    private void RenderLogs()
    {
        var lines = new List<string>(_logEntries.Count);
        foreach (var entry in _logEntries)
        {
            var emoji = entry.Type switch
            {
                "Success" => "☑",
                "Warning" => "⚠",
                "Error" => "❌",
                _ => "ℹ"
            };
            string message;
            if (!string.IsNullOrEmpty(entry.Key))
            {
                var template = _localization.GetText(entry.Key, _currentLanguage);
                message = entry.Args != null && entry.Args.Length > 0 ? string.Format(template, entry.Args) : template;
            }
            else
            {
                message = entry.RawMessage ?? "";
            }
            lines.Add($"[{entry.Timestamp:HH:mm:ss}] {emoji} {message}");
        }
        txtLog.Text = string.Join("\n", lines);
    }

    #endregion

    #region Configuration

    private void LoadConfiguration()
    {
        var config = _config.Load();
        _currentLanguage = LocalizationService.ResolveLanguage(config.Language);
        _currentTheme = config.Theme ?? "dark";
        _currentReceiveMode = string.IsNullOrWhiteSpace(config.DefaultReceiveMode) ? "low-latency" : config.DefaultReceiveMode;
        UpdateReceiveModeButton();

        if (!string.IsNullOrEmpty(config.LastServerIP))
            txtServerIP.Text = config.LastServerIP;

        chkStartMinimized.IsChecked = config.StartMinimized;
        if (_trayStartMinimizedItem != null)
            _trayStartMinimizedItem.Checked = config.StartMinimized;
        chkAutoDetachOnSleep.IsChecked = config.AutoDetachOnSleep;
        if (_trayAutoDetachOnSleepItem != null)
            _trayAutoDetachOnSleepItem.Checked = config.AutoDetachOnSleep;
        chkTempDriver.IsChecked = config.TemporaryDriverMode;
        chkLocalApi.IsChecked = config.LocalApiEnabled;
        chkSessionIsolation.IsChecked = config.EnforceSessionIsolation;

        _usbIds.LoadCustomNames(config.CustomDeviceNames);
    }

    private async void OnSystemPowerModeChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        try
        {
            var config = _config.Load();
            if (!config.AutoDetachOnSleep) return;

            if (e.Mode == Microsoft.Win32.PowerModes.Suspend)
            {
                _connectionMonitor.PauseForSleep();
                CancelResume();

                // Release local VHCI ports synchronously (< 5ms) before Windows suspends the process
                var fastDetached = _usbip.DetachAllConnectedDevicesFastForSuspend();
                if (fastDetached.Count > 0)
                {
                    foreach (var dev in fastDetached)
                    {
                        RememberSuspendedDevice(new SuspendedDeviceState(
                            dev.ServerIP,
                            dev.BusId,
                            dev.Description,
                            dev.VendorId,
                            dev.ProductId,
                            _currentReceiveMode));
                    }

                    await Dispatcher.InvokeAsync(() =>
                    {
                        nodeConnected.Items.Clear();
                        UpdateConnectedCount();
                    });

                    await _usbip.NotifyRemoteUnbindBestEffortAsync(
                        fastDetached.Select(d => (d.ServerIP, d.BusId)),
                        timeoutMs: 800);
                    return;
                }

                var connected = await _usbip.GetConnectedDevicesAsync();
                foreach (var dev in connected)
                {
                    RememberSuspendedDevice(new SuspendedDeviceState(
                        dev.ServerIP,
                        dev.BusId,
                        dev.Description,
                        dev.VendorId,
                        dev.ProductId,
                        _currentReceiveMode));
                }

                if (connected.Count > 0)
                {
                    await _usbip.DetachAllConnectedDevicesAsync();
                    await Dispatcher.InvokeAsync(() =>
                    {
                        nodeConnected.Items.Clear();
                        UpdateConnectedCount();
                    });
                }
            }
            else if (e.Mode == Microsoft.Win32.PowerModes.Resume)
            {
                await BeginResumeAsync();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[PowerModeChanged] {ex.Message}");
        }
    }

    private async Task BeginResumeAsync()
    {
        Task resume;
        lock (_resumeLock)
        {
            int sleepEpoch = _connectionMonitor.TryBeginResume();
            if (sleepEpoch == 0 || _isShuttingDown) return;
            _resumeCts = new CancellationTokenSource();
            resume = _resumeTask = ResumeAfterSleepAsync(sleepEpoch, _resumeCts.Token);
        }
        await resume;
    }

    /// <summary>
    /// Call it once the monitor is paused or stopped: a wake-up being claimed at that moment is
    /// then either cancelled here or finds nothing left to claim.
    /// </summary>
    private void CancelResume()
    {
        lock (_resumeLock)
            _resumeCts?.Cancel();
    }

    /// <summary>
    /// PowerModeChanged only reports a wake-up once someone uses the PC. A PC woken by the network
    /// or a scheduled task gets just this message, which Windows sends on every wake-up.
    /// </summary>
    internal static bool IsAutomaticResumeMessage(int msg, IntPtr wParam) =>
        msg == WM_POWERBROADCAST && wParam.ToInt64() == PBT_APMRESUMEAUTOMATIC;

    private async Task OnAutomaticResumeAsync()
    {
        try
        {
            if (_config.Load().AutoDetachOnSleep)
                await BeginResumeAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[AutomaticResume] {ex.Message}");
        }
    }

    /// <summary>
    /// Devices stay in the list until the wake-up has dealt with them, so going back to sleep
    /// halfway through does not lose the ones still pending.
    /// </summary>
    private void RememberSuspendedDevice(SuspendedDeviceState device)
    {
        lock (_suspendedDevices)
        {
            _suspendedDevices.RemoveAll(d => d.ServerIP == device.ServerIP && d.BusId == device.BusId);
            _suspendedDevices.Add(device);
        }
    }

    private async Task ResumeAfterSleepAsync(int sleepEpoch, CancellationToken ct)
    {
        bool restoredAny = false;
        try
        {
            restoredAny = await RestoreSuspendedDevicesAsync(ct);
        }
        catch (OperationCanceledException)
        {
            // Asleep again or closing: whoever cancelled takes over.
        }
        finally
        {
            if (!_isShuttingDown)
                _connectionMonitor.CompleteResume(sleepEpoch, restoredAny);
        }
    }

    private async Task<bool> RestoreSuspendedDevicesAsync(CancellationToken ct)
    {
        List<SuspendedDeviceState> toRestore;
        lock (_suspendedDevices)
            toRestore = _suspendedDevices.ToList();
        if (toRestore.Count == 0) return false;

        await Task.Delay(2500, ct);
        var favs = _favorites.GetFavorites();
        bool streamActive = _streamMonitor.IsStreamActive;
        static string? BuildHardwareId(string? vid, string? pid) =>
            !string.IsNullOrWhiteSpace(vid) && !string.IsNullOrWhiteSpace(pid)
                ? $"{vid.Trim().ToLowerInvariant()}:{pid.Trim().ToLowerInvariant()}"
                : null;
        var resumeBatch = toRestore
            .Select(d => (d.ServerIP, d.BusId, HardwareId: BuildHardwareId(d.VendorId, d.ProductId)))
            .ToList();
        bool restoredAny = false;
        await Dispatcher.InvokeAsync(async () =>
        {
            foreach (var dev in toRestore)
            {
                if (ct.IsCancellationRequested || _isShuttingDown) return;
                var hwId = BuildHardwareId(dev.VendorId, dev.ProductId);
                if (!StreamingSessionMonitor.ShouldRestoreAfterResume(favs, dev.ServerIP, dev.BusId, streamActive, hwId, resumeBatch))
                {
                    _connectionMonitor.RemoveDevice(dev.ServerIP, dev.BusId);
                    await _usbip.StopKernelAttachAttemptsAsync(dev.ServerIP, dev.BusId);
                }
                else
                {
                    var options = _connectionMonitor.GetDeviceOptions(dev.ServerIP, dev.BusId);
                    restoredAny |= await ConnectDeviceCoreAsync(dev.ServerIP, dev.BusId, dev.Description, dev.VendorId, dev.ProductId,
                        receiveMode: options?.ReceiveMode ?? dev.ReceiveMode,
                        matchByHardwareId: options?.MatchByHardwareId ?? true,
                        startMonitor: false);
                }
                if (ct.IsCancellationRequested) return;
                lock (_suspendedDevices)
                    _suspendedDevices.Remove(dev);
            }
        }).Task.Unwrap();
        return restoredAny;
    }

    private void InitializeLocalControlApi()
    {
        try
        {
            var cfg = _config.Load();
            if (cfg.LocalApiEnabled)
            {
                _localApi = new LocalControlApiService(_config, _usbip, _drivers, _favorites, _streamMonitor, cfg.LocalApiPort);
                _localApi.Start();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[LocalControlApi] {ex.Message}");
        }

        _streamMonitor.StreamStarted += OnStreamStartedAsync;
        _streamMonitor.StreamStopped += OnStreamStoppedAsync;
        _streamPollTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        _streamPollTimer.Tick += (_, _) =>
        {
            try
            {
                var rawProcs = Process.GetProcesses();
                var procs = new List<string>(rawProcs.Length);
                foreach (var proc in rawProcs)
                {
                    try { procs.Add(proc.ProcessName); }
                    catch { }
                    finally { proc.Dispose(); }
                }
                var udpPorts = StreamingSessionMonitor.GetActiveLocalUdpPorts();
                var detected = StreamingSessionMonitor.DetectActiveStreamingProvider(procs, udpPorts, _config.Load().GameStreamBasePort);
                _streamMonitor.UpdateDetectedStreamState(detected != null, detected);
            }
            catch { }

            if ((++_releasePollTickCounter % 2) == 0)
            {
                if (nodeConnected.Items.Count > 0 &&
                    Interlocked.CompareExchange(ref _releasePollRunning, 1, 0) == 0)
                {
                    _ = PollIncomingReleaseRequestsAsync();
                }
                if (_outgoingReleaseTracker.Count > 0 &&
                    Interlocked.CompareExchange(ref _outgoingReleasePollRunning, 1, 0) == 0)
                {
                    _ = PollOutgoingReleaseRequestsAsync();
                }
            }
        };
        _streamPollTimer.Start();
    }

    private async Task PollIncomingReleaseRequestsAsync()
    {
        try
        {
            var connectedServers = nodeConnected.Items
                .OfType<TreeViewItem>()
                .Select(n => n.Tag as ConnectedDevice)
                .Where(d => d != null && !string.IsNullOrWhiteSpace(d.ServerIP))
                .Select(d => d!.ServerIP)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var serverIp in connectedServers)
            {
                var reqs = await _usbip.PollReleaseRequestsAsync(serverIp, Environment.MachineName);
                foreach (var req in reqs)
                {
                    bool isNew;
                    lock (_handledReleaseRequestIds)
                    {
                        isNew = _handledReleaseRequestIds.Add(req.RequestId);
                    }
                    if (!isNew) continue;

                    await Dispatcher.InvokeAsync(async () =>
                    {
                        var title = _localization.GetText("prompt_release_incoming_title", _currentLanguage);
                        var msg = _localization.GetText("prompt_release_incoming_msg", _currentLanguage,
                            req.RequesterName, req.DeviceName, req.BusId);
                        ShowNotification(title, msg, Forms.ToolTipIcon.Info);

                        var answer = System.Windows.MessageBox.Show(
                            this,
                            msg,
                            title,
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Question);

                        bool accept = answer == MessageBoxResult.Yes;
                        await _usbip.RespondReleaseRequestAsync(req.ServerIP, req.RequestId, accept);
                        if (accept)
                        {
                            var match = nodeConnected.Items
                                .OfType<TreeViewItem>()
                                .FirstOrDefault(n => n.Tag is ConnectedDevice cd &&
                                    ConnectedDeviceMatcher.FindMatch(new[] { cd }, req.ServerIP, req.BusId) != null);
                            if (match?.Tag is ConnectedDevice targetCd)
                            {
                                await DisconnectDeviceCoreAsync(targetCd, match);
                            }
                        }
                    });
                }
            }
        }
        catch
        {
            // Ignore transient polling failures
        }
        finally
        {
            Interlocked.Exchange(ref _releasePollRunning, 0);
        }
    }

    private async Task PollOutgoingReleaseRequestsAsync()
    {
        try
        {
            var outcomes = await _outgoingReleaseTracker.PollAllAsync(_usbip);
            if (outcomes.Count == 0) return;

            var accepted = new List<PendingReleaseRequest>();
            await Dispatcher.InvokeAsync(() =>
            {
                foreach (var outcome in outcomes)
                {
                    var req = outcome.Request;
                    switch (outcome.Kind)
                    {
                        case ReleaseRequestOutcomeKind.Accepted:
                            var accMsg = _localization.GetText("log_release_request_accepted", _currentLanguage,
                                req.DeviceName, req.BusId, req.HolderName);
                            AddLog("Success", accMsg);
                            ShowNotification(_localization.GetText("prompt_release_incoming_title", _currentLanguage), accMsg, Forms.ToolTipIcon.Info);
                            lblStatus.Text = accMsg;
                            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusSuccess");
                            accepted.Add(req);
                            break;

                        case ReleaseRequestOutcomeKind.Declined:
                            var decMsg = _localization.GetText("log_release_request_declined", _currentLanguage,
                                req.DeviceName, req.BusId, req.HolderName);
                            AddLog("Warning", decMsg);
                            ShowNotification(_localization.GetText("prompt_release_incoming_title", _currentLanguage), decMsg, Forms.ToolTipIcon.Warning);
                            lblStatus.Text = decMsg;
                            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusWarning");
                            break;

                        case ReleaseRequestOutcomeKind.Expired:
                            var expMsg = _localization.GetText("log_release_request_expired", _currentLanguage,
                                req.DeviceName, req.BusId);
                            AddLog("Warning", expMsg);
                            ShowNotification(_localization.GetText("prompt_release_incoming_title", _currentLanguage), expMsg, Forms.ToolTipIcon.Warning);
                            lblStatus.Text = expMsg;
                            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusWarning");
                            break;
                    }
                }
            });

            if (accepted.Count > 0)
            {
                // Older v4.0.0 holders send "accepted" before detaching; retry refresh in background without blocking poll/UI.
                _ = RefreshAcceptedDevicesUntilFreeAsync(accepted);
            }
        }
        catch
        {
            // Ignore transient polling failures
        }
        finally
        {
            Interlocked.Exchange(ref _outgoingReleasePollRunning, 0);
        }
    }

    private bool AreDevicesFreeInTree(IReadOnlyList<PendingReleaseRequest> requests)
    {
        var remoteDevices = new List<UsbDevice>();
        foreach (var hubItem in nodeHubs.Items.OfType<TreeViewItem>())
        {
            foreach (var devItem in hubItem.Items.OfType<TreeViewItem>())
            {
                if (devItem.Tag is UsbDevice d)
                    remoteDevices.Add(d);
            }
        }

        return requests.All(req =>
        {
            var match = remoteDevices.FirstOrDefault(d =>
                ConnectedDeviceMatcher.HostsEquivalent(d.ServerIP, req.ServerIP) &&
                string.Equals(d.BusId, req.BusId, StringComparison.OrdinalIgnoreCase));
            return match != null && !match.InUseByOther && !match.IsConnected;
        });
    }

    private async Task RefreshAcceptedDevicesUntilFreeAsync(List<PendingReleaseRequest> accepted)
    {
        try
        {
            var token = _windowClosingCts.Token;
            await ReleaseRequestTracker.RefreshUntilFreeAsync(
                async ct =>
                {
                    if (_isShuttingDown || ct.IsCancellationRequested)
                        return true;
                    return await Dispatcher.InvokeAsync(async () =>
                    {
                        if (_isShuttingDown || ct.IsCancellationRequested)
                            return true;
                        await RefreshServerDevicesAsync();
                        return AreDevicesFreeInTree(accepted);
                    }).Task.Unwrap();
                },
                ct: token);
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            // Ignore transient refresh failures while polling follow-ups
        }
    }

    private async void OnStreamStartedAsync(object? sender, string provider)
    {
        try
        {
            var cfg = _config.Load();
            if (!SessionIsolationService.ShouldAllowAutoConnect(SessionIsolationService.GetCurrentSessionInfo(), cfg.EnforceSessionIsolation))
            {
                await Dispatcher.InvokeAsync(() =>
                    AddLog("Warning", $"🎬 Stream started ({provider}), but auto-attach was skipped because Enforce Session Isolation is enabled for this session."));
                return;
            }

            var targets = StreamingSessionMonitor.FilterFavoritesForStreamTransition(_favorites.GetFavorites(), true);
            await Dispatcher.InvokeAsync(() =>
                AddLog("Info", $"🎬 Stream started ({provider}): evaluating {targets.Count} only-during-stream favorite(s)."));
            if (targets.Count == 0) return;

            foreach (var fav in targets)
            {
                var (resolvedIp, resolvedBusId, resolvedChanged) = await _favorites.ResolveFavoriteTargetAsync(fav);
                if (resolvedChanged)
                    await Dispatcher.InvokeAsync(LoadFavorites);
                var requestedMode = !string.IsNullOrWhiteSpace(fav.ReceiveMode) ? fav.ReceiveMode : _currentReceiveMode;
                var effectiveMode = UsbipService.ResolveEffectiveReceiveMode(requestedMode, fav.Description, null);

                if (IsDeviceInConnectedNode(resolvedIp, resolvedBusId))
                {
                    var existing = (await _usbip.GetConnectedDevicesAsync()).FirstOrDefault(d =>
                        ConnectedDeviceMatcher.IsMatch(d, resolvedIp, resolvedBusId));
                    if (existing != null)
                    {
                        lock (_streamAttachedPorts) { _streamAttachedPorts.Add(existing.Port); }
                        _sessionIsolation.RegisterPortOwner(existing.Port);
                    }
                    StreamingSessionMonitor.RegisterStreamAttachedFavorite(_connectionMonitor, fav, resolvedIp, resolvedBusId, effectiveMode);
                    continue;
                }

                string? favSerial = !string.IsNullOrWhiteSpace(fav.CustomSerial)
                    ? fav.CustomSerial
                    : GetCustomSerialForDevice(null, resolvedIp, resolvedBusId);

                var op = await _usbip.ConnectAsync(resolvedIp, resolvedBusId, effectiveMode, favSerial);
                if (op.Success)
                {
                    var connected = await _usbip.GetConnectedDevicesAsync();
                    var match = connected.FirstOrDefault(d =>
                        ConnectedDeviceMatcher.IsMatch(d, resolvedIp, resolvedBusId));
                    if (match != null)
                    {
                        lock (_streamAttachedPorts) { _streamAttachedPorts.Add(match.Port); }
                        _sessionIsolation.RegisterPortOwner(match.Port);
                    }
                    StreamingSessionMonitor.RegisterStreamAttachedFavorite(_connectionMonitor, fav, resolvedIp, resolvedBusId, effectiveMode);
                    await Dispatcher.InvokeAsync(() =>
                        AddLog("Success", $"🎬 Stream auto-attached {fav.Description} ({resolvedIp}/{resolvedBusId}) [{effectiveMode}]"));
                }
                else
                {
                    await Dispatcher.InvokeAsync(() =>
                        AddLog("Warning", $"🎬 Stream auto-attach failed for {fav.Description} ({resolvedIp}/{resolvedBusId}): {op.Error}"));
                }
            }
            await Dispatcher.InvokeAsync(async () => await RefreshConnectedDevicesAsync());
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StreamStarted] {ex.Message}");
        }
    }

    private async void OnStreamStoppedAsync(object? sender, string provider)
    {
        try
        {
            List<int> ports;
            lock (_streamAttachedPorts)
            {
                ports = _streamAttachedPorts.ToList();
                _streamAttachedPorts.Clear();
            }

            var portSet = new HashSet<int>(ports);
            var streamFavs = StreamingSessionMonitor.FilterFavoritesForStreamTransition(_favorites.GetFavorites(), false);
            if (streamFavs.Count > 0)
            {
                var connected = await _usbip.GetConnectedDevicesAsync();
                foreach (var fav in streamFavs)
                {
                    var (resolvedIp, resolvedBusId, _) = await _favorites.ResolveFavoriteTargetAsync(fav);
                    StreamingSessionMonitor.UnregisterStreamAttachedFavorite(_connectionMonitor, resolvedIp, resolvedBusId);
                    if (!ConnectedDeviceMatcher.HostsEquivalent(fav.ServerIP, resolvedIp) ||
                        !string.Equals(fav.BusId, resolvedBusId, StringComparison.OrdinalIgnoreCase))
                    {
                        StreamingSessionMonitor.UnregisterStreamAttachedFavorite(_connectionMonitor, fav.ServerIP, fav.BusId);
                    }
                    foreach (var dev in connected)
                    {
                        if (ConnectedDeviceMatcher.IsMatch(dev, resolvedIp, resolvedBusId))
                        {
                            portSet.Add(dev.Port);
                        }
                    }
                }
            }

            await Dispatcher.InvokeAsync(() =>
                AddLog("Info", $"🎬 Stream stopped ({provider}): detaching {portSet.Count} stream-managed device(s)."));

            foreach (var port in portSet)
            {
                await _usbip.DisconnectAsync(port);
                _sessionIsolation.ReleasePortOwner(port);
            }
            if (portSet.Count > 0)
                await Dispatcher.InvokeAsync(async () => await RefreshConnectedDevicesAsync());
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StreamStopped] {ex.Message}");
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        try { _streamPollTimer?.Stop(); _streamPollTimer = null; } catch { }
        try { _windowClosingCts.Cancel(); _windowClosingCts.Dispose(); } catch { }
        try { _localApi?.Dispose(); _localApi = null; } catch { }
        try
        {
            _vhciListenerCts?.Cancel();
            _vhciListenerCts?.Dispose();
            _vhciListenerCts = null;
        }
        catch (Exception ignoreEx) { System.Diagnostics.Debug.WriteLine($"[MainWindow.xaml.cs] {ignoreEx.Message}"); }

        CleanupIpcAndHotkey();
        Microsoft.Win32.SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged;
        _connectionMonitor.Stop();
        _connectionMonitor.Dispose();

        if (_trayIcon != null)
        {
            try
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            catch (Exception ignoreEx) { System.Diagnostics.Debug.WriteLine($"[MainWindow.xaml.cs] {ignoreEx.Message}"); }
            _trayIcon = null;
        }

        var config = _config.Load();
        config.Language = _currentLanguage;
        config.Theme = _currentTheme;
        config.DefaultReceiveMode = _currentReceiveMode;
        config.LastServerIP = txtServerIP.Text;
        config.Favorites = _favorites.GetFavorites().ToList();
        _config.Save(config);

        base.OnClosed(e);
    }

    #endregion

    #region Context Menu

    private async void MenuConnect_Click(object sender, RoutedEventArgs e)
    {
        if (treeDevices.SelectedItem is TreeViewItem node)
        {
            if (node.Tag is UsbDevice device)
            {
                if (device.InUseByOther && !IsDeviceInConnectedNode(device.ServerIP, device.BusId))
                {
                    var holder = string.IsNullOrWhiteSpace(device.HolderName) ? device.HolderIp : device.HolderName;
                    var dur = UsbipService.FormatOccupiedDuration(device.OccupiedDurationSeconds);
                    var title = _localization.GetText("prompt_in_use_title", _currentLanguage);
                    var prompt = _localization.GetText("prompt_in_use_request", _currentLanguage,
                        device.Description, device.BusId, holder, dur);
                    var choice = System.Windows.MessageBox.Show(this, prompt, title, MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (choice == MessageBoxResult.Yes)
                    {
                        await RequestReleaseForDeviceAsync(device);
                    }
                    return;
                }
                await ConnectDeviceCoreAsync(device.ServerIP, device.BusId, device.Description, device.VendorId, device.ProductId);
            }
            else if (node.Tag is FavoriteDevice fav)
            {
                await ConnectFavoriteAsync(fav);
            }
        }
    }

    private async void MenuRequestRelease_Click(object sender, RoutedEventArgs e)
    {
        if (treeDevices.SelectedItem is TreeViewItem node && node.Tag is UsbDevice device)
        {
            await RequestReleaseForDeviceAsync(device);
        }
    }

    private async Task RequestReleaseForDeviceAsync(UsbDevice device)
    {
        var res = await _usbip.RequestReleaseAsync(device.ServerIP, device.BusId, Environment.MachineName);
        if (res.Success)
        {
            var holder = string.IsNullOrWhiteSpace(res.HolderName) ? device.HolderName : res.HolderName;
            if (!string.IsNullOrWhiteSpace(res.RequestId))
            {
                _outgoingReleaseTracker.Track(device.ServerIP, device.BusId, res.RequestId, holder, device.Description);
            }
            AddLocalizedLog("Info", "log_release_request_sent", device.BusId, holder);
            lblStatus.Text = _localization.GetText("log_release_request_sent", _currentLanguage, device.BusId, holder);
            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusInfo");
        }
        else
        {
            AddLocalizedLog("Warning", "log_release_not_in_use", device.BusId);
            lblStatus.Text = _localization.GetText("log_release_not_in_use", _currentLanguage, device.BusId);
            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusWarning");
        }
    }

    private async void MenuDisconnect_Click(object sender, RoutedEventArgs e)
    {
        if (treeDevices.SelectedItem is not TreeViewItem node) return;

        if (node.Tag is ConnectedDevice device)
        {
            await DisconnectDeviceCoreAsync(device, node);
            return;
        }

        string? serverIp = null;
        string? busId = null;
        if (node.Tag is UsbDevice usbDev)
        {
            serverIp = ResolveNodeServerIp(node, usbDev.ServerIP);
            busId = usbDev.BusId;
        }
        else if (node.Tag is FavoriteDevice fav)
        {
            serverIp = fav.ServerIP;
            busId = fav.BusId;
        }

        if (!string.IsNullOrWhiteSpace(busId))
        {
            var nodeCandidates = nodeConnected.Items
                .OfType<TreeViewItem>()
                .Where(n => n.Tag is ConnectedDevice)
                .Select(n => (Node: n, Device: (ConnectedDevice)n.Tag))
                .ToList();

            var matched = ConnectedDeviceMatcher.FindMatch(
                nodeCandidates.Select(x => x.Device),
                serverIp,
                busId);

            if (matched != null)
            {
                var connNode = nodeCandidates.First(x => ReferenceEquals(x.Device, matched)).Node;
                await DisconnectDeviceCoreAsync(matched, connNode);
                return;
            }

            // Fallback: query live VHCI ports in case nodeConnected was out of sync
            var liveConnected = await _usbip.GetConnectedDevicesAsync();
            var liveMatch = ConnectedDeviceMatcher.FindMatch(liveConnected, serverIp, busId);
            if (liveMatch != null)
            {
                await DisconnectDeviceCoreAsync(liveMatch, null);
            }
        }
    }

    private void MenuAddFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (treeDevices.SelectedItem is TreeViewItem node && node.Tag is UsbDevice device)
        {
            string? serverHost = null;
            if (node.Parent is TreeViewItem parentNode && parentNode.Tag is string parentHost && !string.IsNullOrWhiteSpace(parentHost))
            {
                serverHost = parentHost;
            }
            var result = _favorites.AddFavorite(
                device.ServerIP,
                device.BusId,
                device.Description,
                true,
                _currentReceiveMode,
                device.HardwareId,
                serverHostname: serverHost,
                deviceSerial: device.Serial,
                revision: device.Revision);
            if (result.Success)
            {
                AddLocalizedLog("Success", "log_favorite_added");
                LoadFavorites();
            }
            else
            {
                AddLog("Warning", result.Error ?? "Already in favorites");
            }
        }
    }

    private void MenuRemoveFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (treeDevices.SelectedItem is TreeViewItem node)
        {
            string serverIP = "", busId = "";

            if (node.Tag is UsbDevice device)
            {
                serverIP = device.ServerIP;
                busId = device.BusId;
            }
            else if (node.Tag is FavoriteDevice fav)
            {
                serverIP = fav.ServerIP;
                busId = fav.BusId;
            }
            else if (node.Tag is ConnectedDevice cd)
            {
                serverIP = cd.ServerIP;
                busId = cd.BusId;
            }

            if (!string.IsNullOrEmpty(serverIP))
            {
                var result = _favorites.RemoveFavorite(serverIP, busId);
                if (result.Success)
                {
                    AddLocalizedLog("Success", "log_favorite_removed");
                    LoadFavorites();
                }
            }
        }
    }

    private void MenuRemoveServer_Click(object sender, RoutedEventArgs e)
    {
        if (treeDevices.SelectedItem is TreeViewItem node && node.Parent is TreeViewItem parent)
        {
            if (parent == nodeHubs)
            {
                nodeHubs.Items.Remove(node);
                nodeHubs.Header = $"{_localization.GetText("node_hubs", _currentLanguage)} ({nodeHubs.Items.Count})";
                UpdateEmptyHintVisibility();
            }
        }
    }

    private void MenuProperties_Click(object sender, RoutedEventArgs e)
    {
        if (treeDevices.SelectedItem is TreeViewItem node && node.Tag is UsbDevice device)
        {
            var vendorDesc = _usbIds.GetVendor(device.VendorId);
            var productDesc = _usbIds.GetProduct(device.VendorId, device.ProductId);

            var props = $"{_localization.GetText("props_busid", _currentLanguage)}: {device.BusId}\n" +
                        $"{_localization.GetText("props_server", _currentLanguage)}: {device.ServerIP}\n" +
                        $"{_localization.GetText("props_desc", _currentLanguage)}: {device.Description}\n" +
                        $"{_localization.GetText("props_vidpid", _currentLanguage)}: {device.VendorId}:{device.ProductId}\n" +
                        $"{_localization.GetText("props_vendor", _currentLanguage)}: {vendorDesc}\n" +
                        $"{_localization.GetText("props_product", _currentLanguage)}: {productDesc}";
            System.Windows.MessageBox.Show(props, _localization.GetText("props_title", _currentLanguage), System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
        }
    }


    private string? GetCustomSerialForDevice(string? hwId, string serverIP, string busId)
    {
        var cfg = _config.Load();
        if (cfg.CustomDeviceSerials == null) return null;
        string key = !string.IsNullOrWhiteSpace(hwId) ? hwId : $"{serverIP}|{busId}";
        if (cfg.CustomDeviceSerials.TryGetValue(key, out var s) && !string.IsNullOrWhiteSpace(s))
            return s.Trim();
        if (cfg.CustomDeviceSerials.TryGetValue($"{serverIP}|{busId}", out var s2) && !string.IsNullOrWhiteSpace(s2))
            return s2.Trim();
        return null;
    }

    private void MenuSetSerial_Click(object sender, RoutedEventArgs e)
    {
        if (treeDevices.SelectedItem is not TreeViewItem node || node.Tag is not UsbDevice device) return;
        string key = !string.IsNullOrWhiteSpace(device.HardwareId) ? device.HardwareId : $"{device.ServerIP}|{device.BusId}";
        string current = GetCustomSerialForDevice(device.HardwareId, device.ServerIP, device.BusId) ?? VhciNativeClient.GenerateUsbSerial();
        var prompt = _localization.GetText("ui_serial_prompt", _currentLanguage, device.Description);
        var input = Microsoft.VisualBasic.Interaction.InputBox(prompt, _localization.GetText("ui_serial_title", _currentLanguage), current);
        if (input == null) return;
        string trimmed = input.Trim();
        if (!VhciNativeClient.IsValidUsbSerial(trimmed))
        {
            lblStatus.Text = _localization.GetText("ui_serial_invalid", _currentLanguage);
            return;
        }
        var cfg = _config.Load();
        cfg.CustomDeviceSerials ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(trimmed)) cfg.CustomDeviceSerials.Remove(key);
        else cfg.CustomDeviceSerials[key] = trimmed;
        _config.Save(cfg);
        AddLog("Success", string.IsNullOrEmpty(trimmed)
            ? _localization.GetText("ui_serial_cleared", _currentLanguage, device.BusId)
            : _localization.GetText("ui_serial_set", _currentLanguage, trimmed, device.BusId));
    }

    private async void MenuToggleKernelPersist_Click(object sender, RoutedEventArgs e)
    {
        if (treeDevices.SelectedItem is not TreeViewItem node || node.Tag is not UsbDevice device) return;
        var current = await _usbip.GetKernelPersistentDevicesAsync();
        bool exists = current.Any(p => string.Equals(p.Host, device.ServerIP, StringComparison.OrdinalIgnoreCase) && string.Equals(p.BusId, device.BusId, StringComparison.OrdinalIgnoreCase));
        var updated = current.Where(p => !(string.Equals(p.Host, device.ServerIP, StringComparison.OrdinalIgnoreCase) && string.Equals(p.BusId, device.BusId, StringComparison.OrdinalIgnoreCase))).ToList();
        if (!exists)
        {
            string serial = GetCustomSerialForDevice(device.HardwareId, device.ServerIP, device.BusId) ?? string.Empty;
            updated.Add(new VhciPersistentDevice(device.ServerIP, VhciNativeClient.DefaultServicePort, device.BusId, serial, _currentReceiveMode, AttachOnce: false));
        }
        var res = await _usbip.SetKernelPersistentDevicesAsync(updated);
        if (res.Success)
        {
            AddLog("Success", exists
                ? _localization.GetText("ui_kernel_persist_removed", _currentLanguage, device.BusId)
                : _localization.GetText("ui_kernel_persist_pinned", _currentLanguage, device.BusId, device.ServerIP));
            lblStatus.Text = exists
                ? _localization.GetText("ui_kernel_unpinned_status", _currentLanguage)
                : _localization.GetText("ui_kernel_pinned_status", _currentLanguage);
        }
        else
        {
            AddLog("Warning", res.Error ?? _localization.GetText("ui_kernel_persist_failed", _currentLanguage));
        }
    }

    private async void MenuStopAttachRetries_Click(object sender, RoutedEventArgs e)
    {
        string? host = null;
        string? busId = null;
        if (treeDevices.SelectedItem is TreeViewItem node && node.Tag is UsbDevice device)
        {
            host = device.ServerIP;
            busId = device.BusId;
        }
        int canceled = await _usbip.StopKernelAttachAttemptsAsync(host, busId);
        AddLog("Info", _localization.GetText("ui_attach_retries_stopped", _currentLanguage, canceled));
        lblStatus.Text = _localization.GetText("ui_attach_retries_canceled", _currentLanguage, canceled);
    }

    private void MenuConfigureHubPorts_Click(object sender, RoutedEventArgs e)
    {
        var cur = KernelConfigService.GetVirtualHubPortSettings();
        var prompt = _localization.GetText("ui_hub_ports_prompt", _currentLanguage, cur.Usb20Ports, cur.Usb30Ports);
        var input = Microsoft.VisualBasic.Interaction.InputBox(prompt, _localization.GetText("ui_hub_ports_title", _currentLanguage), $"{cur.Usb20Ports},{cur.Usb30Ports}");
        if (string.IsNullOrWhiteSpace(input)) return;
        var parts = input.Split(',');
        if (parts.Length == 2 && int.TryParse(parts[0].Trim(), out int u20) && int.TryParse(parts[1].Trim(), out int u30))
        {
            var res = KernelConfigService.SetVirtualHubPortSettings(u20, u30);
            AddLog(res.Success ? "Success" : "Warning", res.Success
                ? _localization.GetText("ui_hub_ports_updated", _currentLanguage, u20, u30)
                : (res.Error ?? _localization.GetText("ui_hub_ports_failed", _currentLanguage)));
        }
        else
        {
            string msg = _localization.GetText("ui_hub_ports_invalid_format", _currentLanguage);
            AddLog("Warning", msg);
            lblStatus.Text = _localization.GetText("ui_hub_ports_invalid_status", _currentLanguage);
        }
    }

    private async void BtnExportLog_Click(object sender, RoutedEventArgs e)
    {
        await ExportDiagnosticsAsync();
    }

    private async void MenuExportDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        await ExportDiagnosticsAsync();
    }

    private async Task ExportDiagnosticsAsync()
    {
        btnExportLog.IsEnabled = false;
        try
        {
            string defaultPath = KernelDiagnosticsService.GetDefaultDiagnosticZipPath();
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = _localization.GetText("btn_export_log", _currentLanguage),
                InitialDirectory = System.IO.Path.GetDirectoryName(defaultPath),
                FileName = System.IO.Path.GetFileName(defaultPath),
                DefaultExt = ".zip",
                Filter = "ZIP Diagnostics (*.zip)|*.zip"
            };

            if (dialog.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dialog.FileName))
                return;

            string[] recentUiLogs = txtLog.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            string driverStatus = lblDriverValue.Text;
            var connected = await _usbip.GetConnectedDevicesAsync();
            var persistent = await _usbip.GetKernelPersistentDevicesAsync();
            var cfg = _config.Load();
            string appVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "3.6.8";
            var extraLines = new[]
            {
                $"ReceiveMode: {cfg.DefaultReceiveMode}",
                $"AutoDetachOnSleep: {cfg.AutoDetachOnSleep}",
                $"LocalApiEnabled: {cfg.LocalApiEnabled}",
                $"EnforceSessionIsolation: {cfg.EnforceSessionIsolation}",
                $"FavoritesCount: {cfg.Favorites?.Count ?? 0}",
                $"PairedServersCount: {cfg.PairedServers?.Count ?? 0}"
            };

            string zipPath = await Task.Run(() => KernelDiagnosticsService.ExportDiagnosticBundle(
                outputZipPath: dialog.FileName,
                recentUiLogs: recentUiLogs,
                driverStatusText: driverStatus,
                connectedDevices: connected,
                persistentDevices: persistent,
                logsDirectory: _env?.LogsPath,
                appVersion: appVersion,
                isPortableMode: _env?.IsPortableMode,
                extraSummaryLines: extraLines));

            AddLog("Success", _localization.GetText("ui_diag_exported", _currentLanguage, zipPath));
            lblStatus.Text = System.IO.Path.GetFileName(zipPath);

            try
            {
                Process.Start("explorer.exe", $"/select,\"{zipPath}\"");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ExportDiagnostics] {ex.Message}");
            }

            var openIssues = System.Windows.MessageBox.Show(
                this,
                _localization.GetText("diag_export_prompt", _currentLanguage, zipPath),
                _localization.GetText("diag_export_title", _currentLanguage),
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (openIssues == MessageBoxResult.Yes)
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "https://github.com/oscarlosu-lab/USBAnywhere/issues/new",
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ExportDiagnostics] {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            AddLog("Error", _localization.GetText("diag_export_failed", _currentLanguage, ex.Message));
        }
        finally
        {
            btnExportLog.IsEnabled = true;
        }
    }

    private void MenuRename_Click(object sender, RoutedEventArgs e)
    {
        if (treeDevices.SelectedItem is TreeViewItem node && node.Tag is UsbDevice device)
        {
            var currentName = _usbIds.GetDeviceDescription(device.VendorId, device.ProductId);

            var prompt = _localization.GetText("rename_prompt", _currentLanguage, device.VendorId, device.ProductId);
            var title = _localization.GetText("rename_title", _currentLanguage);

            var newName = Microsoft.VisualBasic.Interaction.InputBox(
                prompt,
                title,
                currentName);

            if (!string.IsNullOrWhiteSpace(newName) && newName != currentName)
            {
                _usbIds.SetCustomName(device.VendorId, device.ProductId, newName);
                device.Description = newName;

                var isConnected = node.Header?.ToString()?.StartsWith("☑️") == true;
                node.Header = isConnected
                    ? $"☑️ {LtrIsolate($"{device.BusId}: {newName}")}"
                    : $"🔌 {LtrIsolate($"{device.BusId}: {newName}")}";

                var config = _config.Load();
                config.CustomDeviceNames ??= new Dictionary<string, string>();
                string renameKey;
                if (!string.IsNullOrWhiteSpace(device.Serial) && !device.Serial.Contains('&') &&
                    !string.IsNullOrWhiteSpace(device.VendorId) && !string.IsNullOrWhiteSpace(device.ProductId))
                {
                    renameKey = $"{device.VendorId.ToLowerInvariant()}:{device.ProductId.ToLowerInvariant()}:{device.Serial.ToLowerInvariant()}";
                }
                else
                {
                    bool hasDuplicateVidPid = false;
                    if (node.Parent is TreeViewItem hubNode)
                    {
                        hasDuplicateVidPid = hubNode.Items.OfType<TreeViewItem>()
                            .Select(n => n.Tag as UsbDevice)
                            .Count(d => d != null &&
                                string.Equals(d.VendorId, device.VendorId, StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(d.ProductId, device.ProductId, StringComparison.OrdinalIgnoreCase)) > 1;
                    }
                    renameKey = hasDuplicateVidPid
                        ? $"bus:{device.ServerIP}|{device.BusId}"
                        : $"{device.VendorId}:{device.ProductId}";
                }
                config.CustomDeviceNames[renameKey] = newName;
                _config.Save(config);

                AddLocalizedLog("Success", "log_device_renamed", newName);
            }
        }
    }

    #endregion

    #region Connection Monitor Events

    private void OnConnectionLost(object? sender, ConnectionLostEventArgs e)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            AddLocalizedLog("Warning", "log_connection_lost_detail", e.ServerIP, e.BusId);
            ShowNotification(
                _localization.GetText("notify_connection_lost", _currentLanguage),
                $"{e.BusId} @ {e.ServerIP}",
                Forms.ToolTipIcon.Warning);
            lblStatus.Text = $"⚠️ {_localization.GetText("notify_connection_lost", _currentLanguage)}: {e.BusId}";
            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusWarning");
        });
    }

    private void OnConnectionRestored(object? sender, ConnectionRestoredEventArgs e)
    {
        _ = Dispatcher.InvokeAsync(async () =>
        {
            if (!string.IsNullOrEmpty(e.PreviousBusId))
                LoadFavorites();
            await RefreshConnectedDevicesAsync();
            if (_streamMonitor.IsStreamActive)
            {
                var streamFav = StreamingSessionMonitor.FilterFavoritesForStreamTransition(_favorites.GetFavorites(), true)
                    .FirstOrDefault(f =>
                        ConnectedDeviceMatcher.HostsEquivalent(f.ServerIP, e.ServerIP) &&
                        string.Equals(f.BusId, e.BusId, StringComparison.OrdinalIgnoreCase));
                if (streamFav != null)
                {
                    var live = (await _usbip.GetConnectedDevicesAsync())
                        .FirstOrDefault(d => ConnectedDeviceMatcher.IsMatch(d, e.ServerIP, e.BusId));
                    if (live != null)
                    {
                        lock (_streamAttachedPorts) { _streamAttachedPorts.Add(live.Port); }
                        _sessionIsolation.RegisterPortOwner(live.Port);
                    }
                }
            }
            await RefreshServerDevicesAsync();
            AddLocalizedLog("Success", "log_connection_restored_detail", e.ServerIP, e.BusId);
            ShowNotification(
                _localization.GetText("notify_reconnected", _currentLanguage),
                $"{e.BusId} @ {e.ServerIP}",
                Forms.ToolTipIcon.Info);
            lblStatus.Text = $"✓ {_localization.GetText("notify_reconnected", _currentLanguage)}: {e.BusId}";
            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusSuccess");
        });
    }

    private void OnDisconnectedByOwner(object? sender, DisconnectedByOwnerEventArgs e)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            var msg = _localization.GetText("log_disconnected_by_owner", _currentLanguage, e.ServerIP, e.BusId);
            AddLog("Warning", msg);
            ShowNotification(_localization.GetText("notify_connection_lost", _currentLanguage), msg, Forms.ToolTipIcon.Warning);
            lblStatus.Text = msg;
            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusWarning");
        });
    }

    #endregion

    #region Global Hotkey & Headless CLI IPC

    internal static bool TryParseHotkey(string? hotkey, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;
        if (string.IsNullOrWhiteSpace(hotkey)) return false;

        foreach (var rawToken in hotkey.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var token = rawToken.ToUpperInvariant();
            switch (token)
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= MOD_CONTROL;
                    break;
                case "ALT":
                    modifiers |= MOD_ALT;
                    break;
                case "SHIFT":
                    modifiers |= MOD_SHIFT;
                    break;
                default:
                    if (token.Length == 1 && ((token[0] >= 'A' && token[0] <= 'Z') || (token[0] >= '0' && token[0] <= '9')))
                    {
                        virtualKey = token[0];
                    }
                    else if (token.StartsWith('F') && int.TryParse(token[1..], out int fNum) && fNum is >= 1 and <= 24)
                    {
                        virtualKey = (uint)(0x70 + fNum - 1);
                    }
                    break;
            }
        }

        return modifiers != 0 && virtualKey != 0;
    }

    private void InitializeIpcAndHotkey()
    {
        try
        {
            _disconnectAllEvent = new EventWaitHandle(false, EventResetMode.AutoReset, App.DisconnectAllEventName);
            _disconnectAllWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                _disconnectAllEvent,
                (_, _) => _ = Dispatcher.InvokeAsync(() => DisconnectAllDevicesFromHotkeyOrCliAsync("CLI")),
                null,
                Timeout.Infinite,
                false);

            _gracefulExitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, App.GracefulExitEventName);
            _gracefulExitWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                _gracefulExitEvent,
                (_, _) => _ = Dispatcher.InvokeAsync(GracefulShutdownAsync),
                null,
                Timeout.Infinite,
                false);

            _ipcPipeCts = new CancellationTokenSource();
            _ = RunIpcPipeServerAsync(_ipcPipeCts.Token);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[IPC Init] {ex.Message}");
        }

        try
        {
            var hwnd = new WindowInteropHelper(this).EnsureHandle();
            if (hwnd != IntPtr.Zero)
            {
                _hwndSource = HwndSource.FromHwnd(hwnd);
                _hwndSource?.AddHook(WndProc);

                if (!TryParseHotkey(_config.Load().DisconnectAllHotkey, out uint mods, out uint vk))
                {
                    mods = MOD_CONTROL | MOD_ALT;
                    vk = 0x44; // 'D'
                }

                _hotkeyRegistered = RegisterHotKey(hwnd, HOTKEY_ID_DISCONNECT_ALL, mods | MOD_NOREPEAT, vk);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Hotkey Init] {ex.Message}");
        }
    }

    private void CleanupIpcAndHotkey()
    {
        try
        {
            if (_hwndSource != null)
            {
                if (_hotkeyRegistered && _hwndSource.Handle != IntPtr.Zero)
                {
                    UnregisterHotKey(_hwndSource.Handle, HOTKEY_ID_DISCONNECT_ALL);
                    _hotkeyRegistered = false;
                }
                _hwndSource.RemoveHook(WndProc);
                _hwndSource = null;
            }
        }
        catch (Exception ignoreEx) { System.Diagnostics.Debug.WriteLine($"[MainWindow.xaml.cs] {ignoreEx.Message}"); }

        try
        {
            _disconnectAllWaitHandle?.Unregister(null);
            _disconnectAllWaitHandle = null;
            _disconnectAllEvent?.Dispose();
            _disconnectAllEvent = null;

            _gracefulExitWaitHandle?.Unregister(null);
            _gracefulExitWaitHandle = null;
            _gracefulExitEvent?.Dispose();
            _gracefulExitEvent = null;

            _ipcPipeCts?.Cancel();
            _ipcPipeCts?.Dispose();
            _ipcPipeCts = null;
        }
        catch (Exception ignoreEx) { System.Diagnostics.Debug.WriteLine($"[MainWindow.xaml.cs] {ignoreEx.Message}"); }
    }

    private async Task RunIpcPipeServerAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var server = new System.IO.Pipes.NamedPipeServerStream(
                    App.IpcPipeName,
                    System.IO.Pipes.PipeDirection.In,
                    1,
                    System.IO.Pipes.PipeTransmissionMode.Byte,
                    System.IO.Pipes.PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(ct);
                using var reader = new System.IO.StreamReader(server, System.Text.Encoding.UTF8);
                string? line = await reader.ReadLineAsync(ct);
                if (!string.IsNullOrWhiteSpace(line))
                {
                    var parts = line.Split('|', 3, StringSplitOptions.TrimEntries);
                    if (parts.Length == 3 &&
                        parts[0].Equals("CONNECT", StringComparison.OrdinalIgnoreCase) &&
                        USBAnywhere.Utils.InputValidator.IsValidCliServerTarget(parts[1]) &&
                        USBAnywhere.Utils.InputValidator.IsValidCliDeviceTarget(parts[2]))
                    {
                        await Dispatcher.InvokeAsync(() => ConnectCliDeviceAsync(parts[1], parts[2]));
                    }
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                Debug.WriteLine($"[IPC Pipe] {ex.Message}");
                await Task.Delay(250, ct);
            }
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID_DISCONNECT_ALL)
        {
            handled = true;
            _ = Dispatcher.InvokeAsync(() => DisconnectAllDevicesFromHotkeyOrCliAsync("Hotkey"));
        }
        else if (IsAutomaticResumeMessage(msg, wParam))
        {
            _ = Dispatcher.InvokeAsync(OnAutomaticResumeAsync);
        }
        return IntPtr.Zero;
    }

    private void MainWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        if (e.Key == Key.D &&
            mods.HasFlag(ModifierKeys.Control) &&
            (mods.HasFlag(ModifierKeys.Shift) || mods.HasFlag(ModifierKeys.Alt)))
        {
            e.Handled = true;
            _ = DisconnectAllDevicesFromHotkeyOrCliAsync("Hotkey");
        }
    }

    private async Task RefreshConnectedDevicesAsync()
    {
        try
        {
            var connectedDevices = await _usbip.GetConnectedDevicesAsync();
            nodeConnected.Items.Clear();
            foreach (var device in connectedDevices)
            {
                AddDeviceToConnectedTree(device);
            }
            UpdateConnectedCount();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[RefreshConnectedDevices] {ex.Message}");
        }
    }

    private Task RefreshServerDevicesAsync()
    {
        try
        {
            foreach (TreeViewItem hubNode in nodeHubs.Items)
            {
                string serverIp = string.Empty;
                var match = System.Text.RegularExpressions.Regex.Match(
                    hubNode.Header?.ToString() ?? string.Empty,
                    @"🖥️\s+([a-zA-Z0-9\.\-]+)");
                if (match.Success) serverIp = match.Groups[1].Value;

                foreach (TreeViewItem deviceNode in hubNode.Items)
                {
                    if (deviceNode.Tag is UsbDevice dev)
                    {
                        var ip = string.IsNullOrEmpty(dev.ServerIP) ? serverIp : dev.ServerIP;
                        var icon = IsDeviceInConnectedNode(ip, dev.BusId) ? "☑️" : "🔌";
                        deviceNode.Header = $"{icon} {LtrIsolate($"{dev.BusId}: {dev.Description}")}";
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[RefreshServerDevices] {ex.Message}");
        }
        return Task.CompletedTask;
    }

    private async Task DisconnectAllDevicesFromHotkeyOrCliAsync(string triggerSource)
    {
        if (!await _disconnectAllLock.WaitAsync(0))
            return;

        try
        {
            // Clear background reconnect monitor first so devices stay unplugged
            _connectionMonitor.ClearAll();

            int detached = await _usbip.DetachAllConnectedDevicesAsync();
            await RefreshConnectedDevicesAsync();
            await RefreshServerDevicesAsync();

            AddLocalizedLog("Info", "log_disconnect_all_done", detached, triggerSource);
            lblStatus.Text = $"✓ {_localization.GetText("log_disconnected", _currentLanguage)} ({detached})";
            lblStatus.Foreground = (SolidColorBrush)FindResource("StatusSuccess");

            ShowNotification(
                _localization.GetText("log_disconnected", _currentLanguage),
                _localization.GetText("log_disconnect_all_done", _currentLanguage, detached, triggerSource),
                Forms.ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            AddLog("Error", ex.Message);
        }
        finally
        {
            _disconnectAllLock.Release();
        }
    }

    private void StartVhciDeviceStateListener()
    {
        if (_vhciListenerCts != null)
            return;

        var cts = new CancellationTokenSource();
        _vhciListenerCts = cts;

        _vhciListenerTask = Task.Run(async () =>
        {
            try
            {
                await VhciNativeClient.RunDeviceStateListenerAsync(evt =>
                {
                    if ((evt.State == VhciDeviceState.Connected || evt.State == VhciDeviceState.Plugged) &&
                        LogitechUnifyingQuirk.IsSupportedReceiver(evt.Device.VendorId, evt.Device.ProductId))
                    {
                        _ = Task.Run(
                            () => LogitechUnifyingQuirk.TrySwitchVirtualReceiversToStandardHidModeAsync(null, cts.Token),
                            cts.Token);
                    }

                    long seq = Interlocked.Increment(ref _vhciRefreshVersion);
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(120, cts.Token).ConfigureAwait(false);
                        if (cts.IsCancellationRequested || Interlocked.Read(ref _vhciRefreshVersion) != seq)
                            return;

                        await Dispatcher.InvokeAsync(async () =>
                        {
                            await RefreshConnectedDevicesAsync();
                            await RefreshServerDevicesAsync();
                        });
                    }, cts.Token);
                }, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[VhciListener] {ex.Message}");
            }
        });
    }

    private async Task StopVhciDeviceStateListenerAsync()
    {
        var cts = Interlocked.Exchange(ref _vhciListenerCts, null);
        var task = Interlocked.Exchange(ref _vhciListenerTask, null);
        if (cts == null)
            return;

        try
        {
            cts.Cancel();
            if (task != null)
                await Task.WhenAny(task, Task.Delay(3000));
        }
        catch (ObjectDisposedException)
        {
        }
        finally
        {
            try { cts.Dispose(); } catch { }
        }
    }

    #endregion
}
