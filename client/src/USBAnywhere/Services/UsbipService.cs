using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using USBAnywhere.Models;
using USBAnywhere.Services.Interfaces;
using USBAnywhere.Utils;

namespace USBAnywhere.Services
{
    /// <summary>
    /// Service for USBIP operations with input validation, binary integrity checks and robust output parsing.
    /// </summary>
    public class UsbipService : IUsbipService
    {
        private readonly ILogger<UsbipService> _logger;
        private readonly IEnvironmentService _envService;
        private readonly IDriverService _driverService;
        private readonly IUsbIdsService? _usbIds;
        private readonly IConfigService? _configService;
        private readonly ConcurrentDictionary<int, (string ServerIP, string BusId)> _portBindings = new();
        private readonly ConcurrentDictionary<string, string> _knownDeviceHardwareIds = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, TlsTunnelBridge> _tlsBridges = new(StringComparer.OrdinalIgnoreCase);
        public bool AllowNativeVhci { get; set; } = true;
        internal bool EnablePostAttachQuirks { get; set; } = true;

        // Integrity check: SHA-256 of the bundled usbip-win client binaries, Portable/usbipw.exe == usbip.exe)
        // Any binary not listed here is NOT executed (fail-closed). Update when shipping a new usbip build.
        internal static readonly HashSet<string> ValidHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "817DA219FA153B4B37C3BC1AA8FCC63F33E046188C57CC3DD2C60A6EF0883C56", // usbipw.exe / usbip.exe (x64 bundled)
            "90663093D9E13795E567536328EC960D2AB5275F6342C5D3342CDF13E397E579"  // usbipw.exe / usbip.exe (ARM64 bundled)
        };

