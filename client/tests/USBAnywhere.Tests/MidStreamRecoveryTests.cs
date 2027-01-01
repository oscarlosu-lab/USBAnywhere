using System.Net;
using System.Reflection;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using Xunit;

namespace USBAnywhere.Tests;

/// <summary>Mid-stream power-cycle recovery, obsolete BusId retry cancellation, and identical-twin protection (#49).</summary>
public class MidStreamRecoveryTests
{
    private const string Host = "192.0.2.1";
    private const string Pad = "054c:0ce6";

    private readonly FakeUsbip _usbip = DispatchProxy.Create<IUsbipService, FakeUsbip>() as FakeUsbip ?? throw new InvalidOperationException();
    private readonly AppConfig _config = new();
    private bool _streaming;

    private ConnectionMonitorService CreateMonitor(params FavoriteDevice[] favorites)
    {
        _config.Favorites.AddRange(favorites);
        var usbip = (IUsbipService)(object)_usbip;
        return new ConnectionMonitorService(usbip, new FavoritesService(new FakeConfig(_config), usbip, (_, _) => Task.FromResult(Array.Empty<IPAddress>())))
        {
            StreamActiveProvider = () => _streaming
        };
    }

    private static FavoriteDevice Favorite(string mode, string busId = "1-5", string host = Host, bool matchVidPid = true, string? serial = null) => new()
    {
        ServerIP = host,
        BusId = busId,
        HardwareId = Pad,
        AttachMode = mode,
        MatchByHardwareId = matchVidPid,
        DeviceSerial = serial
    };

    private static UsbDevice Remote(string busId, string? serial = null, bool connected = false) => new()
    {
        ServerIP = Host,
        BusId = busId,
        HardwareId = Pad,
        Serial = serial ?? string.Empty,
        IsConnected = connected
    };

    [Fact]
    public async Task MidStreamRemap_Attempt1_CancelsKernelRetriesOnOldBusId_AndReconnects()
    {
        _streaming = true;
        _usbip.FailingBusIds.Add("1-5");
        _usbip.Remote.Add(Remote("1-6"));
        using var monitor = CreateMonitor(Favorite("only-during-stream"));
        ConnectionRestoredEventArgs? restored = null;
        monitor.ConnectionRestored += (_, e) => restored = e;

        monitor.AddDevice(Host, "1-5", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: false, hardwareId: Pad, matchByHardwareId: true);
        monitor.Start();
        var device = monitor.GetMonitoredDevice(Host, "1-5")!;
        await monitor.TryReconnect(device);
        monitor.Stop();

        Assert.NotNull(restored);
        Assert.Equal("1-5", restored!.PreviousBusId);
        Assert.Equal("1-6", restored.BusId);
        Assert.Contains((Host, "1-6"), _usbip.ConnectCalls);
        Assert.Contains(((string?)Host, (string?)"1-5"), _usbip.StopKernelCalls);
    }

    [Fact]
    public async Task MidStreamRemap_LaterAttempt_CancelsKernelRetriesOnOldBusId_AndReconnects()
    {
        _streaming = true;
        _usbip.FailingBusIds.Add("1-5");
        using var monitor = CreateMonitor(Favorite("only-during-stream"));
        ConnectionRestoredEventArgs? restored = null;
        monitor.ConnectionRestored += (_, e) => restored = e;

        monitor.AddDevice(Host, "1-5", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: false, hardwareId: Pad, matchByHardwareId: true);
        monitor.Start();
        var device = monitor.GetMonitoredDevice(Host, "1-5")!;

        // Attempt 1: device still rebooting, absent on server.
        await monitor.TryReconnect(device);
        Assert.Null(restored);

        // Attempt 2: device re-enumerates under new BusId 1-6.
        _usbip.Remote.Add(Remote("1-6"));
        await monitor.TryReconnect(device);
        monitor.Stop();

        Assert.NotNull(restored);
        Assert.Equal("1-5", restored!.PreviousBusId);
        Assert.Equal("1-6", restored.BusId);
        Assert.Contains((Host, "1-6"), _usbip.ConnectCalls);
        Assert.Contains(((string?)Host, (string?)"1-5"), _usbip.StopKernelCalls);
    }

