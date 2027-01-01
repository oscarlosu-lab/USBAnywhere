using System.Net;
using System.Reflection;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using Xunit;

namespace USBAnywhere.Tests;

/// <summary>Client-side owner-disconnect handling and outgoing release-request status tracking (#44 / T2).</summary>
public class ReleaseAndOwnerDisconnectTests
{
    private const string Host = "192.0.2.1";
    private const string Pad = "054c:0ce6";

    private readonly FakeUsbip _usbip = DispatchProxy.Create<IUsbipService, FakeUsbip>() as FakeUsbip ?? throw new InvalidOperationException();
    private readonly AppConfig _config = new();

    private ConnectionMonitorService CreateMonitor(params FavoriteDevice[] favorites)
    {
        _config.Favorites.AddRange(favorites);
        var usbip = (IUsbipService)(object)_usbip;
        return new ConnectionMonitorService(usbip, new FavoritesService(new FakeConfig(_config), usbip, (_, _) => Task.FromResult(Array.Empty<IPAddress>())));
    }

    [Fact]
    public void ParseBindResponse_ReadsStructuredReasonCode_AndKeepsLegacyCompatible()
    {
        var blocked = UsbipService.ParseBindResponse(
            """{"status":"DENIED","busid":"1-1","reason":"disconnected_by_owner","message":"The owner disconnected this device"}""",
            "1-1");
        Assert.NotNull(blocked);
        Assert.False(blocked!.Value.Allowed);
        Assert.Equal(UsbipService.ReasonDisconnectedByOwner, blocked.Value.Reason);

        var legacy = UsbipService.ParseBindResponse(
            """{"status":"DENIED","busid":"1-1","message":"Device is in use"}""",
            "1-1");
        Assert.NotNull(legacy);
        Assert.False(legacy!.Value.Allowed);
        Assert.Null(legacy.Value.Reason);

        var ok = UsbipService.ParseBindResponse("""{"status":"OK","busid":"1-1"}""", "1-1");
        Assert.NotNull(ok);
        Assert.True(ok!.Value.Allowed);
        Assert.True(ok.Value.BoundOnDemand);
        Assert.Null(ok.Value.Reason);
    }

    [Fact]
    public async Task DisconnectedByOwner_StopsAutoReconnect_AndNotifiesOnce_EvenInAlwaysMode()
    {
        _usbip.ConnectResult = OperationResult.Fail("Owner disconnected", UsbipService.ReasonDisconnectedByOwner);
        using var monitor = CreateMonitor(new FavoriteDevice
        {
            ServerIP = Host,
            BusId = "1-5",
            HardwareId = Pad,
            AttachMode = "always"
        });
        int notifications = 0;
        DisconnectedByOwnerEventArgs? lastArgs = null;
        monitor.DisconnectedByOwner += (_, e) => { notifications++; lastArgs = e; };

        monitor.AddDevice(Host, "1-5", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: false, hardwareId: Pad);
        monitor.Start();
        var device = monitor.GetMonitoredDevice(Host, "1-5")!;

        await monitor.TryReconnect(device);
        Assert.False(device.AutoReconnect);
        Assert.False(ConnectionMonitorService.ShouldAttemptReconnect(device, DateTime.UtcNow.AddMinutes(10)));
        Assert.Equal(1, notifications);
        Assert.Equal(Host, lastArgs!.ServerIP);
        Assert.Equal("1-5", lastArgs.BusId);

        // Calling TryReconnect again must not spam a second notification.
        await monitor.TryReconnect(device);
        Assert.Equal(1, notifications);

        // Re-adding manually re-enables auto-reconnect and clears the notification latch.
        monitor.AddDevice(Host, "1-5", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: false, hardwareId: Pad);
        Assert.True(device.AutoReconnect);
        Assert.False(device.OwnerBlockedNotified);
        monitor.Stop();
    }

