using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using USBAnywhere.Utils;

namespace USBAnywhere.Linux.Services;

public sealed class LocalUsbDevice
{
    public string BusId { get; init; } = string.Empty;
    public string VendorId { get; init; } = string.Empty;
    public string ProductId { get; init; } = string.Empty;
    public string HardwareId => $"{VendorId}:{ProductId}";
    public string Manufacturer { get; init; } = string.Empty;
    public string Product { get; init; } = string.Empty;
    public string Serial { get; init; } = string.Empty;
    public string Revision { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool IsShared { get; init; }
    public string ClassTag { get; init; } = string.Empty;
    public string QuirkBadge { get; init; } = string.Empty;
}

public sealed record LinuxServerStatus(
    bool Running,
    bool PortActive,
    string ServiceManager,
    string LanIp,
    int DevicesCount);

public sealed record LinuxPairingInfo(
    string Code,
    int ExpiresIn,
    string Host,
    int TlsPort,
    string TlsFingerprint,
    string Ua2Token);

public sealed record DiagnosticsExportResult(
    bool Success,
    string? ZipPath,
    int EntryCount,
    string? Error);

/// <summary>
/// Linux USB/IP desktop client & server controller.
/// Unprivileged operations (sysfs scan, remote LIST, usbip port, LAN discovery) run directly;
/// privileged operations (attach, detach, share, unshare, systemd control, export-logs) use pkexec via LinuxPrivilegeRunner.
/// </summary>
public sealed class LinuxControlClient : IDisposable
{
    private const int ControlPort = 3241;
    private static readonly Regex UsbipPortHeaderRegex = new(@"^Port\s+(\d{2}):\s+<(.+?)>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex UsbipPortUriRegex = new(@"usbip://\[?([a-zA-Z0-9\.\-:]+?)\]?(?::(\d+))?/([0-9]+(?:-[0-9]+)*(?:\.[0-9]+)*)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex UsbipPortVidPidRegex = new(@"\(([0-9a-fA-F]{4}):([0-9a-fA-F]{4})\)", RegexOptions.Compiled);
    private static readonly Regex UsbipListBusRegex = new(@"^\s*([0-9]+(?:-[0-9]+)*(?:\.[0-9]+)*)\s*:\s*(.+?)\s*\(([0-9a-fA-F]{4}:[0-9a-fA-F]{4})\)\s*$", RegexOptions.Compiled);

    private readonly ILinuxCommandRunner _runner;
    private readonly IUsbIdsService _usbIds;
    private readonly IConfigService? _configService;
    private readonly string _ctlPath;
    private readonly Func<bool> _isRootProvider;
    private readonly ConcurrentDictionary<string, TlsTunnelBridge> _tlsBridges = new(StringComparer.OrdinalIgnoreCase);

    public LinuxControlClient(
        ILinuxCommandRunner? runner = null,
        IUsbIdsService? usbIds = null,
        string? ctlPath = null,
        Func<bool>? isRootProvider = null,
        IConfigService? configService = null)
    {
        _runner = runner ?? new LinuxPrivilegeRunner();
        _usbIds = usbIds ?? new UsbIdsService();
        _configService = configService;
        _ctlPath = string.IsNullOrWhiteSpace(ctlPath) ? LinuxPrivilegeRunner.ResolveCtlPath() : ctlPath;
        _isRootProvider = isRootProvider ?? LinuxPrivilegeRunner.IsCurrentProcessRoot;
    }

    public (string ConnectHost, int ConnectPort, string DisplayHost, bool UsingTls, bool UsingMutualTls) ResolveEndpoint(string host, AppConfig? cfg = null)
    {
        if (!InputValidator.TryParseHostAndPort(host, out var bareHost, out var explicitPort))
        {
            throw new ArgumentException("Invalid server host.", nameof(host));
        }

        var effectiveCfg = cfg ?? _configService?.Load();
        var paired = effectiveCfg?.PairedServers?.FirstOrDefault(s =>
            string.Equals(s.Host, bareHost, StringComparison.OrdinalIgnoreCase));

        if (paired != null && (paired.UseTls || paired.UseMutualTls))
        {
            if (SecureClientIdentity.NormalizeFingerprint(paired.TlsFingerprint) == null)
            {
                throw new InvalidOperationException($"Paired server '{bareHost}' requires TLS/mTLS but has an invalid or missing SHA-256 fingerprint.");
            }

            int targetTlsPort = paired.TlsPort > 0 ? paired.TlsPort : 3243;
            var bridge = _tlsBridges.AddOrUpdate(
                bareHost,
                _ =>
                {
                    var b = new TlsTunnelBridge(
                        bareHost,
                        targetTlsPort,
                        paired.TlsFingerprint,
                        paired.UseMutualTls,
                        paired.UseMutualTls ? () => SecureClientIdentity.GetOrCreateIdentity() : null);
                    b.Start();
                    return b;
                },
                (_, existing) =>
                {
                    if (existing.MatchesConfig(targetTlsPort, paired.TlsFingerprint, paired.UseMutualTls))
                        return existing;
                    existing.Dispose();
                    var b = new TlsTunnelBridge(
                        bareHost,
                        targetTlsPort,
                        paired.TlsFingerprint,
                        paired.UseMutualTls,
                        paired.UseMutualTls ? () => SecureClientIdentity.GetOrCreateIdentity() : null);
                    b.Start();
                    return b;
                });

            return ("127.0.0.1", bridge.LocalPort, InputValidator.FormatHostPort(bareHost, targetTlsPort), true, paired.UseMutualTls);
        }

        int effectivePort = explicitPort != InputValidator.DefaultUsbipPort
            ? explicitPort
            : (paired != null && InputValidator.IsValidTcpPort(paired.UsbipPort) ? paired.UsbipPort : InputValidator.DefaultUsbipPort);
        return (bareHost, effectivePort, InputValidator.FormatHostPort(bareHost, effectivePort), false, false);
    }

    public bool ForgetPairedServer(string host)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;
        var bareHost = InputValidator.TryParseHostAndPort(host.Trim(), out var parsed, out _) ? parsed : host.Trim();

        bool removed = false;
        if (_configService != null)
        {
            var cfg = _configService.Load();
            if (cfg.PairedServers != null)
            {
                int before = cfg.PairedServers.Count;
                cfg.PairedServers.RemoveAll(s => string.Equals(s.Host, bareHost, StringComparison.OrdinalIgnoreCase));
                removed = cfg.PairedServers.Count != before;
                if (removed) _configService.Save(cfg);
            }
        }

        if (_tlsBridges.TryRemove(bareHost, out var bridge))
        {
            bridge.Dispose();
        }

        return removed;
    }