    [Fact]
    public async Task NoStream_StreamOnlyFavorite_DoesNotReconnectOrRemap()
    {
        _streaming = false;
        _usbip.Remote.Add(Remote("1-6"));
        using var monitor = CreateMonitor(Favorite("only-during-stream"));

        monitor.AddDevice(Host, "1-5", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: false, hardwareId: Pad, matchByHardwareId: true);
        monitor.Start();
        await monitor.TryReconnect(monitor.GetMonitoredDevice(Host, "1-5")!);
        monitor.Stop();

        Assert.Empty(_usbip.ConnectCalls);
    }

    [Fact]
    public async Task AlwaysMode_RemapPreserved_AndCancelsStaleBusId()
    {
        _streaming = false;
        _usbip.FailingBusIds.Add("1-5");
        _usbip.Remote.Add(Remote("1-6"));
        using var monitor = CreateMonitor(Favorite("always"));
        ConnectionRestoredEventArgs? restored = null;
        monitor.ConnectionRestored += (_, e) => restored = e;

        monitor.AddDevice(Host, "1-5", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: false, hardwareId: Pad, matchByHardwareId: true);
        monitor.Start();
        await monitor.TryReconnect(monitor.GetMonitoredDevice(Host, "1-5")!);
        monitor.Stop();

        Assert.NotNull(restored);
        Assert.Equal("1-5", restored!.PreviousBusId);
        Assert.Equal("1-6", restored.BusId);
        Assert.Contains((Host, "1-6"), _usbip.ConnectCalls);
        Assert.Contains(((string?)Host, (string?)"1-5"), _usbip.StopKernelCalls);
    }

    [Fact]
    public void AddDevice_DoesNotOverwriteConnectedIdenticalTwin()
    {
        using var monitor = CreateMonitor();

        monitor.AddDevice(Host, "1-5", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: true, hardwareId: Pad, matchByHardwareId: true);
        monitor.AddDevice(Host, "1-6", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: true, hardwareId: Pad, matchByHardwareId: true);

        Assert.NotNull(monitor.GetMonitoredDevice(Host, "1-5"));
        Assert.NotNull(monitor.GetMonitoredDevice(Host, "1-6"));
    }

    [Fact]
    public async Task TryReconnect_NonFavoriteTwin_DoesNotInheritStreamOnlyFavorite()
    {
        _streaming = false;
        // Favorite 1-5 is still on server; non-favorite twin 1-6 dropped while no stream is active.
        _usbip.Remote.Add(Remote("1-5", connected: false));
        _usbip.Remote.Add(Remote("1-6", connected: false));
        using var monitor = CreateMonitor(Favorite("only-during-stream", busId: "1-5", matchVidPid: true));

        monitor.AddDevice(Host, "1-6", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: false, hardwareId: Pad, matchByHardwareId: true);
        monitor.Start();
        await monitor.TryReconnect(monitor.GetMonitoredDevice(Host, "1-6")!);
        monitor.Stop();

        Assert.Single(_usbip.ConnectCalls);
        Assert.Equal((Host, "1-6"), _usbip.ConnectCalls[0]);
        Assert.Equal("1-5", _config.Favorites[0].BusId);
    }

