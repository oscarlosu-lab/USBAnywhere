using System.Collections.Generic;
using USBAnywhere.Models;
using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests;

public class Issue30And31Tests
{
    [Fact]
    public void DetectActiveStreamingProvider_IgnoresIdleBackgroundServicesWithoutActiveUdpPorts()
    {
        var idleProcs = new[] { "explorer", "sunshine", "vibepollo", "apollo", "parsecd" };
        var noPorts = System.Array.Empty<int>();

        Assert.Null(StreamingSessionMonitor.DetectActiveStreamingProvider(idleProcs, noPorts));
    }

    [Theory]
    [InlineData("vibepollo", 47998, "vibepollo")]
    [InlineData("vibepollosvc", 47999, "vibepollo")]
    [InlineData("apollo.exe", 48000, "apollo")]
    [InlineData("sunshine.exe", 47998, "sunshine")]
    [InlineData("vibeshine", 47999, "vibeshine")]
    public void DetectActiveStreamingProvider_DetectsGameStreamHostOnlyWhenActiveUdpPortsBound(
        string processName,
        int udpPort,
        string expectedProvider)
    {
        var result = StreamingSessionMonitor.DetectActiveStreamingProvider(
            new[] { "svchost", processName },
            new[] { udpPort });

        Assert.Equal(expectedProvider, result);
    }

    [Fact]
    public void DetectActiveStreamingProvider_FallsBackToSunshineWhenTwoOrMoreStreamUdpPortsBound()
    {
        var result = StreamingSessionMonitor.DetectActiveStreamingProvider(
            new[] { "custom-stream-host" },
            new[] { 47998, 47999 });

        Assert.Equal("sunshine", result);
    }

    [Fact]
    public void DetectActiveStreamingProvider_DetectsInteractiveClientsWithoutUdpPorts()
    {
        Assert.Equal(
            "steam_remote_play",
            StreamingSessionMonitor.DetectActiveStreamingProvider(new[] { "streaming_client.exe" }, System.Array.Empty<int>()));
        Assert.Equal(
            "parsec",
            StreamingSessionMonitor.DetectActiveStreamingProvider(new[] { "parsec.exe" }, System.Array.Empty<int>()));
    }

    [Fact]
    public void ManualStreamState_IsNotOverwrittenByPolling_UntilCleared()
    {
        var monitor = new StreamingSessionMonitor();
        var events = new List<(bool active, string provider)>();
        monitor.StreamStarted += (_, p) => events.Add((true, p));
        monitor.StreamStopped += (_, p) => events.Add((false, p));

        monitor.SetManualStreamState(true, "vibepollo");
        Assert.True(monitor.IsStreamActive);
        Assert.True(monitor.IsManualOverrideActive);
        Assert.Equal("vibepollo", monitor.ActiveProvider);

        // 3-second polling reporting inactive must NOT overwrite manual API override
        monitor.UpdateDetectedStreamState(false, null);
        Assert.True(monitor.IsStreamActive);
        Assert.Single(events);

        // Explicit manual stop clears override and fires StreamStopped
        monitor.SetManualStreamState(false, "vibepollo");
        Assert.False(monitor.IsStreamActive);
        Assert.False(monitor.IsManualOverrideActive);
        Assert.Equal(2, events.Count);
        Assert.False(events[1].active);
    }

    [Fact]
    public void ShouldAutoConnectFavorite_RespectsAttachModeAndStreamState()
    {
        var alwaysFav = new FavoriteDevice { AutoConnect = true, AttachMode = "always" };
        var alwaysDisabledFav = new FavoriteDevice { AutoConnect = false, AttachMode = "always" };
        var streamFav = new FavoriteDevice { AutoConnect = true, AttachMode = "only-during-stream" };
        var manualFav = new FavoriteDevice { AutoConnect = true, AttachMode = "manual" };

        Assert.True(StreamingSessionMonitor.ShouldAutoConnectFavorite(alwaysFav, isStreamActive: false));
        Assert.False(StreamingSessionMonitor.ShouldAutoConnectFavorite(alwaysDisabledFav, isStreamActive: true));
        Assert.False(StreamingSessionMonitor.ShouldAutoConnectFavorite(streamFav, isStreamActive: false));
        Assert.True(StreamingSessionMonitor.ShouldAutoConnectFavorite(streamFav, isStreamActive: true));
        Assert.False(StreamingSessionMonitor.ShouldAutoConnectFavorite(manualFav, isStreamActive: true));
    }

