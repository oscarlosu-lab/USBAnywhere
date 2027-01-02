using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using Avalonia.Media;
using USBAnywhere.Linux.Services;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using USBAnywhere.Utils;

namespace USBAnywhere.Linux.ViewModels;

public sealed class RemoteDeviceItem
{
    public UsbDevice Device { get; init; } = new();
    public string BusId => Device.BusId;
    public string HardwareId => Device.HardwareId;
    public string Description => Device.Description;
    public string Serial => string.IsNullOrWhiteSpace(Device.Serial) ? "-" : Device.Serial;
    public string QuirkBadge => LinuxControlClient.ComputeQuirkBadge(Device.VendorId, Device.ProductId, Device.Description);
    public string DisplayLine => string.IsNullOrEmpty(QuirkBadge)
        ? $"{BusId}  {HardwareId}  {Description}"
        : $"{BusId}  {HardwareId}  {Description}  [{QuirkBadge}]";
}

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IConfigService _configService;
    private readonly INetworkScanner _scanner;
    private readonly LinuxControlClient _ctlClient;
    private readonly LinuxAppLocalization _loc = new();
    private readonly PairingClientService _pairingClient;
    private readonly LinuxUpdateService _updateService = new();
    private System.Timers.Timer? _updateCheckTimer;
    private readonly CancellationTokenSource _updateStartupCts = new();
    private bool _isUpdating;
    private readonly Action<bool>? _onThemeChanged;
    private readonly Func<string, List<LocalUsbDevice>>? _localSysfsReader;

    private AppConfig _config;
    private LinuxUpdateInfo? _pendingUpdate;
    private bool _autoCheckUpdates;
    private string _currentLanguage;
    private bool _isDarkTheme;
    private bool _minimizeToTray;
    private bool _isBusy;
    private string _statusMessage;
    private string _subnetInput;
    private string _manualHostInput = string.Empty;
    private string _pairingCodeInput = string.Empty;
    private string _generatedPairingSummary = string.Empty;
    private string _clientFingerprint = string.Empty;
    private string _mtlsHostInput = string.Empty;
    private string _mtlsPortInput = "3243";
    private string _mtlsServerNameInput = string.Empty;
    private string _mtlsServerPinInput = string.Empty;
    private string _mtlsStatusMessage = string.Empty;
    private PairedServerEntry? _selectedPairedServer;
    private bool _isServerRunning;
    private string _serverLanIp = string.Empty;
    private string? _selectedServer;
    private RemoteDeviceItem? _selectedRemoteDevice;
    private ConnectedDevice? _selectedAttachedPort;
    private LocalUsbDevice? _selectedLocalDevice;
    private FavoriteDevice? _selectedFavorite;

    public MainViewModel(
        IConfigService? configService = null,
        INetworkScanner? scanner = null,
        LinuxControlClient? ctlClient = null,
        Action<bool>? onThemeChanged = null,
        Func<string, List<LocalUsbDevice>>? localSysfsReader = null)
    {
        _configService = configService ?? new LinuxConfigService();
        _scanner = scanner ?? new NetworkScanner();
        _ctlClient = ctlClient ?? new LinuxControlClient(configService: _configService);
        _pairingClient = new PairingClientService(_configService);
        _onThemeChanged = onThemeChanged;
        _localSysfsReader = localSysfsReader;

        _config = _configService.Load();
        _currentLanguage = LocalizationService.ResolveLanguage(_config.Language);
        _isDarkTheme = !string.Equals(_config.Theme, "light", StringComparison.OrdinalIgnoreCase);
        _minimizeToTray = _config.MinimizeToTray;
        _autoCheckUpdates = _config.AutoCheckUpdates;
        _subnetInput = string.IsNullOrWhiteSpace(_config.LastSubnet) ? DetectDefaultSubnet() : _config.LastSubnet!;
        _manualHostInput = _config.LastServerIP ?? string.Empty;
        _statusMessage = _loc.GetText("linux_status_ready", _currentLanguage);

        foreach (var fav in _config.Favorites)
        {
            Favorites.Add(fav);
        }
        RefreshPairedServers();
        try
        {
            _clientFingerprint = SecureClientIdentity.FormatFingerprint(SecureClientIdentity.GetFingerprint());
        }
        catch (Exception ex)
        {
            _mtlsStatusMessage = ex.Message;
        }

        ScanNetworkCommand = new AsyncRelayCommand(ScanNetworkAsync);
        QueryRemoteHostCommand = new AsyncRelayCommand(QueryRemoteHostAsync);
        AttachSelectedCommand = new AsyncRelayCommand(AttachSelectedAsync);
        DetachSelectedCommand = new AsyncRelayCommand(DetachSelectedAsync);
        DetachAllCommand = new AsyncRelayCommand(DetachAllAsync);
        AddFavoriteCommand = new AsyncRelayCommand(AddSelectedFavorite);
        PairRemoteCommand = new AsyncRelayCommand(PairRemoteAsync);

        RefreshLocalCommand = new AsyncRelayCommand(RefreshServerStateAsync);
        ShareSelectedCommand = new AsyncRelayCommand(ShareSelectedAsync);
        UnshareSelectedCommand = new AsyncRelayCommand(UnshareSelectedAsync);
        StartServerCommand = new AsyncRelayCommand(() => ControlServerAsync("start"));
        StopServerCommand = new AsyncRelayCommand(() => ControlServerAsync("stop"));
        RestartServerCommand = new AsyncRelayCommand(() => ControlServerAsync("restart"));
        GeneratePairingCommand = new AsyncRelayCommand(GeneratePairingAsync);

        ConnectFavoriteCommand = new AsyncRelayCommand(ConnectFavoriteAsync);
        RemoveFavoriteCommand = new AsyncRelayCommand(RemoveSelectedFavorite);

        ToggleLanguageCommand = new AsyncRelayCommand(ToggleLanguage);
        ToggleThemeCommand = new AsyncRelayCommand(ToggleTheme);
        ExportDiagnosticsCommand = new AsyncRelayCommand(ExportDiagnosticsAsync);
        CheckUpdatesManualCommand = new AsyncRelayCommand(() => CheckUpdatesAsync(isManual: true));
        UpdateNowCommand = new AsyncRelayCommand(ApplyPendingUpdateAsync);
        PostponeUpdateCommand = new AsyncRelayCommand(PostponeUpdate);
        SkipUpdateCommand = new AsyncRelayCommand(SkipUpdate);
        ClearLogsCommand = new AsyncRelayCommand(() => ActivityLogs.Clear());

        RotateMtlsKeyCommand = new AsyncRelayCommand(RotateMtlsKey);
        TestAndPairMtlsCommand = new AsyncRelayCommand(TestAndPairMtlsAsync);
        ForgetPairedServerCommand = new AsyncRelayCommand(ForgetSelectedPairedServer);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<string> DiscoveredServers { get; } = new();
    public ObservableCollection<RemoteDeviceItem> RemoteDevices { get; } = new();
    public ObservableCollection<ConnectedDevice> AttachedPorts { get; } = new();
    public ObservableCollection<LocalUsbDevice> LocalDevices { get; } = new();
    public ObservableCollection<FavoriteDevice> Favorites { get; } = new();
    public ObservableCollection<PairedServerEntry> PairedServers { get; } = new();
    public ObservableCollection<string> ActivityLogs { get; } = new();
    public IReadOnlyList<LanguageOption> LanguageOptions => LinuxAppLocalization.LanguageOptions;

    public AsyncRelayCommand ScanNetworkCommand { get; }
    public AsyncRelayCommand QueryRemoteHostCommand { get; }
    public AsyncRelayCommand AttachSelectedCommand { get; }
    public AsyncRelayCommand DetachSelectedCommand { get; }
    public AsyncRelayCommand DetachAllCommand { get; }
    public AsyncRelayCommand AddFavoriteCommand { get; }
    public AsyncRelayCommand PairRemoteCommand { get; }

    public AsyncRelayCommand RefreshLocalCommand { get; }
    public AsyncRelayCommand ShareSelectedCommand { get; }
    public AsyncRelayCommand UnshareSelectedCommand { get; }
    public AsyncRelayCommand StartServerCommand { get; }
    public AsyncRelayCommand StopServerCommand { get; }
    public AsyncRelayCommand RestartServerCommand { get; }
    public AsyncRelayCommand GeneratePairingCommand { get; }

    public AsyncRelayCommand ConnectFavoriteCommand { get; }
    public AsyncRelayCommand RemoveFavoriteCommand { get; }

    public AsyncRelayCommand ToggleLanguageCommand { get; }
    public AsyncRelayCommand ToggleThemeCommand { get; }
    public AsyncRelayCommand ExportDiagnosticsCommand { get; }
    public AsyncRelayCommand CheckUpdatesManualCommand { get; }
    public AsyncRelayCommand UpdateNowCommand { get; }
    public AsyncRelayCommand PostponeUpdateCommand { get; }
    public AsyncRelayCommand SkipUpdateCommand { get; }
    public AsyncRelayCommand ClearLogsCommand { get; }
    public AsyncRelayCommand RotateMtlsKeyCommand { get; }
    public AsyncRelayCommand TestAndPairMtlsCommand { get; }
    public AsyncRelayCommand ForgetPairedServerCommand { get; }

    public string CurrentLanguage
    {
        get => _currentLanguage;
        set
        {
            var resolved = LocalizationService.ResolveLanguage(value);
            if (_currentLanguage == resolved) return;
            _currentLanguage = resolved;
            _config.Language = resolved;
            _configService.Save(_config);
            OnPropertyChanged(string.Empty);
        }
    }

    public LanguageOption SelectedLanguageOption
    {
        get => LanguageOptions.FirstOrDefault(o => string.Equals(o.Code, _currentLanguage, StringComparison.OrdinalIgnoreCase))
               ?? LanguageOptions[0];
        set
        {
            if (value != null)
            {
                CurrentLanguage = value.Code;
            }
        }
    }

    public FlowDirection WindowFlowDirection => LinuxAppLocalization.GetAvaloniaFlowDirection(_currentLanguage);
    public string LanguageBadge => LocalizationService.GetLanguageBadge(_currentLanguage);

    public bool IsDarkTheme
    {
        get => _isDarkTheme;
        set
        {
            if (_isDarkTheme == value) return;
            _isDarkTheme = value;
            _config.Theme = value ? "dark" : "light";
            _configService.Save(_config);
            _onThemeChanged?.Invoke(value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(ThemeButtonLabel));
        }
    }

    public bool MinimizeToTray
    {
        get => _minimizeToTray;
        set
        {
            if (_minimizeToTray == value) return;
            _minimizeToTray = value;
            _config.MinimizeToTray = value;
            _configService.Save(_config);
            OnPropertyChanged();
        }
    }

    public bool AutoCheckUpdates
    {
        get => _autoCheckUpdates;
        set
        {
            if (_autoCheckUpdates == value) return;
            _autoCheckUpdates = value;
            _config.AutoCheckUpdates = value;
            _configService.Save(_config);
            OnPropertyChanged();
        }
    }

    public bool HasPendingUpdate => _pendingUpdate is not null;
    public string UpdateBannerTitle => _pendingUpdate is null
        ? string.Empty
        : _loc.GetText("update_banner_title", _currentLanguage).Replace("{0}", _pendingUpdate.LatestVersion);
    public string UpdateNowLabel => _loc.GetText("update_btn_now", _currentLanguage);
    public string UpdatePostponeLabel => _loc.GetText("update_btn_postpone", _currentLanguage);
    public string UpdateSkipLabel => _loc.GetText("update_btn_skip", _currentLanguage);
    public string AutoCheckUpdatesLabel => _loc.GetText("chk_auto_check_updates", _currentLanguage);

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (_isBusy == value) return;
            _isBusy = value;
            OnPropertyChanged();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (_statusMessage == value) return;
            _statusMessage = value;
            OnPropertyChanged();
        }
    }

    public string SubnetInput
    {
        get => _subnetInput;
        set
        {
            if (_subnetInput == value) return;
            _subnetInput = value;
            OnPropertyChanged();
        }
    }

    public string ManualHostInput
    {
        get => _manualHostInput;
        set
        {
            if (_manualHostInput == value) return;
            _manualHostInput = value;
            OnPropertyChanged();
        }
    }

    public string PairingCodeInput
    {
        get => _pairingCodeInput;
        set
        {
            if (_pairingCodeInput == value) return;
            _pairingCodeInput = value;
            OnPropertyChanged();
        }
    }

    public string GeneratedPairingSummary
    {
        get => _generatedPairingSummary;
        private set
        {
            if (_generatedPairingSummary == value) return;
            _generatedPairingSummary = value;
            OnPropertyChanged();
        }
    }

    public string ClientFingerprint
    {
        get => _clientFingerprint;
        private set
        {
            if (_clientFingerprint == value) return;
            _clientFingerprint = value;
            OnPropertyChanged();
        }
    }

    public string MtlsHostInput
    {
        get => _mtlsHostInput;
        set
        {
            if (_mtlsHostInput == value) return;
            _mtlsHostInput = value;
            OnPropertyChanged();
        }
    }

    public string MtlsPortInput
    {
        get => _mtlsPortInput;
        set
        {
            if (_mtlsPortInput == value) return;
            _mtlsPortInput = value;
            OnPropertyChanged();
        }
    }

    public string MtlsServerNameInput
    {
        get => _mtlsServerNameInput;
        set
        {
            if (_mtlsServerNameInput == value) return;
            _mtlsServerNameInput = value;
            OnPropertyChanged();
        }
    }

    public string MtlsServerPinInput
    {
        get => _mtlsServerPinInput;
        set
        {
            if (_mtlsServerPinInput == value) return;
            _mtlsServerPinInput = value;
            OnPropertyChanged();
        }
    }

    public string MtlsStatusMessage
    {
        get => _mtlsStatusMessage;
        private set
        {
            if (_mtlsStatusMessage == value) return;
            _mtlsStatusMessage = value;
            OnPropertyChanged();
        }
    }

    public PairedServerEntry? SelectedPairedServer
    {
        get => _selectedPairedServer;
        set { _selectedPairedServer = value; OnPropertyChanged(); }
    }

    public bool IsServerRunning
    {
        get => _isServerRunning;
        private set
        {
            if (_isServerRunning == value) return;
            _isServerRunning = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ServerStatusLabel));
        }
    }

    public string ServerLanIp
    {
        get => _serverLanIp;
        private set
        {
            if (_serverLanIp == value) return;
            _serverLanIp = value;
            OnPropertyChanged();
        }
    }

    public string? SelectedServer
    {
        get => _selectedServer;
        set
        {
            if (_selectedServer == value) return;
            _selectedServer = value;
            if (!string.IsNullOrWhiteSpace(value))
            {
                ManualHostInput = value;
                _ = QueryRemoteHostAsync();
            }
            OnPropertyChanged();
        }
    }

    public RemoteDeviceItem? SelectedRemoteDevice
    {
        get => _selectedRemoteDevice;
        set { _selectedRemoteDevice = value; OnPropertyChanged(); }
    }

    public ConnectedDevice? SelectedAttachedPort
    {
        get => _selectedAttachedPort;
        set { _selectedAttachedPort = value; OnPropertyChanged(); }
    }

    public LocalUsbDevice? SelectedLocalDevice
    {
        get => _selectedLocalDevice;
        set { _selectedLocalDevice = value; OnPropertyChanged(); }
    }

    public FavoriteDevice? SelectedFavorite
    {
        get => _selectedFavorite;
        set { _selectedFavorite = value; OnPropertyChanged(); }
    }

    // Localized UI bindings
    public string AppSubtitle => _loc.GetText("linux_app_subtitle", _currentLanguage);
    public string TabClientLabel => _loc.GetText("linux_tab_client", _currentLanguage);
    public string TabServerLabel => _loc.GetText("linux_tab_server", _currentLanguage);
    public string TabFavoritesLabel => _loc.GetText("linux_tab_favorites", _currentLanguage);
    public string TabSettingsLabel => _loc.GetText("linux_tab_settings", _currentLanguage);
    public string ScanLabel => _loc.GetText("linux_scan", _currentLanguage);
    public string RefreshLabel => _loc.GetText("linux_refresh", _currentLanguage);
    public string ConnectLabel => _loc.GetText("linux_connect", _currentLanguage);
    public string DisconnectLabel => _loc.GetText("linux_disconnect", _currentLanguage);
    public string DisconnectAllLabel => _loc.GetText("linux_disconnect_all", _currentLanguage);
    public string AddFavoriteLabel => _loc.GetText("linux_add_favorite", _currentLanguage);
    public string RemoveFavoriteLabel => _loc.GetText("linux_remove_favorite", _currentLanguage);
    public string ShareLabel => _loc.GetText("linux_share", _currentLanguage);
    public string UnshareLabel => _loc.GetText("linux_unshare", _currentLanguage);
    public string ServerStartLabel => _loc.GetText("linux_server_start", _currentLanguage);
    public string ServerStopLabel => _loc.GetText("linux_server_stop", _currentLanguage);
    public string ServerRestartLabel => _loc.GetText("linux_server_restart", _currentLanguage);
    public string ServerStatusLabel => IsServerRunning
        ? _loc.GetText("linux_server_running", _currentLanguage)
        : _loc.GetText("linux_server_stopped", _currentLanguage);
    public string LocalDevicesLabel => _loc.GetText("linux_local_devices", _currentLanguage);
    public string RemoteDevicesLabel => _loc.GetText("linux_remote_devices", _currentLanguage);
    public string AttachedPortsLabel => _loc.GetText("linux_attached_ports", _currentLanguage);
    public string HostPlaceholder => _loc.GetText("linux_host_placeholder", _currentLanguage);
    public string SubnetPlaceholder => _loc.GetText("linux_subnet_placeholder", _currentLanguage);
    public string PairTitle => _loc.GetText("linux_pair_title", _currentLanguage);
    public string PairCodePlaceholder => _loc.GetText("linux_pair_code_placeholder", _currentLanguage);
    public string PairConnectLabel => _loc.GetText("linux_pair_connect", _currentLanguage);
    public string PairGenerateLabel => _loc.GetText("linux_pair_generate", _currentLanguage);
    public string ThemeLabel => _loc.GetText("linux_theme_label", _currentLanguage);
    public string ThemeButtonLabel => IsDarkTheme
        ? _loc.GetText("linux_theme_dark", _currentLanguage)
        : _loc.GetText("linux_theme_light", _currentLanguage);
    public string LanguageLabel => _loc.GetText("linux_language_label", _currentLanguage);
    public string LanguageToggleLabel => _loc.GetText("linux_lang_toggle", _currentLanguage);
    public string MinimizeTrayLabel => _loc.GetText("linux_minimize_tray", _currentLanguage);
    public string ExportDiagLabel => _loc.GetText("linux_export_diag", _currentLanguage);
    public string ActivityLogLabel => _loc.GetText("linux_activity_log", _currentLanguage);
    public string PolkitNoteLabel => _loc.GetText("linux_polkit_note", _currentLanguage);
    public string MatchVidPidLabel => _loc.GetText("linux_match_vidpid", _currentLanguage);
    public string TrayShowLabel => _loc.GetText("linux_tray_show", _currentLanguage);
    public string TrayQuitLabel => _loc.GetText("linux_tray_quit", _currentLanguage);
    public string TabMtlsLabel => _loc.GetText("pair_tab_mtls", _currentLanguage);
    public string MtlsPcPinLabel => _loc.GetText("pair_mtls_pc_pin", _currentLanguage);
    public string MtlsCopyLabel => _loc.GetText("pair_mtls_copy", _currentLanguage);
    public string MtlsRotateLabel => _loc.GetText("pair_mtls_rotate", _currentLanguage);
    public string MtlsHostLabel => _loc.GetText("pair_mtls_host", _currentLanguage);
    public string MtlsPortLabel => _loc.GetText("pair_mtls_port", _currentLanguage);
    public string MtlsNameLabel => _loc.GetText("pair_mtls_name", _currentLanguage);
    public string MtlsServerPinLabel => _loc.GetText("pair_mtls_server_pin", _currentLanguage);
    public string MtlsTestPairLabel => _loc.GetText("pair_mtls_btn", _currentLanguage);
    public string MtlsPairedListLabel => _loc.GetText("pair_mtls_list", _currentLanguage);
    public string MtlsForgetLabel => _loc.GetText("linux_remove_favorite", _currentLanguage);

    public async Task InitializeAsync()
    {
        await RefreshServerStateAsync();
        if (_config.AutoScanOnStart)
        {
            await ScanNetworkAsync();
        }
        StartAutoUpdateMonitor();
    }

    private static void RunOnUi(Action action)
    {
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            action();
        else
            Avalonia.Threading.Dispatcher.UIThread.Post(action);
    }

    private void StartAutoUpdateMonitor()
    {
        if (_updateCheckTimer is not null) return;
        _updateCheckTimer = new System.Timers.Timer(TimeSpan.FromHours(1).TotalMilliseconds)
        {
            AutoReset = true,
            Enabled = true
        };
        _updateCheckTimer.Elapsed += (_, _) => _ = CheckUpdatesAsync(isManual: false);
        var ct = _updateStartupCts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(2500, ct);
                if (!ct.IsCancellationRequested)
                    await CheckUpdatesAsync(isManual: false);
            }
            catch (OperationCanceledException) { }
        }, ct);
    }

    public Task CheckUpdatesAutomaticallyAsync() => CheckUpdatesAsync(isManual: false);

    public async Task CheckUpdatesAsync(bool isManual)
    {
        try
        {
            var now = DateTime.UtcNow;
            if (!isManual && !UpdatePromptPolicy.ShouldRunAutomaticCheck(_config.AutoCheckUpdates, _config.LastUpdateCheckUtc, now))
                return;

            var info = await _updateService.CheckForUpdatesAsync();
            RunOnUi(() =>
            {
                _config.LastUpdateCheckUtc = now;
                _configService.Save(_config);

                if (!UpdatePromptPolicy.ShouldPromptForUpdate(
                        info.CurrentVersion,
                        info.LatestVersion,
                        _config.AutoCheckUpdates,
                        _config.SkippedUpdateVersion,
                        _config.UpdateSnoozeUntilUtc,
                        now,
                        isManualCheck: isManual))
                {
                    if (isManual)
                        StatusMessage = $"Up to date (v{info.CurrentVersion})";
                    return;
                }

                _pendingUpdate = info;
                OnPropertyChanged(nameof(HasPendingUpdate));
                OnPropertyChanged(nameof(UpdateBannerTitle));
                AppendLog($"Update available: v{info.LatestVersion}");
            });
        }
        catch (Exception ex)
        {
            RunOnUi(() =>
            {
                if (isManual)
                    StatusMessage = ex.Message;
                AppendLog($"Update check skipped: {ex.Message}");
            });
        }
    }

    public async Task ApplyPendingUpdateAsync()
    {
        if (_pendingUpdate is null || _isUpdating) return;
        _isUpdating = true;
        try
        {
            _config.UpdateSnoozeUntilUtc = null;
            _config.SkippedUpdateVersion = string.Empty;
            _configService.Save(_config);

            var (ok, err) = await _updateService.DownloadAndVerifyOrOpenAsync(_pendingUpdate);
            RunOnUi(() =>
            {
                if (ok)
                {
                    ClearPendingUpdate();
                }
                else if (!string.IsNullOrWhiteSpace(err))
                {
                    StatusMessage = err;
                    AppendLog($"Update failed: {err}");
                }
            });
        }
        finally
        {
            _isUpdating = false;
        }
    }

    public void PostponeUpdate()
    {
        _config.UpdateSnoozeUntilUtc = UpdatePromptPolicy.CreateSnoozeUntil(DateTime.UtcNow);
        _configService.Save(_config);
        ClearPendingUpdate();
    }

    public void SkipUpdate()
    {
        if (_pendingUpdate is not null)
        {
            _config.SkippedUpdateVersion = UpdatePromptPolicy.NormalizeVersion(_pendingUpdate.LatestVersion);
            _config.UpdateSnoozeUntilUtc = null;
            _configService.Save(_config);
        }
        ClearPendingUpdate();
    }

    private void ClearPendingUpdate()
    {
        _pendingUpdate = null;
        OnPropertyChanged(nameof(HasPendingUpdate));
        OnPropertyChanged(nameof(UpdateBannerTitle));
    }

    public void ToggleLanguage()
    {
        CurrentLanguage = LocalizationService.ToggleLanguage(_currentLanguage);
        AppendLog($"Language switched to {CurrentLanguage}");
    }

    public void ToggleTheme()
    {
        IsDarkTheme = !IsDarkTheme;
    }

    public async Task ScanNetworkAsync()
    {
        IsBusy = true;
        try
        {
            var subnet = SubnetInput.Trim();
            _config.LastSubnet = subnet;
            _configService.Save(_config);
            var hosts = await _scanner.ScanNetworkAsync(subnet);
            DiscoveredServers.Clear();
            foreach (var host in hosts)
            {
                DiscoveredServers.Add(host);
            }

            if (DiscoveredServers.Count > 0 && string.IsNullOrWhiteSpace(ManualHostInput))
            {
                SelectedServer = DiscoveredServers[0];
            }

            StatusMessage = $"LAN scan: {DiscoveredServers.Count} server(s)";
            AppendLog(StatusMessage);
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
            AppendLog($"Scan error: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task QueryRemoteHostAsync()
    {
        var host = ManualHostInput.Trim();
        if (!InputValidator.IsValidHostOrHostPort(host))
        {
            StatusMessage = "Invalid server host.";
            return;
        }

        IsBusy = true;
        try
        {
            _config.LastServerIP = host;
            _configService.Save(_config);

            var devs = await _ctlClient.QueryRemoteDevicesAsync(host);
            RemoteDevices.Clear();
            foreach (var d in devs)
            {
                RemoteDevices.Add(new RemoteDeviceItem { Device = d });
            }

            await RefreshAttachedPortsAsync();
            StatusMessage = $"{host}: {RemoteDevices.Count} remote device(s)";
            AppendLog(StatusMessage);
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
            AppendLog($"Query error for {host}: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task AttachSelectedAsync()
    {
        if (SelectedRemoteDevice == null)
        {
            return;
        }

        var host = string.IsNullOrWhiteSpace(SelectedRemoteDevice.Device.RemoteIp)
            ? ManualHostInput.Trim()
            : SelectedRemoteDevice.Device.RemoteIp;
        var busId = SelectedRemoteDevice.BusId;

        IsBusy = true;
        try
        {
            var res = await _ctlClient.AttachAsync(host, busId);
            StatusMessage = res.Success ? $"Connected {busId} ({host})" : (res.Error ?? "Attach failed");
            AppendLog(StatusMessage);
            await RefreshAttachedPortsAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
            AppendLog($"Attach error for {busId} ({host}): {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task DetachSelectedAsync()
    {
        if (SelectedAttachedPort == null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var port = SelectedAttachedPort.Port.ToString();
            var res = await _ctlClient.DetachAsync(port);
            StatusMessage = res.Success ? $"Disconnected port {port}" : (res.Error ?? "Detach failed");
            AppendLog(StatusMessage);
            await RefreshAttachedPortsAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
            AppendLog($"Operation error: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task DetachAllAsync()
    {
        IsBusy = true;
        try
        {
            var res = await _ctlClient.DetachAsync("all");
            StatusMessage = res.Success ? "Disconnected all ports" : (res.Error ?? "Disconnect all failed");
            AppendLog(StatusMessage);
            await RefreshAttachedPortsAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RefreshAttachedPortsAsync()
    {
        var ports = await _ctlClient.GetAttachedPortsAsync();
        AttachedPorts.Clear();
        foreach (var p in ports)
        {
            AttachedPorts.Add(p);
        }
    }

    public void AddSelectedFavorite()
    {
        if (SelectedRemoteDevice == null)
        {
            return;
        }

        var d = SelectedRemoteDevice.Device;
        var host = string.IsNullOrWhiteSpace(d.RemoteIp) ? ManualHostInput.Trim() : d.RemoteIp;
        var existing = Favorites.FirstOrDefault(f =>
            string.Equals(f.ServerIP, host, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(f.BusId, d.BusId, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            return;
        }

        var fav = new FavoriteDevice
        {
            ServerIP = host,
            BusId = d.BusId,
            Description = d.Description,
            HardwareId = d.HardwareId,
            Revision = d.Revision,
            DeviceSerial = d.Serial,
            MatchByHardwareId = true,
            AddedDate = DateTime.UtcNow.ToString("O")
        };

        Favorites.Add(fav);
        _config.Favorites = Favorites.ToList();
        _configService.Save(_config);
        StatusMessage = $"Added favorite {d.Description}";
        AppendLog(StatusMessage);
    }

    public void RemoveSelectedFavorite()
    {
        if (SelectedFavorite == null)
        {
            return;
        }

        var removed = SelectedFavorite;
        Favorites.Remove(removed);
        _config.Favorites = Favorites.ToList();
        _configService.Save(_config);
        StatusMessage = $"Removed favorite {removed.Description}";
        AppendLog(StatusMessage);
    }

    public async Task ConnectFavoriteAsync()
    {
        if (SelectedFavorite == null)
        {
            return;
        }

        var fav = SelectedFavorite;
        IsBusy = true;
        try
        {
            var remoteDevices = await _ctlClient.QueryRemoteDevicesAsync(fav.ServerIP);
            var (match, remapped) = LinuxConfigService.ResolveFavoriteTarget(fav, remoteDevices);
            var targetBusId = match?.BusId ?? fav.BusId;

            var res = await _ctlClient.AttachAsync(fav.ServerIP, targetBusId);
            if (res.Success && remapped && match != null)
            {
                fav.BusId = match.BusId;
                _config.Favorites = Favorites.ToList();
                _configService.Save(_config);
            }

            StatusMessage = res.Success
                ? (remapped ? $"Connected {fav.Description} (remapped BusID -> {targetBusId})" : $"Connected {fav.Description}")
                : (res.Error ?? "Favorite attach failed");
            AppendLog(StatusMessage);
            await RefreshAttachedPortsAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task PairRemoteAsync()
    {
        var host = ManualHostInput.Trim();
        var code = PairingCodeInput.Trim();
        IsBusy = true;
        try
        {
            var (ok, _, msg) = await _pairingClient.PairWithServerAsync(host, code);
            StatusMessage = msg;
            AppendLog(ok ? $"Paired with {host}" : $"Pairing failed: {msg}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RefreshServerStateAsync()
    {
        var localList = _localSysfsReader != null
            ? _localSysfsReader("/sys/bus/usb/devices")
            : LinuxControlClient.ReadLocalSysfsDevices();
        LocalDevices.Clear();
        foreach (var dev in localList)
        {
            LocalDevices.Add(dev);
        }

        var status = await _ctlClient.GetServerStatusAsync();
        IsServerRunning = status.Running;
        ServerLanIp = status.LanIp;
        await RefreshAttachedPortsAsync();
    }

    public async Task ShareSelectedAsync()
    {
        if (SelectedLocalDevice == null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var res = await _ctlClient.ShareDeviceAsync(SelectedLocalDevice.BusId);
            StatusMessage = res.Success ? $"Shared {SelectedLocalDevice.BusId}" : (res.Error ?? "Share failed");
            AppendLog(StatusMessage);
            await RefreshServerStateAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task UnshareSelectedAsync()
    {
        if (SelectedLocalDevice == null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var res = await _ctlClient.UnshareDeviceAsync(SelectedLocalDevice.BusId);
            StatusMessage = res.Success ? $"Unshared {SelectedLocalDevice.BusId}" : (res.Error ?? "Unshare failed");
            AppendLog(StatusMessage);
            await RefreshServerStateAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ControlServerAsync(string action)
    {
        IsBusy = true;
        try
        {
            var res = await _ctlClient.ControlServiceAsync(action);
            StatusMessage = res.Success ? $"Server {action} OK" : (res.Error ?? $"Server {action} failed");
            AppendLog(StatusMessage);
            await RefreshServerStateAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task GeneratePairingAsync()
    {
        IsBusy = true;
        try
        {
            var info = await _ctlClient.GeneratePairingAsync();
            GeneratedPairingSummary = info != null
                ? $"Code: {info.Code} ({info.ExpiresIn}s) | {info.Ua2Token}"
                : "Pairing generation unavailable";
            AppendLog(GeneratedPairingSummary);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ExportDiagnosticsAsync()
    {
        IsBusy = true;
        try
        {
            var res = await _ctlClient.ExportDiagnosticsAsync();
            StatusMessage = res.Success
                ? $"Diagnostics exported ({res.EntryCount}): {res.ZipPath}"
                : (res.Error ?? "Diagnostics export failed");
            AppendLog(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void RefreshPairedServers()
    {
        _config = _configService.Load();
        PairedServers.Clear();
        if (_config.PairedServers != null)
        {
            foreach (var entry in _config.PairedServers)
            {
                PairedServers.Add(entry);
            }
        }
    }

    public void RotateMtlsKey()
    {
        try
        {
            using var fresh = SecureClientIdentity.RotateIdentity();
            ClientFingerprint = SecureClientIdentity.FormatFingerprint(SecureClientIdentity.ComputeFingerprint(fresh));
            _ctlClient.ResetMutualTlsBridges();
            MtlsStatusMessage = _loc.GetText("pair_mtls_rotated", _currentLanguage);
            AppendLog(MtlsStatusMessage);
        }
        catch (Exception ex)
        {
            MtlsStatusMessage = ex.Message;
            AppendLog($"mTLS key rotate failed: {ex.Message}");
        }
    }

    public async Task TestAndPairMtlsAsync()
    {
        var rawHost = MtlsHostInput.Trim();
        if (!InputValidator.TryParseHostAndPort(rawHost, out var bareHost, out var parsedPort))
        {
            MtlsStatusMessage = "Invalid server host.";
            return;
        }

        int tlsPort = int.TryParse(MtlsPortInput.Trim(), out var p) && InputValidator.IsValidTcpPort(p)
            ? p
            : (parsedPort != InputValidator.DefaultUsbipPort ? parsedPort : 3243);

        var normPin = SecureClientIdentity.NormalizeFingerprint(MtlsServerPinInput);
        if (normPin == null)
        {
            MtlsStatusMessage = _loc.GetText("pair_mtls_err_pin", _currentLanguage);
            return;
        }

        IsBusy = true;
        try
        {
            using var clientCert = SecureClientIdentity.GetOrCreateIdentity();
            var res = await TlsTunnelBridge.TestMutualTlsAsync(bareHost, tlsPort, normPin, clientCert);
            if (!res.Success)
            {
                MtlsStatusMessage = $"[{res.FailureKind}] {res.Message}";
                AppendLog($"mTLS pair failed for {bareHost}:{tlsPort}: {MtlsStatusMessage}");
                return;
            }

            var cfg = _configService.Load();
            cfg.PairedServers ??= new List<PairedServerEntry>();
            cfg.PairedServers.RemoveAll(s => string.Equals(s.Host, bareHost, StringComparison.OrdinalIgnoreCase));
            var serverName = string.IsNullOrWhiteSpace(MtlsServerNameInput) ? bareHost : MtlsServerNameInput.Trim();
            cfg.PairedServers.Add(new PairedServerEntry
            {
                Host = bareHost,
                ServerName = serverName,
                TlsPort = tlsPort,
                TlsFingerprint = normPin,
                UseTls = true,
                UseMutualTls = true,
                PairedAtUtc = DateTime.UtcNow.ToString("O")
            });
            _configService.Save(cfg);
            RefreshPairedServers();
            MtlsStatusMessage = $"{res.Protocol} OK ({res.DeviceCount})";
            StatusMessage = $"Paired (mTLS) with {bareHost}:{tlsPort}";
            AppendLog(StatusMessage);
        }
        catch (Exception ex)
        {
            MtlsStatusMessage = ex.Message;
            StatusMessage = ex.Message;
            AppendLog($"mTLS pair error for {bareHost}:{tlsPort}: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void ForgetSelectedPairedServer()
    {
        if (SelectedPairedServer == null)
        {
            return;
        }

        var host = SelectedPairedServer.Host;
        if (_ctlClient.ForgetPairedServer(host))
        {
            RefreshPairedServers();
            MtlsStatusMessage = $"Forgot {host}";
            AppendLog(MtlsStatusMessage);
        }
    }

    public void Dispose()
    {
        _updateStartupCts.Cancel();
        _updateStartupCts.Dispose();
        _updateCheckTimer?.Stop();
        _updateCheckTimer?.Dispose();
        _updateCheckTimer = null;
        _ctlClient.Dispose();
    }

    private void AppendLog(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {InputValidator.ForLog(message)}";
        ActivityLogs.Insert(0, line);
        while (ActivityLogs.Count > 200)
        {
            ActivityLogs.RemoveAt(ActivityLogs.Count - 1);
        }
    }

    private static string DetectDefaultSubnet()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        return NetworkScanner.BuildCidrFromInterface(ua.Address, ua.IPv4Mask);
                    }
                }
            }
        }
        catch
        {
            // Fallback to common LAN CIDR
        }

        return "192.168.1.0/24";
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
