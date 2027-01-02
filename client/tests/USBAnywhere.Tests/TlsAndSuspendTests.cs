using System.Net;
using System.Reflection;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using Xunit;

namespace USBAnywhere.Tests;

/// <summary>TLS real-server mapping, resume attach-mode gating, and 30s driver retry suppression (#49 / T6).</summary>
public class TlsAndSuspendTests
{
    private const string Host = "192.0.2.10";
    private const string Pad = "054c:0ce6";

    [Fact]
    public void ResolveRealServerIp_MapsLoopbackBackToBoundRealHost()
    {
        var bindings = new Dictionary<int, (string ServerIP, string BusId)>
        {
            [2] = (Host, "1-5"),
            [3] = ("127.0.0.1:54321", "1-6")
        };
        using var bridge = new TlsTunnelBridge("198.51.100.7", 3243, new string('a', 64), requireMutualTls: false);

        // Non-loopback stays untouched.
        Assert.Equal("203.0.113.5:3240",
            UsbipService.ResolveRealServerIp("203.0.113.5:3240", 1, bindings, new[] { bridge }));

        // Loopback with known real port binding returns real server (never 127.0.0.1).
        Assert.Equal(Host,
            UsbipService.ResolveRealServerIp("127.0.0.1:49152", 2, bindings, new[] { bridge }));

        // IPv6 loopback with binding also resolves.
        Assert.Equal(Host,
            UsbipService.ResolveRealServerIp("[::1]:49152", 2, bindings, new[] { bridge }));

        // Loopback binding falls through cleanly without throwing.
        Assert.Equal("127.0.0.1:54321",
            UsbipService.ResolveRealServerIp("127.0.0.1:54321", 3, bindings, Array.Empty<TlsTunnelBridge>()));
    }

    [Fact]
    public void ResolveRealServerIp_FallsBackToActiveTlsBridgePort()
    {
        using var bridge = new TlsTunnelBridge("198.51.100.7", 3243, new string('b', 64), requireMutualTls: false);
        int localPort = bridge.Start();
        try
        {
            var resolved = UsbipService.ResolveRealServerIp(
                $"127.0.0.1:{localPort}",
                vhciPort: 9,
                new Dictionary<int, (string ServerIP, string BusId)>(),
                new[] { bridge });
            Assert.Equal("198.51.100.7", resolved);
        }
        finally
        {
            bridge.Stop();
        }
    }

    [Theory]
    [InlineData("only-during-stream", false, false)]
    [InlineData("only-during-stream", true, true)]
    [InlineData("manual", false, true)]
    [InlineData("manual", true, true)]
    [InlineData("always", false, true)]
    [InlineData("always", true, true)]
    public void ShouldRestoreAfterResume_RespectsAttachModeAndStreamState(string mode, bool streamActive, bool expected)
    {
        var favs = new[]
        {
            new FavoriteDevice { ServerIP = Host + ":3240", BusId = "1-5", AttachMode = mode, AutoConnect = false }
        };

        Assert.Equal(expected, StreamingSessionMonitor.ShouldRestoreAfterResume(favs, Host, "1-5", streamActive));
    }

    [Fact]
    public void ShouldRestoreAfterResume_MovedStreamOnlyFavorite_BlockedWithoutStream_AndSparesTwin()
    {
        var favs = new[]
        {
            new FavoriteDevice
            {
                ServerIP = Host + ":3240",
                BusId = "1-5",
                HardwareId = Pad,
                MatchByHardwareId = true,
                AttachMode = "only-during-stream",
                AutoConnect = false
            }
        };

        // Favorite moved from 1-5 to 1-7; 1-5 is NOT in the suspended batch -> do not restore without stream.
        var movedOnly = new[] { (Host, "1-7", (string?)Pad) };
        Assert.False(StreamingSessionMonitor.ShouldRestoreAfterResume(favs, Host, "1-7", isStreamActive: false, hardwareId: Pad, batchDevices: movedOnly));
        Assert.True(StreamingSessionMonitor.ShouldRestoreAfterResume(favs, Host, "1-7", isStreamActive: true, hardwareId: Pad, batchDevices: movedOnly));

        // Favorite 1-5 IS still in the batch; 1-6 is an identical non-favorite twin -> twin still restores, 1-5 does not.
        var withTwin = new[] { (Host, "1-5", (string?)Pad), (Host, "1-6", (string?)Pad) };
        Assert.False(StreamingSessionMonitor.ShouldRestoreAfterResume(favs, Host, "1-5", isStreamActive: false, hardwareId: Pad, batchDevices: withTwin));
        Assert.True(StreamingSessionMonitor.ShouldRestoreAfterResume(favs, Host, "1-6", isStreamActive: false, hardwareId: Pad, batchDevices: withTwin));
    }

