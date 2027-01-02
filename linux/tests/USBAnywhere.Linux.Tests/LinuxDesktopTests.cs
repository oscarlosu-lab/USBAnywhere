using Avalonia.Media;
using USBAnywhere.Linux.Services;
using USBAnywhere.Linux.ViewModels;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using Xunit;

namespace USBAnywhere.Linux.Tests;

public sealed class LinuxDesktopTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ua_linux_tests_" + Guid.NewGuid().ToString("N"));

    public LinuxDesktopTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // Best-effort temp cleanup
        }
    }

    private sealed class FakeCommandRunner : ILinuxCommandRunner
    {
        public List<(string FileName, IReadOnlyList<string> Args)> Calls { get; } = new();
        public Func<string, IReadOnlyList<string>, CommandExecutionResult>? Handler { get; set; }

        public Task<CommandExecutionResult> RunAsync(
            string fileName,
            IReadOnlyList<string> args,
            int timeoutMs = 20000,
            CancellationToken ct = default)
        {
            Calls.Add((fileName, args.ToList()));
            var result = Handler != null
                ? Handler(fileName, args)
                : new CommandExecutionResult(0, string.Empty, string.Empty, false);
            return Task.FromResult(result);
        }
    }

    private sealed class StubScanner : INetworkScanner
    {
        public Task<List<string>> ScanNetworkAsync(string subnetSpec) =>
            Task.FromResult(new List<string> { "192.0.2.10" });
    }

    [Fact]
    public void BuildCommandSpec_UsesPkexecWhenUnprivilegedAndDirectWhenRoot()
    {
        var nonRootElevated = LinuxPrivilegeRunner.BuildCommandSpec(
            "/usr/local/bin/usbanywhere-ctl", ["connect", "192.0.2.10", "1-2"], requiresElevation: true, isRoot: false);
        Assert.Equal("pkexec", nonRootElevated.FileName);
        Assert.Equal(["/usr/local/bin/usbanywhere-ctl", "connect", "192.0.2.10", "1-2"], nonRootElevated.Arguments);

        var rootElevated = LinuxPrivilegeRunner.BuildCommandSpec(
            "/usr/local/bin/usbanywhere-ctl", ["share", "1-2"], requiresElevation: true, isRoot: true);
        Assert.Equal("/usr/local/bin/usbanywhere-ctl", rootElevated.FileName);
        Assert.Equal(["share", "1-2"], rootElevated.Arguments);

        var unprivileged = LinuxPrivilegeRunner.BuildCommandSpec(
            "/usr/local/bin/usbanywhere-ctl", ["status", "--json"], requiresElevation: false, isRoot: false);
        Assert.Equal("/usr/local/bin/usbanywhere-ctl", unprivileged.FileName);
        Assert.Equal(["status", "--json"], unprivileged.Arguments);
    }

    [Fact]
    public void BuildCommandSpec_RejectsControlCharacterInjection()
    {
        Assert.Throws<ArgumentException>(() =>
            LinuxPrivilegeRunner.BuildCommandSpec("/usr/local/bin/usbanywhere-ctl", ["connect", "192.0.2.10\nrm -rf /", "1-1"], true, false));
        Assert.Throws<ArgumentException>(() =>
            LinuxPrivilegeRunner.BuildCommandSpec("/usr/local/bin/usbanywhere-ctl", ["share", "1-1\0"], true, false));
    }

    [Fact]
    public async Task ControlClient_RejectsInvalidInputsWithoutInvokingRunner()
    {
        var runner = new FakeCommandRunner();
        var client = new LinuxControlClient(runner, ctlPath: "/usr/local/bin/usbanywhere-ctl", isRootProvider: () => false);

        var badHost = await client.AttachAsync("-evil-flag", "1-1");
        var badBus = await client.AttachAsync("192.0.2.10", "1-1;rm");
        var badPort = await client.DetachAsync("abc");
        var badSvc = await client.ControlServiceAsync("destroy");

        Assert.False(badHost.Success);
        Assert.False(badBus.Success);
        Assert.False(badPort.Success);
        Assert.False(badSvc.Success);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public void ReadLocalSysfsDevices_FiltersHubsAndDetectsSharedAndQuirks()
    {
        var sysfs = Path.Combine(_tempDir, "sysfs");
        Directory.CreateDirectory(sysfs);

        // Root hub (1d6b) -> must be skipped
        var rootHub = Path.Combine(sysfs, "1-0");
        Directory.CreateDirectory(rootHub);
        File.WriteAllText(Path.Combine(rootHub, "idVendor"), "1d6b\n");
        File.WriteAllText(Path.Combine(rootHub, "idProduct"), "0002\n");
        File.WriteAllText(Path.Combine(rootHub, "bDeviceClass"), "09\n");

        // USB hub (bDeviceClass 09) -> must be skipped
        var extHub = Path.Combine(sysfs, "1-1");
        Directory.CreateDirectory(extHub);
        File.WriteAllText(Path.Combine(extHub, "idVendor"), "2109\n");
        File.WriteAllText(Path.Combine(extHub, "idProduct"), "2817\n");
        File.WriteAllText(Path.Combine(extHub, "bDeviceClass"), "09\n");

        var sep = OperatingSystem.IsWindows() ? "_" : ":";

        // CH340 Laser Controller (1a86:7523) bound to usbip-host -> No-Reset + Shared
        var laser = Path.Combine(sysfs, "1-2");
        var laserIf = Path.Combine(laser, $"1-2{sep}1.0");
        Directory.CreateDirectory(laserIf);
        File.WriteAllText(Path.Combine(laser, "idVendor"), "1a86\n");
        File.WriteAllText(Path.Combine(laser, "idProduct"), "7523\n");
        File.WriteAllText(Path.Combine(laser, "bDeviceClass"), "ff\n");
        File.WriteAllText(Path.Combine(laser, "product"), "CH340 Laser CNC\n");
        File.WriteAllText(Path.Combine(laser, "serial"), "LASER-01\n");
        File.WriteAllText(Path.Combine(laserIf, "bInterfaceClass"), "ff\n");
        File.WriteAllText(Path.Combine(laserIf, "uevent"), "DRIVER=usbip-host\n");

        // DualSense (054c:0ce6) unbound -> Low-Latency + Local
        var ds = Path.Combine(sysfs, "3-4");
        var dsIf = Path.Combine(ds, $"3-4{sep}1.0");
        Directory.CreateDirectory(dsIf);
        File.WriteAllText(Path.Combine(ds, "idVendor"), "054c\n");
        File.WriteAllText(Path.Combine(ds, "idProduct"), "0ce6\n");
        File.WriteAllText(Path.Combine(ds, "bDeviceClass"), "00\n");
        File.WriteAllText(Path.Combine(ds, "product"), "DualSense Wireless Controller\n");
        File.WriteAllText(Path.Combine(dsIf, "bInterfaceClass"), "03\n");

        var devices = LinuxControlClient.ReadLocalSysfsDevices(sysfs);
        Assert.Equal(2, devices.Count);

        var ch340 = devices.Single(d => d.BusId == "1-2");
        Assert.True(ch340.IsShared);
        Assert.Equal("No-Reset", ch340.QuirkBadge);
        Assert.Equal("LASER-01", ch340.Serial);

        var dualSense = devices.Single(d => d.BusId == "3-4");
        Assert.False(dualSense.IsShared);
        Assert.Equal("Low-Latency", dualSense.QuirkBadge);
        Assert.Equal("HID", dualSense.ClassTag);
    }

    [Fact]
    public void ControlClient_ParsesListPortsAndServerStatus()
    {
        const string json = """
            {
              "devices": [
                { "busid": "1-3.2", "vid": "1a86", "pid": "7523", "product": "Laser Engraver", "serial": "SN42", "revision": "0264" }
              ]
            }
            """;
        var remote = LinuxControlClient.ParseControlApiListJson(json, "192.0.2.10");
        Assert.Single(remote);
        Assert.Equal("1-3.2", remote[0].BusId);
        Assert.Equal("1a86:7523", remote[0].HardwareId);
        Assert.Equal("SN42", remote[0].Serial);

        const string portOut = """
            Imported USB devices
            ====================
            Port 00: <Port in Use> at Full Speed(12Mbps)
                   Sony Corp. : DualSense (054c:0ce6)
                   3-1 -> usbip://192.0.2.10:3240/1-4
            """;
        var ports = LinuxControlClient.ParseAttachedPortsOutput(portOut);
        Assert.Single(ports);
        Assert.Equal(0, ports[0].Port);
        Assert.Equal("192.0.2.10", ports[0].ServerIP);
        Assert.Equal("1-4", ports[0].BusId);
        Assert.Equal("054c", ports[0].VendorId);

        const string statusJson = """{"running":true,"port_active":true,"service_manager":"systemd","lan_ip":"192.0.2.10","devices":["1-2"]}""";
        var status = LinuxControlClient.ParseServerStatusJson(statusJson);
        Assert.NotNull(status);
        Assert.True(status!.Running);
        Assert.Equal("192.0.2.10", status.LanIp);
        Assert.Equal(1, status.DevicesCount);
    }

    [Fact]
    public void LinuxConfigService_RoundtripAndTwinDeviceSerialDisambiguation()
    {
        var cfgPath = Path.Combine(_tempDir, "config.json");
        var cfgSvc = new LinuxConfigService(cfgPath);
        var cfg = cfgSvc.Load();
        cfg.Language = "es";
        cfg.Favorites.Add(new FavoriteDevice
        {
            ServerIP = "192.0.2.10",
            BusId = "1-2",
            HardwareId = "1a86:7523",
            DeviceSerial = "CNC-B",
            MatchByHardwareId = true
        });
        cfgSvc.Save(cfg);

        var reloaded = cfgSvc.Load();
        Assert.Equal("es", reloaded.Language);
        Assert.Single(reloaded.Favorites);

        var liveRemote = new List<UsbDevice>
        {
            new() { BusId = "1-2", HardwareId = "1a86:7523", Serial = "CNC-A", Description = "CH340 Serial" },
            new() { BusId = "1-5", HardwareId = "1a86:7523", Serial = "CNC-B", Description = "CH340 Serial" }
        };

        var (match, remapped) = LinuxConfigService.ResolveFavoriteTarget(reloaded.Favorites[0], liveRemote);
        Assert.NotNull(match);
        Assert.Equal("1-5", match!.BusId);
        Assert.True(remapped);
    }

    [Fact]
    public void LinuxAppLocalization_HasAll15LanguagesAndArabicRtl()
    {
        Assert.Equal(15, LocalizationService.SupportedLanguages.Length);
        Assert.True(LinuxAppLocalization.HasAllLanguagesComplete());
        Assert.Equal(FlowDirection.RightToLeft, LinuxAppLocalization.GetAvaloniaFlowDirection("ar"));
        Assert.Equal(FlowDirection.LeftToRight, LinuxAppLocalization.GetAvaloniaFlowDirection("en"));
        Assert.Equal(FlowDirection.LeftToRight, LinuxAppLocalization.GetAvaloniaFlowDirection("es"));

        var loc = new LinuxAppLocalization();
        Assert.Equal("العميل", loc.GetText("linux_tab_client", "ar"));
        Assert.Equal("Cliente", loc.GetText("linux_tab_client", "es"));
    }

    [Fact]
    public async Task MainViewModel_CommandsAndRtlLanguageSwitchWork()
    {
        var runner = new FakeCommandRunner();
        var cfgPath = Path.Combine(_tempDir, "vm_config.json");
        var cfgSvc = new LinuxConfigService(cfgPath);
        var client = new LinuxControlClient(runner, ctlPath: "/usr/local/bin/usbanywhere-ctl", isRootProvider: () => false);
        var vm = new MainViewModel(cfgSvc, new StubScanner(), client, localSysfsReader: _ =>
        [
            new LocalUsbDevice { BusId = "1-2", VendorId = "1a86", ProductId = "7523", Description = "Laser", QuirkBadge = "No-Reset" }
        ]);

        vm.CurrentLanguage = "ar";
        Assert.Equal(FlowDirection.RightToLeft, vm.WindowFlowDirection);

        vm.ToggleLanguage();
        Assert.Equal("en", vm.CurrentLanguage);
        Assert.Equal(FlowDirection.LeftToRight, vm.WindowFlowDirection);

        await vm.RefreshServerStateAsync();
        Assert.Single(vm.LocalDevices);

        vm.SelectedLocalDevice = vm.LocalDevices[0];
        await vm.ShareSelectedAsync();
        await vm.ControlServerAsync("start");

        Assert.Contains(runner.Calls, c => c.FileName == "pkexec" && c.Args.Contains("share") && c.Args.Contains("1-2"));
        Assert.Contains(runner.Calls, c => c.FileName == "pkexec" && c.Args.Contains("start"));
    }

    [Fact]
    public async Task ControlClient_MutualTlsRoutingFailClosedAndForgetWork()
    {
        var runner = new FakeCommandRunner( ) { Handler = (_, args) =>
            args.Contains("list")
                ? new CommandExecutionResult(0, "  1-2 : CH340 (1a86:7523)\n", string.Empty, false)
                : new CommandExecutionResult(0, "ok", string.Empty, false) };
        var cfgPath = Path.Combine(_tempDir, "mtls_config.json");
        var cfgSvc = new LinuxConfigService(cfgPath);
        cfgSvc.Save(new AppConfig
        {
            PairedServers =
            [
                new PairedServerEntry { Host = "192.0.2.10", ServerName = "Phone", TlsPort = 3243, TlsFingerprint = new string('a', 64), UseTls = true, UseMutualTls = true },
                new PairedServerEntry { Host = "192.0.2.20", ServerName = "Pi", UsbipPort = 3240, UseTls = false, UseMutualTls = false },
                new PairedServerEntry { Host = "192.0.2.30", ServerName = "Bad", TlsPort = 3243, TlsFingerprint = "", UseTls = true, UseMutualTls = true }
            ]
        });

        using var client = new LinuxControlClient(runner, ctlPath: "/usr/local/bin/usbanywhere-ctl", isRootProvider: () => true, configService: cfgSvc);
        using var vm = new MainViewModel(cfgSvc, new StubScanner(), client);

        // Paired mTLS host routes through local loopback bridge and preserves real display host.
        var devs = await client.QueryRemoteDevicesAsync("192.0.2.10");
        Assert.Single(devs);
        Assert.Equal("192.0.2.10:3243", devs[0].ServerIP);
        Assert.Contains(runner.Calls, c => c.FileName == "usbip" && c.Args.Contains("127.0.0.1") && c.Args.Contains("--tcp-port"));

        // Attach routes through loopback bridge port instead of plaintext host.
        var attach = await client.AttachAsync("192.0.2.10", "1-2");
        Assert.True(attach.Success);
        Assert.Contains(runner.Calls, c => c.Args.Count >= 3 && c.Args[0] == "connect" && c.Args[1].StartsWith("127.0.0.1:"));

        // Unpaired host stays plaintext.
        var epPi = client.ResolveEndpoint("192.0.2.20");
        Assert.False(epPi.UsingTls);
        Assert.Equal("192.0.2.20", epPi.ConnectHost);

        // Missing pin fails closed.
        Assert.Throws<InvalidOperationException>(() => client.ResolveEndpoint("192.0.2.30"));

        // Forget removes only the selected host.
        vm.RefreshPairedServers();
        vm.SelectedPairedServer = vm.PairedServers.Single(s => s.Host == "192.0.2.10");
        vm.ForgetSelectedPairedServer();
        Assert.DoesNotContain(vm.PairedServers, s => s.Host == "192.0.2.10");
        Assert.Contains(vm.PairedServers, s => s.Host == "192.0.2.20");
    }

    [Fact]
    public async Task MainViewModel_AcceptsHostWithPort()
    {
        var runner = new FakeCommandRunner
        {
            Handler = (_, args) => args.Contains("list")
                ? new CommandExecutionResult(0, "  1-2 : CH340 (1a86:7523)\n", string.Empty, false)
                : new CommandExecutionResult(0, "ok", string.Empty, false)
        };
        var cfgSvc = new LinuxConfigService(Path.Combine(_tempDir, "hostport_config.json"));
        using var client = new LinuxControlClient(runner, ctlPath: "/usr/local/bin/usbanywhere-ctl", isRootProvider: () => true, configService: cfgSvc);
        using var vm = new MainViewModel(cfgSvc, new StubScanner(), client);

        vm.ManualHostInput = "127.0.0.1:13240";
        await vm.QueryRemoteHostAsync();
        Assert.Single(vm.RemoteDevices);
        Assert.Contains(runner.Calls, c => c.FileName == "usbip" && c.Args.SequenceEqual(["--tcp-port", "13240", "list", "-r", "127.0.0.1"]));

        vm.SelectedRemoteDevice = vm.RemoteDevices[0];
        await vm.AttachSelectedAsync();
        Assert.Contains(runner.Calls, c => c.Args.SequenceEqual(["connect", "127.0.0.1:13240", "1-2"]));

        runner.Calls.Clear();
        vm.ManualHostInput = "127.0.0.1:99999";
        await vm.QueryRemoteHostAsync();
        Assert.Empty(runner.Calls);
    }

    [Theory]
    [InlineData("127.0.0.1", 13240, true)]
    [InlineData("localhost", 13240, true)]
    [InlineData("::1", 13240, true)]
    [InlineData("127.0.0.1", 3240, false)]
    [InlineData("192.0.2.10", 13240, false)]
    public void IsLocalTunnel_OnlyForLoopbackWithAnotherPort(string host, int port, bool expected) =>
        Assert.Equal(expected, LinuxControlClient.IsLocalTunnel(host, port));

    [Fact]
    public void LinuxAppLocalization_MtlsKeysPresentInAll15Languages()
    {
        var loc = new LinuxAppLocalization();
        string[] keys =
        [
            "pair_tab_mtls", "pair_mtls_pc_pin", "pair_mtls_copy", "pair_mtls_rotate",
            "pair_mtls_host", "pair_mtls_port", "pair_mtls_name", "pair_mtls_server_pin",
            "pair_mtls_btn", "pair_mtls_list", "linux_remove_favorite", "pair_mtls_err_pin"
        ];
        foreach (var lang in LocalizationService.SupportedLanguages)
        {
            foreach (var key in keys)
            {
                var val = loc.GetText(key, lang);
                Assert.False(string.IsNullOrWhiteSpace(val), $"Missing '{key}' for '{lang}'");
                Assert.NotEqual(key, val);
            }
        }
    }

    [Fact]
    public async Task ControlClient_TlsOnlyServerDoesNotProbeLoopbackControlPort()
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), $"usb-linux-tls-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            var cfgSvc = new LinuxConfigService(Path.Combine(tmpDir, "config.json"));
            var cfg = cfgSvc.Load();
            cfg.PairedServers.Add(new PairedServerEntry
            {
                Host = "192.0.2.55",
                ServerName = "tls-only",
                TlsPort = 3243,
                TlsFingerprint = "invalid-pin",
                UseTls = true,
                UseMutualTls = false
            });
            cfgSvc.Save(cfg);

            using var client = new LinuxControlClient(new FakeCommandRunner(), configService: cfgSvc);
            await Assert.ThrowsAsync<InvalidOperationException>(() => client.QueryRemoteDevicesAsync("192.0.2.55"));
        }
        finally
        {
            Directory.Delete(tmpDir, true);
        }
    }
}
