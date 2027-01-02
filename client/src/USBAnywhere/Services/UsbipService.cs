using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    /// Service for pure native USB/IP operations (TCP OP_REQ_DEVLIST + kernel VHCI IOCTLs).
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
                return ("127.0.0.1", bridge.LocalPort.ToString(), true);
            }

            int effectivePort = explicitPort != InputValidator.DefaultUsbipPort
                ? explicitPort
                : (paired != null && InputValidator.IsValidTcpPort(paired.UsbipPort) ? paired.UsbipPort : InputValidator.DefaultUsbipPort);
            return (bareHost, effectivePort.ToString(), false);
        }

        public async Task<bool> ForgetPairedServerAsync(string host, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(host)) return false;
            var bareHost = host.Trim();
            if (InputValidator.TryParseHostAndPort(bareHost, out var parsedHost, out _))
            {
                bareHost = parsedHost;
            }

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

            foreach (var kv in _portBindings.ToArray())
            {
                var boundHost = kv.Value.ServerIP;
                if (InputValidator.TryParseHostAndPort(boundHost, out var bh, out _)) boundHost = bh;
                if (string.Equals(boundHost, bareHost, StringComparison.OrdinalIgnoreCase))
                {
                    await DetachDeviceAsync(kv.Key.ToString(), ct);
                }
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
                var (queryHost, queryPortStr, usingTls) = ResolveAttachEndpoint(ip, effectiveCfg);
                int queryPort = int.TryParse(queryPortStr, out var qp) ? qp : effectivePort;
                if (usingTls && paired?.UseMutualTls == true)
                {
                    displayServer = InputValidator.FormatHostPort(bareHost, paired.TlsPort > 0 ? paired.TlsPort : 3243);
                }

                var protocolDevices = await UsbipProtocolClient.ListExportedDevicesAsync(
                    queryHost, queryPort, _usbIds, timeoutMs: 10000, ct: ct, logger: _logger);
                devices.AddRange(protocolDevices);

                // Never probe plaintext TCP 3241 for mutual-TLS paired phones.
                if (paired?.UseMutualTls != true && !IsLocalTunnel(displayServer))
                {
                    await TryQueryDynamicInventoryAsync(bareHost, devices, ct);
                }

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
                var bindStatus = await TryDynamicBindAsync(ip, busId, ct);
                if (!bindStatus.Allowed)
                {
                    var error = bindStatus.ErrorMessage ?? $"Device {busId} blocked by server export policy";
                    _logger.LogWarning("Conexión denegada por política del servidor {IP}: {Reason}", ip, error);
                    return OperationResult.Fail(error, bindStatus.Reason);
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
                bool wskEvents = effectiveMode != "zero-copy";
                if (!AllowNativeVhci)
                {
                    return OperationResult.Fail("Native VHCI kernel transport is disabled.");
                }

                var attachClock = System.Diagnostics.Stopwatch.StartNew();
                var nativeRes = VhciNativeClient.TryAttachDevice(targetHost, busId, wskEvents, once: attachOnce, serial: serial, servicePort: targetPort);
                if (!nativeRes.InterfaceAvailable)
                {
                    var error = nativeRes.ErrorMessage ?? "VHCI kernel driver (usbip2_ude) interface is not available. Install or repair the USB/IP driver first.";
                    _logger.LogError("Interfaz VHCI nativa no disponible al conectar {BusId}: {Error}", busId, error);
                    return OperationResult.Fail(error);
                }

                int[] retryDelaysMs = { 250, 450, 700 };
                for (int rIdx = 0;
                     rIdx < retryDelaysMs.Length &&
                     nativeRes.InterfaceAvailable &&
                     !nativeRes.ShouldFallbackToCli &&
                     nativeRes.Port <= 0 &&
                     VhciNativeClient.ShouldRetryAttach(nativeRes.Win32Error, bindStatus.BoundOnDemand, attachClock.Elapsed);
                     rIdx++)
                {
                    if (!bindStatus.BoundOnDemand || rIdx == 1)
                    {
                        bindStatus = await TryDynamicBindAsync(ip, busId, ct);
                        if (!bindStatus.Allowed)
                        {
                            var error = bindStatus.ErrorMessage ?? $"Device {busId} blocked by server export policy";
                            _logger.LogWarning("Conexión denegada por política del servidor {IP}: {Reason}", ip, error);
                            return OperationResult.Fail(error, bindStatus.Reason);
                        }
                    }

                    await Task.Delay(retryDelaysMs[rIdx], ct);
                    attachClock.Restart();
                    nativeRes = VhciNativeClient.TryAttachDevice(targetHost, busId, wskEvents, once: attachOnce, serial: serial, servicePort: targetPort);
                }

                if (!nativeRes.InterfaceAvailable)
                {
                    var error = nativeRes.ErrorMessage ?? "VHCI kernel driver (usbip2_ude) interface is not available. Install or repair the USB/IP driver first.";
                    _logger.LogError("Interfaz VHCI nativa no disponible al reintentar {BusId}: {Error}", busId, error);
                    return OperationResult.Fail(error);
                }

                if (nativeRes.ShouldFallbackToCli)
                {
                    var abiError = nativeRes.ErrorMessage ?? "VHCI kernel driver ABI mismatch. Please reinstall the bundled USB/IP driver.";
                    _logger.LogError("Incompatibilidad ABI del controlador VHCI al conectar {BusId}: {Error}", busId, abiError);
                    return OperationResult.Fail(abiError);
                }

                if (nativeRes.Port > 0)
                {
                    int displayPort = !usingTls && int.TryParse(targetPort, out var parsedTargetPort) ? parsedTargetPort : explicitPort;
                    _portBindings[nativeRes.Port] = (InputValidator.FormatHostPort(bareHost, displayPort), busId);
                    _logger.LogInformation(
                        "Dispositivo {BusId} conectado por IOCTL nativo (puerto {Port}, modo: {Mode}).",
                        busId, nativeRes.Port, effectiveMode);
                    TriggerPostAttachQuirksBestEffort(ip, busId, nativeRes.Port, hardwareId);
                    _ = ClaimDeviceBestEffortAsync(ip, busId, Environment.MachineName, CancellationToken.None);
                    return OperationResult.Ok();
                }

                var nativeError = nativeRes.ErrorMessage ?? $"VHCI attach failed with Win32 error {nativeRes.Win32Error}.";
                _logger.LogError("Fallo IOCTL nativo al conectar {BusId}: {Error}", busId, nativeError);
                return OperationResult.Fail(nativeError, VhciNativeClient.IsDeviceBusyError(nativeRes.Win32Error) ? ReasonDeviceBusy : null);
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

                bool success = false;
                int exitCode = 0;
                string errorText = string.Empty;

                if (AllowNativeVhci && int.TryParse(port.Trim(), out var nativePort) && nativePort > 0)
                {
                    var nativeDetach = VhciNativeClient.TryDetachPort(nativePort);
                    if (nativeDetach.InterfaceAvailable)
                    {
                        success = nativeDetach.Success;
                        exitCode = nativeDetach.Win32Error;
                        if (!success)
                            errorText = $"Win32 IOCTL error {nativeDetach.Win32Error}";
                    }
                    else
                    {
                        errorText = "VHCI kernel driver (usbip2_ude) interface is not available.";
                        exitCode = -1;
                    }
                }
                else
                {
                    errorText = "Invalid VHCI port or native VHCI transport disabled.";
                    exitCode = -1;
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

        internal static bool IsLoopbackEndpoint(string? endpoint)
        {
            if (string.IsNullOrWhiteSpace(endpoint))
                return false;
            string bare = InputValidator.TryParseHostAndPort(endpoint.Trim(), out var parsedHost, out _)
                ? parsedHost
                : endpoint.Trim();
            return string.Equals(bare, "localhost", StringComparison.OrdinalIgnoreCase) ||
                   (System.Net.IPAddress.TryParse(bare, out var addr) && System.Net.IPAddress.IsLoopback(addr));
        }

        /// <summary>
        /// True for 127.0.0.1:port tunnels: TCP 3241 there is this PC, not the remote server.
        /// </summary>
        internal static bool IsLocalTunnel(string? endpoint) =>
            IsLoopbackEndpoint(endpoint) &&
            InputValidator.TryParseHostAndPort(endpoint!.Trim(), out _, out var port) &&
            port != InputValidator.DefaultUsbipPort;

        /// <summary>
        /// Maps a loopback endpoint reported by the VHCI driver (127.0.0.1:&lt;localPort&gt;) back to the
        /// real remote server host so TLS connections are displayed accurately and never treated as lost.
        /// </summary>
        internal static string ResolveRealServerIp(
            string reportedServerIp,
            int vhciPort,
            IReadOnlyDictionary<int, (string ServerIP, string BusId)> portBindings,
            IEnumerable<TlsTunnelBridge> tlsBridges)
        {
            if (!IsLoopbackEndpoint(reportedServerIp))
                return reportedServerIp;

            if (vhciPort >= 0 &&
                portBindings.TryGetValue(vhciPort, out var binding) &&
                !string.IsNullOrWhiteSpace(binding.ServerIP) &&
                !IsLoopbackEndpoint(binding.ServerIP))
            {
                return binding.ServerIP;
            }

            if (InputValidator.TryParseHostAndPort(reportedServerIp, out _, out var localPort))
            {
                var bridge = tlsBridges.FirstOrDefault(b => b.LocalPort == localPort);
                if (bridge != null && !string.IsNullOrWhiteSpace(bridge.RemoteHost))
                    return bridge.RemoteHost;
            }

            return reportedServerIp;
        }

        internal static (string? Host, string? Port) ResolveStopAttachTarget(
            string? host,
            IReadOnlyDictionary<string, TlsTunnelBridge> tlsBridges,
            AppConfig? cfg)
        {
            if (string.IsNullOrWhiteSpace(host))
                return (null, null);

            string trimmed = host.Trim();
            bool parsed = InputValidator.TryParseHostAndPort(trimmed, out var parsedHost, out var parsedPort);
            string bareHost = parsed ? parsedHost : trimmed;

            if (tlsBridges.TryGetValue(bareHost, out var bridge) && bridge.LocalPort > 0)
                return ("127.0.0.1", bridge.LocalPort.ToString());

            int? effectivePort;
            if (parsed && parsedPort != InputValidator.DefaultUsbipPort)
            {
                effectivePort = parsedPort;
            }
            else
            {
                var paired = cfg?.PairedServers?.FirstOrDefault(s =>
                    string.Equals(s.Host, bareHost, StringComparison.OrdinalIgnoreCase));
                if (paired != null && InputValidator.IsValidTcpPort(paired.UsbipPort))
                    effectivePort = paired.UsbipPort;
                else
                    effectivePort = parsed ? parsedPort : null;
            }

            return (bareHost, effectivePort?.ToString());
        }

        public Task<int> StopKernelAttachAttemptsAsync(string? host = null, string? busId = null)
        {
            var (targetHost, targetPort) = ResolveStopAttachTarget(host, _tlsBridges, _configService?.Load());
            var res = VhciNativeClient.TryStopAttachAttempts(targetHost, busId, targetPort);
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
                if (AllowNativeVhci)
                {
                    VhciNativeClient.TryStopAttachAttempts();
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
            if (!AllowNativeVhci)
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
                        dev.ServerIP = ResolveRealServerIp(dev.ServerIP, dev.Port, _portBindings, _tlsBridges.Values);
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
        /// Queries currently imported virtual USB devices directly from usbip2_ude.sys via IOCTL.
        /// </summary>
        public Task<List<ConnectedDevice>> GetConnectedDevicesAsync()
        {
            var devices = new List<ConnectedDevice>();

            try
            {
                if (AllowNativeVhci)
                {
                    var nativeDevices = VhciNativeClient.TryGetImportedDevices(_usbIds);
                    if (nativeDevices != null)
                    {
                        foreach (var d in nativeDevices)
                        {
                            if (d.Port >= 0 && !string.IsNullOrWhiteSpace(d.ServerIP) && !string.IsNullOrWhiteSpace(d.BusId))
                            {
                                d.ServerIP = ResolveRealServerIp(d.ServerIP, d.Port, _portBindings, _tlsBridges.Values);
                                _portBindings[d.Port] = (d.ServerIP, d.BusId);
                            }
                        }
                        _logger.LogDebug("GetConnectedDevicesAsync (IOCTL nativo) found {Count} connected device(s)", nativeDevices.Count);
                        return Task.FromResult(nativeDevices);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error querying connected devices via native VHCI IOCTL");
            }

            return Task.FromResult(devices);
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

        private bool IsMutualTlsPairedHost(string ip)
        {
            var bareHost = InputValidator.TryParseHostAndPort(ip, out var h, out _) ? h : ip.Trim();
            var cfg = _configService?.Load();
            var paired = cfg?.PairedServers?.FirstOrDefault(s =>
                string.Equals(s.Host, bareHost, StringComparison.OrdinalIgnoreCase));
            return paired?.UseMutualTls == true;
        }

        private bool IsControlOnThisPc(string ip)
        {
            if (!IsLoopbackEndpoint(ip)) return false;
            if (IsLocalTunnel(ip)) return true;
            var bareHost = InputValidator.TryParseHostAndPort(ip, out var h, out _) ? h : ip.Trim();
            var paired = _configService?.Load()?.PairedServers?.FirstOrDefault(s =>
                string.Equals(s.Host, bareHost, StringComparison.OrdinalIgnoreCase));
            return paired != null && InputValidator.IsValidTcpPort(paired.UsbipPort) &&
                   paired.UsbipPort != InputValidator.DefaultUsbipPort;
        }

        public const string ReasonDisconnectedByOwner = "disconnected_by_owner";
        public const string ReasonDeviceBusy = "device_busy";

        private async Task<(bool Allowed, bool BoundOnDemand, string? ErrorMessage, string? Reason)> TryDynamicBindAsync(string ip, string busId, CancellationToken ct)
        {
            if (IsMutualTlsPairedHost(ip) || IsControlOnThisPc(ip))
                return (true, false, null, null);

            var bareHost = InputValidator.TryParseHostAndPort(ip, out var h, out _) ? h : ip;

            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    using var tcp = new System.Net.Sockets.TcpClient();
                    using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    connectCts.CancelAfter(2500);
                    await tcp.ConnectAsync(bareHost, 3241, connectCts.Token);

                    using var stream = tcp.GetStream();
                    var msg = Encoding.UTF8.GetBytes(FormatControlCommand(ip, $"BIND {busId}"));
                    await stream.WriteAsync(msg, 0, msg.Length, connectCts.Token);
                    _logger.LogDebug("Comando dinámico BIND {BusId} enviado a {IP}:3241 (intento {Attempt}/2)", busId, ip, attempt + 1);

                    using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    readCts.CancelAfter(9000);
                    var respLine = await ReadBoundedUtf8Async(stream, 4096, stopAtNewLine: true, readCts.Token);
                    if (!string.IsNullOrWhiteSpace(respLine))
                    {
                        var parsed = ParseBindResponse(respLine, busId);
                        if (parsed.HasValue)
                            return parsed.Value;
                    }
                    return (true, false, null, null);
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
            return (true, false, null, null);
        }

        internal static (bool Allowed, bool BoundOnDemand, string? ErrorMessage, string? Reason)? ParseBindResponse(string respLine, string busId)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(respLine.Trim());
            if (!doc.RootElement.TryGetProperty("status", out var statusProp))
                return null;

            var status = statusProp.GetString() ?? "";
            if (status.Equals("DENIED", StringComparison.OrdinalIgnoreCase) ||
                status.Equals("ERROR", StringComparison.OrdinalIgnoreCase) ||
                status.Equals("UNSUPPORTED", StringComparison.OrdinalIgnoreCase))
            {
                var errorMessage = doc.RootElement.TryGetProperty("message", out var msgProp)
                    ? msgProp.GetString()
                    : $"Server rejected the bind request for device {busId}";
                var reasonCode = doc.RootElement.TryGetProperty("reason", out var reasonProp)
                    ? reasonProp.GetString()
                    : null;
                return (false, false, errorMessage, string.IsNullOrWhiteSpace(reasonCode) ? null : reasonCode.Trim());
            }
            if (status.Equals("OK", StringComparison.OrdinalIgnoreCase))
            {
                return (true, true, null, null);
            }
            return null;
        }

        private async Task TryDynamicUnbindAsync(string ip, string busId, CancellationToken ct)
        {
            if (IsMutualTlsPairedHost(ip) || IsControlOnThisPc(ip))
                return;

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
            if (IsMutualTlsPairedHost(serverIp) || IsControlOnThisPc(serverIp))
                return null;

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
                return string.IsNullOrEmpty(state) ? "unknown" : state.ToLowerInvariant();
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