    public void ResetMutualTlsBridges()
    {
        foreach (var kv in _tlsBridges.ToArray())
        {
            if (kv.Value.RequireMutualTls && _tlsBridges.TryRemove(kv.Key, out var b))
            {
                b.Dispose();
            }
        }
    }

    public void Dispose()
    {
        foreach (var kv in _tlsBridges.ToArray())
        {
            if (_tlsBridges.TryRemove(kv.Key, out var b))
            {
                b.Dispose();
            }
        }
    }

    public static string ComputeQuirkBadge(string? vid, string? pid, string? description)
    {
        var hwId = !string.IsNullOrWhiteSpace(vid) && !string.IsNullOrWhiteSpace(pid) ? $"{vid}:{pid}" : string.Empty;
        var match = UsbQuirkDatabase.Resolve(hwId, description);
        if (match.MatchedQuirkId == null)
        {
            return string.Empty;
        }

        if (match.PostAttachHook == "logitech-unifying-hid")
        {
            return "Unifying";
        }

        if (match.NoPrebindReset)
        {
            return "No-Reset";
        }

        if (match.ForceLowLatency)
        {
            return "Low-Latency";
        }

        return match.MatchedQuirkId;
    }

    public static List<LocalUsbDevice> ReadLocalSysfsDevices(
        string sysfsRoot = "/sys/bus/usb/devices",
        IUsbIdsService? usbIds = null)
    {
        var results = new List<LocalUsbDevice>();
        if (!Directory.Exists(sysfsRoot))
        {
            return results;
        }

        foreach (var dir in Directory.GetDirectories(sysfsRoot).OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            var busId = Path.GetFileName(dir);
            if (string.IsNullOrEmpty(busId) || busId.StartsWith("usb", StringComparison.OrdinalIgnoreCase) || !InputValidator.IsValidBusId(busId))
            {
                continue;
            }

            var vid = ReadTrimmedFile(Path.Combine(dir, "idVendor")).ToLowerInvariant();
            var pid = ReadTrimmedFile(Path.Combine(dir, "idProduct")).ToLowerInvariant();
            if (vid.Length != 4 || pid.Length != 4 || vid == "1d6b")
            {
                continue;
            }

            var devClass = ReadTrimmedFile(Path.Combine(dir, "bDeviceClass")).ToLowerInvariant();
            if (devClass == "09")
            {
                continue;
            }

            var mfg = ReadTrimmedFile(Path.Combine(dir, "manufacturer"));
            var prod = ReadTrimmedFile(Path.Combine(dir, "product"));
            var serial = ReadTrimmedFile(Path.Combine(dir, "serial"));
            var revision = ReadTrimmedFile(Path.Combine(dir, "bcdDevice"));

            bool isShared = false;
            var ifClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var subDir in Directory.GetDirectories(dir))
            {
                var subName = Path.GetFileName(subDir);
                if (string.IsNullOrEmpty(subName) ||
                    (!subName.StartsWith(busId + ":", StringComparison.Ordinal) &&
                     !subName.StartsWith(busId + "_", StringComparison.Ordinal)))
                {
                    continue;
                }

                var ifClass = ReadTrimmedFile(Path.Combine(subDir, "bInterfaceClass")).ToLowerInvariant();
                if (!string.IsNullOrEmpty(ifClass))
                {
                    ifClasses.Add(ifClass);
                }

                if (IsInterfaceBoundToUsbipHost(subDir))
                {
                    isShared = true;
                }
            }

            string desc;
            if (usbIds != null)
            {
                desc = usbIds.ResolveDeviceName(vid, pid, mfg, prod);
            }
            else
            {
                desc = string.Join(" ", new[] { mfg, prod }.Where(s => !string.IsNullOrWhiteSpace(s)));
                if (string.IsNullOrWhiteSpace(desc))
                {
                    desc = $"USB Device ({vid}:{pid})";
                }
            }

            var classTag = ifClasses.Contains("03") || devClass == "03"
                ? "HID"
                : ifClasses.Contains("01")
                    ? "Audio"
                    : ifClasses.Contains("02") || ifClasses.Contains("0a")
                        ? "Serial/CDC"
                        : ifClasses.Contains("0e")
                            ? "Video"
                            : string.Empty;

            results.Add(new LocalUsbDevice
            {
                BusId = busId,
                VendorId = vid,
                ProductId = pid,
                Manufacturer = mfg,
                Product = prod,
                Serial = serial,
                Revision = revision,
                Description = desc,
                IsShared = isShared,
                ClassTag = classTag,
                QuirkBadge = ComputeQuirkBadge(vid, pid, desc)
            });
        }