    [Fact]
    public async Task TryReconnect_DifferentSerialOnSameBusId_RemapsToMatchingSerial()
    {
        _streaming = true;
        _usbip.FailingBusIds.Add("1-5");
        _usbip.Remote.Add(Remote("1-5", serial: "SER-B"));
        using var monitor = CreateMonitor(Favorite("only-during-stream", busId: "1-5", matchVidPid: true, serial: "SER-A"));
        ConnectionRestoredEventArgs? restored = null;
        monitor.ConnectionRestored += (_, e) => restored = e;

        monitor.AddDevice(Host, "1-5", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: false, hardwareId: Pad, matchByHardwareId: true);
        monitor.Start();
        var device = monitor.GetMonitoredDevice(Host, "1-5")!;
        // Attempt 1: only SER-B is present on 1-5; SER-A has not re-enumerated yet.
        await monitor.TryReconnect(device);
        Assert.Null(restored);
        int callsBeforeAttempt2 = _usbip.ConnectCalls.Count;

        // Attempt 2: server now has SER-B on 1-5 (not failing anymore) and SER-A on 1-6.
        // Serial mismatch on 1-5 must trigger remap to 1-6 instead of attaching SER-B.
        _usbip.FailingBusIds.Clear();
        _usbip.Remote.Add(Remote("1-6", serial: "SER-A"));
        await monitor.TryReconnect(device);
        monitor.Stop();

        Assert.NotNull(restored);
        Assert.Equal("1-5", restored!.PreviousBusId);
        Assert.Equal("1-6", restored.BusId);
        Assert.Contains(((string?)Host, (string?)"1-5"), _usbip.StopKernelCalls);
        Assert.DoesNotContain((Host, "1-5"), _usbip.ConnectCalls.Skip(callsBeforeAttempt2));
        Assert.Contains((Host, "1-6"), _usbip.ConnectCalls.Skip(callsBeforeAttempt2));
    }

    [Fact]
    public async Task AlwaysMode_SerialChangedOnOnlyDevice_StillReconnectsOnAttempt2()
    {
        _streaming = false;
        _usbip.FailingBusIds.Add("1-5");
        _usbip.Remote.Add(Remote("1-5", serial: "NEW-FW-SERIAL"));
        using var monitor = CreateMonitor(Favorite("always", busId: "1-5", matchVidPid: true, serial: "OLD-SERIAL"));
        ConnectionRestoredEventArgs? restored = null;
        monitor.ConnectionRestored += (_, e) => restored = e;

        monitor.AddDevice(Host, "1-5", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: false, hardwareId: Pad, matchByHardwareId: true);
        monitor.Start();
        var device = monitor.GetMonitoredDevice(Host, "1-5")!;

        // Attempt 1 fails transiently; no other device carries OLD-SERIAL.
        await monitor.TryReconnect(device);
        Assert.Null(restored);

        // Attempt 2 must keep v4.0.0 behavior and reconnect to 1-5 instead of stalling forever.
        _usbip.FailingBusIds.Clear();
        await monitor.TryReconnect(device);
        monitor.Stop();

        Assert.NotNull(restored);
        Assert.Equal(Host, restored!.ServerIP);
        Assert.Equal("1-5", restored.BusId);
        Assert.Null(restored.PreviousBusId);
        Assert.Empty(_usbip.StopKernelCalls);
    }

    [Fact]
    public async Task StreamStop_UnregistersFavorite_NoFalseConnectionLostOrRace()
    {
        _streaming = true;
        var fav = Favorite("only-during-stream", busId: "1-5", matchVidPid: true);
        using var monitor = CreateMonitor(fav);
        bool lostFired = false;
        monitor.ConnectionLost += (_, _) => lostFired = true;

        StreamingSessionMonitor.RegisterStreamAttachedFavorite(monitor, fav, Host + ":3240", "1-5", "low-latency");
        Assert.NotNull(monitor.GetMonitoredDevice(Host, "1-5"));

        // Stop stream removes the monitored favorite BEFORE detaching so no false ConnectionLost fires.
        StreamingSessionMonitor.UnregisterStreamAttachedFavorite(monitor, Host, "1-5");
        Assert.Null(monitor.GetMonitoredDevice(Host, "1-5"));

        _streaming = false;
        await Task.Delay(100);
        monitor.Stop();

        Assert.False(lostFired);
        Assert.Empty(_usbip.ConnectCalls);
    }

