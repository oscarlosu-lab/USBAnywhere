using System.Reflection;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using Xunit;

namespace USBAnywhere.Tests;

/// <summary>Background reconnect must respect "only-during-stream" without affecting other devices (#49).</summary>
public class StreamOnlyReconnectTests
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
        return new ConnectionMonitorService(usbip, new FavoritesService(new FakeConfig(_config), usbip))
        {
            StreamActiveProvider = () => _streaming
        };
    }

    private static FavoriteDevice Favorite(string mode, string busId = "1-5", string host = Host, bool matchVidPid = true) => new()
    {
        ServerIP = host, BusId = busId, HardwareId = Pad, AttachMode = mode, MatchByHardwareId = matchVidPid
    };

    private static UsbDevice Remote(string busId) => new() { ServerIP = Host, BusId = busId, HardwareId = Pad };

    private static async Task<MonitoredDevice> ReconnectAsync(ConnectionMonitorService monitor, string busId = "1-5")
    {
        if (monitor.GetMonitoredDevice(Host, busId) == null)
            monitor.AddDevice(Host, busId, hardwareId: Pad, initiallyConnected: false);
        monitor.Start();
        var device = monitor.GetMonitoredDevice(Host, busId)!;
        await monitor.TryReconnect(device);
        monitor.Stop();
        return device;
    }

    [Theory]
    [InlineData("only-during-stream", false, 0)]
    [InlineData("only-during-stream", true, 1)]
    [InlineData("manual", false, 1)]
    [InlineData("manual", true, 1)]
    [InlineData("always", false, 1)]
    [InlineData("always", true, 1)]
    public async Task AttachMode_OnlyHoldsStreamOnlyFavoritesOutsideAStream(string mode, bool streaming, int attaches)
    {
        _streaming = streaming;
        _usbip.Remote.Add(Remote("1-5"));
        using var monitor = CreateMonitor(Favorite(mode));

        await ReconnectAsync(monitor);

        Assert.Equal(attaches, _usbip.Attached.Count);
    }

    [Fact]
    public async Task MonitorTick_DoesNotReattach_WhenStreamEndDetachesTheDevice()
    {
        using var monitor = CreateMonitor(Favorite("only-during-stream"));
        var lost = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        monitor.ConnectionLost += (_, _) => lost.TrySetResult();
        monitor.AddDevice(Host, "1-5", hardwareId: Pad);
        monitor.Start();

        await lost.Task.WaitAsync(TimeSpan.FromSeconds(15));
        await Task.Delay(300);

        Assert.Empty(_usbip.Attached);
    }

    [Theory]
    [InlineData("1-5", Host + ":3240", 0)] // default port is optional
    [InlineData("1-5", Host + ":4321", 1)] // another server
    [InlineData("1-6", Host, 0)]           // the favorite moved to a new BusId
    public async Task FavoriteIsRecognized(string busId, string favoriteHost, int attaches)
    {
        _usbip.Remote.Add(Remote(busId));
        using var monitor = CreateMonitor(Favorite("only-during-stream", host: favoriteHost));

        await ReconnectAsync(monitor, busId);

        Assert.Equal(attaches, _usbip.Attached.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IdenticalDeviceThatIsNotTheFavorite_StillReconnects(bool matchVidPid)
    {
        _usbip.Remote.AddRange(new[] { Remote("1-5"), Remote("1-6") });
        using var monitor = CreateMonitor(Favorite("only-during-stream", matchVidPid: matchVidPid));

        await ReconnectAsync(monitor, "1-6");

        Assert.Equal("1-6", Assert.Single(_usbip.Attached));
    }

    [Fact]
    public async Task NextStream_LetsTheStartHandlerGoFirst_ThenRecovers()
    {
        _usbip.Remote.Add(Remote("1-5"));
        using var monitor = CreateMonitor(Favorite("only-during-stream"));
        await ReconnectAsync(monitor);

        _streaming = true;
        var device = await ReconnectAsync(monitor);
        Assert.Empty(_usbip.Attached);
        Assert.False(ConnectionMonitorService.ShouldAttemptReconnect(device, device.LastReconnectAttemptUtc.AddSeconds(5)));
        Assert.True(ConnectionMonitorService.ShouldAttemptReconnect(device, device.LastReconnectAttemptUtc.AddSeconds(6)));

        await ReconnectAsync(monitor);
        Assert.Single(_usbip.Attached);
    }

    [Theory]
    [InlineData(true)]  // attached by the stream-start handler
    [InlineData(false)] // attach noticed by the monitor
    public async Task DropDuringNextStream_ReconnectsImmediately(bool byHandler)
    {
        _usbip.Remote.Add(Remote("1-5"));
        using var monitor = CreateMonitor(Favorite("only-during-stream"));
        await ReconnectAsync(monitor);

        _streaming = true;
        if (byHandler)
        {
            monitor.AddDevice(Host, "1-5", hardwareId: Pad, initiallyConnected: true);
        }
        else
        {
            var restored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            monitor.ConnectionRestored += (_, _) => restored.TrySetResult();
            _usbip.Connected.Add(new ConnectedDevice { ServerIP = Host, BusId = "1-5", Port = 1 });
            monitor.Start();
            await restored.Task.WaitAsync(TimeSpan.FromSeconds(15));
            monitor.Stop();
        }
        Assert.Empty(_usbip.Attached);

        await ReconnectAsync(monitor);

        Assert.Single(_usbip.Attached);
    }

    [Fact]
    public async Task StreamEndsDuringAttach_DetachesOnlyThatDevice()
    {
        _streaming = true;
        _usbip.Connected.Add(new ConnectedDevice { ServerIP = "192.0.2.9", BusId = "1-5", Port = 3 });
        _usbip.OnAttach = busId =>
        {
            _streaming = false;
            _usbip.Connected.Add(new ConnectedDevice { ServerIP = Host, BusId = busId, Port = 7 });
        };
        using var monitor = CreateMonitor(Favorite("only-during-stream"));

        var device = await ReconnectAsync(monitor);

        Assert.Equal(7, Assert.Single(_usbip.Detached));
        Assert.False(device.IsConnected);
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
        public List<string> Attached { get; } = new();
        public List<int> Detached { get; } = new();
        public Action<string>? OnAttach { get; set; }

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
                    Attached.Add((string)args![1]!);
                    OnAttach?.Invoke((string)args[1]!);
                    return Task.FromResult(new OperationResult { Success = true });
                case nameof(IUsbipService.DisconnectAsync):
                    Detached.Add((int)args![0]!);
                    return Task.FromResult(new OperationResult { Success = true });
                default:
                    throw new NotSupportedException(method.Name);
            }
        }
    }
}