    [Fact]
    public async Task LegacyDeniedWithoutReason_KeepsAlwaysAutoReconnectEnabled()
    {
        _usbip.ConnectResult = OperationResult.Fail("Device is in use by another client");
        using var monitor = CreateMonitor(new FavoriteDevice
        {
            ServerIP = Host,
            BusId = "1-5",
            HardwareId = Pad,
            AttachMode = "always"
        });
        int notifications = 0;
        monitor.DisconnectedByOwner += (_, _) => notifications++;

        monitor.AddDevice(Host, "1-5", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: false, hardwareId: Pad);
        monitor.Start();
        var device = monitor.GetMonitoredDevice(Host, "1-5")!;

        await monitor.TryReconnect(device);
        monitor.Stop();

        Assert.True(device.AutoReconnect);
        Assert.Equal(0, notifications);
    }

    [Theory]
    [InlineData("accepted", ReleaseRequestOutcomeKind.Accepted)]
    [InlineData("APPROVED", ReleaseRequestOutcomeKind.Accepted)]
    [InlineData("declined", ReleaseRequestOutcomeKind.Declined)]
    [InlineData("rejected", ReleaseRequestOutcomeKind.Declined)]
    [InlineData("expired", ReleaseRequestOutcomeKind.Expired)]
    [InlineData("not_found", ReleaseRequestOutcomeKind.Expired)]
    public async Task ReleaseRequestTracker_CompletesAndStopsPolling_OnTerminalState(string state, ReleaseRequestOutcomeKind expected)
    {
        var tracker = new ReleaseRequestTracker();
        Assert.True(tracker.Track(Host, "1-5", "req-1", "PC-A", "Xbox Pad"));
        Assert.False(tracker.Track(Host, "1-5", "req-1", "PC-A", "Xbox Pad")); // dedup

        _usbip.StatusById["req-1"] = state;
        var outcomes = await tracker.PollAllAsync((IUsbipService)(object)_usbip);

        var single = Assert.Single(outcomes);
        Assert.Equal(expected, single.Kind);
        Assert.Equal("req-1", single.Request.RequestId);
        Assert.Equal(0, tracker.Count);

        // Must stop polling once completed.
        int callsAfter = _usbip.StatusCalls.Count;
        var second = await tracker.PollAllAsync((IUsbipService)(object)_usbip);
        Assert.Empty(second);
        Assert.Equal(callsAfter, _usbip.StatusCalls.Count);
    }

    [Fact]
    public async Task ReleaseRequestTracker_KeepsPending_ThenExpiresAfterMaxAge()
    {
        var now = new DateTime(2027, 1, 1, 3, 0, 0, DateTimeKind.Utc);
        var tracker = new ReleaseRequestTracker(() => now);
        tracker.Track(Host, "1-5", "req-2", "PC-B", "Flight Stick");

        _usbip.StatusById["req-2"] = "pending";
        Assert.Empty(await tracker.PollAllAsync((IUsbipService)(object)_usbip));
        Assert.Equal(1, tracker.Count);

        now = now.AddSeconds(151);
        var outcomes = await tracker.PollAllAsync((IUsbipService)(object)_usbip);
        var single = Assert.Single(outcomes);
        Assert.Equal(ReleaseRequestOutcomeKind.Expired, single.Kind);
        Assert.Equal(0, tracker.Count);
    }

    [Fact]
    public async Task RefreshUntilFreeAsync_RetriesBoundedSchedule_StopsEarlyWhenFree_AndHonorsCancellation()
    {
        // Case 1: already free on first refresh -> 1 attempt, zero waits.
        var waits1 = new List<TimeSpan>();
        int attempts1 = await ReleaseRequestTracker.RefreshUntilFreeAsync(
            _ => Task.FromResult(true),
            delayAsync: (d, _) => { waits1.Add(d); return Task.CompletedTask; });
        Assert.Equal(1, attempts1);
        Assert.Empty(waits1);

        // Case 2: still busy at t=0 (v4.0.0 holder detaching), free at +3s -> stops after 2 attempts.
        var waits2 = new List<TimeSpan>();
        int seen2 = 0;
        int attempts2 = await ReleaseRequestTracker.RefreshUntilFreeAsync(
            _ => Task.FromResult(++seen2 >= 2),
            delayAsync: (d, _) => { waits2.Add(d); return Task.CompletedTask; });
        Assert.Equal(2, attempts2);
        Assert.Equal(new[] { TimeSpan.FromSeconds(3) }, waits2);

        // Case 3: always busy -> capped at 3 attempts (0s, +3s, +8s).
        var waits3 = new List<TimeSpan>();
        int attempts3 = await ReleaseRequestTracker.RefreshUntilFreeAsync(
            _ => Task.FromResult(false),
            delayAsync: (d, _) => { waits3.Add(d); return Task.CompletedTask; });
        Assert.Equal(3, attempts3);
        Assert.Equal(new[] { TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(8) }, waits3);

        // Case 4: cancelled during wait (window closed) -> stops immediately after attempt 1.
        using var cts = new CancellationTokenSource();
        int attempts4 = await ReleaseRequestTracker.RefreshUntilFreeAsync(
            _ => Task.FromResult(false),
            delayAsync: (_, token) =>
            {
                cts.Cancel();
                token.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            },
            ct: cts.Token);
        Assert.Equal(1, attempts4);
    }

