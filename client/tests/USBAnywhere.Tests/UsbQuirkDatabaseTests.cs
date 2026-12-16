using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using Xunit;

namespace USBAnywhere.Tests;

public class UsbQuirkDatabaseTests
{
    [Fact]
    public void Resolve_ReturnsExpectedQuirks_ForSerialUnifyingAndInteractiveDevices()
    {
        var unifying = UsbQuirkDatabase.Resolve("046d:c52b", "Logitech Unifying Receiver");
        Assert.Equal("logitech-unifying", unifying.MatchedQuirkId);
        Assert.True(unifying.ForceLowLatency);
        Assert.Equal("logitech-unifying-hid", unifying.PostAttachHook);
        Assert.True(unifying.InterfaceClaimRetry);

        var ch340 = UsbQuirkDatabase.Resolve("1a86:7523", "USB-SERIAL CH340");
        Assert.Equal("qinheng-ch34x-serial", ch340.MatchedQuirkId);
        Assert.True(ch340.NoPrebindReset);
        Assert.True(ch340.SkipEp0ClearHalt);
        Assert.False(ch340.ForceLowLatency);

        var pimax = UsbQuirkDatabase.Resolve("34a4:0001", "Pimax Headset");
        Assert.True(pimax.ForceLowLatency);
        Assert.Equal("low-latency", UsbipService.ResolveEffectiveReceiveMode("zero-copy", "USB Audio DAC", "054c:0ce6"));
        Assert.Equal("zero-copy", UsbipService.ResolveEffectiveReceiveMode("zero-copy", "Laser CH340", "1a86:7523"));
    }

    [Fact]
    public void LoadUserOverrides_PrecedesBuiltInAndIgnoresCorruptJson()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"ua_quirk_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string corruptPath = Path.Combine(tempDir, "corrupt.json");
            File.WriteAllText(corruptPath, "{ not-json");
            Assert.Empty(UsbQuirkDatabase.LoadUserOverrides(corruptPath));
            Assert.Empty(UsbQuirkDatabase.LoadUserOverrides(Path.Combine(tempDir, "missing.json")));

            string overridePath = Path.Combine(tempDir, "usb_quirks.json");
            File.WriteAllText(overridePath, """
            [
              {
                "id": "custom-laser-safe",
                "match_type": "vid_pid",
                "pattern": "1a86:7523",
                "no_prebind_reset": true,
                "force_low_latency": true,
                "notes": "Custom override"
              }
            ]
            """);

            var overrides = UsbQuirkDatabase.LoadUserOverrides(overridePath);
            Assert.Single(overrides);

            var match = UsbQuirkDatabase.Resolve("1a86:7523", "Laser", overrides);
            Assert.Equal("custom-laser-safe", match.MatchedQuirkId);
            Assert.True(match.NoPrebindReset);
            Assert.True(match.ForceLowLatency);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task FavoritesService_DisambiguatesTwinDevicesBySerial_WhenBusIdsSwap()
    {
        var initialFav = new FavoriteDevice
        {
            ServerIP = "192.168.1.41",
            BusId = "1-1",
            Description = "Laser CH340",
            HardwareId = "1a86:7523",
            DeviceSerial = "LASER-B",
            MatchByHardwareId = true
        };
        var fakeConfig = new InMemoryConfigService(new AppConfig
        {
            Favorites = [initialFav]
        });

        var remoteList = new List<UsbDevice>
        {
            new() { ServerIP = "192.168.1.41", BusId = "1-1", HardwareId = "1a86:7523", Serial = "LASER-A", Description = "Laser CH340" },
            new() { ServerIP = "192.168.1.41", BusId = "1-3", HardwareId = "1a86:7523", Serial = "LASER-B", Description = "Laser CH340" }
        };

        var fakeUsbip = new StubUsbipService(remoteList);
        var svc = new FavoritesService(fakeConfig, fakeUsbip);

        var (ip, busId, changed) = await svc.ResolveFavoriteTargetAsync(initialFav);
        Assert.Equal("192.168.1.41", ip);
        Assert.Equal("1-3", busId);
        Assert.True(changed);
        Assert.Equal("1-3", fakeConfig.Load().Favorites[0].BusId);
    }