        return results;
    }

    private static bool IsInterfaceBoundToUsbipHost(string ifaceDir)
    {
        var driverPath = Path.Combine(ifaceDir, "driver");
        try
        {
            if (Directory.Exists(driverPath))
            {
                var info = new DirectoryInfo(driverPath);
                var target = info.ResolveLinkTarget(returnFinalTarget: true)?.Name;
                if (string.Equals(target, "usbip-host", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }
        catch
        {
            // Ignore symlink resolution issues
        }

        var ueventPath = Path.Combine(ifaceDir, "uevent");
        if (File.Exists(ueventPath))
        {
            try
            {
                foreach (var line in File.ReadLines(ueventPath))
                {
                    if (string.Equals(line.Trim(), "DRIVER=usbip-host", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // Ignore read errors
            }
        }

        return false;
    }

    private static string ReadTrimmedFile(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path).Trim() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    public async Task<LinuxServerStatus> GetServerStatusAsync(CancellationToken ct = default)
    {
        var spec = LinuxPrivilegeRunner.BuildCommandSpec(_ctlPath, ["status", "--json"], requiresElevation: false, isRoot: _isRootProvider());
        var res = await _runner.RunAsync(spec.FileName, spec.Arguments, 10000, ct);
        if (res.ExitCode == 0 && !string.IsNullOrWhiteSpace(res.StdOut))
        {
            var parsed = ParseServerStatusJson(res.StdOut);
            if (parsed != null)
            {
                return parsed;
            }
        }

        return new LinuxServerStatus(false, false, "systemd", string.Empty, 0);
    }

    public static LinuxServerStatus? ParseServerStatusJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            bool running = root.TryGetProperty("running", out var rEl) && rEl.ValueKind == JsonValueKind.True;
            bool portActive = root.TryGetProperty("port_active", out var pEl) && pEl.ValueKind == JsonValueKind.True;
            var svcMgr = root.TryGetProperty("service_manager", out var smEl) ? smEl.GetString() ?? "systemd" : "systemd";
            var lanIp = root.TryGetProperty("lan_ip", out var ipEl) ? ipEl.GetString() ?? string.Empty : string.Empty;
            int count = root.TryGetProperty("devices", out var dEl) && dEl.ValueKind == JsonValueKind.Array ? dEl.GetArrayLength() : 0;
            return new LinuxServerStatus(running, portActive, svcMgr, lanIp, count);
        }
        catch
        {
            return null;
        }
    }

    internal static bool IsLocalTunnel(string host, int port) =>
        port != InputValidator.DefaultUsbipPort &&
        (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
         (System.Net.IPAddress.TryParse(host, out var ip) && System.Net.IPAddress.IsLoopback(ip)));

    public async Task<List<UsbDevice>> QueryRemoteDevicesAsync(string host, CancellationToken ct = default)
    {
        var rawTarget = host?.Trim() ?? string.Empty;
        if (!InputValidator.TryParseHostAndPort(rawTarget, out _, out _))
        {
            return new List<UsbDevice>();
        }

        var (connectHost, connectPort, displayHost, usingTls, _) = ResolveEndpoint(rawTarget);

        // Never probe plaintext TCP 3241 on loopback bridges (TLS-only or mutual-TLS paired servers),
        // nor on local tunnels (127.0.0.1:port): there it would answer this machine, not the remote server.
        if (!usingTls && !IsLocalTunnel(connectHost, connectPort))
        {
            try
            {
                using var tcp = new TcpClient();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(3000);
                await tcp.ConnectAsync(connectHost, ControlPort, cts.Token);
                using var stream = tcp.GetStream();
                var req = Encoding.UTF8.GetBytes("LIST\n");
                await stream.WriteAsync(req, cts.Token);
                await stream.FlushAsync(cts.Token);

                using var reader = new StreamReader(stream, Encoding.UTF8);
                var payload = await reader.ReadToEndAsync(cts.Token);
                var parsed = ParseControlApiListJson(payload, displayHost, _usbIds);
                if (parsed.Count > 0)
                {
                    return parsed;
                }
            }
            catch
            {
                // Fall back to standard usbip list -r
            }
        }

        string[] listArgs = connectPort != InputValidator.DefaultUsbipPort
            ? ["--tcp-port", connectPort.ToString(), "list", "-r", connectHost]
            : ["list", "-r", connectHost];
        var res = await _runner.RunAsync("usbip", listArgs, 8000, ct);
        if (res.ExitCode == 0 && !string.IsNullOrWhiteSpace(res.StdOut))
        {
            return ParseUsbipListOutput(res.StdOut, displayHost, _usbIds);
        }

        return new List<UsbDevice>();
    }

    public static List<UsbDevice> ParseControlApiListJson(string json, string host, IUsbIdsService? usbIds = null)
    {
        var list = new List<UsbDevice>();
        if (string.IsNullOrWhiteSpace(json))
        {
            return list;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("devices", out var devsEl) || devsEl.ValueKind != JsonValueKind.Array)
            {
                return list;
            }

            foreach (var item in devsEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var busId = GetStringProp(item, "busid", "busId");
                if (!InputValidator.IsValidBusId(busId))
                {
                    continue;
                }

                var vid = GetStringProp(item, "vid", "vendorId").ToLowerInvariant();
                var pid = GetStringProp(item, "pid", "productId").ToLowerInvariant();
                var mfg = GetStringProp(item, "manufacturer", "descriptor_manufacturer");
                var prod = GetStringProp(item, "product", "descriptor_product");
                var serial = GetStringProp(item, "serial");
                var revision = GetStringProp(item, "revision", "bcdDevice");
                var rawDesc = GetStringProp(item, "description");

                string desc = !string.IsNullOrWhiteSpace(rawDesc)
                    ? rawDesc
                    : (usbIds != null && vid.Length == 4 && pid.Length == 4
                        ? usbIds.ResolveDeviceName(vid, pid, mfg, prod)
                        : (!string.IsNullOrWhiteSpace(prod) ? prod : $"USB Device ({vid}:{pid})"));

                list.Add(new UsbDevice
                {
                    BusId = busId,
                    HardwareId = vid.Length == 4 && pid.Length == 4 ? $"{vid}:{pid}" : string.Empty,
                    Description = desc,
                    RemoteIp = host,
                    ServerIP = host,
                    Serial = serial,
                    Revision = revision,
                    DescriptorManufacturer = mfg,
                    DescriptorProduct = prod
                });
            }
        }
        catch
        {
            // Ignore malformed JSON
        }

        return list;
    }

    private static string GetStringProp(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String)
            {
                return el.GetString()?.Trim() ?? string.Empty;
            }
        }
        return string.Empty;
    }

    public static List<UsbDevice> ParseUsbipListOutput(string output, string host, IUsbIdsService? usbIds = null)
    {
        var list = new List<UsbDevice>();
        if (string.IsNullOrWhiteSpace(output))
        {
            return list;
        }

        foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var m = UsbipListBusRegex.Match(line);
            if (!m.Success)
            {
                continue;
            }

            var busId = m.Groups[1].Value.Trim();
            var rawDesc = m.Groups[2].Value.Trim();
            var hwId = m.Groups[3].Value.Trim().ToLowerInvariant();
            var parts = hwId.Split(':');
            var desc = usbIds != null && parts.Length == 2
                ? usbIds.ResolveDeviceName(parts[0], parts[1], null, rawDesc)
                : rawDesc;

            list.Add(new UsbDevice
            {
                BusId = busId,
                HardwareId = hwId,
                Description = desc,
                RemoteIp = host,
                ServerIP = host
            });
        }

        return list;
    }