    [Fact]
    public void ShouldRestoreAfterResume_NonFavoriteAlwaysRestores()
    {
        Assert.True(StreamingSessionMonitor.ShouldRestoreAfterResume(Array.Empty<FavoriteDevice>(), Host, "1-9", isStreamActive: false));
    }

    [Fact]
    public void ResolveStopAttachTarget_MapsTlsBridgeAndCustomPorts()
    {
        var emptyBridges = new Dictionary<string, TlsTunnelBridge>(StringComparer.OrdinalIgnoreCase);

        Assert.Equal(((string?)null, (string?)null), UsbipService.ResolveStopAttachTarget(null, emptyBridges, null));

        using var bridge = new TlsTunnelBridge(Host, 3243, new string('c', 64), requireMutualTls: false);
        int localPort = bridge.Start();
        try
        {
            var bridges = new Dictionary<string, TlsTunnelBridge>(StringComparer.OrdinalIgnoreCase)
            {
                [Host] = bridge
            };
            Assert.Equal(("127.0.0.1", localPort.ToString()), UsbipService.ResolveStopAttachTarget(Host, bridges, null));
        }
        finally
        {
            bridge.Stop();
        }

        Assert.Equal((Host, "4240"), UsbipService.ResolveStopAttachTarget($"{Host}:4240", emptyBridges, null));

        var cfg = new AppConfig();
        cfg.PairedServers.Add(new PairedServerEntry { Host = Host, UsbipPort = 4242 });
        Assert.Equal((Host, "4242"), UsbipService.ResolveStopAttachTarget(Host, emptyBridges, cfg));
    }

    [Fact]
    public async Task StreamOnlyOutsideStream_CancelsKernel30sRetryOnce_AndLeavesAlwaysModeAlone()
    {
        const string wheel = "046d:c21f";
        var usbip = DispatchProxy.Create<IUsbipService, FakeUsbip>() as FakeUsbip ?? throw new InvalidOperationException();
        var cfg = new AppConfig();
        cfg.Favorites.Add(new FavoriteDevice { ServerIP = Host, BusId = "1-5", HardwareId = Pad, AttachMode = "only-during-stream" });
        cfg.Favorites.Add(new FavoriteDevice { ServerIP = Host, BusId = "1-6", HardwareId = wheel, AttachMode = "always" });
        var svc = (IUsbipService)(object)usbip;
        using var monitor = new ConnectionMonitorService(svc, new FavoritesService(new FakeConfig(cfg), svc, (_, _) => Task.FromResult(Array.Empty<IPAddress>())))
        {
            StreamActiveProvider = () => false
        };

        monitor.AddDevice(Host, "1-5", autoReconnect: true, initiallyConnected: false, hardwareId: Pad);
        monitor.AddDevice(Host, "1-6", autoReconnect: true, initiallyConnected: false, hardwareId: wheel);
        monitor.Start();

        var streamOnly = monitor.GetMonitoredDevice(Host, "1-5");
        Assert.NotNull(streamOnly);
        await monitor.TryReconnect(streamOnly!);
        Assert.Single(usbip.StopKernelCalls);
        Assert.Equal(((string?)Host, (string?)"1-5"), usbip.StopKernelCalls[0]);
        Assert.Empty(usbip.ConnectCalls);

        // Calling again while still waiting does not spam the kernel IOCTL.
        await monitor.TryReconnect(streamOnly!);
        Assert.Single(usbip.StopKernelCalls);

        // Always mode still reconnects normally without suppressing its kernel retry.
        usbip.Remote.Add(new UsbDevice { ServerIP = Host, BusId = "1-6", HardwareId = wheel });
        var alwaysDev = monitor.GetMonitoredDevice(Host, "1-6");
        Assert.NotNull(alwaysDev);
        await monitor.TryReconnect(alwaysDev!);
        Assert.Single(usbip.ConnectCalls);
        Assert.Equal((Host, "1-6"), usbip.ConnectCalls[0]);
        Assert.Single(usbip.StopKernelCalls); // still only 1-5
        monitor.Stop();
    }

    [Fact]
    public void WakeUp_RestartsMonitoring_EvenWhenNothingCouldBeRestored()
    {
        using var monitor = CreateMonitor();
        monitor.Start();
        monitor.PauseForSleep();
        Assert.False(monitor.IsRunning);

        int epoch = monitor.TryBeginResume();
        Assert.NotEqual(0, epoch);
        Assert.Equal(0, monitor.TryBeginResume()); // the same wake-up announced twice
        Assert.False(monitor.IsRunning);           // not before the restore has finished
        monitor.CompleteResume(epoch);
        Assert.True(monitor.IsRunning);
    }