    [Fact]
    public void DriverSafetyAdvisory_DetectsConflictingVBoxFilter()
    {
        var advisory = DriverService.EvaluateDriverSafetyAdvisory(
            udeInfContent: null,
            osVersion: new Version(10, 0, 26200),
            upperFilters: ["usbip2_filter", "VBoxUSBMon"]);

        Assert.True(advisory.IsWin1125H2OrNewer);
        Assert.True(advisory.HasConflictingFilterDriver);
        Assert.Contains("VBoxUSBMon", advisory.WarningMessage);
    }

    [Fact]
    public void KernelDiagnostics_ExportBundle_IncludesAnonymousHardwareFingerprintJson()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"ua_diag_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string zipPath = Path.Combine(tempDir, "diag.zip");
            var connected = new List<ConnectedDevice>
            {
                new()
                {
                    Port = 1,
                    BusId = "1-1",
                    ServerIP = "192.168.1.41",
                    VendorId = "046d",
                    ProductId = "c52b",
                    Serial = "SECRET-SERIAL-999",
                    Description = "Unifying Receiver"
                }
            };

            KernelDiagnosticsService.ExportDiagnosticBundle(
                outputZipPath: zipPath,
                recentUiLogs: ["started"],
                driverStatusText: "Installed",
                connectedDevices: connected,
                persistentDevices: null,
                logsDirectory: tempDir,
                appVersion: "3.7.0",
                isPortableMode: true);

            using var archive = ZipFile.OpenRead(zipPath);
            var fpEntry = archive.GetEntry("hardware_fingerprint.json");
            Assert.NotNull(fpEntry);

            using var reader = new StreamReader(fpEntry!.Open());
            string json = reader.ReadToEnd();
            Assert.DoesNotContain("192.168.1.41", json, StringComparison.Ordinal);
            Assert.DoesNotContain("SECRET-SERIAL-999", json, StringComparison.Ordinal);

            using var doc = JsonDocument.Parse(json);
            var dev = doc.RootElement.GetProperty("devices")[0];
            Assert.Equal("046d:c52b", dev.GetProperty("vid_pid").GetString());
            Assert.True(dev.GetProperty("has_serial").GetBoolean());
            Assert.Equal("logitech-unifying", dev.GetProperty("matched_quirk_id").GetString());
            Assert.Equal("logitech-unifying-hid", dev.GetProperty("post_attach_hook").GetString());
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    private sealed class InMemoryConfigService(AppConfig config) : IConfigService
    {
        private AppConfig _config = config;
        public AppConfig Load() => _config;
        public void Save(AppConfig config) => _config = config;
        public void SetLanguage(string language) { }
    }

    private sealed class StubUsbipService(List<UsbDevice> remoteDevices) : IUsbipService
    {
        public Task<List<UsbDevice>> ListRemoteDevicesAsync(string ip, CancellationToken ct = default)
            => Task.FromResult(remoteDevices);
        public Task<bool> AttachDeviceAsync(string ip, string busId, string? receiveMode = null, CancellationToken ct = default, string? serial = null, bool attachOnce = true)
            => Task.FromResult(true);
        public Task<bool> DetachDeviceAsync(string port, CancellationToken ct = default) => Task.FromResult(true);
        public Task<int> DetachAllConnectedDevicesAsync(CancellationToken ct = default) => Task.FromResult(0);
        public Task<List<UsbDevice>> ListDevicesAsync(string serverIP) => Task.FromResult(remoteDevices);
        public Task<OperationResult> ConnectAsync(string serverIP, string busId, string? receiveMode = null, string? serial = null, bool attachOnce = true)
            => Task.FromResult(new OperationResult { Success = true });
        public Task<OperationResult> DisconnectAsync(int port) => Task.FromResult(new OperationResult { Success = true });
        public Task<List<ConnectedDevice>> GetConnectedDevicesAsync() => Task.FromResult(new List<ConnectedDevice>());
        public Task<List<VhciPersistentDevice>> GetKernelPersistentDevicesAsync() => Task.FromResult(new List<VhciPersistentDevice>());
        public Task<OperationResult> SetKernelPersistentDevicesAsync(IReadOnlyList<VhciPersistentDevice> devices)
            => Task.FromResult(new OperationResult { Success = true });
        public Task<int> StopKernelAttachAttemptsAsync(string? host = null, string? busId = null) => Task.FromResult(0);
        public List<ConnectedDevice> DetachAllConnectedDevicesFastForSuspend() => new();
        public Task NotifyRemoteUnbindBestEffortAsync(IEnumerable<(string ServerIP, string BusId)> bindings, int timeoutMs = 800)
            => Task.CompletedTask;
    }
}
