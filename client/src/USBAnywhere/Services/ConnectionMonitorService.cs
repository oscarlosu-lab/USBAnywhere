using System.Timers;
using Timer = System.Timers.Timer;

using USBAnywhere.Services.Interfaces;

namespace USBAnywhere.Services;

/// <summary>
/// Connection monitor for auto-reconnection
/// Port of PowerShell connection monitoring logic
/// </summary>
public class ConnectionMonitorService : IConnectionMonitorService, IDisposable
{
    private readonly IUsbipService _usbip;
    private readonly IFavoritesService _favorites;
    private readonly Timer _monitorTimer;
    private readonly List<MonitoredDevice> _monitoredDevices = new();
    private readonly object _lock = new();
    private bool _isRunning = false;
    private bool _disposed = false;

    public event EventHandler<ConnectionLostEventArgs>? ConnectionLost;
    public event EventHandler<ConnectionRestoredEventArgs>? ConnectionRestored;

    public Func<bool>? StreamActiveProvider { get; set; }

    public ConnectionMonitorService(IUsbipService usbip, IFavoritesService favorites)
    {
        _usbip = usbip;
        _favorites = favorites;

        // Check every 2 seconds for faster detection, sequential ticks (no re-entrancy)
        _monitorTimer = new Timer(2000);
        _monitorTimer.Elapsed += OnMonitorTick;
        _monitorTimer.AutoReset = false;
    }

    /// <summary>
    /// Start monitoring connections
    /// </summary>
    public void Start()
    {
        lock (_lock)
        {
            if (_isRunning || _disposed) return;
            _isRunning = true;
        }
        try { _monitorTimer.Start(); } catch (ObjectDisposedException) { }
    }

    /// <summary>
    /// Stop monitoring
    /// </summary>
    public void Stop()
    {
        lock (_lock)
        {
            _isRunning = false;
        }
        try { _monitorTimer.Stop(); } catch (ObjectDisposedException) { }
    }