    [Theory]
    [InlineData(0x0218, 0x12, true)]   // every wake-up, also with nobody at the PC
    [InlineData(0x0218, 0x07, false)]  // someone used the PC: PowerModeChanged reports it
    [InlineData(0x0218, 0x04, false)]  // going to sleep
    [InlineData(0x0218, 0x0A, false)]  // battery or charger change
    [InlineData(0x0312, 0x12, false)]  // another message with the same value
    public void AutomaticResumeMessage_IsToldApartFromOtherPowerMessages(int msg, int wParam, bool expected) =>
        Assert.Equal(expected, MainWindow.IsAutomaticResumeMessage(msg, wParam));

    [Fact]
    public void WakeUp_DoesNotStartMonitoring_ThatWasNotRunningOrWasStopped()
    {
        using var monitor = CreateMonitor();
        Assert.Equal(0, monitor.TryBeginResume());
        monitor.CompleteResume(0);
        Assert.False(monitor.IsRunning);

        monitor.PauseForSleep();
        monitor.CompleteResume(monitor.TryBeginResume());
        Assert.False(monitor.IsRunning);

        monitor.Start();
        monitor.PauseForSleep();
        int epoch = monitor.TryBeginResume();
        monitor.Stop(); // the app is closing
        monitor.CompleteResume(epoch);
        monitor.CompleteResume(epoch, start: true);
        Assert.Equal(0, monitor.TryBeginResume());
        Assert.False(monitor.IsRunning);
    }

    [Fact]
    public void SleepingAgainDuringTheWakeUp_KeepsMonitoringPausedUntilTheLastOne()
    {
        using var monitor = CreateMonitor();
        monitor.Start();
        monitor.PauseForSleep();
        int first = monitor.TryBeginResume();
        monitor.PauseForSleep();
        monitor.CompleteResume(first);
        Assert.False(monitor.IsRunning);

        monitor.CompleteResume(monitor.TryBeginResume());
        Assert.True(monitor.IsRunning);
    }

    [Fact]
    public void RestoredDevice_StartsMonitoring_UnlessThePcIsAsleepAgain()
    {
        using var monitor = CreateMonitor();
        monitor.PauseForSleep();
        int first = monitor.TryBeginResume();
        monitor.PauseForSleep();
        monitor.CompleteResume(first, start: true);
        Assert.False(monitor.IsRunning);

        monitor.CompleteResume(monitor.TryBeginResume(), start: true);
        Assert.True(monitor.IsRunning);
    }

    [Fact]
    public void DeviceOptions_SurviveTheSleep()
    {
        using var monitor = CreateMonitor();
        monitor.AddDevice("192.0.2.10", "1-2", receiveMode: "zero-copy", hardwareId: "1234:5678", matchByHardwareId: false);
        monitor.PauseForSleep();
        monitor.CompleteResume(monitor.TryBeginResume());

        Assert.Equal(("zero-copy", false), monitor.GetDeviceOptions("192.0.2.10", "1-2"));
        Assert.Null(monitor.GetDeviceOptions("192.0.2.10", "1-3"));
    }

    private static ConnectionMonitorService CreateMonitor()
    {
        var svc = (IUsbipService)(object)DispatchProxy.Create<IUsbipService, FakeUsbip>();
        return new ConnectionMonitorService(svc, new FavoritesService(new FakeConfig(new AppConfig()), svc, (_, _) => Task.FromResult(Array.Empty<IPAddress>())));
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
        public List<(string Ip, string BusId)> ConnectCalls { get; } = new();
        public List<(string? Host, string? BusId)> StopKernelCalls { get; } = new();

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method!.Name)
            {
                case nameof(IUsbipService.ListDevicesAsync):
                case nameof(IUsbipService.ListRemoteDevicesAsync):
                    return Task.FromResult(Remote.ToList());
                case nameof(IUsbipService.GetConnectedDevicesAsync):
                    return Task.FromResult(new List<ConnectedDevice>());
                case nameof(IUsbipService.ConnectAsync):
                    ConnectCalls.Add(((string)args![0]!, (string)args[1]!));
                    return Task.FromResult(OperationResult.Ok());
                case nameof(IUsbipService.StopKernelAttachAttemptsAsync):
                    StopKernelCalls.Add(((string?)args?[0], (string?)args?[1]));
                    return Task.FromResult(1);
                default:
                    throw new NotSupportedException(method.Name);
            }
        }
    }
}
