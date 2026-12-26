using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using Xunit;

namespace USBAnywhere.Tests;

public class MultiUserClientTests
{
    [Theory]
    [InlineData(0, "<1m")]
    [InlineData(59, "<1m")]
    [InlineData(60, "1m")]
    [InlineData(305, "5m")]
    [InlineData(4320, "1h 12m")]
    public void FormatOccupiedDuration_FormatsReadableStrings(int seconds, string expected)
    {
        Assert.Equal(expected, UsbipService.FormatOccupiedDuration(seconds));
    }

    [Fact]
    public void ApplyMultiUserMetadata_PopulatesNicknamesAndOccupancy()
    {
        var devices = new List<UsbDevice>
        {
            new() { BusId = "1-1", HardwareId = "0529:0001", Description = "USB Dongle" },
            new() { BusId = "2-2", HardwareId = "0529:0001", Description = "USB Dongle" }
        };

        using var doc = JsonDocument.Parse("""
        {
          "status": "OK",
          "nicknames": { "1-1": "CAD License Key A" },
          "occupancy": {
            "1-1": {
              "in_use": true,
              "holder_name": "WORKSTATION-A",
              "holder_ip": "198.51.100.10",
              "since_utc": "2026-12-26T09:00:00Z",
              "duration_seconds": 185
            }
          }
        }
        """);

        int applied = UsbipService.ApplyMultiUserMetadata(doc.RootElement, devices);
        Assert.Equal(2, applied);
        Assert.Equal("CAD License Key A", devices[0].ServerNickname);
        Assert.True(devices[0].InUseByOther);
        Assert.Equal("WORKSTATION-A", devices[0].HolderName);
        Assert.Equal(185, devices[0].OccupiedDurationSeconds);
        Assert.False(devices[1].InUseByOther);
        Assert.Equal(string.Empty, devices[1].ServerNickname);

        using var legacy = JsonDocument.Parse("""{"status":"OK","devices":[]}""");
        Assert.Equal(0, UsbipService.ApplyMultiUserMetadata(legacy.RootElement, devices));
        Assert.False(devices[0].InUseByOther);
    }

    [Fact]
    public void ContextMenuVisibilityResolver_ShowsRequestReleaseOnlyWhenOccupiedByOther()
    {
        var occupied = ContextMenuVisibilityResolver.Resolve(
            TreeNodeKind.AvailableDevice, isConnected: false, isFavorite: false, attachMode: null, isInUseByOther: true);
        Assert.True(occupied.ShowRequestRelease);

        var free = ContextMenuVisibilityResolver.Resolve(
            TreeNodeKind.AvailableDevice, isConnected: false, isFavorite: false, attachMode: null, isInUseByOther: false);
        Assert.False(free.ShowRequestRelease);

        var mine = ContextMenuVisibilityResolver.Resolve(
            TreeNodeKind.AvailableDevice, isConnected: true, isFavorite: false, attachMode: null, isInUseByOther: true);
        Assert.False(mine.ShowRequestRelease);
    }

    [Fact]
    public async Task ReleaseRequestControlMethods_RoundTripOverLoopback()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var serverTask = Task.Run(async () =>
        {
            for (int i = 0; i < 4; i++)
            {
                using var cli = await listener.AcceptTcpClientAsync();
                using var s = cli.GetStream();
                var buf = new byte[1024];
                int n = await s.ReadAsync(buf);
                var cmd = Encoding.UTF8.GetString(buf, 0, n).Trim();
                string reply;
                if (cmd.StartsWith("REQUEST_RELEASE", StringComparison.Ordinal))
                    reply = """{"status":"OK","request_id":"deadbeef1234","holder_name":"WS-A","message":"Release request queued"}""";
                else if (cmd.StartsWith("POLL_REQUESTS", StringComparison.Ordinal))
                    reply = """{"status":"OK","requests":[{"request_id":"deadbeef1234","busid":"1-1","device_name":"CAD Key","requester_name":"WS-B","requester_ip":"198.51.100.20","requested_at_utc":"2026-12-26T09:05:00Z"}]}""";
                else if (cmd.StartsWith("RESPOND_RELEASE", StringComparison.Ordinal))
                    reply = """{"status":"OK","request_id":"deadbeef1234","busid":"1-1","state":"accepted"}""";
                else
                    reply = """{"status":"OK","request_id":"deadbeef1234","busid":"1-1","state":"accepted"}""";

                var outBytes = Encoding.UTF8.GetBytes(reply + "\n");
                await s.WriteAsync(outBytes);
            }
        });

        var svc = new UsbipService(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<UsbipService>.Instance,
            new StubEnvService(),
            new StubDriverService());

        var reqRes = await svc.RequestReleaseAsync("127.0.0.1", "1-1", "WS-B", port);
        Assert.True(reqRes.Success);
        Assert.Equal("deadbeef1234", reqRes.RequestId);
        Assert.Equal("WS-A", reqRes.HolderName);

        var polled = await svc.PollReleaseRequestsAsync("127.0.0.1", "WS-A", port);
        Assert.Single(polled);
        Assert.Equal("WS-B", polled[0].RequesterName);

        Assert.True(await svc.RespondReleaseRequestAsync("127.0.0.1", "deadbeef1234", true, port));
        Assert.Equal("accepted", await svc.GetReleaseRequestStatusAsync("127.0.0.1", "deadbeef1234", port));

        await serverTask;
    }

    private sealed class StubEnvService : IEnvironmentService
    {
        public string AppDataPath => ".";
        public string LogsPath => ".";
        public string BinPath => ".";
        public string DriversPath => ".";
        public string TempPath => ".";
        public bool IsPortableMode => true;
        public bool IsPortable => true;
        public string GetConfigFilePath() => "config.json";
        public void Initialize() { }
    }

    private sealed class StubDriverService : IDriverService
    {
        public string GetDriverStatus() => "INSTALADO";
        public Task<bool> IsDriverInstalledAsync() => Task.FromResult(true);
        public Task<bool> InstallDriverAsync() => Task.FromResult(true);
        public Task<bool> UninstallDriverAsync() => Task.FromResult(true);
    }
}