        // Whitelist for companion native DLLs loaded in the usbip directory (anti-DLL planting)
        internal static readonly HashSet<string> ValidDllHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "F123EF5D288B817A890CBE39A3C2D212B3D8B1765C691C8703CCB76C7337986C", // libusbip.dll (x64)
            "593AE7551B53FF34E8EB6FA25CF8E00523606A9F9F8129F83C8EB94195A44F0B", // libusbip.dll (ARM64)
            "4BFC862E5891D9B4C12A8EBD43D3BA871EBF94B65F7A00C22527C905949E0FFF", // resources.dll (x64)
            "B9FF5A60212F7BDED02A16510EEE031C59C312A4A396AC2956478E6A32165928"  // resources.dll (ARM64)
        };

        private static readonly string[] RequiredNativeDlls = { "libusbip.dll", "resources.dll" };
        private static readonly string[] HijackCandidateDlls = { "version.dll", "winmm.dll", "dbghelp.dll", "cryptbase.dll", "dwmapi.dll" };

        // High-speed metadata cache so 2-second 'usbip port' polling does not re-read 2.5 MB from disk
        // unless file length, write timestamp, or directory contents change.
        private readonly object _integrityCacheLock = new();
        private string? _cachedIntegritySignature;
        private bool _cachedIntegrityResult;

        /// <summary>
        /// Resolves the optimal usbip2_ude receive mode. Interactive Interrupt IN and Isochronous
        /// peripherals (controllers, mice, keyboards, HID dongles, audio headsets) require 'low-latency'
        /// to avoid Linux/UDE EOVERFLOW (-75) stalls.
        /// </summary>
        public static string ResolveEffectiveReceiveMode(string? requestedMode, string? description = null, string? hardwareId = null)
        {
            if (!string.IsNullOrWhiteSpace(requestedMode))
            {
                var norm = requestedMode.Trim().ToLowerInvariant();
                if (norm == "low-latency") return "low-latency";
                if (norm == "zero-copy" && !IsInteractiveOrIsochronousDevice(description, hardwareId))
                {
                    return "zero-copy";
                }
            }

            if (IsInteractiveOrIsochronousDevice(description, hardwareId))
            {
                return "low-latency";
            }

            return "low-latency";
        }

        public static bool IsInteractiveOrIsochronousDevice(string? description, string? hardwareId)
            => UsbQuirkDatabase.Resolve(hardwareId, description).ForceLowLatency;

        public UsbipService(
            ILogger<UsbipService> logger,
            IEnvironmentService envService,
            IDriverService driverService,
            IUsbIdsService? usbIds = null,
            IConfigService? configService = null)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _envService = envService ?? throw new ArgumentNullException(nameof(envService));
            _driverService = driverService ?? throw new ArgumentNullException(nameof(driverService));
            _usbIds = usbIds;
            _configService = configService;
        }

        internal static List<string> BuildAttachCliArgs(
            string targetHost,
            string targetPort,
            string busId,
            bool attachOnce,
            string? serial,
            string effectiveMode)
        {
            var args = new List<string>();
            if (!string.IsNullOrWhiteSpace(targetPort) &&
                !string.Equals(targetPort.Trim(), "3240", StringComparison.Ordinal))
            {
                args.Add("--tcp-port");
                args.Add(targetPort.Trim());
            }

            args.Add("attach");
            args.Add("-r");
            args.Add(targetHost);
            args.Add("-b");
            args.Add(busId);
            if (attachOnce) args.Add("--once");
            if (!string.IsNullOrWhiteSpace(serial))
            {
                args.Add("--serial");
                args.Add(serial.Trim());
            }
            if (effectiveMode == "zero-copy" || effectiveMode == "low-latency")
            {
                args.Add($"--receive-mode={effectiveMode}");
            }
            return args;
        }

        internal static List<string> BuildListCliArgs(string host, int port = InputValidator.DefaultUsbipPort)
        {
            var args = new List<string>();
            if (port != InputValidator.DefaultUsbipPort && InputValidator.IsValidTcpPort(port))
            {
                args.Add("--tcp-port");
                args.Add(port.ToString());
            }
            args.Add("list");
            args.Add("-r");
            args.Add(host);
            return args;
        }

        internal (string Host, string Port, bool UsingTls) ResolveAttachEndpoint(string ip, AppConfig? cfg = null)
        {
            var bareHost = ip;
            int explicitPort = InputValidator.DefaultUsbipPort;
            if (InputValidator.TryParseHostAndPort(ip, out var parsedHost, out var parsedPort))
            {
                bareHost = parsedHost;
                explicitPort = parsedPort;
            }

            var effectiveCfg = cfg ?? _configService?.Load();
            var paired = effectiveCfg?.PairedServers?.FirstOrDefault(s =>
                string.Equals(s.Host, bareHost, StringComparison.OrdinalIgnoreCase));
            if (paired != null && paired.UseTls && !string.IsNullOrWhiteSpace(paired.TlsFingerprint))
            {
                var bridge = _tlsBridges.GetOrAdd(bareHost, _ =>
                {
                    var b = new TlsTunnelBridge(bareHost, paired.TlsPort > 0 ? paired.TlsPort : 3243, paired.TlsFingerprint);
                    b.Start();
                    return b;
                });
                return ("127.0.0.1", bridge.LocalPort.ToString(), true);
            }

            int effectivePort = explicitPort != InputValidator.DefaultUsbipPort
                ? explicitPort
                : (paired != null && InputValidator.IsValidTcpPort(paired.UsbipPort) ? paired.UsbipPort : InputValidator.DefaultUsbipPort);
            return (bareHost, effectivePort.ToString(), false);
        }

        public async Task<List<UsbDevice>> ListRemoteDevicesAsync(string ip, CancellationToken ct = default)
        {
            _logger.LogInformation("Escaneando dispositivos remotos en {IP}...", InputValidator.ForLog(ip));
            var devices = new List<UsbDevice>();

            if (!InputValidator.TryParseHostAndPort(ip, out var bareHost, out var explicitPort))
            {
                _logger.LogWarning("SEGURIDAD: IP/host inválido rechazado: {IP}", InputValidator.ForLog(ip));
                return devices;
            }

            var effectiveCfg = _configService?.Load();
            var paired = effectiveCfg?.PairedServers?.FirstOrDefault(s =>
                string.Equals(s.Host, bareHost, StringComparison.OrdinalIgnoreCase));
            int effectivePort = explicitPort != InputValidator.DefaultUsbipPort
                ? explicitPort
                : (paired != null && InputValidator.IsValidTcpPort(paired.UsbipPort) ? paired.UsbipPort : InputValidator.DefaultUsbipPort);
            string displayServer = InputValidator.FormatHostPort(bareHost, effectivePort);

            try
            {
                var result = await RunCommandAsync(BuildListCliArgs(bareHost, effectivePort), 15000, ct);
                if (!string.IsNullOrEmpty(result.Output))
                {
                    // Pattern 1: Modern usbip / usbipw format:
                    //   3-1    : Realtek Semiconductor Corp. : unknown product (0bda:5100)
                    var regexModern = new Regex(@"^\s+([\d\-\.]+)\s*:\s*(.+?)\s*\(([0-9a-fA-F]{4}:[0-9a-fA-F]{4})\)\s*$", RegexOptions.Multiline);
                    var matchesModern = regexModern.Matches(result.Output);

                    if (matchesModern.Count > 0)
                    {
                        foreach (Match match in matchesModern)
                        {
                            devices.Add(new UsbDevice
                            {
                                BusId = match.Groups[1].Value.Trim(),
                                Description = match.Groups[2].Value.Trim(),
                                HardwareId = match.Groups[3].Value.Trim(),
                                RemoteIp = ip,
                                ServerIP = ip,
                                IsConnected = false
                            });
                        }
                    }
                    else
                    {
                        // Pattern 2: Legacy usbip format:
                        //   3-1    : 0bda:5100 Realtek Semiconductor Corp.
                        var regexLegacy = new Regex(@"^\s+([\d\-\.]+)\s*:\s*([0-9a-fA-F]{4}:[0-9a-fA-F]{4})\s+(.+)$", RegexOptions.Multiline);
                        var matchesLegacy = regexLegacy.Matches(result.Output);

                        foreach (Match match in matchesLegacy)
                        {
                            devices.Add(new UsbDevice
                            {
                                BusId = match.Groups[1].Value.Trim(),
                                HardwareId = match.Groups[2].Value.Trim(),
                                Description = match.Groups[3].Value.Trim(),
                                RemoteIp = ip,
                                ServerIP = ip,
                                IsConnected = false
                            });
                        }
                    }

                    // Pattern 3: Fallback line-by-line if still empty
                    if (devices.Count == 0)
                    {
                        var lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                        foreach (var rawLine in lines)
                        {
                            var line = rawLine.Trim();
                            if (line.StartsWith("=") || line.StartsWith("/") || line.StartsWith("Exportable", StringComparison.OrdinalIgnoreCase))
                                continue;

                            var headerMatch = Regex.Match(line, @"^([\d\-\.]+)\s*:\s*(.+)$");
                            if (headerMatch.Success)
                            {
                                var busId = headerMatch.Groups[1].Value.Trim();
                                var rest = headerMatch.Groups[2].Value.Trim();

                                if (Regex.IsMatch(busId, @"^\d+$") && rest.Contains("Interface", StringComparison.OrdinalIgnoreCase))
                                    continue;

                                var vidPidMatch = Regex.Match(rest, @"\b([0-9a-fA-F]{4}:[0-9a-fA-F]{4})\b");
                                string hardwareId = vidPidMatch.Success ? vidPidMatch.Groups[1].Value : string.Empty;

                                string desc = rest;
                                if (vidPidMatch.Success)
                                {
                                    desc = Regex.Replace(desc, @"\s*\(" + Regex.Escape(hardwareId) + @"\)", "").Trim();
                                    desc = Regex.Replace(desc, @"\b" + Regex.Escape(hardwareId) + @"\b", "").Trim();
                                }
                                if (string.IsNullOrWhiteSpace(desc)) desc = "USB Device";

                                devices.Add(new UsbDevice
                                {
                                    BusId = busId,
                                    HardwareId = hardwareId,
                                    Description = desc,
                                    RemoteIp = ip,
                                    ServerIP = ip,
                                    IsConnected = false
                                });
                            }
                        }
                    }
                } // end if (!string.IsNullOrEmpty(result.Output))

                // Dynamic Control API (TCP 3241) discovery for unbound/local physical devices
                await TryQueryDynamicInventoryAsync(bareHost, devices, ct);

                foreach (var dev in devices)
                {
                    dev.RemoteIp = displayServer;
                    dev.ServerIP = displayServer;
                    if (!string.IsNullOrWhiteSpace(dev.BusId) && !string.IsNullOrWhiteSpace(dev.HardwareId))
                    {
                        _knownDeviceHardwareIds[BuildDeviceKey(displayServer, dev.BusId)] = dev.HardwareId.Trim();
                    }
                }

                _logger.LogInformation("Encontrados {Count} dispositivos en {IP}", devices.Count, InputValidator.ForLog(ip));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error crítico al listar dispositivos remotos en {IP}", InputValidator.ForLog(ip));
            }

            return devices;
        }

        public async Task<bool> AttachDeviceAsync(string ip, string busId, string? receiveMode = null, CancellationToken ct = default, string? serial = null, bool attachOnce = true)
        {
            var result = await AttachDeviceWithResultAsync(ip, busId, receiveMode, ct, serial: serial, attachOnce: attachOnce);
            return result.Success;
        }

        private async Task<OperationResult> AttachDeviceWithResultAsync(string ip, string busId, string? receiveMode, CancellationToken ct, string? description = null, string? hardwareId = null, string? serial = null, bool attachOnce = true)
        {
            if (string.IsNullOrWhiteSpace(ip) || string.IsNullOrWhiteSpace(busId))
            {
                return OperationResult.Fail("Server IP and USB bus ID are required.");
            }

            if (!VhciNativeClient.IsValidUsbSerial(serial))
            {
                return OperationResult.Fail("Custom USB serial must be 1-15 ASCII alphanumeric characters.");
            }

            if (!InputValidator.TryParseHostAndPort(ip, out var bareHost, out var explicitPort) || !InputValidator.IsValidBusId(busId))
            {
                _logger.LogWarning("SEGURIDAD: Parámetros inválidos rechazados (ip='{IP}', busId='{BusId}')", ip, busId);
                return OperationResult.Fail("Invalid server IP or USB bus ID.");
            }

            _logger.LogInformation("Intentando conectar dispositivo {BusId} desde {IP} (modo: {Mode})...", busId, ip, receiveMode ?? "default");

            try
            {
                if (!await _driverService.IsDriverInstalledAsync())
                {
                    _logger.LogWarning("Driver usbip-win no detectado. La conexión podría fallar.");
                }

                // Dynamic on-demand binding (USBAnywhere Dynamic Daemon on port 3241)
                var bindStatus = await TryDynamicBindAsync(bareHost, busId, ct);
                if (!bindStatus.Allowed)
                {
                    var error = bindStatus.ErrorMessage ?? $"Device {busId} blocked by server export policy";
                    _logger.LogWarning("Conexión denegada por política del servidor {IP}: {Reason}", ip, error);
                    return OperationResult.Fail(error);
                }

                if (bindStatus.BoundOnDemand)
                {
                    // Allow usbipd a brief window to register the newly bound device
                    await Task.Delay(150, ct);
                }

                var (targetHost, targetPort, usingTls) = ResolveAttachEndpoint(ip);
                if (usingTls)
                {
                    _logger.LogInformation("Usando puente TLS 1.3 para {IP} vía 127.0.0.1:{Port}", ip, targetPort);
                }

                if (!string.IsNullOrEmpty(description) && description.Contains("[Storage/UAS]", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("Dispositivo {BusId} usa protocolo UAS (USB 3.0 Mass Storage). Recomendado modo Zero-Copy o puerto USB 2.0 si Windows no monta la unidad.", busId);
                }
                var effectiveMode = ResolveEffectiveReceiveMode(receiveMode, description, hardwareId);
                var cmdArgs = BuildAttachCliArgs(targetHost, targetPort, busId, attachOnce, serial, effectiveMode);

                bool wskEvents = effectiveMode != "zero-copy";
                if (AllowNativeVhci && GetUsbipExecutable() != null)
                {
                    var nativeRes = VhciNativeClient.TryAttachDevice(targetHost, busId, wskEvents, once: attachOnce, serial: serial, servicePort: targetPort);
                    if (nativeRes.InterfaceAvailable && !nativeRes.ShouldFallbackToCli)
                    {
                        int[] retryDelaysMs = { 250, 450, 700 };
                        for (int rIdx = 0;
                             rIdx < retryDelaysMs.Length &&
                             nativeRes.InterfaceAvailable &&
                             !nativeRes.ShouldFallbackToCli &&
                             nativeRes.Port <= 0 &&
                             (bindStatus.BoundOnDemand || VhciNativeClient.IsTransientNotReadyError(nativeRes.Win32Error));
                             rIdx++)
                        {
                            if (!bindStatus.BoundOnDemand || rIdx == 1)
                            {
                                bindStatus = await TryDynamicBindAsync(bareHost, busId, ct);
                                if (!bindStatus.Allowed)
                                {
                                    var error = bindStatus.ErrorMessage ?? $"Device {busId} blocked by server export policy";
                                    _logger.LogWarning("Conexión denegada por política del servidor {IP}: {Reason}", ip, error);
                                    return OperationResult.Fail(error);
                                }
                            }

                            await Task.Delay(retryDelaysMs[rIdx], ct);
                            nativeRes = VhciNativeClient.TryAttachDevice(targetHost, busId, wskEvents, once: attachOnce, serial: serial, servicePort: targetPort);
                        }

                        if (nativeRes.InterfaceAvailable && !nativeRes.ShouldFallbackToCli)
                        {
                            if (nativeRes.Port > 0)
                            {
                                int displayPort = !usingTls && int.TryParse(targetPort, out var parsedTargetPort) ? parsedTargetPort : explicitPort;
                                _portBindings[nativeRes.Port] = (InputValidator.FormatHostPort(bareHost, displayPort), busId);
                                _logger.LogInformation(
                                    "Dispositivo {BusId} conectado por IOCTL nativo (puerto {Port}, modo: {Mode}).",
                                    busId, nativeRes.Port, effectiveMode);
                                TriggerPostAttachQuirksBestEffort(ip, busId, nativeRes.Port, hardwareId);
                                _ = ClaimDeviceBestEffortAsync(bareHost, busId, Environment.MachineName, CancellationToken.None);
                                return OperationResult.Ok();
                            }

                            var nativeError = nativeRes.ErrorMessage ?? $"VHCI attach failed with Win32 error {nativeRes.Win32Error}.";
                            _logger.LogError("Fallo IOCTL nativo al conectar {BusId}: {Error}", busId, nativeError);
                            return OperationResult.Fail(nativeError);
                        }
                    }
                }

                var result = await RunCommandAsync(cmdArgs, 10000, ct);

                // FIX: usbip attach returns exit code 0 on success (output may be empty)
                // Only fail if exit code != 0 OR output explicitly contains error keywords
                bool hasError = result.Output.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                                result.Output.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
                                result.Error.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                                result.Error.Contains("failed", StringComparison.OrdinalIgnoreCase);

                bool success = result.ExitCode == 0 && !hasError;

                if (!success && bindStatus.BoundOnDemand)
                {
                    await Task.Delay(350, ct);
                    result = await RunCommandAsync(cmdArgs, 10000, ct);
                    hasError = result.Output.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                               result.Output.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
                               result.Error.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                               result.Error.Contains("failed", StringComparison.OrdinalIgnoreCase);
                    success = result.ExitCode == 0 && !hasError;
                }

                if (success)
                {
                    _logger.LogInformation("Dispositivo {BusId} conectado exitosamente.", busId);
                    TriggerPostAttachQuirksBestEffort(ip, busId, -1, hardwareId);
                    _ = ClaimDeviceBestEffortAsync(bareHost, busId, Environment.MachineName, CancellationToken.None);
                    return OperationResult.Ok();
                }
                else
                {
                    var details = !string.IsNullOrWhiteSpace(result.Error)
                        ? result.Error.Trim()
                        : result.Output.Trim();
                    if (details.Length > 512) details = details[..512];
                    var error = string.IsNullOrWhiteSpace(details)
                        ? $"usbip attach failed with exit code {result.ExitCode}."
                        : $"usbip attach failed with exit code {result.ExitCode}: {details}";
                    _logger.LogError("Fallo al conectar {BusId}. ExitCode: {ExitCode}, Output: {Output}, Error: {Error}",
                        busId, result.ExitCode, result.Output, result.Error);
                    return OperationResult.Fail(error);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Excepción al conectar dispositivo {BusId}", busId);
                return OperationResult.Fail(ex.Message);
            }
        }

        private static string BuildDeviceKey(string ip, string busId) =>
            $"{ip.Trim().ToLowerInvariant()}|{busId.Trim()}";

        internal string? GetCachedHardwareId(string ip, string busId) =>
            _knownDeviceHardwareIds.TryGetValue(BuildDeviceKey(ip, busId), out var hwId) ? hwId : null;

        private void TriggerPostAttachQuirksBestEffort(string ip, string busId, int attachedPort, string? explicitHardwareId)
        {
            if (!EnablePostAttachQuirks || !OperatingSystem.IsWindows())
            {
                return;
            }

            string? knownHwId = !string.IsNullOrWhiteSpace(explicitHardwareId)
                ? explicitHardwareId
                : GetCachedHardwareId(ip, busId);

            if (!string.IsNullOrWhiteSpace(knownHwId))
            {
                var quirk = UsbQuirkDatabase.Resolve(knownHwId);
                if (!string.Equals(quirk.PostAttachHook, "logitech-unifying-hid", StringComparison.Ordinal))
                {
                    return;
                }
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(knownHwId) && AllowNativeVhci)
                    {
                        var imported = VhciNativeClient.TryGetImportedDevices(_usbIds);
                        var match = imported?.FirstOrDefault(d =>
                            attachedPort > 0
                                ? d.Port == attachedPort
                                : string.Equals(d.ServerIP, ip, StringComparison.OrdinalIgnoreCase) &&
                                  string.Equals(d.BusId, busId, StringComparison.OrdinalIgnoreCase));

                        if (match != null &&
                            !string.IsNullOrWhiteSpace(match.VendorId) &&
                            !string.IsNullOrWhiteSpace(match.ProductId) &&
                            !LogitechUnifyingQuirk.IsSupportedReceiver(match.VendorId, match.ProductId))
                        {
                            return;
                        }
                    }

                    await LogitechUnifyingQuirk.TrySwitchVirtualReceiversToStandardHidModeAsync(
                        _logger,
                        CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Post-attach quirk execution skipped for {BusId}", busId);
                }
            });
        }

        public async Task<bool> DetachDeviceAsync(string port, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(port)) return false;

            if (!InputValidator.IsValidPort(port))
            {
                _logger.LogWarning("SEGURIDAD: Puerto inválido rechazado: '{Port}'", port);
                return false;
            }

            _logger.LogInformation("Desconectando dispositivo en puerto {Port}...", port);

            try
            {
                (string ServerIP, string BusId)? targetBinding = null;
                if (int.TryParse(port.Trim(), out var portNum))
                {
                    if (!_portBindings.TryGetValue(portNum, out var cached))
                    {
                        var current = await GetConnectedDevicesAsync();
                        var matched = current.FirstOrDefault(d => d.Port == portNum);
                        if (matched != null && !string.IsNullOrWhiteSpace(matched.ServerIP) && !string.IsNullOrWhiteSpace(matched.BusId))
                            targetBinding = (matched.ServerIP, matched.BusId);
                    }
                    else
                    {
                        targetBinding = cached;
                    }
                }

                bool handledNatively = false;
                bool success = false;
                int exitCode = 0;
                string errorText = string.Empty;

                if (AllowNativeVhci && int.TryParse(port.Trim(), out var nativePort) && nativePort > 0 && GetUsbipExecutable() != null)
                {
                    var nativeDetach = VhciNativeClient.TryDetachPort(nativePort);
                    if (nativeDetach.InterfaceAvailable)
                    {
                        handledNatively = true;
                        success = nativeDetach.Success;
                        exitCode = nativeDetach.Win32Error;
                        if (!success)
                            errorText = $"Win32 IOCTL error {nativeDetach.Win32Error}";
                    }
                }

                if (!handledNatively)
                {
                    var result = await RunCommandAsync(new[] { "detach", "-p", port }, 5000, ct);

                    // FIX: usbip detach produces empty output on success — use exit code
                    bool hasError = result.Output.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                                    result.Error.Contains("error", StringComparison.OrdinalIgnoreCase);

                    success = result.ExitCode == 0 && !hasError;
                    exitCode = result.ExitCode;
                    errorText = result.Error;
                }

                if (success)
                {
                    _logger.LogInformation("Puerto {Port} liberado.", port);
                    if (int.TryParse(port.Trim(), out var detachedPort))
                        _portBindings.TryRemove(detachedPort, out _);

                    if (targetBinding.HasValue)
                    {
                        await ReleaseDeviceBestEffortAsync(targetBinding.Value.ServerIP, targetBinding.Value.BusId, ct);
                        await TryDynamicUnbindAsync(targetBinding.Value.ServerIP, targetBinding.Value.BusId, ct);
                    }
                }
                else
                {
                    _logger.LogError("Fallo al desconectar puerto {Port}. ExitCode: {ExitCode}, Error: {Error}",
                        port, exitCode, errorText);
                }

                return success;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al desconectar puerto {Port}", port);
                return false;
            }
        }

        /// <summary>
        /// Result of a command execution including exit code
        /// </summary>
        private record CommandResult(string Output, string Error, int ExitCode);

        private async Task<CommandResult> RunCommandAsync(IReadOnlyList<string> args, int timeoutMs, CancellationToken ct)
        {
            var exePath = GetUsbipExecutable();
            if (exePath == null)
            {
                _logger.LogError("Binario USBIP no encontrado en {Path}", _envService.BinPath);
                return new CommandResult(string.Empty, "Binary not found", -1);
            }

            // Security Gate
            if (!ValidateBinaryHash(exePath))
            {
                _logger.LogCritical("SEGURIDAD: El binario {Path} no es de confianza. Operación abortada.", exePath);
                return new CommandResult(string.Empty, "Untrusted binary", -2);
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = exePath,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? _envService.BinPath,
                StandardOutputEncoding = Encoding.UTF8
            };
            // ArgumentList: each token is quoted by the runtime → no argument injection
            foreach (var a in args) startInfo.ArgumentList.Add(a);

            using (var process = new Process { StartInfo = startInfo })
            {
                var outputBuilder = new StringBuilder();
                var errorBuilder = new StringBuilder();

                process.OutputDataReceived += (s, e) => { if (e.Data != null) lock (outputBuilder) outputBuilder.AppendLine(e.Data); };
                process.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (errorBuilder) errorBuilder.AppendLine(e.Data); };

                _logger.LogDebug("Exec: {Exe} {Args}", exePath, string.Join(' ', args));

                if (!process.Start()) return new CommandResult(string.Empty, "Failed to start process", -3);

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                int exitCode = -1;
                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    var waitTask = Task.Run(() => process.WaitForExit(), cts.Token);
                    if (await Task.WhenAny(waitTask, Task.Delay(timeoutMs, cts.Token)) == waitTask)
                    {
                        exitCode = process.ExitCode;
                    }
                    else
                    {
                        _logger.LogWarning("Comando USBIP excedió el timeout de {Timeout}ms.", timeoutMs);
                        try
                        {
                            process.Kill(entireProcessTree: true);
                            process.WaitForExit(2000);
                        }
                        catch (Exception kex)
                        {
                            _logger.LogDebug(kex, "No se pudo terminar el árbol de procesos usbip tras timeout");
                        }
                        exitCode = -4;
                    }
                }

                string errorResult; lock (errorBuilder) errorResult = errorBuilder.ToString();
                if (!string.IsNullOrEmpty(errorResult))
                {
                    _logger.LogWarning("USBIP Stderr: {Error}", errorResult);
                }

                string outputResult; lock (outputBuilder) outputResult = outputBuilder.ToString(); return new CommandResult(outputResult, errorResult, exitCode);
            }
        }

        private string? GetUsbipExecutable()
        {
            var candidates = new[] { "usbipw.exe", "usbip-win.exe", "usbip.exe" };

            // Search in BinPath first
            foreach (var name in candidates)
            {
                var path = Path.Combine(_envService.BinPath, name);
                if (File.Exists(path)) return path;
            }

            // FIX: Also search in BaseDirectory (portable mode — binaries next to exe)
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            foreach (var name in candidates)
            {
                var path = Path.Combine(baseDir, name);
                if (File.Exists(path)) return path;
            }

            return null;
        }

        internal void InvalidateIntegrityCache()
        {
            lock (_integrityCacheLock)
            {
                _cachedIntegritySignature = null;
                _cachedIntegrityResult = false;
            }
        }

        private static string BuildDirectoryIntegritySignature(string exePath)
        {
            var sb = new StringBuilder(256);
            var exeInfo = new FileInfo(exePath);
            sb.Append(exePath).Append('|')
              .Append(exeInfo.Exists ? exeInfo.Length : -1).Append('|')
              .Append(exeInfo.Exists ? exeInfo.LastWriteTimeUtc.Ticks : -1);

            var binDir = Path.GetDirectoryName(exePath);
            if (!string.IsNullOrEmpty(binDir) && Directory.Exists(binDir))
            {
                foreach (var dllName in RequiredNativeDlls)
                {
                    var fi = new FileInfo(Path.Combine(binDir, dllName));
                    sb.Append('|').Append(dllName).Append(':')
                      .Append(fi.Exists ? fi.Length : -1).Append(':')
                      .Append(fi.Exists ? fi.LastWriteTimeUtc.Ticks : -1);
                }

                foreach (var hijackName in HijackCandidateDlls)
                {
                    var fi = new FileInfo(Path.Combine(binDir, hijackName));
                    if (fi.Exists)
                    {
                        sb.Append("|H:").Append(hijackName).Append(':')
                          .Append(fi.Length).Append(':')
                          .Append(fi.LastWriteTimeUtc.Ticks);
                    }
                }
            }

            return sb.ToString();
        }

        private bool ValidateBinaryHash(string path)
        {
            try
            {
                string currentSignature = BuildDirectoryIntegritySignature(path);
                lock (_integrityCacheLock)
                {
                    if (_cachedIntegritySignature == currentSignature)
                    {
                        return _cachedIntegrityResult;
                    }
                }

                using (var sha256 = SHA256.Create())
                {
                    // 1. Validate the executable itself
                    string exeHash;
                    using (var stream = File.OpenRead(path))
                    {
                        var hashBytes = sha256.ComputeHash(stream);
                        exeHash = BitConverter.ToString(hashBytes).Replace("-", "");
                    }

                    if (!ValidHashes.Contains(exeHash))
                    {
                        _logger.LogCritical("SEGURIDAD: Hash de ejecutable NO reconocido: {Hash} ({Path}). Ejecución bloqueada.", exeHash, path);
                        lock (_integrityCacheLock)
                        {
                            _cachedIntegritySignature = currentSignature;
                            _cachedIntegrityResult = false;
                        }
                        return false;
                    }

                    // 2. Validate companion native DLLs and block known DLL hijacking vectors in the executable directory
                    var binDir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(binDir) && Directory.Exists(binDir))
                    {
                        foreach (var dllName in RequiredNativeDlls)
                        {
                            var dll = Path.Combine(binDir, dllName);
                            if (File.Exists(dll))
                            {
                                using var dllStream = File.OpenRead(dll);
                                var dllBytes = sha256.ComputeHash(dllStream);
                                var dllHash = BitConverter.ToString(dllBytes).Replace("-", "");

                                if (!ValidDllHashes.Contains(dllHash))
                                {
                                    _logger.LogCritical("SEGURIDAD: DLL nativa no autorizada o manipulada detectada: {Dll} (Hash: {Hash}). Operación abortada.", dll, dllHash);
                                    lock (_integrityCacheLock)
                                    {
                                        _cachedIntegritySignature = currentSignature;
                                        _cachedIntegrityResult = false;
                                    }
                                    return false;
                                }
                            }
                        }

                        foreach (var hijackName in HijackCandidateDlls)
                        {
                            var hijackPath = Path.Combine(binDir, hijackName);
                            if (File.Exists(hijackPath))
                            {
                                using var dllStream = File.OpenRead(hijackPath);
                                var dllBytes = sha256.ComputeHash(dllStream);
                                var dllHash = BitConverter.ToString(dllBytes).Replace("-", "");

                                if (!ValidDllHashes.Contains(dllHash))
                                {
                                    _logger.LogCritical("SEGURIDAD: DLL de secuestro detectada: {Dll} (Hash: {Hash}). Operación abortada.", hijackPath, dllHash);
                                    lock (_integrityCacheLock)
                                    {
                                        _cachedIntegritySignature = currentSignature;
                                        _cachedIntegrityResult = false;
                                    }
                                    return false;
                                }
                            }
                        }
                    }

                    lock (_integrityCacheLock)
                    {
                        _cachedIntegritySignature = currentSignature;
                        _cachedIntegrityResult = true;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Fallo en la validación de integridad de {Path}", path);
                return false;
            }
        }

        // ── IUsbipService compatibility methods ──────────────────────────────

        public Task<List<UsbDevice>> ListDevicesAsync(string serverIP)
            => ListRemoteDevicesAsync(serverIP);

        public async Task<OperationResult> ConnectAsync(string serverIP, string busId, string? receiveMode = null, string? serial = null, bool attachOnce = true)
        {
            return await AttachDeviceWithResultAsync(serverIP, busId, receiveMode, CancellationToken.None, serial: serial, attachOnce: attachOnce);
        }

        public Task<List<VhciPersistentDevice>> GetKernelPersistentDevicesAsync()
        {
            var res = VhciNativeClient.TryGetPersistentDevices();
            return Task.FromResult(res.Devices);
        }

        public Task<OperationResult> SetKernelPersistentDevicesAsync(IReadOnlyList<VhciPersistentDevice> devices)
        {
            var res = VhciNativeClient.TrySetPersistentDevices(devices);
            if (!res.InterfaceAvailable)
                return Task.FromResult(OperationResult.Fail("VHCI driver interface not available."));
            return Task.FromResult(res.Success ? OperationResult.Ok() : OperationResult.Fail($"Kernel persistence update failed (Win32 error {res.Win32Error})."));
        }

        public Task<int> StopKernelAttachAttemptsAsync(string? host = null, string? busId = null)
        {
            var res = VhciNativeClient.TryStopAttachAttempts(host, busId);
            return Task.FromResult(res.CanceledCount);
        }

        public async Task<OperationResult> DisconnectAsync(int port)
        {
            bool ok = await DetachDeviceAsync(port.ToString());
            return new OperationResult { Success = ok, Error = ok ? null : "Detach failed" };
        }

        public async Task<int> DetachAllConnectedDevicesAsync(CancellationToken ct = default)
        {
            int detached = 0;
            try
            {
                _logger.LogInformation("Iniciando desconexión limpia de todos los dispositivos...");
                // Stop any active background kernel attach loops in usbip2_ude.sys first
                bool stoppedNatively = AllowNativeVhci && GetUsbipExecutable() != null && VhciNativeClient.TryStopAttachAttempts().InterfaceAvailable;
                if (!stoppedNatively)
                {
                    try { await RunCommandAsync(new[] { "attach", "-X" }, 3000, ct); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[UsbipService.cs] {ex.Message}"); }
                }

                var connected = await GetConnectedDevicesAsync();
                foreach (var dev in connected)
                {
                    if (await DetachDeviceAsync(dev.Port.ToString(), ct))
                    {
                        detached++;
                    }
                }
                foreach (var kv in _tlsBridges)
                {
                    try { kv.Value.Dispose(); } catch { }
                }
                _tlsBridges.Clear();
                _logger.LogInformation("Desconexión limpia finalizada. Total liberados: {Count}", detached);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso durante desconexión masiva de dispositivos");
            }
            return detached;
        }

        public List<ConnectedDevice> DetachAllConnectedDevicesFastForSuspend()
        {
            var detached = new List<ConnectedDevice>();
            if (!AllowNativeVhci || GetUsbipExecutable() == null)
                return detached;

            try
            {
                VhciNativeClient.TryStopAttachAttempts();
                var imported = VhciNativeClient.TryGetImportedDevices(_usbIds);
                if (imported == null || imported.Count == 0)
                    return detached;

                foreach (var dev in imported)
                {
                    if (dev.Port <= 0) continue;
                    var res = VhciNativeClient.TryDetachPort(dev.Port);
                    if (res.Success)
                    {
                        _portBindings.TryRemove(dev.Port, out _);
                        detached.Add(dev);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso durante desconexión síncrona por suspensión");
            }

            return detached;
        }

        public async Task NotifyRemoteUnbindBestEffortAsync(IEnumerable<(string ServerIP, string BusId)> bindings, int timeoutMs = 800)
        {
            var list = bindings
                .Where(b => !string.IsNullOrWhiteSpace(b.ServerIP) && !string.IsNullOrWhiteSpace(b.BusId))
                .Distinct()
                .ToList();
            if (list.Count == 0) return;

            try
            {
                using var cts = new CancellationTokenSource(Math.Clamp(timeoutMs, 100, 5000));
                await Task.WhenAll(list.Select(b => TryDynamicUnbindAsync(b.ServerIP, b.BusId, cts.Token)));
            }
            catch (Exception ex)
            {
                _logger.LogDebug("Notificación remota best-effort de UNBIND finalizada: {Message}", ex.Message);
            }
        }

        /// <summary>
        /// FIX: Actually parse 'usbip port' output to detect connected devices.
        /// This enables connection monitoring, auto-reconnect, and disconnect by port.
        /// </summary>
        public async Task<List<ConnectedDevice>> GetConnectedDevicesAsync()
        {
            var devices = new List<ConnectedDevice>();

            try
            {
                if (AllowNativeVhci && GetUsbipExecutable() != null)
                {
                    var nativeDevices = VhciNativeClient.TryGetImportedDevices(_usbIds);
                    if (nativeDevices != null)
                    {
                        foreach (var d in nativeDevices)
                        {
                            if (d.Port >= 0 && !string.IsNullOrWhiteSpace(d.ServerIP) && !string.IsNullOrWhiteSpace(d.BusId))
                                _portBindings[d.Port] = (d.ServerIP, d.BusId);
                        }
                        _logger.LogDebug("GetConnectedDevicesAsync (IOCTL nativo) found {Count} connected device(s)", nativeDevices.Count);
                        return nativeDevices;
                    }
                }

                var result = await RunCommandAsync(new[] { "port" }, 10000, CancellationToken.None);
                if (string.IsNullOrEmpty(result.Output)) return devices;

                // Parse usbip port output format:
                // Port 00: <Port in Use> at Speed(480Mbps)
                //        Server IP: 198.51.100.50
                //        busid: 1-1.4 (0bda:5100)
                //  or (usbip-win format):
                // Port 0: imported
                //     remote: 198.51.100.50
                //     bus id: 1-1.4 (class: 0e / subclass: 01 / protocol: 00)

                var lines = result.Output.Split('\n', StringSplitOptions.None);

                int currentPort = -1;
                string currentServerIP = "";
                string currentBusId = "";
                string currentVidPid = "";
                string currentDesc = "";
                bool portInUse = false;

                foreach (var rawLine in lines)
                {
                    var line = rawLine.Trim();

                    // Match port line: "Port XX:" or "Port 0:"
                    var portMatch = Regex.Match(line, @"Port\s+(\d+)\s*:", RegexOptions.IgnoreCase);
                    if (portMatch.Success)
                    {
                        // Save previous device if valid
                        if (portInUse && currentPort >= 0 && !string.IsNullOrEmpty(currentServerIP))
                        {
                            devices.Add(new ConnectedDevice
                            {
                                Port = currentPort,
                                ServerIP = currentServerIP,
                                BusId = currentBusId,
                                VendorId = currentVidPid.Contains(':') ? currentVidPid.Split(':')[0] : "",
                                ProductId = currentVidPid.Contains(':') ? currentVidPid.Split(':')[1] : "",
                                Description = currentDesc
                            });
                        }

                        currentPort = int.Parse(portMatch.Groups[1].Value);
                        currentServerIP = "";
                        currentBusId = "";
                        currentVidPid = "";
                        currentDesc = "";

                        // Check if port is in use
                        portInUse = line.Contains("Use", StringComparison.OrdinalIgnoreCase) ||
                                    line.Contains("imported", StringComparison.OrdinalIgnoreCase) ||
                                    !line.Contains("empty", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }

                    // Match modern usbip URI: "-> usbip://198.51.100.162:3240/5-1" or IPv6
                    var urlMatch = Regex.Match(line, @"usbip://\[?([a-zA-Z0-9\.\-:]+?)\]?(?::(\d+))?/([\d\-\.]+)", RegexOptions.IgnoreCase);
                    if (urlMatch.Success)
                    {
                        var rawHost = urlMatch.Groups[1].Value;
                        int parsedUriPort = urlMatch.Groups[2].Success && int.TryParse(urlMatch.Groups[2].Value, out var up) ? up : InputValidator.DefaultUsbipPort;
                        currentServerIP = InputValidator.FormatHostPort(rawHost, parsedUriPort);
                        currentBusId = urlMatch.Groups[3].Value;
                        continue;
                    }

                    // Match modern description line: "QinHeng Electronics : CH340 serial converter (1a86:7523)"
                    if (string.IsNullOrEmpty(currentVidPid) && !line.StartsWith("->"))
                    {
                        var descMatch = Regex.Match(line, @"^([^\->\r\n]+?)\s*\(([0-9a-fA-F]{4}:[0-9a-fA-F]{4})\)");
                        if (descMatch.Success)
                        {
                            currentDesc = descMatch.Groups[1].Value.Trim();
                            currentVidPid = descMatch.Groups[2].Value.Trim();
                            continue;
                        }
                    }

                    // Match server IP (legacy / alt format, including IPv6)
                    var serverMatch = Regex.Match(line, @"(?:Server\s+IP|remote)\s*:\s*([a-zA-Z0-9\.\-:]+)", RegexOptions.IgnoreCase);
                    if (serverMatch.Success)
                    {
                        currentServerIP = serverMatch.Groups[1].Value;
                        continue;
                    }

                    // Match bus id with VID:PID (legacy format)
                    var busMatch = Regex.Match(line, @"bus\s*id\s*:\s*([\d\-\.]+)\s*(?:\(([0-9a-fA-F]{4}:[0-9a-fA-F]{4})\))?", RegexOptions.IgnoreCase);
                    if (busMatch.Success)
                    {
                        currentBusId = busMatch.Groups[1].Value;
                        if (busMatch.Groups[2].Success)
                            currentVidPid = busMatch.Groups[2].Value;
                        continue;
                    }

                    // Alternate busid format
                    var busMatch2 = Regex.Match(line, @"busid\s*:\s*([\d\-\.]+)\s*\(([0-9a-fA-F]{4}:[0-9a-fA-F]{4})\)", RegexOptions.IgnoreCase);
                    if (busMatch2.Success)
                    {
                        currentBusId = busMatch2.Groups[1].Value;
                        currentVidPid = busMatch2.Groups[2].Value;
                        continue;
                    }
                }

                // Don't forget last device
                if (portInUse && currentPort >= 0 && !string.IsNullOrEmpty(currentServerIP))
                {
                    devices.Add(new ConnectedDevice
                    {
                        Port = currentPort,
                        ServerIP = currentServerIP,
                        BusId = currentBusId,
                        VendorId = currentVidPid.Contains(':') ? currentVidPid.Split(':')[0] : "",
                        ProductId = currentVidPid.Contains(':') ? currentVidPid.Split(':')[1] : "",
                        Description = currentDesc
                    });
                }

                foreach (var d in devices)
                {
                    if (d.Port >= 0 && !string.IsNullOrWhiteSpace(d.ServerIP) && !string.IsNullOrWhiteSpace(d.BusId))
                        _portBindings[d.Port] = (d.ServerIP, d.BusId);
                }

                _logger.LogDebug("GetConnectedDevicesAsync found {Count} connected device(s)", devices.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error parsing connected devices from 'usbip port'");
            }

            return devices;
        }

        private static async Task<string> ReadBoundedUtf8Async(Stream stream, int maxBytes, bool stopAtNewLine, CancellationToken ct)
        {
            var buffer = new byte[Math.Min(4096, maxBytes)];
            using var ms = new MemoryStream();
            while (ms.Length < maxBytes)
            {
                int toRead = Math.Min(buffer.Length, maxBytes - (int)ms.Length);
                int read = await stream.ReadAsync(buffer.AsMemory(0, toRead), ct);
                if (read <= 0)
                    break;

                if (stopAtNewLine)
                {
                    int nlIdx = Array.IndexOf(buffer, (byte)'\n', 0, read);
                    if (nlIdx >= 0)
                    {
                        ms.Write(buffer, 0, nlIdx);
                        break;
                    }
                }

                ms.Write(buffer, 0, read);
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }

        internal string FormatControlCommand(string ip, string command, AppConfig? cfg = null)
        {
            var bareHost = InputValidator.TryParseHostAndPort(ip, out var h, out _) ? h : ip;
            var effectiveCfg = cfg ?? _configService?.Load();
            var paired = effectiveCfg?.PairedServers?.FirstOrDefault(s =>
                string.Equals(s.Host, bareHost, StringComparison.OrdinalIgnoreCase));
            if (paired != null && !string.IsNullOrWhiteSpace(paired.ControlToken))
            {
                return $"TOKEN {paired.ControlToken.Trim()} {command}\n";
            }
            return $"{command}\n";
        }

        private async Task<(bool Allowed, bool BoundOnDemand, string? ErrorMessage)> TryDynamicBindAsync(string ip, string busId, CancellationToken ct)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    using var tcp = new System.Net.Sockets.TcpClient();
                    using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    connectCts.CancelAfter(2500);
                    await tcp.ConnectAsync(ip, 3241, connectCts.Token);

                    using var stream = tcp.GetStream();
                    var msg = Encoding.UTF8.GetBytes(FormatControlCommand(ip, $"BIND {busId}"));
                    await stream.WriteAsync(msg, 0, msg.Length, connectCts.Token);
                    _logger.LogDebug("Comando dinámico BIND {BusId} enviado a {IP}:3241 (intento {Attempt}/2)", busId, ip, attempt + 1);

                    using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    readCts.CancelAfter(9000);
                    var respLine = await ReadBoundedUtf8Async(stream, 4096, stopAtNewLine: true, readCts.Token);
                    if (!string.IsNullOrWhiteSpace(respLine))
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(respLine.Trim());
                        if (doc.RootElement.TryGetProperty("status", out var statusProp))
                        {
                            var status = statusProp.GetString() ?? "";
                            if (status.Equals("DENIED", StringComparison.OrdinalIgnoreCase) ||
                                status.Equals("ERROR", StringComparison.OrdinalIgnoreCase) ||
                                status.Equals("UNSUPPORTED", StringComparison.OrdinalIgnoreCase))
                            {
                                var reason = doc.RootElement.TryGetProperty("message", out var msgProp)
                                    ? msgProp.GetString()
                                    : $"Server rejected the bind request for device {busId}";
                                return (false, false, reason);
                            }
                            if (status.Equals("OK", StringComparison.OrdinalIgnoreCase))
                            {
                                return (true, true, null);
                            }
                        }
                    }
                    return (true, false, null);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning("Intento {Attempt}/2 de BIND dinámico para {BusId} en {IP}:3241 falló: {Message}",
                        attempt + 1, busId, ip, ex.Message);
                    if (attempt == 0)
                        await Task.Delay(300, ct);
                }
            }

            // Dynamic daemon not running or unreachable; fallback to standard attach
            return (true, false, null);
        }

        private async Task TryDynamicUnbindAsync(string ip, string busId, CancellationToken ct)
        {
            if (!InputValidator.TryParseHostAndPort(ip, out var bareHost, out _) || !InputValidator.IsValidBusId(busId))
                return;

            try
            {
                using var tcp = new System.Net.Sockets.TcpClient();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(2500);
                await tcp.ConnectAsync(bareHost, 3241, cts.Token);

                using var stream = tcp.GetStream();
                var msg = Encoding.UTF8.GetBytes(FormatControlCommand(bareHost, $"UNBIND {busId}"));
                await stream.WriteAsync(msg, 0, msg.Length, cts.Token);
                _logger.LogDebug("Comando dinámico UNBIND {BusId} enviado a {IP}:3241", busId, ip);

                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                readCts.CancelAfter(5500);
                await ReadBoundedUtf8Async(stream, 1024, stopAtNewLine: true, readCts.Token);
            }
            catch (Exception ex)
            {
                _logger.LogDebug("UNBIND dinámico para {BusId} en {IP}:3241 no completado (auto-unbind lo liberará): {Message}",
                    busId, ip, ex.Message);
            }
        }

        private async Task TryQueryDynamicInventoryAsync(string ip, List<UsbDevice> devices, CancellationToken ct)
        {
            try
            {
                using var tcp = new System.Net.Sockets.TcpClient();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(1200);
                await tcp.ConnectAsync(ip, 3241, cts.Token);
                using var stream = tcp.GetStream();
                var msg = Encoding.UTF8.GetBytes(FormatControlCommand(ip, "LIST"));
                await stream.WriteAsync(msg, 0, msg.Length, cts.Token);

                string json = (await ReadBoundedUtf8Async(stream, 65536, stopAtNewLine: false, cts.Token)).Trim();
                if (!string.IsNullOrEmpty(json))
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("devices", out var devsProp) && devsProp.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        var existing = new HashSet<string>(devices.Select(d => d.BusId), StringComparer.OrdinalIgnoreCase);
                        foreach (var item in devsProp.EnumerateArray())
                        {
                            if (TryParseDynamicInventoryItem(item, ip, out var device) &&
                                device is not null &&
                                !existing.Contains(device.BusId))
                            {
                                devices.Add(device);
                                existing.Add(device.BusId);
                            }
                        }
                    }

                    ApplyDescriptorNames(doc.RootElement, devices);
                    ApplyMultiUserMetadata(doc.RootElement, devices);
                }
            }
            catch
            {
                // Dynamic inventory not available
            }
        }

        public static string FormatOccupiedDuration(int seconds)
        {
            if (seconds < 60) return "<1m";
            if (seconds < 3600) return $"{seconds / 60}m";
            return $"{seconds / 3600}h {(seconds % 3600) / 60}m";
        }

        internal static int ApplyMultiUserMetadata(JsonElement root, IList<UsbDevice> devices)
        {
            if (root.ValueKind != JsonValueKind.Object || devices.Count == 0) return 0;

            var nicknames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("nicknames", out var nickProp) && nickProp.ValueKind == JsonValueKind.Object)
            {
                foreach (var entry in nickProp.EnumerateObject())
                {
                    if (entry.Value.ValueKind != JsonValueKind.String) continue;
                    var clean = UsbIdsService.SanitizeDescriptor(entry.Value.GetString());
                    if (!string.IsNullOrWhiteSpace(clean))
                        nicknames[entry.Name.Trim()] = clean.Length > 64 ? clean[..64].Trim() : clean;
                }
            }

            var occupancy = new Dictionary<string, (string HolderName, string HolderIp, string SinceUtc, int DurationSeconds)>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("occupancy", out var occProp) && occProp.ValueKind == JsonValueKind.Object)
            {
                foreach (var entry in occProp.EnumerateObject())
                {
                    if (entry.Value.ValueKind != JsonValueKind.Object) continue;
                    bool inUse = !entry.Value.TryGetProperty("in_use", out var iu) || iu.ValueKind != JsonValueKind.False;
                    if (!inUse) continue;
                    string holderName = ReadJsonString(entry.Value, "holder_name");
                    string holderIp = ReadJsonString(entry.Value, "holder_ip");
                    string sinceUtc = ReadJsonString(entry.Value, "since_utc");
                    int durSec = entry.Value.TryGetProperty("duration_seconds", out var ds) && ds.TryGetInt32(out var dv) ? Math.Max(0, dv) : 0;
                    occupancy[entry.Name.Trim()] = (holderName, holderIp, sinceUtc, durSec);
                }
            }

            int applied = 0;
            foreach (var device in devices)
            {
                if (nicknames.TryGetValue(device.BusId, out var nick))
                {
                    device.ServerNickname = nick;
                    applied++;
                }
                if (occupancy.TryGetValue(device.BusId, out var occ))
                {
                    device.InUseByOther = true;
                    device.HolderName = occ.HolderName;
                    device.HolderIp = occ.HolderIp;
                    device.OccupiedSinceUtc = occ.SinceUtc;
                    device.OccupiedDurationSeconds = occ.DurationSeconds;
                    applied++;
                }
                else
                {
                    device.InUseByOther = false;
                    device.HolderName = string.Empty;
                    device.HolderIp = string.Empty;
                    device.OccupiedSinceUtc = string.Empty;
                    device.OccupiedDurationSeconds = 0;
                }
            }
            return applied;
        }

        internal async Task<string?> SendControlCommandAsync(string serverIp, string command, int controlPort = 3241, int timeoutMs = 1500, CancellationToken ct = default)
        {
            var bareHost = InputValidator.TryParseHostAndPort(serverIp, out var h, out _) ? h : serverIp.Trim();
            if (string.IsNullOrWhiteSpace(bareHost)) return null;

            try
            {
                using var tcp = new System.Net.Sockets.TcpClient();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(Math.Clamp(timeoutMs, 250, 10000));
                await tcp.ConnectAsync(bareHost, controlPort, cts.Token);
                using var stream = tcp.GetStream();
                var payload = Encoding.UTF8.GetBytes(FormatControlCommand(bareHost, command));
                await stream.WriteAsync(payload, 0, payload.Length, cts.Token);
                var resp = (await ReadBoundedUtf8Async(stream, 65536, stopAtNewLine: false, cts.Token)).Trim();
                return string.IsNullOrEmpty(resp) ? null : resp;
            }
            catch
            {
                return null;
            }
        }

        public Task ClaimDeviceBestEffortAsync(string serverIp, string busId, string? workstationName = null, CancellationToken ct = default)
            => ClaimDeviceBestEffortAsync(serverIp, busId, workstationName, 3241, ct);

        public async Task ClaimDeviceBestEffortAsync(string serverIp, string busId, string? workstationName, int controlPort, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(busId) || !InputValidator.IsValidBusId(busId)) return;
            var cleanWs = string.IsNullOrWhiteSpace(workstationName) ? Environment.MachineName : workstationName.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (cleanWs.Length > 64) cleanWs = cleanWs[..64];
            await SendControlCommandAsync(serverIp, $"CLAIM {busId} {cleanWs}", controlPort, 1200, ct);
        }

        public Task ReleaseDeviceBestEffortAsync(string serverIp, string busId, CancellationToken ct = default)
            => ReleaseDeviceBestEffortAsync(serverIp, busId, 3241, ct);

        public async Task ReleaseDeviceBestEffortAsync(string serverIp, string busId, int controlPort, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(busId) || !InputValidator.IsValidBusId(busId)) return;
            await SendControlCommandAsync(serverIp, $"RELEASE {busId}", controlPort, 1200, ct);
        }

        public Task<ReleaseRequestResult> RequestReleaseAsync(string serverIp, string busId, string? requesterName = null, CancellationToken ct = default)
            => RequestReleaseAsync(serverIp, busId, requesterName, 3241, ct);

        public async Task<ReleaseRequestResult> RequestReleaseAsync(string serverIp, string busId, string? requesterName, int controlPort, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(busId) || !InputValidator.IsValidBusId(busId))
                return new ReleaseRequestResult(false, "", "", "", "Invalid BusId");

            var cleanReq = string.IsNullOrWhiteSpace(requesterName) ? Environment.MachineName : requesterName.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (cleanReq.Length > 64) cleanReq = cleanReq[..64];
            var resp = await SendControlCommandAsync(serverIp, $"REQUEST_RELEASE {busId} {cleanReq}", controlPort, 2000, ct);
            if (string.IsNullOrEmpty(resp))
                return new ReleaseRequestResult(false, "", "", "", "Server unreachable");

            try
            {
                using var doc = JsonDocument.Parse(resp);
                var root = doc.RootElement;
                var status = ReadJsonString(root, "status");
                bool ok = string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase);
                return new ReleaseRequestResult(
                    ok,
                    ReadJsonString(root, "request_id"),
                    ReadJsonString(root, "holder_name"),
                    ok ? "pending" : status.ToLowerInvariant(),
                    ReadJsonString(root, "message"));
            }
            catch (Exception ex)
            {
                return new ReleaseRequestResult(false, "", "", "", ex.Message);
            }
        }

        public Task<List<IncomingReleaseRequest>> PollReleaseRequestsAsync(string serverIp, string? workstationName = null, CancellationToken ct = default)
            => PollReleaseRequestsAsync(serverIp, workstationName, 3241, ct);

        public async Task<List<IncomingReleaseRequest>> PollReleaseRequestsAsync(string serverIp, string? workstationName, int controlPort, CancellationToken ct = default)
        {
            var list = new List<IncomingReleaseRequest>();
            var cleanWs = string.IsNullOrWhiteSpace(workstationName) ? Environment.MachineName : workstationName.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (cleanWs.Length > 64) cleanWs = cleanWs[..64];
            var resp = await SendControlCommandAsync(serverIp, $"POLL_REQUESTS {cleanWs}", controlPort, 1500, ct);
            if (string.IsNullOrEmpty(resp)) return list;

            try
            {
                using var doc = JsonDocument.Parse(resp);
                if (!doc.RootElement.TryGetProperty("requests", out var arr) || arr.ValueKind != JsonValueKind.Array)
                    return list;

                foreach (var item in arr.EnumerateArray())
                {
                    var reqId = ReadJsonString(item, "request_id");
                    var busId = ReadJsonString(item, "busid");
                    if (string.IsNullOrEmpty(reqId) || string.IsNullOrEmpty(busId)) continue;
                    list.Add(new IncomingReleaseRequest(
                        reqId,
                        serverIp,
                        busId,
                        ReadJsonString(item, "device_name"),
                        ReadJsonString(item, "requester_name"),
                        ReadJsonString(item, "requester_ip"),
                        ReadJsonString(item, "requested_at_utc")));
                }
            }
            catch
            {
                // Ignore malformed response
            }
            return list;
        }

        public Task<bool> RespondReleaseRequestAsync(string serverIp, string requestId, bool accept, CancellationToken ct = default)
            => RespondReleaseRequestAsync(serverIp, requestId, accept, 3241, ct);

        public async Task<bool> RespondReleaseRequestAsync(string serverIp, string requestId, bool accept, int controlPort, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(requestId)) return false;
            var decision = accept ? "ACCEPT" : "DECLINE";
            var resp = await SendControlCommandAsync(serverIp, $"RESPOND_RELEASE {requestId.Trim()} {decision}", controlPort, 2000, ct);
            if (string.IsNullOrEmpty(resp)) return false;
            try
            {
                using var doc = JsonDocument.Parse(resp);
                return string.Equals(ReadJsonString(doc.RootElement, "status"), "OK", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public Task<string> GetReleaseRequestStatusAsync(string serverIp, string requestId, CancellationToken ct = default)
            => GetReleaseRequestStatusAsync(serverIp, requestId, 3241, ct);

        public async Task<string> GetReleaseRequestStatusAsync(string serverIp, string requestId, int controlPort, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(requestId)) return "unknown";
            var resp = await SendControlCommandAsync(serverIp, $"RELEASE_STATUS {requestId.Trim()}", controlPort, 1500, ct);
            if (string.IsNullOrEmpty(resp)) return "unknown";
            try
            {
                using var doc = JsonDocument.Parse(resp);
                var status = ReadJsonString(doc.RootElement, "status");
                if (!string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase))
                    return status.ToLowerInvariant();
                var state = ReadJsonString(doc.RootElement, "state");
                return string.IsNullOrEmpty(state) ? "unknown" : state;
            }
            catch
            {
                return "unknown";
            }
        }

        /// <summary>
        /// Attach the iManufacturer/iProduct string descriptors that newer servers publish in
        /// the Control API LIST reply, either as a top-level map
        /// <c>"descriptor_names": { "&lt;busid&gt;": { "manufacturer": "...", "product": "..." } }</c>
        /// or as <c>manufacturer</c>/<c>product</c> fields of object entries. Older servers send
        /// neither and are left untouched. Applies to every listed device, including the ones
        /// that came from <c>usbip list</c>.
        /// </summary>
        internal static int ApplyDescriptorNames(JsonElement root, IList<UsbDevice> devices)
        {
            if (root.ValueKind != JsonValueKind.Object || devices.Count == 0) return 0;

            var names = new Dictionary<string, (string? Manufacturer, string? Product, string? Serial)>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("descriptor_names", out var map) && map.ValueKind == JsonValueKind.Object)
            {
                foreach (var entry in map.EnumerateObject())
                {
                    if (entry.Value.ValueKind != JsonValueKind.Object) continue;
                    names[entry.Name.Trim()] = (
                        ReadJsonString(entry.Value, "manufacturer"),
                        ReadJsonString(entry.Value, "product"),
                        ReadJsonString(entry.Value, "serial"));
                }
            }
            if (root.TryGetProperty("devices", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    var busId = ReadJsonString(item, "busid").Trim();
                    var mfg = ReadJsonString(item, "manufacturer");
                    var prod = ReadJsonString(item, "product");
                    var serial = ReadJsonString(item, "serial");
                    if (busId.Length == 0 || (mfg.Length == 0 && prod.Length == 0 && serial.Length == 0) || names.ContainsKey(busId)) continue;
                    names[busId] = (mfg, prod, serial);
                }
            }

            int applied = 0;
            foreach (var device in devices)
            {
                if (!names.TryGetValue(device.BusId, out var n)) continue;
                var serial = UsbIdsService.SanitizeDescriptor(n.Serial);
                if (serial != null && string.IsNullOrWhiteSpace(device.Serial))
                {
                    device.Serial = serial;
                }
                var mfg = UsbIdsService.SanitizeDescriptor(n.Manufacturer);
                var prod = UsbIdsService.SanitizeDescriptor(n.Product);
                if (mfg == null && prod == null) continue;
                device.DescriptorManufacturer = mfg ?? string.Empty;
                device.DescriptorProduct = prod ?? string.Empty;
                applied++;
            }
            return applied;
        }

        internal static bool TryParseDynamicInventoryItem(JsonElement item, string ip, out UsbDevice? device)
        {
            device = null;
            string busId;
            string description;
            string hardwareId;

            string revision = string.Empty;
            string serial = string.Empty;
            if (item.ValueKind == JsonValueKind.String)
            {
                var line = item.GetString();
                if (string.IsNullOrWhiteSpace(line)) return false;

                var revMatch = Regex.Match(line, @"\s*\[Rev:([0-9a-fA-F]{4})\]\s*$");
                if (revMatch.Success)
                {
                    revision = revMatch.Groups[1].Value.ToUpperInvariant();
                    line = line[..revMatch.Index].TrimEnd();
                }

                var match = Regex.Match(
                    line,
                    @"^\s*([0-9a-zA-Z\-\.]+)\s*:\s*(.+?)\s*(?:\(([0-9a-fA-F]{4}:[0-9a-fA-F]{4})\))?$");
                if (!match.Success) return false;

                busId = match.Groups[1].Value.Trim();
                description = match.Groups[2].Value.Trim();
                hardwareId = match.Groups[3].Success ? match.Groups[3].Value.Trim() : string.Empty;
            }
            else if (item.ValueKind == JsonValueKind.Object)
            {
                busId = ReadJsonString(item, "busid");
                description = ReadJsonString(item, "description");
                revision = ReadJsonString(item, "revision");
                serial = UsbIdsService.SanitizeDescriptor(ReadJsonString(item, "serial")) ?? string.Empty;
                var vidPid = ReadJsonString(item, "vid_pid");
                if (!Regex.IsMatch(vidPid, @"^[0-9a-fA-F]{4}:[0-9a-fA-F]{4}$"))
                {
                    var vendorId = ReadJsonString(item, "vid");
                    var productId = ReadJsonString(item, "pid");
                    vidPid = Regex.IsMatch(vendorId, @"^[0-9a-fA-F]{4}$") &&
                        Regex.IsMatch(productId, @"^[0-9a-fA-F]{4}$")
                        ? $"{vendorId}:{productId}"
                        : string.Empty;
                }

                hardwareId = vidPid;
            }
            else
            {
                return false;
            }

            if (!InputValidator.IsValidBusId(busId)) return false;

            device = new UsbDevice
            {
                BusId = busId,
                HardwareId = hardwareId,
                Description = string.IsNullOrWhiteSpace(description) ? "USB Device" : description,
                RemoteIp = ip,
                ServerIP = ip,
                Revision = revision,
                Serial = serial,
                IsConnected = false
            };
            return true;
        }

        private static string ReadJsonString(JsonElement item, string propertyName)
        {
            if (!item.TryGetProperty(propertyName, out var property)) return string.Empty;
            return property.ValueKind switch
            {
                JsonValueKind.String => property.GetString() ?? string.Empty,
                JsonValueKind.Number => property.GetRawText(),
                _ => string.Empty
            };
        }
    }
}