    [Fact]
    public async Task DisconnectedByOwner_OnOneTwin_DoesNotRemapOrConnectToOtherIdenticalDevice()
    {
        _usbip.Remote.Add(new UsbDevice { ServerIP = Host, BusId = "1-5", HardwareId = Pad, IsConnected = false });
        _usbip.Remote.Add(new UsbDevice { ServerIP = Host, BusId = "1-6", HardwareId = Pad, IsConnected = false });
        _usbip.ConnectResult = OperationResult.Fail("Owner disconnected", UsbipService.ReasonDisconnectedByOwner);

        var fav = new FavoriteDevice
        {
            ServerIP = Host,
            BusId = "1-5",
            HardwareId = Pad,
            AttachMode = "always",
            MatchByHardwareId = true
        };
        using var monitor = CreateMonitor(fav);
        int notifications = 0;
        DisconnectedByOwnerEventArgs? lastArgs = null;
        monitor.DisconnectedByOwner += (_, e) => { notifications++; lastArgs = e; };

        monitor.AddDevice(Host, "1-5", autoReconnect: true, receiveMode: "low-latency", initiallyConnected: false, hardwareId: Pad, matchByHardwareId: true);
        monitor.Start();
        var device = monitor.GetMonitoredDevice(Host, "1-5")!;

        await monitor.TryReconnect(device);
        monitor.Stop();

        Assert.Single(_usbip.ConnectCalls);
        Assert.Equal((Host, "1-5"), _usbip.ConnectCalls[0]);
        Assert.Empty(_usbip.StopKernelCalls);
        Assert.False(device.AutoReconnect);
        Assert.Equal(1, notifications);
        Assert.Equal("1-5", lastArgs!.BusId);
        Assert.Equal("1-5", _config.Favorites[0].BusId);
    }

    private sealed class FakeConfig(AppConfig config) : IConfigService
    {
        public AppConfig Load() => config;
        public void Save(AppConfig _) { }
        public void SetLanguage(string _) { }
    }

    public class FakeUsbip : DispatchProxy
    {
        public List<(string Ip, string BusId)> ConnectCalls { get; } = new();
        public List<(string? Host, string? BusId)> StopKernelCalls { get; } = new();
        public List<UsbDevice> Remote { get; } = new();
        public OperationResult ConnectResult { get; set; } = OperationResult.Ok();
        public Dictionary<string, string> StatusById { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<(string Ip, string RequestId)> StatusCalls { get; } = new();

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
                    return Task.FromResult(ConnectResult);
                case nameof(IUsbipService.StopKernelAttachAttemptsAsync):
                    StopKernelCalls.Add(((string?)args?[0], (string?)args?[1]));
                    return Task.FromResult(0);
                case nameof(IUsbipService.GetReleaseRequestStatusAsync):
                {
                    var ip = (string)args![0]!;
                    var id = (string)args[1]!;
                    StatusCalls.Add((ip, id));
                    return Task.FromResult(StatusById.TryGetValue(id, out var st) ? st : "unknown");
                }
                default:
                    throw new NotSupportedException(method.Name);
            }
        }
    }
}
