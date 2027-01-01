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
    private bool _resumeAfterSleep;
    private int _sleepEpoch;
    private int _resumedEpoch;

    public event EventHandler<ConnectionLostEventArgs>? ConnectionLost;
    public event EventHandler<ConnectionRestoredEventArgs>? ConnectionRestored;
    public event EventHandler<DisconnectedByOwnerEventArgs>? DisconnectedByOwner;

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

    internal bool IsRunning { get { lock (_lock) return _isRunning; } }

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
            _resumeAfterSleep = false;
            _resumedEpoch = ++_sleepEpoch; // a wake-up still in progress must not start it again
        }
        try { _monitorTimer.Stop(); } catch (ObjectDisposedException) { }
    }

    /// <summary>
    /// Pause monitoring while the PC sleeps, remembering whether it was running.
    /// </summary>
    public void PauseForSleep()
    {
        lock (_lock)
        {
            _resumeAfterSleep |= _isRunning;
            _isRunning = false;
            _sleepEpoch++;
        }
        try { _monitorTimer.Stop(); } catch (ObjectDisposedException) { }
    }

    /// <summary>
    /// Claims the wake-up of the last sleep. Returns 0 when there is none or it is already being handled
    /// (Windows can announce the same wake-up more than once).
    /// </summary>
    public int TryBeginResume()
    {
        lock (_lock)
        {
            if (_resumedEpoch == _sleepEpoch) return 0;
            _resumedEpoch = _sleepEpoch;
            return _sleepEpoch;
        }
    }

    /// <summary>
    /// Monitoring goes on after the wake-up even if no device could be restored yet, for example
    /// because the network was not ready. Does nothing if the PC went back to sleep meanwhile.
    /// </summary>
    public void CompleteResume(int epoch, bool start = false)
    {
        lock (_lock)
        {
            if (epoch == 0 || epoch != _sleepEpoch || (!_resumeAfterSleep && !start)) return;
            _resumeAfterSleep = false;
        }
        Start();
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
                ConnectedDeviceMatcher.HostsEquivalent(d.ServerIP, serverIP) &&
                string.Equals(d.BusId, busId, StringComparison.OrdinalIgnoreCase));
            if (existing == null && matchByHardwareId && !string.IsNullOrWhiteSpace(normalizedHwId))
            {
                // Only coalesce onto a disconnected entry so a second connected identical twin is never overwritten.
                existing = _monitoredDevices.FirstOrDefault(d =>
                    !d.IsConnected &&
                    ConnectedDeviceMatcher.HostsEquivalent(d.ServerIP, serverIP) &&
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
                existing.OwnerBlockedNotified = false;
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
    /// Options a device was connected with, or null when it is not monitored
    /// </summary>
    public (string? ReceiveMode, bool MatchByHardwareId)? GetDeviceOptions(string serverIP, string busId)
    {
        lock (_lock)
        {
            var device = _monitoredDevices.FirstOrDefault(d =>
                ConnectedDeviceMatcher.HostsEquivalent(d.ServerIP, serverIP) &&
                string.Equals(d.BusId, busId, StringComparison.OrdinalIgnoreCase));
            return device == null ? null : (device.ReceiveMode, device.MatchByHardwareId);
        }
    }

    /// <summary>
    /// Remove device from monitoring
    /// </summary>
    public void RemoveDevice(string serverIP, string busId)
    {
        lock (_lock)
        {
            _monitoredDevices.RemoveAll(d =>
                ConnectedDeviceMatcher.HostsEquivalent(d.ServerIP, serverIP) &&
                string.Equals(d.BusId, busId, StringComparison.OrdinalIgnoreCase));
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
                ConnectedDeviceMatcher.HostsEquivalent(d.ServerIP, serverIP) &&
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
                        ConnectedDeviceMatcher.IsMatch(c, device.ServerIP, device.BusId));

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
                            device.WaitingForStream = false;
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
                if (!device.WaitingForStream)
                {
                    device.WaitingForStream = true;
                    // Cancel the kernel driver's 30 s internal reattach loop for stream-only favorites outside a stream.
                    await _usbip.StopKernelAttachAttemptsAsync(device.ServerIP, device.BusId);
                }
                return;
            }
            if (device.WaitingForStream)
            {
                // The stream-start handler attaches this favorite itself: give it a head start.
                device.WaitingForStream = false;
                lock (_lock) { device.ReconnectAttempts = 4; }
                return;
            }

            List<Models.UsbDevice>? cachedRemoteDevices = null;
            async Task<List<Models.UsbDevice>> GetRemoteDevicesAsync(string ip)
            {
                if (cachedRemoteDevices != null && ConnectedDeviceMatcher.HostsEquivalent(device.ServerIP, ip))
                    return cachedRemoteDevices;
                var list = await _usbip.ListDevicesAsync(ip);
                if (ConnectedDeviceMatcher.HostsEquivalent(device.ServerIP, ip))
                    cachedRemoteDevices = list;
                return list;
            }

            var favs = _favorites.GetFavorites();
            var fav = favs.FirstOrDefault(f =>
                ConnectedDeviceMatcher.HostsEquivalent(f.ServerIP, device.ServerIP) &&
                string.Equals(f.BusId, device.BusId, StringComparison.OrdinalIgnoreCase));
            if (fav == null && !string.IsNullOrWhiteSpace(device.HardwareId))
            {
                var hwCandidates = favs.Where(f =>
                    f.MatchByHardwareId &&
                    ConnectedDeviceMatcher.HostsEquivalent(f.ServerIP, device.ServerIP) &&
                    string.Equals(f.HardwareId, device.HardwareId, StringComparison.OrdinalIgnoreCase)).ToList();
                if (hwCandidates.Count > 0)
                {
                    var remoteForFav = await GetRemoteDevicesAsync(device.ServerIP);
                    fav = hwCandidates.FirstOrDefault(f =>
                        !remoteForFav.Any(d =>
                            string.Equals(d.BusId, f.BusId, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(d.HardwareId, f.HardwareId, StringComparison.OrdinalIgnoreCase) &&
                            (string.IsNullOrWhiteSpace(f.DeviceSerial) ||
                             string.IsNullOrWhiteSpace(d.Serial) ||
                             string.Equals(d.Serial, f.DeviceSerial, StringComparison.OrdinalIgnoreCase))));
                }
            }

            var effectiveHwId = !string.IsNullOrWhiteSpace(device.HardwareId) ? device.HardwareId : fav?.HardwareId;
            bool allowVidPid = fav != null ? fav.MatchByHardwareId : device.MatchByHardwareId;

            string targetIp = device.ServerIP;
            string targetBusId = device.BusId;
            string? previousBusId = null;

            static bool HasMatchingSerialElsewhere(
                List<Models.UsbDevice> remoteDevices,
                string currentBusId,
                string? hardwareId,
                string? desiredSerial)
            {
                if (string.IsNullOrWhiteSpace(hardwareId) || string.IsNullOrWhiteSpace(desiredSerial))
                    return false;
                return remoteDevices.Any(d =>
                    !string.Equals(d.BusId, currentBusId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(d.HardwareId, hardwareId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(d.Serial, desiredSerial, StringComparison.OrdinalIgnoreCase));
            }

            async Task<bool> TryRemapTargetAsync(List<Models.UsbDevice> remoteDevices)
            {
                if (!allowVidPid || string.IsNullOrWhiteSpace(effectiveHwId))
                    return false;

                var exact = remoteDevices.FirstOrDefault(d =>
                    string.Equals(d.BusId, targetBusId, StringComparison.OrdinalIgnoreCase));
                // Only treat a changed serial on the same BusId+HardwareId as a different device when
                // another remote device with the same HardwareId actually carries the favorite's serial.
                // Otherwise (replaced controller or firmware serial change), keep v4.0.0 reconnect behavior.
                bool serialMovedElsewhere = exact != null &&
                    !string.IsNullOrWhiteSpace(fav?.DeviceSerial) &&
                    !string.IsNullOrWhiteSpace(exact.Serial) &&
                    !string.Equals(exact.Serial, fav.DeviceSerial, StringComparison.OrdinalIgnoreCase) &&
                    HasMatchingSerialElsewhere(remoteDevices, targetBusId, effectiveHwId, fav.DeviceSerial);
                bool stillSameDevice = exact != null &&
                    string.Equals(exact.HardwareId, effectiveHwId, StringComparison.OrdinalIgnoreCase) &&
                    !serialMovedElsewhere;
                if (stillSameDevice)
                    return !exact!.IsConnected;

                if (fav != null)
                {
                    var (resolvedIp, resolvedBusId, resolvedChanged) = await _favorites.ResolveFavoriteTargetAsync(fav);
                    if (resolvedChanged)
                    {
                        var oldIp = targetIp;
                        var oldBusId = targetBusId;
                        previousBusId = oldBusId;
                        targetIp = resolvedIp;
                        targetBusId = resolvedBusId;
                        lock (_lock)
                        {
                            device.ServerIP = resolvedIp;
                            device.BusId = resolvedBusId;
                        }
                        await _usbip.StopKernelAttachAttemptsAsync(oldIp, oldBusId);
                        return true;
                    }
                    return false;
                }

                var candidates = remoteDevices
                    .Where(d => string.Equals(d.HardwareId, effectiveHwId, StringComparison.OrdinalIgnoreCase) && !d.IsConnected)
                    .ToList();
                if (candidates.Count == 1)
                {
                    var oldIp = targetIp;
                    var oldBusId = targetBusId;
                    previousBusId = oldBusId;
                    targetBusId = candidates[0].BusId;
                    lock (_lock)
                    {
                        device.BusId = targetBusId;
                    }
                    await _usbip.StopKernelAttachAttemptsAsync(oldIp, oldBusId);
                    return true;
                }
                return false;
            }

            // After initial attempt fails (e.g. physical unplug or cleanup wait),
            // verify the device actually exists on the server (or moved BusId with same VID:PID) before issuing BIND + attach.
            if (attemptNumber > 1)
            {
                var remoteDevices = await GetRemoteDevicesAsync(targetIp);
                var target = remoteDevices.FirstOrDefault(d =>
                    string.Equals(d.BusId, targetBusId, StringComparison.OrdinalIgnoreCase));
                bool serialMovedElsewhere = target != null &&
                    !string.IsNullOrWhiteSpace(fav?.DeviceSerial) &&
                    !string.IsNullOrWhiteSpace(target.Serial) &&
                    !string.Equals(target.Serial, fav.DeviceSerial, StringComparison.OrdinalIgnoreCase) &&
                    HasMatchingSerialElsewhere(remoteDevices, targetBusId, effectiveHwId, fav.DeviceSerial);
                bool hwMismatch = target != null && allowVidPid && !string.IsNullOrWhiteSpace(effectiveHwId) &&
                    (!string.Equals(target.HardwareId, effectiveHwId, StringComparison.OrdinalIgnoreCase) || serialMovedElsewhere);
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

            bool HandleDisconnectedByOwner(Models.OperationResult opResult)
            {
                if (opResult.Success ||
                    !string.Equals(opResult.Reason, UsbipService.ReasonDisconnectedByOwner, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                bool notify = false;
                lock (_lock)
                {
                    device.AutoReconnect = false;
                    device.ReconnectAttempts = 0;
                    device.LastReconnectAttemptUtc = DateTime.MinValue;
                    if (!device.OwnerBlockedNotified)
                    {
                        device.OwnerBlockedNotified = true;
                        notify = true;
                    }
                }
                if (notify)
                {
                    DisconnectedByOwner?.Invoke(this, new DisconnectedByOwnerEventArgs
                    {
                        ServerIP = targetIp,
                        BusId = targetBusId,
                        Message = opResult.Error
                    });
                }
                return true;
            }

            var result = await _usbip.ConnectAsync(targetIp, targetBusId, device.ReceiveMode);
            // Stop immediately on owner disconnect BEFORE attempting VID/PID remap so a veto on one twin
            // never hops onto another identical device on the same server.
            if (HandleDisconnectedByOwner(result))
                return;

            if (!result.Success && attemptNumber == 1 && allowVidPid && !string.IsNullOrWhiteSpace(effectiveHwId))
            {
                var remoteDevices = await GetRemoteDevicesAsync(targetIp);
                if (await TryRemapTargetAsync(remoteDevices))
                {
                    result = await _usbip.ConnectAsync(targetIp, targetBusId, device.ReceiveMode);
                    if (HandleDisconnectedByOwner(result))
                        return;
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
    public bool OwnerBlockedNotified { get; set; }
}
