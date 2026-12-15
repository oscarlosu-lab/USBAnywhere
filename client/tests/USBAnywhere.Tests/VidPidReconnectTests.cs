using System.Net;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using Xunit;

namespace USBAnywhere.Tests;

public class VidPidReconnectTests
{
    private sealed class StubConfig : IConfigService
    {
        public AppConfig Config { get; set; } = new();
        public AppConfig Load() => Config;
        public void Save(AppConfig config) => Config = config;
        public void SetLanguage(string language) => Config.Language = language;
    }

    private sealed class StubUsbip : IUsbipService
    {
        public List<UsbDevice> RemoteDevices { get; set; } = new();
        public List<ConnectedDevice> ConnectedDevices { get; set; } = new();
        public HashSet<string> FailingBusIds { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<(string Ip, string BusId)> ConnectCalls { get; } = new();

        public Task<List<UsbDevice>> ListRemoteDevicesAsync(string ip, CancellationToken ct = default) =>
            Task.FromResult(RemoteDevices.ToList());

        public Task<List<UsbDevice>> ListDevicesAsync(string serverIP) =>
            Task.FromResult(RemoteDevices.ToList());

        public Task<OperationResult> ConnectAsync(string serverIP, string busId, string? receiveMode = null, string? serial = null, bool attachOnce = true)
        {
            ConnectCalls.Add((serverIP, busId));
            if (FailingBusIds.Contains(busId))
                return Task.FromResult(new OperationResult { Success = false, Error = "BusId not found" });
            return Task.FromResult(new OperationResult { Success = true });
        }

        public Task<bool> AttachDeviceAsync(string ip, string busId, string? receiveMode = null, CancellationToken ct = default, string? serial = null, bool attachOnce = true) => Task.FromResult(true);
        public Task<bool> DetachDeviceAsync(string port, CancellationToken ct = default) => Task.FromResult(true);
        public Task<int> DetachAllConnectedDevicesAsync(CancellationToken ct = default) => Task.FromResult(0);
        public Task<OperationResult> DisconnectAsync(int port) => Task.FromResult(new OperationResult { Success = true });
        public Task<List<ConnectedDevice>> GetConnectedDevicesAsync() => Task.FromResult(ConnectedDevices.ToList());
        public Task<List<VhciPersistentDevice>> GetKernelPersistentDevicesAsync() => Task.FromResult(new List<VhciPersistentDevice>());
        public Task<OperationResult> SetKernelPersistentDevicesAsync(IReadOnlyList<VhciPersistentDevice> devices) => Task.FromResult(new OperationResult { Success = true });
        public Task<int> StopKernelAttachAttemptsAsync(string? host = null, string? busId = null) => Task.FromResult(0);
        public List<ConnectedDevice> DetachAllConnectedDevicesFastForSuspend() => new();
        public Task NotifyRemoteUnbindBestEffortAsync(IEnumerable<(string ServerIP, string BusId)> bindings, int timeoutMs = 800) => Task.CompletedTask;
    }

    [Fact]
    public async Task ConnectionMonitor_AutoReconnects_WhenBusIdChangesWithSameVidPid()
    {
        var cfg = new StubConfig();
        var usbip = new StubUsbip();
        usbip.FailingBusIds.Add("1-5");
        usbip.RemoteDevices.Add(new UsbDevice
        {
            ServerIP = "198.51.100.20",
            BusId = "1-6",
            HardwareId = "2e95:0010",
            Description = "SCUF Envision Pro v2",
            IsConnected = false
        });

        var favs = new FavoritesService(cfg, usbip, (_, _) => Task.FromResult(Array.Empty<IPAddress>()));
        favs.AddFavorite("198.51.100.20", "1-5", "SCUF Envision Pro v2", true, "low-latency", "2e95:0010");

        using var monitor = new ConnectionMonitorService(usbip, favs);
        ConnectionRestoredEventArgs? restored = null;
        monitor.ConnectionRestored += (_, args) => restored = args;

        monitor.AddDevice("198.51.100.20", "1-5", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: false, hardwareId: "2e95:0010", matchByHardwareId: true);
        var monitored = monitor.GetMonitoredDevice("198.51.100.20", "1-5");
        Assert.NotNull(monitored);

        monitor.Start();
        await monitor.TryReconnect(monitored!);

        Assert.NotNull(restored);
        Assert.Equal("198.51.100.20", restored!.ServerIP);
        Assert.Equal("1-6", restored.BusId);
        Assert.Equal("1-5", restored.PreviousBusId);
        Assert.Equal("1-6", cfg.Load().Favorites[0].BusId);
        Assert.Contains(("198.51.100.20", "1-6"), usbip.ConnectCalls);
    }