    /// <summary>
    /// Add device to monitor
    /// </summary>
    public void AddDevice(string serverIP, string busId, bool autoReconnect = true, string? receiveMode = null, bool initiallyConnected = true, string? hardwareId = null, bool matchByHardwareId = true)
    {
        var normalizedHwId = string.IsNullOrWhiteSpace(hardwareId) ? null : hardwareId.Trim().ToLowerInvariant();
        lock (_lock)
        {
            var existing = _monitoredDevices.FirstOrDefault(d =>
                string.Equals(d.ServerIP, serverIP, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(d.BusId, busId, StringComparison.OrdinalIgnoreCase));
            if (existing == null && matchByHardwareId && !string.IsNullOrWhiteSpace(normalizedHwId))
            {
                existing = _monitoredDevices.FirstOrDefault(d =>
                    string.Equals(d.ServerIP, serverIP, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(d.HardwareId, normalizedHwId, StringComparison.OrdinalIgnoreCase));
            }
            if (existing != null)
            {
                existing.BusId = busId;
                if (normalizedHwId != null)
                    existing.HardwareId = normalizedHwId;
                existing.MatchByHardwareId = matchByHardwareId;
                if (receiveMode != null)
                    existing.ReceiveMode = receiveMode;
                existing.AutoReconnect = autoReconnect;
                if (initiallyConnected)
                {
                    existing.IsConnected = true;
                    existing.WaitingForStream = false;
                }
                return;
            }

            _monitoredDevices.Add(new MonitoredDevice
            {
                ServerIP = serverIP,
                BusId = busId,
                HardwareId = normalizedHwId,
                MatchByHardwareId = matchByHardwareId,
                AutoReconnect = autoReconnect,
                ReceiveMode = receiveMode,
                IsConnected = initiallyConnected,
                LastCheck = DateTime.Now
            });
        }
    }

    /// <summary>
    /// Remove device from monitoring
    /// </summary>
    public void RemoveDevice(string serverIP, string busId)
    {
        lock (_lock)
        {
            _monitoredDevices.RemoveAll(d => d.ServerIP == serverIP && d.BusId == busId);
        }
    }

    /// <summary>
    /// Clear all monitored devices
    /// </summary>
    public void ClearAll()
    {
        lock (_lock)
        {
            _monitoredDevices.Clear();
        }
    }

    internal MonitoredDevice? GetMonitoredDevice(string serverIP, string busId)
    {
        lock (_lock)
        {
            return _monitoredDevices.FirstOrDefault(d =>
                string.Equals(d.ServerIP, serverIP, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(d.BusId, busId, StringComparison.OrdinalIgnoreCase));
        }
    }

    private async void OnMonitorTick(object? sender, ElapsedEventArgs e)
    {
        lock (_lock)
        {
            if (!_isRunning || _disposed) return;
        }

        try
        {
            List<MonitoredDevice> devicesToCheck;
            lock (_lock)
            {
                devicesToCheck = _monitoredDevices.ToList();
            }

            if (devicesToCheck.Count > 0)
            {
                var connectedDevices = await _usbip.GetConnectedDevicesAsync();

                foreach (var device in devicesToCheck)
                {
                    var isNowConnected = connectedDevices.Any(c =>
                        c.ServerIP == device.ServerIP &&
                        c.BusId == device.BusId);

                    bool fireLost = false;
                    bool fireRestored = false;
                    bool shouldReconnect = false;

                    lock (_lock)
                    {
                        if (!_isRunning || _disposed || !_monitoredDevices.Contains(device))
                            continue;

                        device.LastCheck = DateTime.Now;

                        // Transition: Connected -> Disconnected
                        if (device.IsConnected && !isNowConnected)
                        {
                            device.IsConnected = false;
                            device.ReconnectAttempts = 0;
                            device.LastReconnectAttemptUtc = DateTime.MinValue;
                            fireLost = true;
                            shouldReconnect = ShouldAttemptReconnect(device, DateTime.UtcNow);
                        }
                        // Still disconnected: keep watching for transient drop or physical replug
                        else if (!device.IsConnected && !isNowConnected)
                        {
                            shouldReconnect = ShouldAttemptReconnect(device, DateTime.UtcNow);
                        }
                        // Transition: Disconnected -> Connected externally
                        else if (!device.IsConnected && isNowConnected)
                        {
                            device.IsConnected = true;
                            device.WaitingForStream = false;
                            device.ReconnectAttempts = 0;
                            device.LastReconnectAttemptUtc = DateTime.MinValue;
                            fireRestored = true;
                        }
                    }

                    if (fireLost)
                    {
                        ConnectionLost?.Invoke(this, new ConnectionLostEventArgs
                        {
                            ServerIP = device.ServerIP,
                            BusId = device.BusId
                        });
                    }

                    if (shouldReconnect)
                    {
                        await TryReconnect(device);
                    }

                    if (fireRestored)
                    {
                        ConnectionRestored?.Invoke(this, new ConnectionRestoredEventArgs
                        {
                            ServerIP = device.ServerIP,
                            BusId = device.BusId
                        });
                    }
                }
            }
        }
        catch (Exception dbgEx)
        {
            System.Diagnostics.Debug.WriteLine($"[ConnectionMonitorService] {dbgEx.Message}");
        }
        finally
        {
            lock (_lock)
            {
                if (_isRunning && !_disposed)
                {
                    try { _monitorTimer.Start(); } catch (ObjectDisposedException) { }
                }
            }
        }
    }

    internal static bool ShouldAttemptReconnect(MonitoredDevice device, DateTime nowUtc)
    {
        if (!device.AutoReconnect || device.IsReconnecting)
            return false;

        if (device.LastReconnectAttemptUtc == DateTime.MinValue)
            return true;

        double requiredSeconds = device.ReconnectAttempts < 3
            ? 2.0
            : Math.Min(15.0, 4.0 + (device.ReconnectAttempts - 3) * 2.0);

        return (nowUtc - device.LastReconnectAttemptUtc).TotalSeconds >= requiredSeconds;
    }

    /// <summary>
    /// True when the device belongs to an "only-during-stream" favorite and no stream is active.
    /// </summary>
    private async Task<bool> IsWaitingForStreamAsync(MonitoredDevice device)
    {
        if (StreamActiveProvider?.Invoke() == true)
            return false;

        var sameHost = _favorites.GetFavorites()
            .Where(f => ConnectedDeviceMatcher.HostsEquivalent(f.ServerIP, device.ServerIP))
            .ToList();

        var exact = sameHost.FirstOrDefault(f =>
            string.Equals(f.BusId, device.BusId, StringComparison.OrdinalIgnoreCase));
        if (exact != null)
            return IsStreamOnly(exact);

        if (string.IsNullOrWhiteSpace(device.HardwareId))
            return false;

        var moved = sameHost.FirstOrDefault(f => f.MatchByHardwareId && IsStreamOnly(f) &&
            string.Equals(f.HardwareId, device.HardwareId, StringComparison.OrdinalIgnoreCase));
        if (moved == null)
            return false;

        // An identical device still on the favorite's own BusId means this one is not the favorite.
        var remoteDevices = await _usbip.ListDevicesAsync(device.ServerIP);
        return !remoteDevices.Any(d =>
            string.Equals(d.BusId, moved.BusId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(d.HardwareId, moved.HardwareId, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsStreamOnly(Models.FavoriteDevice favorite) =>
        string.Equals(favorite.AttachMode, "only-during-stream", StringComparison.OrdinalIgnoreCase);

    internal async Task TryReconnect(MonitoredDevice device)
    {
        int attemptNumber;
        lock (_lock)
        {
            if (!_isRunning || _disposed || !_monitoredDevices.Contains(device) || device.IsReconnecting)
                return;
            device.IsReconnecting = true;
            device.LastReconnectAttemptUtc = DateTime.UtcNow;
            device.ReconnectAttempts++;
            attemptNumber = device.ReconnectAttempts;
        }

        try
        {
            if (await IsWaitingForStreamAsync(device))
            {
                device.WaitingForStream = true;
                return;
            }
            if (device.WaitingForStream)
            {
                // The stream-start handler attaches this favorite itself: give it a head start.
                device.WaitingForStream = false;
                lock (_lock) { device.ReconnectAttempts = 4; }
                return;
            }

            var favs = _favorites.GetFavorites();
            var fav = favs.FirstOrDefault(f =>
                string.Equals(f.ServerIP, device.ServerIP, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(f.BusId, device.BusId, StringComparison.OrdinalIgnoreCase));
            if (fav == null && !string.IsNullOrWhiteSpace(device.HardwareId))
            {
                fav = favs.FirstOrDefault(f =>
                    string.Equals(f.ServerIP, device.ServerIP, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(f.HardwareId, device.HardwareId, StringComparison.OrdinalIgnoreCase));
            }

            var effectiveHwId = !string.IsNullOrWhiteSpace(device.HardwareId) ? device.HardwareId : fav?.HardwareId;
            bool allowVidPid = fav != null ? fav.MatchByHardwareId : device.MatchByHardwareId;

            string targetIp = device.ServerIP;
            string targetBusId = device.BusId;
            string? previousBusId = null;

            async Task<bool> TryRemapTargetAsync(List<Models.UsbDevice> remoteDevices)
            {
                if (!allowVidPid || string.IsNullOrWhiteSpace(effectiveHwId))
                    return false;

                var exact = remoteDevices.FirstOrDefault(d =>
                    string.Equals(d.BusId, targetBusId, StringComparison.OrdinalIgnoreCase));
                bool stillSameDevice = exact != null &&
                    string.Equals(exact.HardwareId, effectiveHwId, StringComparison.OrdinalIgnoreCase);
                if (stillSameDevice)
                    return !exact!.IsConnected;

                if (fav != null)
                {
                    var (resolvedIp, resolvedBusId, resolvedChanged) = await _favorites.ResolveFavoriteTargetAsync(fav);
                    if (resolvedChanged)
                    {
                        previousBusId = targetBusId;
                        targetIp = resolvedIp;
                        targetBusId = resolvedBusId;
                        lock (_lock)
                        {
                            device.ServerIP = resolvedIp;
                            device.BusId = resolvedBusId;
                        }
                        return true;
                    }
                    return false;
                }

                var candidates = remoteDevices
                    .Where(d => string.Equals(d.HardwareId, effectiveHwId, StringComparison.OrdinalIgnoreCase) && !d.IsConnected)
                    .ToList();
                if (candidates.Count == 1)
                {
                    previousBusId = targetBusId;
                    targetBusId = candidates[0].BusId;
                    lock (_lock)
                    {
                        device.BusId = targetBusId;
                    }
                    return true;
                }
                return false;
            }

            // After initial attempt fails (e.g. physical unplug or cleanup wait),
            // verify the device actually exists on the server (or moved BusId with same VID:PID) before issuing BIND + attach.
            if (attemptNumber > 1)
            {
                var remoteDevices = await _usbip.ListDevicesAsync(targetIp);
                var target = remoteDevices.FirstOrDefault(d =>
                    string.Equals(d.BusId, targetBusId, StringComparison.OrdinalIgnoreCase));
                bool hwMismatch = target != null && allowVidPid && !string.IsNullOrWhiteSpace(effectiveHwId) &&
                    !string.Equals(target.HardwareId, effectiveHwId, StringComparison.OrdinalIgnoreCase);
                if (target == null || hwMismatch)
                {
                    if (!await TryRemapTargetAsync(remoteDevices))
                        return;
                }
                else if (target.IsConnected)
                {
                    return;
                }
            }

            var result = await _usbip.ConnectAsync(targetIp, targetBusId, device.ReceiveMode);
            if (!result.Success && attemptNumber == 1 && allowVidPid && !string.IsNullOrWhiteSpace(effectiveHwId))
            {
                var remoteDevices = await _usbip.ListDevicesAsync(targetIp);
                if (await TryRemapTargetAsync(remoteDevices))
                {
                    result = await _usbip.ConnectAsync(targetIp, targetBusId, device.ReceiveMode);
                }
            }

            if (result.Success && await IsWaitingForStreamAsync(device))
            {
                // The stream ended while this attach was in flight.
                var attached = (await _usbip.GetConnectedDevicesAsync())
                    .FirstOrDefault(d => ConnectedDeviceMatcher.IsMatch(d, targetIp, targetBusId));
                if (attached != null)
                    await _usbip.DisconnectAsync(attached.Port);
                return;
            }

            if (result.Success)
            {
                bool fireRestored = false;
                lock (_lock)
                {
                    if (_monitoredDevices.Contains(device))
                    {
                        device.IsConnected = true;
                        device.ReconnectAttempts = 0;
                        device.LastReconnectAttemptUtc = DateTime.MinValue;
                        fireRestored = true;
                    }
                }

                if (fireRestored)
                {
                    ConnectionRestored?.Invoke(this, new ConnectionRestoredEventArgs
                    {
                        ServerIP = targetIp,
                        BusId = targetBusId,
                        PreviousBusId = previousBusId
                    });
                }
            }
        }
        catch (Exception dbgEx)
        {
            System.Diagnostics.Debug.WriteLine($"[ConnectionMonitorService] {dbgEx.Message}");
        }
        finally
        {
            lock (_lock)
            {
                device.IsReconnecting = false;
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _isRunning = false;
        }
        try { _monitorTimer.Stop(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[ConnectionMonitorService.cs] {ex.Message}"); }
        _monitorTimer.Dispose();
    }
}

internal class MonitoredDevice
{
    public string ServerIP { get; set; } = "";
    public string BusId { get; set; } = "";
    public string? HardwareId { get; set; }
    public bool MatchByHardwareId { get; set; } = true;
    public string? ReceiveMode { get; set; }
    public bool IsConnected { get; set; }
    public bool AutoReconnect { get; set; }
    public int ReconnectAttempts { get; set; }
    public DateTime LastCheck { get; set; }
    public DateTime LastReconnectAttemptUtc { get; set; } = DateTime.MinValue;
    public bool IsReconnecting { get; set; }
    public bool WaitingForStream { get; set; }
}
