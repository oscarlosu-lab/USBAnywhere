using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using USBAnywhere.Utils;
using Xunit;

namespace USBAnywhere.Tests;

public class CustomPortSupportTests
{
    [Theory]
    [InlineData("198.51.100.10", "198.51.100.10", 3240)]
    [InlineData("198.51.100.10:8000", "198.51.100.10", 8000)]
    [InlineData("host.local:8000", "host.local", 8000)]
    [InlineData("host.local", "host.local", 3240)]
    [InlineData("[2001:db8::1]:8000", "2001:db8::1", 8000)]
    [InlineData("[::1]", "::1", 3240)]
    [InlineData("2001:db8::1", "2001:db8::1", 3240)]
    public void TryParseHostAndPort_ValidInputs(string input, string expectedHost, int expectedPort)
    {
        Assert.True(InputValidator.TryParseHostAndPort(input, out var host, out var port));
        Assert.Equal(expectedHost, host);
        Assert.Equal(expectedPort, port);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("198.51.100.10:0")]
    [InlineData("198.51.100.10:65536")]
    [InlineData("198.51.100.10:-1")]
    [InlineData("198.51.100.10:abc")]
    [InlineData("-r:8000")]
    [InlineData("198.51.100.10:8000 ")]
    [InlineData("host:1234:5678")]
    [InlineData("[2001:db8::1]:0")]
    [InlineData("[not-ipv6]:8000")]
    [InlineData("fe80::1%eth0")]
    public void TryParseHostAndPort_InvalidInputs(string? input)
    {
        Assert.False(InputValidator.TryParseHostAndPort(input, out _, out _));
    }

    [Theory]
    [InlineData("198.51.100.10", 3240, "198.51.100.10")]
    [InlineData("198.51.100.10", 8000, "198.51.100.10:8000")]
    [InlineData("2001:db8::1", 8000, "[2001:db8::1]:8000")]
    [InlineData("2001:db8::1", 3240, "2001:db8::1")]
    public void FormatHostPort_FormatsCorrectly(string host, int port, string expected)
    {
        Assert.Equal(expected, InputValidator.FormatHostPort(host, port));
    }

    [Fact]
    public void IsValidCliServerTarget_AcceptsHostPortIpv6PortAndMac()
    {
        Assert.True(InputValidator.IsValidCliServerTarget("198.51.100.2:8000"));
        Assert.True(InputValidator.IsValidCliServerTarget("host.local:9001"));
        Assert.True(InputValidator.IsValidCliServerTarget("[2001:db8::5]:8000"));
        Assert.True(InputValidator.IsValidCliServerTarget("aa:bb:cc:dd:ee:ff"));
        Assert.False(InputValidator.IsValidCliServerTarget("host.local:99999"));
        Assert.False(InputValidator.IsValidCliServerTarget("--evil"));
    }