    [Fact]
    public async Task FavoritesService_ResolveFavoriteTarget_RespectsMatchByHardwareIdFalse()
    {
        var cfg = new StubConfig();
        var usbip = new StubUsbip();
        usbip.RemoteDevices.Add(new UsbDevice
        {
            ServerIP = "198.51.100.20",
            BusId = "1-6",
            HardwareId = "2e95:0010",
            Description = "SCUF Envision Pro v2"
        });

        var fav = new FavoriteDevice
        {
            ServerIP = "198.51.100.20",
            BusId = "1-5",
            HardwareId = "2e95:0010",
            Description = "SCUF Envision Pro v2",
            MatchByHardwareId = false
        };
        cfg.Config.Favorites.Add(fav);

        var favs = new FavoritesService(cfg, usbip, (_, _) => Task.FromResult(Array.Empty<IPAddress>()));
        var (ip, busId, changed) = await favs.ResolveFavoriteTargetAsync(fav);

        Assert.False(changed);
        Assert.Equal("198.51.100.20", ip);
        Assert.Equal("1-5", busId);
    }

    [Fact]
    public async Task FavoritesService_ResolveFavoriteTarget_SkipsAlreadyConnectedTwin()
    {
        var cfg = new StubConfig();
        var usbip = new StubUsbip();
        usbip.RemoteDevices.Add(new UsbDevice
        {
            ServerIP = "203.0.113.10",
            BusId = "1-1",
            HardwareId = "045e:02fe",
            Description = "Xbox Wireless Adapter",
            IsConnected = true
        });
        usbip.RemoteDevices.Add(new UsbDevice
        {
            ServerIP = "203.0.113.10",
            BusId = "1-4",
            HardwareId = "045e:02fe",
            Description = "Xbox Wireless Adapter",
            IsConnected = false
        });

        var fav = new FavoriteDevice
        {
            ServerIP = "203.0.113.10",
            BusId = "1-9",
            HardwareId = "045e:02fe",
            Description = "Xbox Wireless Adapter",
            MatchByHardwareId = true
        };
        cfg.Config.Favorites.Add(fav);

        var favs = new FavoritesService(cfg, usbip, (_, _) => Task.FromResult(Array.Empty<IPAddress>()));
        var (_, busId, changed) = await favs.ResolveFavoriteTargetAsync(fav);

        Assert.True(changed);
        Assert.Equal("1-4", busId);
    }

    [Fact]
    public void FavoritesService_AddFavorite_UpdatesExistingBusIdWhenSerialMatches()
    {
        var cfg = new StubConfig();
        var usbip = new StubUsbip();
        var favs = new FavoritesService(cfg, usbip, (_, _) => Task.FromResult(Array.Empty<IPAddress>()));

        var first = favs.AddFavorite("198.51.100.20", "1-5", "SCUF Envision Pro v2", true, "low-latency", "2e95:0010", deviceSerial: "SN-001");
        var second = favs.AddFavorite("198.51.100.20", "1-7", "SCUF Envision Pro v2", true, "low-latency", "2e95:0010", deviceSerial: "SN-001");

        Assert.True(first.Success);
        Assert.True(second.Success);
        var list = favs.GetFavorites();
        Assert.Single(list);
        Assert.Equal("1-7", list[0].BusId);
    }
}