    public async Task<List<ConnectedDevice>> GetAttachedPortsAsync(CancellationToken ct = default)
    {
        var res = await _runner.RunAsync("usbip", ["port"], 8000, ct);
        if (res.ExitCode == 0 && !string.IsNullOrWhiteSpace(res.StdOut))
        {
            return ParseAttachedPortsOutput(res.StdOut);
        }

        return new List<ConnectedDevice>();
    }

    public static List<ConnectedDevice> ParseAttachedPortsOutput(string output)
    {
        var list = new List<ConnectedDevice>();
        if (string.IsNullOrWhiteSpace(output))
        {
            return list;
        }

        ConnectedDevice? current = null;
        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = rawLine.Trim();
            var headerMatch = UsbipPortHeaderRegex.Match(trimmed);
            if (headerMatch.Success && int.TryParse(headerMatch.Groups[1].Value, out int portNum))
            {
                current = new ConnectedDevice { Port = portNum };
                list.Add(current);
                continue;
            }

            if (current == null)
            {
                continue;
            }

            var uriMatch = UsbipPortUriRegex.Match(trimmed);
            if (uriMatch.Success)
            {
                var uriHost = uriMatch.Groups[1].Value;
                int uriPort = uriMatch.Groups[2].Success && int.TryParse(uriMatch.Groups[2].Value, out var up) ? up : InputValidator.DefaultUsbipPort;
                current.ServerIP = InputValidator.FormatHostPort(uriHost, uriPort);
                current.BusId = uriMatch.Groups[3].Value;
                continue;
            }

            var vpMatch = UsbipPortVidPidRegex.Match(trimmed);
            if (vpMatch.Success && string.IsNullOrEmpty(current.VendorId))
            {
                current.VendorId = vpMatch.Groups[1].Value.ToLowerInvariant();
                current.ProductId = vpMatch.Groups[2].Value.ToLowerInvariant();
                current.Description = trimmed;
            }
        }