    [Fact]
    public async Task TryReconnect_AmbiguousIdenticalTwinsWithoutSerial_DoesNotGuess()
    {
        _streaming = true;
        _usbip.FailingBusIds.Add("1-5");
        _usbip.Remote.Add(Remote("1-6"));
        _usbip.Remote.Add(Remote("1-7"));
        using var monitor = CreateMonitor(Favorite("only-during-stream", busId: "1-5", matchVidPid: true));

        monitor.AddDevice(Host, "1-5", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: false, hardwareId: Pad, matchByHardwareId: true);
        monitor.Start();
        await monitor.TryReconnect(monitor.GetMonitoredDevice(Host, "1-5")!);
        monitor.Stop();

        Assert.DoesNotContain((Host, "1-6"), _usbip.ConnectCalls);
        Assert.DoesNotContain((Host, "1-7"), _usbip.ConnectCalls);
    }

    [Fact]
    public async Task StreamStart_RegistersFavoriteInConnectionMonitor_SoMidStreamPowerCycleRecovers()
    {
        _streaming = true;
        _usbip.FailingBusIds.Add("1-5");
        _usbip.Remote.Add(Remote("1-6"));
        var fav = Favorite("only-during-stream", busId: "1-5", matchVidPid: true);
        using var monitor = CreateMonitor(fav);
        ConnectionRestoredEventArgs? restored = null;
        monitor.ConnectionRestored += (_, e) => restored = e;

        StreamingSessionMonitor.RegisterStreamAttachedFavorite(monitor, fav, Host, "1-5", "low-latency");
        var device = monitor.GetMonitoredDevice(Host, "1-5");
        Assert.NotNull(device);
        Assert.True(device!.IsConnected);
        Assert.Equal(Pad, device.HardwareId);

        // Simulate controller power cycle mid-stream and re-enumeration to 1-6.
        device.IsConnected = false;
        await monitor.TryReconnect(device);
        monitor.Stop();

        Assert.NotNull(restored);
        Assert.Equal("1-5", restored!.PreviousBusId);
        Assert.Equal("1-6", restored.BusId);
        Assert.Contains((Host, "1-6"), _usbip.ConnectCalls);
        Assert.Contains(((string?)Host, (string?)"1-5"), _usbip.StopKernelCalls);
    }

    private sealed class FakeConfig(AppConfig config) : IConfigService
    {
        public AppConfig Load() => config;
        public void Save(AppConfig _) { }
        public void SetLanguage(string _) { }
    }

    public class FakeUsbip : DispatchProxy
    {
        public List<UsbDevice> Remote { get; } = new();
        public List<ConnectedDevice> Connected { get; } = new();
        public HashSet<string> FailingBusIds { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<(string Ip, string BusId)> ConnectCalls { get; } = new();
        public List<int> DisconnectCalls { get; } = new();
        public List<(string? Host, string? BusId)> StopKernelCalls { get; } = new();

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method!.Name)
            {
                case nameof(IUsbipService.ListDevicesAsync):
                case nameof(IUsbipService.ListRemoteDevicesAsync):
                    return Task.FromResult(Remote.ToList());
                case nameof(IUsbipService.GetConnectedDevicesAsync):
                    return Task.FromResult(Connected.ToList());
                case nameof(IUsbipService.ConnectAsync):
                {
                    string ip = (string)args![0]!;
                    string busId = (string)args[1]!;
                    ConnectCalls.Add((ip, busId));
                    if (FailingBusIds.Contains(busId))
                        return Task.FromResult(new OperationResult { Success = false, Error = "BusId not found" });
                    return Task.FromResult(new OperationResult { Success = true });
                }
                case nameof(IUsbipService.DisconnectAsync):
                    DisconnectCalls.Add((int)args![0]!);
                    return Task.FromResult(new OperationResult { Success = true });
                case nameof(IUsbipService.StopKernelAttachAttemptsAsync):
                    StopKernelCalls.Add(((string?)args?[0], (string?)args?[1]));
                    return Task.FromResult(1);
                default:
                    throw new NotSupportedException(method.Name);
            }
        }
    }
}