    [Fact]
    public async Task ListExportedDevicesAsync_QueriesCustomLoopbackPort()
    {
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int customPort = ((IPEndPoint)listener.LocalEndpoint).Port;

        var serverTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            var req = new byte[UsbipProtocolClient.OpReqDevlistSize];
            Assert.True(await UsbipWireGuard.ReadExactAsync(stream, req));

            var reply = new byte[UsbipWireGuard.OpRepDevlistHeaderSize];
            Assert.True(UsbipWireGuard.TryWriteEmptyDevlistReply(reply, out _));
            await stream.WriteAsync(reply);
            await stream.FlushAsync();
        });

        var devices = await UsbipProtocolClient.ListExportedDevicesAsync("127.0.0.1", customPort, timeoutMs: 3000);
        await serverTask;
        Assert.Empty(devices);
    }

    [Theory]
    [InlineData("127.0.0.1:13240", true)]
    [InlineData("localhost:13240", true)]
    [InlineData("[::1]:13240", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("127.0.0.1:3240", false)]
    [InlineData("198.51.100.10:13240", false)]
    [InlineData(null, false)]
    public void IsLocalTunnel_OnlyLoopbackWithCustomPort(string? endpoint, bool expected)
    {
        Assert.Equal(expected, UsbipService.IsLocalTunnel(endpoint));
    }

    [Fact]
    public async Task LocalTunnel_NeverSendsControlCommandsToThisPc()
    {
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var svc = new UsbipService(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<UsbipService>.Instance,
            new StubEnvService(),
            new StubDriverService());

        Assert.Null(await svc.SendControlCommandAsync("127.0.0.1:13240", "CLAIM 1-1 PC", port, timeoutMs: 500));
        Assert.False(listener.Pending());

        // The default port is this PC's own server and must keep working.
        var accepted = listener.AcceptTcpClientAsync();
        var send = svc.SendControlCommandAsync("127.0.0.1", "CLAIM 1-1 PC", port, timeoutMs: 3000);
        using (var cli = await accepted.WaitAsync(TimeSpan.FromSeconds(3)))
        {
            var buf = new byte[64];
            int n = await cli.GetStream().ReadAsync(buf);
            Assert.StartsWith("CLAIM 1-1 PC", Encoding.UTF8.GetString(buf, 0, n));
            await cli.GetStream().WriteAsync(Encoding.UTF8.GetBytes("{\"status\":\"OK\"}\n"));
        }
        Assert.Contains("OK", await send);
    }

    [Fact]
    public void ResolveAttachEndpoint_UsesExplicitOrPairedCustomPort()
    {
        var svc = new UsbipService(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<UsbipService>.Instance,
            new StubEnvService(),
            new StubDriverService());

        var cfg = new AppConfig
        {
            PairedServers = new List<PairedServerEntry>
            {
                new() { Host = "198.51.100.5", UsbipPort = 8123, UseTls = false }
            }
        };

        var fromPaired = svc.ResolveAttachEndpoint("198.51.100.5", cfg);
        Assert.Equal(("198.51.100.5", "8123", false), fromPaired);

        var fromExplicit = svc.ResolveAttachEndpoint("198.51.100.5:9000", cfg);
        Assert.Equal(("198.51.100.5", "9000", false), fromExplicit);

        var defaultEp = svc.ResolveAttachEndpoint("203.0.113.10", cfg);
        Assert.Equal(("203.0.113.10", "3240", false), defaultEp);
    }

    [Fact]
    public async Task CliTargetResolver_PreservesCustomPortOnDnsAndPairedServer()
    {
        var cfg = new AppConfig
        {
            PairedServers = new List<PairedServerEntry>
            {
                new() { ServerName = "workshop-pi", Host = "198.51.100.42", UsbipPort = 8000 }
            }
        };

        var fromPaired = await CliTargetResolver.ResolveServerAddressAsync("workshop-pi", cfg);
        Assert.Equal("198.51.100.42:8000", fromPaired);

        var fromDns = await CliTargetResolver.ResolveServerAddressAsync(
            "usb-host.local:8444",
            cfg,
            dnsResolver: _ => Task.FromResult(new[] { IPAddress.Parse("203.0.113.7") }));
        Assert.Equal("203.0.113.7:8444", fromDns);
    }

    [Fact]
    public void ConnectedDeviceMatcher_NormalizesDefaultPortAndMatchesCustomPort()
    {
        var devices = new List<ConnectedDevice>
        {
            new() { Port = 1, ServerIP = "198.51.100.8", BusId = "1-2" },
            new() { Port = 2, ServerIP = "198.51.100.9:8000", BusId = "1-2" }
        };

        Assert.Equal(1, ConnectedDeviceMatcher.FindMatch(devices, "198.51.100.8:3240", "1-2")?.Port);
        Assert.Equal(2, ConnectedDeviceMatcher.FindMatch(devices, "198.51.100.9:8000", "1-2")?.Port);
        Assert.Equal("198.51.100.9:8000", ConnectedDeviceMatcher.ResolveServerIp(null, "🖥️ 198.51.100.9:8000"));
        Assert.Equal("[2001:db8::1]:8000", ConnectedDeviceMatcher.ResolveServerIp(null, "🖥️ [2001:db8::1]:8000"));
    }

    [Theory]
    [InlineData("198.51.100.41", "18240", "198.51.100.41:18240")]
    [InlineData("198.51.100.41", "3240", "198.51.100.41")]
    [InlineData("2001:db8::1", "8000", "[2001:db8::1]:8000")]
    public void VhciNativeClient_ParseImportedDevicesBuffer_PreservesCustomServicePort(
        string host,
        string service,
        string expectedServerIp)
    {
        var buf = new byte[VhciNativeClient.ImportedDeviceHeaderSize + VhciNativeClient.ImportedDeviceRecordSize];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0, 4), (uint)buf.Length);

        var rec = buf.AsSpan(VhciNativeClient.ImportedDeviceHeaderSize, VhciNativeClient.ImportedDeviceRecordSize);
        BinaryPrimitives.WriteInt32LittleEndian(rec.Slice(0, 4), 1);
        Encoding.ASCII.GetBytes("1-1").CopyTo(rec.Slice(0x008, VhciNativeClient.BusIdSize));
        Encoding.ASCII.GetBytes(service).CopyTo(rec.Slice(0x028, VhciNativeClient.ServiceSize));
        Encoding.ASCII.GetBytes(host).CopyTo(rec.Slice(0x048, VhciNativeClient.HostSize));
        BinaryPrimitives.WriteUInt32LittleEndian(rec.Slice(0x44C, 4), 0x00010002u);
        BinaryPrimitives.WriteInt32LittleEndian(rec.Slice(0x450, 4), 3);
        BinaryPrimitives.WriteUInt16LittleEndian(rec.Slice(0x454, 2), 0x0781);
        BinaryPrimitives.WriteUInt16LittleEndian(rec.Slice(0x456, 2), 0x5567);

        var parsed = VhciNativeClient.ParseImportedDevicesBuffer(buf, buf.Length);
        Assert.NotNull(parsed);
        var dev = Assert.Single(parsed);
        Assert.Equal(expectedServerIp, dev.ServerIP);
        Assert.Equal("1-1", dev.BusId);
        Assert.Equal("0781", dev.VendorId);
        Assert.Equal("5567", dev.ProductId);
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