        return list;
    }

    public async Task<OperationResult> AttachAsync(string host, string busId, CancellationToken ct = default)
    {
        var cleanHost = host?.Trim() ?? string.Empty;
        var cleanBus = busId?.Trim() ?? string.Empty;
        if (!InputValidator.IsValidHostOrHostPort(cleanHost))
        {
            return OperationResult.Fail("Invalid server host.");
        }
        if (!InputValidator.IsValidBusId(cleanBus))
        {
            return OperationResult.Fail("Invalid BusID.");
        }

        var (connectHost, connectPort, _, usingTls, _) = ResolveEndpoint(cleanHost);
        var targetArg = usingTls ? InputValidator.FormatHostPort(connectHost, connectPort) : cleanHost;
        return await RunElevatedCtlAsync(["connect", targetArg, cleanBus], ct);
    }

    public async Task<OperationResult> DetachAsync(string portOrAll, CancellationToken ct = default)
    {
        var cleanTarget = portOrAll?.Trim() ?? string.Empty;
        if (!string.Equals(cleanTarget, "all", StringComparison.OrdinalIgnoreCase) &&
            !InputValidator.IsValidPort(cleanTarget))
        {
            return OperationResult.Fail("Invalid port number.");
        }

        return await RunElevatedCtlAsync(["disconnect", cleanTarget.ToLowerInvariant()], ct);
    }

    public async Task<OperationResult> ShareDeviceAsync(string busId, CancellationToken ct = default)
    {
        var cleanBus = busId?.Trim() ?? string.Empty;
        if (!InputValidator.IsValidBusId(cleanBus))
        {
            return OperationResult.Fail("Invalid BusID.");
        }

        return await RunElevatedCtlAsync(["share", cleanBus], ct);
    }

    public async Task<OperationResult> UnshareDeviceAsync(string busId, CancellationToken ct = default)
    {
        var cleanBus = busId?.Trim() ?? string.Empty;
        if (!InputValidator.IsValidBusId(cleanBus))
        {
            return OperationResult.Fail("Invalid BusID.");
        }

        return await RunElevatedCtlAsync(["unshare", cleanBus], ct);
    }

    public async Task<OperationResult> ControlServiceAsync(string action, CancellationToken ct = default)
    {
        var cleanAction = action?.Trim().ToLowerInvariant() ?? string.Empty;
        if (cleanAction is not ("start" or "stop" or "restart"))
        {
            return OperationResult.Fail("Invalid service action.");
        }

        return await RunElevatedCtlAsync([cleanAction], ct);
    }

    public async Task<LinuxPairingInfo?> GeneratePairingAsync(CancellationToken ct = default)
    {
        var spec = LinuxPrivilegeRunner.BuildCommandSpec(_ctlPath, ["pair", "--json"], requiresElevation: false, isRoot: _isRootProvider());
        var res = await _runner.RunAsync(spec.FileName, spec.Arguments, 15000, ct);
        if (res.ExitCode != 0 || string.IsNullOrWhiteSpace(res.StdOut))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(res.StdOut);
            var root = doc.RootElement;
            return new LinuxPairingInfo(
                GetStringProp(root, "code"),
                root.TryGetProperty("expires_in", out var ttl) && ttl.TryGetInt32(out var s) ? s : 300,
                GetStringProp(root, "host"),
                root.TryGetProperty("tls_port", out var tp) && tp.TryGetInt32(out var p) ? p : 3243,
                GetStringProp(root, "tls_fingerprint"),
                GetStringProp(root, "ua2_token"));
        }
        catch
        {
            return null;
        }
    }

    public async Task<DiagnosticsExportResult> ExportDiagnosticsAsync(string? outputPath = null, CancellationToken ct = default)
    {
        var args = new List<string> { "export-logs", "--json" };
        if (!string.IsNullOrWhiteSpace(outputPath))
        {
            args.Add("--output");
            args.Add(outputPath.Trim());
        }

        var spec = LinuxPrivilegeRunner.BuildCommandSpec(_ctlPath, args, requiresElevation: true, isRoot: _isRootProvider());
        var res = await _runner.RunAsync(spec.FileName, spec.Arguments, 30000, ct);
        if (res.ExitCode != 0)
        {
            var err = string.IsNullOrWhiteSpace(res.StdErr) ? res.StdOut : res.StdErr;
            return new DiagnosticsExportResult(false, null, 0, string.IsNullOrWhiteSpace(err) ? "Diagnostics export failed." : err.Trim());
        }

        try
        {
            using var doc = JsonDocument.Parse(res.StdOut);
            var root = doc.RootElement;
            var zipPath = GetStringProp(root, "zip_path");
            int count = root.TryGetProperty("entries", out var arr) && arr.ValueKind == JsonValueKind.Array ? arr.GetArrayLength() : 0;
            return new DiagnosticsExportResult(true, zipPath, count, null);
        }
        catch
        {
            return new DiagnosticsExportResult(true, null, 0, null);
        }
    }

    private async Task<OperationResult> RunElevatedCtlAsync(IReadOnlyList<string> args, CancellationToken ct)
    {
        var spec = LinuxPrivilegeRunner.BuildCommandSpec(_ctlPath, args, requiresElevation: true, isRoot: _isRootProvider());
        var res = await _runner.RunAsync(spec.FileName, spec.Arguments, 25000, ct);
        if (res.ExitCode == 0)
        {
            return OperationResult.Ok(res.StdOut.Trim());
        }

        var msg = string.IsNullOrWhiteSpace(res.StdErr) ? res.StdOut : res.StdErr;
        return OperationResult.Fail(string.IsNullOrWhiteSpace(msg) ? $"Command exited with code {res.ExitCode}." : msg.Trim());
    }
}