    [Fact]
    public void ContextMenuVisibilityResolver_ShowsOnlyRelevantItemsPerNodeKind()
    {
        // Available disconnected non-favorite device
        var avail = ContextMenuVisibilityResolver.Resolve(TreeNodeKind.AvailableDevice, isConnected: false, isFavorite: false);
        Assert.True(avail.ShowConnect);
        Assert.False(avail.ShowDisconnect);
        Assert.True(avail.ShowAddFavorite);
        Assert.False(avail.ShowRemoveFavorite);
        Assert.False(avail.ShowAttachMode);
        Assert.True(avail.ShowProperties);
        Assert.True(avail.ShowRename);
        Assert.True(avail.ShowSetSerial);
        Assert.True(avail.ShowToggleKernelPersist);
        Assert.True(avail.ShowStopAttachRetries);
        Assert.False(avail.ShowRemoveServer);
        Assert.False(avail.ShowConfigureHubPorts);
        Assert.False(avail.ShowExportDiagnostics);
        Assert.True(avail.ShowSepConnect);
        Assert.True(avail.ShowSepFavorite);
        Assert.False(avail.ShowSepTools);
        Assert.Null(avail.CheckedAttachMode);

        // Connected favorite device
        var connFav = ContextMenuVisibilityResolver.Resolve(TreeNodeKind.ConnectedDevice, isConnected: true, isFavorite: true, attachMode: "only-during-stream");
        Assert.False(connFav.ShowConnect);
        Assert.True(connFav.ShowDisconnect);
        Assert.False(connFav.ShowAddFavorite);
        Assert.True(connFav.ShowRemoveFavorite);
        Assert.True(connFav.ShowAttachMode);
        Assert.False(connFav.ShowProperties);
        Assert.False(connFav.ShowExportDiagnostics);
        Assert.True(connFav.ShowSepConnect);
        Assert.False(connFav.ShowSepFavorite);
        Assert.False(connFav.ShowSepTools);
        Assert.Equal("only-during-stream", connFav.CheckedAttachMode);

        // Disconnected favorite device
        var fav = ContextMenuVisibilityResolver.Resolve(TreeNodeKind.FavoriteDevice, isConnected: false, isFavorite: true, attachMode: "manual");
        Assert.True(fav.ShowConnect);
        Assert.False(fav.ShowDisconnect);
        Assert.True(fav.ShowRemoveFavorite);
        Assert.True(fav.ShowAttachMode);
        Assert.False(fav.ShowProperties);
        Assert.True(fav.ShowSepConnect);
        Assert.False(fav.ShowSepFavorite);
        Assert.False(fav.ShowSepTools);
        Assert.Equal("manual", fav.CheckedAttachMode);

        // Server node
        var srv = ContextMenuVisibilityResolver.Resolve(TreeNodeKind.Server, isConnected: false, isFavorite: false);
        Assert.False(srv.ShowConnect);
        Assert.False(srv.ShowAttachMode);
        Assert.True(srv.ShowRemoveServer);
        Assert.True(srv.ShowExportDiagnostics);
        Assert.False(srv.ShowSepConnect);
        Assert.False(srv.ShowSepFavorite);
        Assert.True(srv.ShowSepTools);

        // Root/Empty node
        var root = ContextMenuVisibilityResolver.Resolve(TreeNodeKind.RootOrEmpty, isConnected: false, isFavorite: false);
        Assert.False(root.ShowConnect);
        Assert.False(root.ShowRemoveServer);
        Assert.True(root.ShowStopAttachRetries);
        Assert.True(root.ShowConfigureHubPorts);
        Assert.True(root.ShowExportDiagnostics);
        Assert.False(root.ShowSepConnect);
        Assert.False(root.ShowSepFavorite);
        Assert.True(root.ShowSepTools);
    }

    [Fact]
    public void UsbipService_TreatsValveAndPimaxAsInteractiveDevices()
    {
        Assert.True(UsbipService.IsInteractiveOrIsochronousDevice("Steam Controller", "28de:1102"));
        Assert.True(UsbipService.IsInteractiveOrIsochronousDevice("Pimax Crystal", "34a4:0001"));
    }

    [Fact]
    public void ComputeGameStreamUdpPorts_SupportsCustomBasePortAndFallback()
    {
        Assert.Equal(new[] { 47998, 47999, 48000 }, StreamingSessionMonitor.ComputeGameStreamUdpPorts());
        Assert.Equal(new[] { 48019, 48020, 48021 }, StreamingSessionMonitor.ComputeGameStreamUdpPorts(48010));
        Assert.Equal(new[] { 47998, 47999, 48000 }, StreamingSessionMonitor.ComputeGameStreamUdpPorts(80));
        Assert.Equal(new[] { 47998, 47999, 48000 }, StreamingSessionMonitor.ComputeGameStreamUdpPorts(70000));
    }

    [Fact]
    public void DetectActiveStreamingProvider_DetectsCustomGameStreamBasePort()
    {
        Assert.Null(StreamingSessionMonitor.DetectActiveStreamingProvider(
            new[] { "apollo.exe" },
            new[] { 48019 }));

        Assert.Equal("apollo", StreamingSessionMonitor.DetectActiveStreamingProvider(
            new[] { "apollo.exe" },
            new[] { 48019 },
            gameStreamBasePort: 48010));
    }
}
