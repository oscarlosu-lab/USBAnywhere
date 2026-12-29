using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using USBAnywhere.Models;
using USBAnywhere.Services.Interfaces;

namespace USBAnywhere.Services;

public sealed record DriverSafetyAdvisory(
    bool IsWin1125H2OrNewer,
    bool HasKnownMdlBugRisk,
    string? WarningMessage,
    bool HasConflictingFilterDriver = false);

/// <summary>
/// Industrial Driver Service - Manage USBIP drivers via Plug-and-Play Utility (pnputil)
/// and native Win32 SetupAPI/newdev.dll device node management.
/// </summary>
public class DriverService : IDriverService
{
    private static readonly string[] KnownConflictingFilterNames = ["VBoxUSBMon", "VBoxUSB"];

    public static DriverSafetyAdvisory EvaluateDriverSafetyAdvisory(string? udeInfContent, Version? osVersion)
        => EvaluateDriverSafetyAdvisory(udeInfContent, osVersion, upperFilters: null);

    public static DriverSafetyAdvisory EvaluateDriverSafetyAdvisory(string? udeInfContent, Version? osVersion, IEnumerable<string>? upperFilters)
    {
        bool is25H2 = osVersion is { Major: >= 10, Build: >= 26200 };
        bool mdlRisk = false;
        if (!string.IsNullOrWhiteSpace(udeInfContent))
        {
            var m = Regex.Match(udeInfContent, @"DriverVer\s*=\s*(\d{2}/\d{2}/\d{4})\s*,\s*([0-9]+\.[0-9]+\.[0-9]+\.[0-9]+)", RegexOptions.IgnoreCase);
            if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, "MM/dd/yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var drvDate))
            {
                if (drvDate < new DateTime(2026, 9, 22))
                    mdlRisk = true;
            }
        }

        var conflictingFilters = new List<string>();
        if (upperFilters != null)
        {
            foreach (var f in upperFilters)
            {
                if (string.IsNullOrWhiteSpace(f)) continue;
                var trimmed = f.Trim();
                if (KnownConflictingFilterNames.Any(k => string.Equals(k, trimmed, StringComparison.OrdinalIgnoreCase)) &&
                    !conflictingFilters.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
                {
                    conflictingFilters.Add(trimmed);
                }
            }
        }
        bool hasConflict = conflictingFilters.Count > 0;

        var parts = new List<string>();
        if (is25H2)
            parts.Add("Windows 11 25H2+ detected: use clean PnP installation and avoid forced third-party driver overrides.");
        if (mdlRisk)
            parts.Add("Bundled usbip2_ude.inf predates 09/22/2026: verify MDL completion fix against PFN_LIST_CORRUPT (0x4E).");
        if (hasConflict)
            parts.Add($"Third-party USB filter detected ({string.Join(", ", conflictingFilters)}): if local or remote USB devices stall, temporarily test without the conflicting filter.");

        return new DriverSafetyAdvisory(is25H2, mdlRisk, parts.Count > 0 ? string.Join(" ", parts) : null, hasConflict);
    }
    internal const string UdeHardwareId = "ROOT\\USBIP_WIN2\\UDE";
    private const string UsbClassRegistryPath = @"SYSTEM\CurrentControlSet\Control\Class\{36fc9e60-c465-11cf-8056-444553540000}";
    private const string FilterServiceRegistryPath = @"SYSTEM\CurrentControlSet\Services\usbip2_filter";
    private const string UsbRootHub30EnumPath = @"SYSTEM\CurrentControlSet\Enum\USB\ROOT_HUB30";
    private const string FilterDriverName = "usbip2_filter";
    private static readonly string PnputilPath = GetSystemPnputilPath();

    /// <summary>
    /// Pure helper to strip usbip2_filter from a Registry REG_MULTI_SZ UpperFilters array
    /// while preserving all other system filter drivers (e.g. TsUsbFlt, usbfilter).
    /// Prevents loss of local USB input devices or INACCESSIBLE_BOOT_DEVICE on driver removal.
    /// </summary>
    public static string[] RemoveFilterFromMultiString(string[]? currentFilters, string filterToRemove = FilterDriverName)
    {
        if (currentFilters == null || currentFilters.Length == 0)
            return Array.Empty<string>();

        return currentFilters
            .Where(f => !string.IsNullOrWhiteSpace(f) &&
                        !string.Equals(f.Trim(), filterToRemove, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    /// <summary>
    /// Strips a driver filter entry from a UTF-16LE NUL-separated PnP property blob
    /// (e.g. "*Upper\0usbip2_filter\0\0" under Enum\USB\ROOT_HUB30\*\Properties\{a193307d-...}\0002).
    /// Returns null when the blob is empty or does not contain the filter.
    /// </summary>
    public static byte[]? StripFilterFromUtf16PropertyBlob(byte[]? blob, string filterName)
    {
        if (blob == null || blob.Length < 2 || string.IsNullOrWhiteSpace(filterName))
            return null;

        string decoded = System.Text.Encoding.Unicode.GetString(blob);
        var tokens = decoded.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var kept = new List<string>(tokens.Length);
        bool removed = false;

        foreach (string token in tokens)
        {
            if (string.Equals(token.Trim(), filterName, StringComparison.OrdinalIgnoreCase))
            {
                removed = true;
                continue;
            }
            kept.Add(token);
        }

        if (!removed)
            return null;

        if (kept.Count == 0)
            return new byte[4];

        string rebuilt = string.Join('\0', kept) + "\0\0";
        return System.Text.Encoding.Unicode.GetBytes(rebuilt);
    }

    /// <summary>
    /// Detects if Windows is running as Windows To Go / Portable USB-booted OS.
    /// Installing usbip2_filter (StartType=3 DEMAND_START, ErrorControl=2 SEVERE on USB\ROOT_HUB30)
    /// on a USB-booted Windows installation causes INACCESSIBLE_BOOT_DEVICE at next boot.
    /// </summary>
    public static bool IsPortableOperatingSystem()
    {
        try
        {
            using var controlKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control", writable: false);
            if (controlKey?.GetValue("PortableOperatingSystem") is int portableVal && portableVal != 0)
            {
                return true;
            }
        }
        catch
        {
            // Non-fatal if registry read is restricted
        }
        return false;
    }

    public static string? ResolveServiceImagePath(string? rawImagePath, string windowsDir)
    {
        if (string.IsNullOrWhiteSpace(rawImagePath))
            return null;

        string trimmed = rawImagePath.Trim().Trim('"');
        if (trimmed.StartsWith(@"\??\", StringComparison.Ordinal))
            trimmed = trimmed[4..];

        string winRoot = windowsDir.TrimEnd('\\');
        if (trimmed.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase))
            return winRoot + @"\" + trimmed[@"\SystemRoot\".Length..];

        if (!Path.IsPathRooted(trimmed))
            return Path.Combine(winRoot, trimmed);

        return trimmed;
    }

    public static bool EvaluateNeedsDriverUpdate(
        bool bundledUdePresent,
        bool installedUdePresent,
        bool udeMatches,
        bool isPortableOs,
        bool bundledFilterPresent,
        bool installedFilterPresent,
        bool filterMatches,
        bool upgradeOnly)
    {
        if (!bundledUdePresent) return false;
        if (!installedUdePresent) return !upgradeOnly;
        if (!udeMatches) return true;
        if (!isPortableOs && bundledFilterPresent && installedFilterPresent && !filterMatches) return true;
        return false;
    }

    public static bool NeedsDriverUpdate(string driversDir, bool upgradeOnly = false)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(driversDir) || !Directory.Exists(driversDir))
            return false;

        string bundledUde = Path.Combine(driversDir, "usbip2_ude.sys");
        string bundledFilter = Path.Combine(driversDir, "usbip2_filter.sys");
        bool bundledUdePresent = File.Exists(bundledUde);
        bool bundledFilterPresent = File.Exists(bundledFilter);
        if (!bundledUdePresent)
            return false;

        string windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string? installedUdePath = TryReadServiceDriverPath("usbip2_ude", windowsDir);
        bool installedUdePresent = !string.IsNullOrEmpty(installedUdePath) && File.Exists(installedUdePath);
        bool udeMatches = installedUdePresent && FilesEqualSha256(bundledUde, installedUdePath!);

        string? installedFilterPath = TryReadServiceDriverPath(FilterDriverName, windowsDir);
        bool installedFilterPresent = !string.IsNullOrEmpty(installedFilterPath) && File.Exists(installedFilterPath);
        bool filterMatches = installedFilterPresent && bundledFilterPresent && FilesEqualSha256(bundledFilter, installedFilterPath!);

        return EvaluateNeedsDriverUpdate(
            bundledUdePresent,
            installedUdePresent,
            udeMatches,
            IsPortableOperatingSystem(),
            bundledFilterPresent,
            installedFilterPresent,
            filterMatches,
            upgradeOnly);
    }

    private static string? TryReadServiceDriverPath(string serviceName, string windowsDir)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}", writable: false);
            return ResolveServiceImagePath(key?.GetValue("ImagePath") as string, windowsDir);
        }
        catch
        {
            return null;
        }
    }

    private static bool FilesEqualSha256(string pathA, string pathB)
    {
        try
        {
            using var sha = SHA256.Create();
            using var sa = File.OpenRead(pathA);
            using var sb = File.OpenRead(pathB);
            byte[] ha = sha.ComputeHash(sa);
            byte[] hb = sha.ComputeHash(sb);
            return CryptographicOperations.FixedTimeEquals(ha, hb);
        }
        catch
        {
            return false;
        }
    }

    private void SanitizeUsbFilterBeforeUninstall()
    {
        try
        {
            // 1. Disarm SERVICE_ERROR_SEVERE (2) -> SERVICE_ERROR_IGNORE (0) on usbip2_filter service
            using (var svcKey = Registry.LocalMachine.OpenSubKey(FilterServiceRegistryPath, writable: true))
            {
                if (svcKey != null)
                {
                    svcKey.SetValue("ErrorControl", 0, RegistryValueKind.DWord);
                    _logger.LogInformation("Desarmado ErrorControl=0 en servicio usbip2_filter antes de desinstalar.");
                }
            }

            // 2. Clean UpperFilters in USB Class key {36fc9e60-c465-11cf-8056-444553540000}
            using (var usbClassKey = Registry.LocalMachine.OpenSubKey(UsbClassRegistryPath, writable: true))
            {
                if (usbClassKey?.GetValue("UpperFilters") is string[] upperFilters)
                {
                    var cleaned = RemoveFilterFromMultiString(upperFilters, FilterDriverName);
                    if (cleaned.Length != upperFilters.Length)
                    {
                        if (cleaned.Length == 0)
                            usbClassKey.DeleteValue("UpperFilters", throwOnMissingValue: false);
                        else
                            usbClassKey.SetValue("UpperFilters", cleaned, RegistryValueKind.MultiString);

                        _logger.LogInformation("Limpiada entrada {Filter} de USB Class UpperFilters.", FilterDriverName);
                    }
                }
            }

            // 3. Clean UpperFilters on Enum\USB\ROOT_HUB30 instances if orphaned
            using (var rootHubKey = Registry.LocalMachine.OpenSubKey(UsbRootHub30EnumPath, writable: false))
            {
                if (rootHubKey != null)
                {
                    foreach (var subKeyName in rootHubKey.GetSubKeyNames())
                    {
                        try
                        {
                            using var instKey = rootHubKey.OpenSubKey(subKeyName, writable: true);
                            if (instKey?.GetValue("UpperFilters") is string[] instFilters)
                            {
                                var cleaned = RemoveFilterFromMultiString(instFilters, FilterDriverName);
                                if (cleaned.Length != instFilters.Length)
                                {
                                    if (cleaned.Length == 0)
                                        instKey.DeleteValue("UpperFilters", throwOnMissingValue: false);
                                    else
                                        instKey.SetValue("UpperFilters", cleaned, RegistryValueKind.MultiString);
                                }
                            }

                            using var filtersKey = instKey?.OpenSubKey("Filters", writable: true);
                            if (filtersKey != null)
                            {
                                foreach (var valName in filtersKey.GetValueNames())
                                {
                                    if (filtersKey.GetValue(valName) is string[] fVals)
                                    {
                                        var cleaned = RemoveFilterFromMultiString(fVals, FilterDriverName);
                                        if (cleaned.Length != fVals.Length)
                                        {
                                            if (cleaned.Length == 0)
                                                filtersKey.DeleteValue(valName, throwOnMissingValue: false);
                                            else
                                                filtersKey.SetValue(valName, cleaned, RegistryValueKind.MultiString);
                                        }
                                    }
                                }
                            }

                            try
                            {
                                using var propKey = instKey?.OpenSubKey(@"Properties\{a193307d-1245-46d3-be67-d8128670e09b}\0002", writable: true);
                                var rawProp = propKey?.GetValue("");
                                if (rawProp is byte[] blob)
                                {
                                    var updatedBlob = StripFilterFromUtf16PropertyBlob(blob, FilterDriverName);
                                    if (updatedBlob != null)
                                        propKey!.SetValue("", updatedBlob, RegistryValueKind.Binary);
                                }
                                else if (rawProp is string[] strProp)
                                {
                                    var cleaned = RemoveFilterFromMultiString(strProp, FilterDriverName);
                                    if (cleaned.Length != strProp.Length)
                                        propKey!.SetValue("", cleaned, RegistryValueKind.MultiString);
                                }
                            }
                            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[DriverService.cs Properties] {ex.Message}"); }
                        }
                        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[DriverService.cs] {ex.Message}"); }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Aviso no fatal al sanitizar registro de filtros USB antes de desinstalar.");
        }
    }

    private static string GetSystemPnputilPath()
    {
        var sysPath = Path.Combine(Environment.SystemDirectory, "pnputil.exe");
        return File.Exists(sysPath) ? sysPath : "pnputil";
    }

    private readonly IEnvironmentService _envService;
    private readonly ILogger<DriverService> _logger;

    public DriverService(IEnvironmentService envService, ILogger<DriverService> logger)
    {
        _envService = envService;
        _logger = logger;
    }

    public string GetDriverStatus()
    {
        var status = CheckInternalStatus();
        return status.Status;
    }

    public async Task<bool> IsDriverInstalledAsync()
    {
        return await Task.Run(() => CheckInternalStatus().Installed);
    }

    public async Task<bool> InstallDriverAsync()
    {
        var result = await InstallInternalAsync();
        return result.Success;
    }

    public async Task<bool> UninstallDriverAsync()
    {
        var result = await UninstallInternalAsync();
        return result.Success;
    }

    private DriverStatus CheckInternalStatus()
    {
        try
        {
            _logger.LogInformation("Verificando estado activo del driver USB/IP...");

            // 1. Check active connected USB devices: look for USBip 3.X Emulated Host Controller or ROOT\USBIP_WIN2
            var devInfo = new ProcessStartInfo
            {
                FileName = PnputilPath,
                Arguments = "/enum-devices /class USB /connected",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var devProc = Process.Start(devInfo);
            if (devProc != null)
            {
                var devTask = devProc.StandardOutput.ReadToEndAsync();
                if (devProc.WaitForExit(10000))
                {
                    var devOut = devTask.GetAwaiter().GetResult();
                    bool isDeviceActive = Regex.IsMatch(devOut, @"USBip\s+3\.X\s+Emulated\s+Host\s+Controller|ROOT\\USBIP_WIN2", RegexOptions.IgnoreCase);
                    if (isDeviceActive)
                    {
                        _logger.LogDebug("Dispositivo emulador USB/IP detectado y activo en el árbol PnP.");
                        return new DriverStatus { Installed = true, Status = "INSTALADO" };
                    }
                }
                else
                {
                    try { devProc.Kill(true); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[DriverService.cs] {ex.Message}"); }
                }
            }

            // 2. Check DriverStore: look if driver package is at least staged
            var drvInfo = new ProcessStartInfo
            {
                FileName = PnputilPath,
                Arguments = "/enum-drivers",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var drvProc = Process.Start(drvInfo);
            if (drvProc != null)
            {
                var drvTask = drvProc.StandardOutput.ReadToEndAsync();
                if (drvProc.WaitForExit(10000))
                {
                    var drvOut = drvTask.GetAwaiter().GetResult();
                    bool isStaged = Regex.IsMatch(drvOut, @"usbip2_ude|usbip_vhci|usbip-win|USBIP-WIN2", RegexOptions.IgnoreCase);
                    if (isStaged)
                    {
                        _logger.LogWarning("Drivers presentes en DriverStore pero dispositivo UDE no instanciado.");
                        return new DriverStatus { Installed = false, Status = "NO_INSTANCIADO" };
                    }
                }
                else
                {
                    try { drvProc.Kill(true); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[DriverService.cs] {ex.Message}"); }
                }
            }

            return new DriverStatus { Installed = false, Status = "FALTANTE" };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en CheckInternalStatus");
            return new DriverStatus { Installed = false, Status = $"Error: {ex.Message}" };
        }
    }

    private async Task<OperationResult> InstallInternalAsync(IProgress<string>? progress = null)
    {
        try
        {
            _logger.LogInformation("Iniciando secuencia de instalación de drivers USB/IP...");
            progress?.Report("Iniciando instalación de drivers...");

            var driverDir = _envService.DriversPath;
            if (!Directory.Exists(driverDir))
            {
                _logger.LogError("Directorio de drivers NO detectado: {Dir}", driverDir);
                return new OperationResult { Success = false, Error = "Directorio de drivers no detectado." };
            }

            // 1. Install UDE driver FIRST so a UDE failure never leaves usbip2_filter stranded on local USB ports
            var udeInf = Path.Combine(driverDir, "usbip2_ude.inf");
            if (File.Exists(udeInf))
            {
                try
                {
                    var advisory = EvaluateDriverSafetyAdvisory(File.ReadAllText(udeInf), Environment.OSVersion.Version);
                    if (!string.IsNullOrWhiteSpace(advisory.WarningMessage))
                        _logger.LogWarning("{Advisory}", advisory.WarningMessage);
                }
                catch { }
                progress?.Report("Instalando controlador emulado USB/IP (UDE)...");
                _logger.LogInformation("Instalando controlador UDE: {Inf}", udeInf);

                // Clean up any previous UDE node first to prevent duplicate virtual host controllers in Device Manager
                _logger.LogInformation("Limpiando nodos UDE previos antes de instanciar...");
                await Task.Run(() => NativeDevnodeInstaller.RemoveRootDeviceNodes(UdeHardwareId));

                _logger.LogInformation("Creando nodo de dispositivo UDE con SetupAPI nativo...");
                var nativeRes = await Task.Run(() => NativeDevnodeInstaller.InstallRootDeviceNode(udeInf, UdeHardwareId));
                if (!nativeRes.Success)
                {
                    _logger.LogWarning("Instalación nativa UDE falló (Win32 {Err}): {Msg}. Intentando fallback pnputil...", nativeRes.Win32Error, nativeRes.ErrorMessage);
                    var udeRes = await RunProcessAsync(PnputilPath, $"/add-driver \"{udeInf}\" /install");
                    if (!udeRes.Success && udeRes.Error != "Reinicio requerido")
                    {
                        return udeRes;
                    }

                    // pnputil only stages the package; retry native devnode creation so we never falsely report success.
                    var retryRes = await Task.Run(() => NativeDevnodeInstaller.InstallRootDeviceNode(udeInf, UdeHardwareId));
                    if (!retryRes.Success)
                    {
                        return OperationResult.Fail(
                            retryRes.ErrorMessage ?? "El paquete UDE se registró pero no se pudo crear el nodo ROOT\\USBIP_WIN2\\UDE.");
                    }
                }
            }
            else
            {
                _logger.LogError("Archivo de controlador requerido no encontrado: {Inf}", udeInf);
                return OperationResult.Fail("Archivo de controlador usbip2_ude.inf no encontrado.");
            }

            // 2. Install filter driver second if present (unless running Windows To Go / Portable USB OS)
            var filterInf = Path.Combine(driverDir, "usbip2_filter.inf");
            if (File.Exists(filterInf))
            {
                if (IsPortableOperatingSystem())
                {
                    _logger.LogWarning("Detectado Windows To Go / PortableOperatingSystem=1. Se omite usbip2_filter.inf para prevenir BSOD INACCESSIBLE_BOOT_DEVICE.");
                    progress?.Report("Omitiendo usbip2_filter en Windows To Go (protección de arranque USB)...");
                }
                else
                {
                    progress?.Report("Instalando filtro de drivers USB/IP (usbip2_filter)...");
                    _logger.LogInformation("Instalando driver de filtro: {Inf}", filterInf);
                    var filterRes = await RunProcessAsync(PnputilPath, $"/add-driver \"{filterInf}\" /install");
                    if (!filterRes.Success && filterRes.Error != "Reinicio requerido")
                    {
                        _logger.LogWarning("Aviso en usbip2_filter: {Err}", filterRes.Error);
                    }
                }
            }

            _logger.LogInformation("Secuencia de instalación completada exitosamente.");
            progress?.Report("Instalación completada exitosamente.");
            return new OperationResult { Success = true };
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "Excepción fatal durante InstallDriverAsync");
            return new OperationResult { Success = false, Error = ex.Message };
        }
    }

    private async Task<OperationResult> UninstallInternalAsync(IProgress<string>? progress = null)
    {
        try
        {
            _logger.LogInformation("Iniciando remoción de drivers USB/IP.");
            progress?.Report("Removiendo dispositivos virtuales...");

            // 1. Remove UDE virtual device node first
            _logger.LogInformation("Removiendo nodo UDE con SetupAPI nativo...");
            await Task.Run(() => NativeDevnodeInstaller.RemoveRootDeviceNodes(UdeHardwareId));

            // 1.5. Sanitize USB Class UpperFilters and disarm ErrorControl on usbip2_filter BEFORE pnputil removal
            // to prevent dead local USB ports (missing UDE class key) or INACCESSIBLE_BOOT_DEVICE
            SanitizeUsbFilterBeforeUninstall();

            // 2. Enumerate installed driver packages from DriverStore
            progress?.Report("Enumerando drivers en DriverStore...");
            var enumResult = await RunProcessAsync(PnputilPath, "/enum-drivers");
            if (!enumResult.Success)
            {
                _logger.LogError("Error al iniciar enumeración de drivers: {Error}", enumResult.Error);
                return new OperationResult { Success = false, Error = "Error al enumerar drivers." };
            }

            var output = enumResult.Message ?? string.Empty;
            var usbipDrivers = ExtractPublishedNames(output);

            if (!usbipDrivers.Any())
            {
                _logger.LogInformation("No se encontraron drivers USBIP para remover en DriverStore.");
                progress?.Report("No hay drivers de USBIP para remover.");
                return new OperationResult { Success = true, Message = output };
            }

            _logger.LogInformation("Detectados {Count} drivers para remoción: {Drivers}", usbipDrivers.Count, string.Join(", ", usbipDrivers));

            foreach (var driver in usbipDrivers)
            {
                progress?.Report($"Removiendo {driver}...");
                _logger.LogInformation("Ejecutando delete-driver /uninstall para {Driver}", driver);
                var result = await RunProcessAsync(PnputilPath, $"/delete-driver {driver} /uninstall");
                if (!result.Success)
                {
                    _logger.LogInformation("Reintentando delete-driver /force para {Driver}", driver);
                    result = await RunProcessAsync(PnputilPath, $"/delete-driver {driver} /force");
                    if (!result.Success)
                    {
                        _logger.LogWarning("Aviso al remover {Driver}: {Error}", driver, result.Error);
                    }
                }
            }

            // Re-run sanitization after pnputil removal in case pnputil left a stale UpperFilters reference
            SanitizeUsbFilterBeforeUninstall();

            _logger.LogInformation("Secuencia de desinstalación finalizada.");
            progress?.Report("Drivers removidos.");
            return new OperationResult { Success = true, Message = output };
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "Excepción fatal durante UninstallDriverAsync");
            return new OperationResult { Success = false, Error = ex.Message };
        }
    }

    private List<string> ExtractPublishedNames(string output)
    {
        var names = new List<string>();
        var blocks = Regex.Split(output, @"\r?\n\r?\n");

        foreach (var block in blocks)
        {
            if (block.Contains("usbip2_ude.inf", StringComparison.OrdinalIgnoreCase) ||
                block.Contains("usbip2_filter.inf", StringComparison.OrdinalIgnoreCase))
            {
                var match = Regex.Match(block, @"oem\d+\.inf", RegexOptions.IgnoreCase);
                if (match.Success && !names.Contains(match.Value))
                {
                    names.Add(match.Value);
                }
            }
        }
        return names;
    }

    private async Task<OperationResult> RunProcessAsync(string fileName, string arguments)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        try
        {
            using var process = Process.Start(psi);
            if (process == null)
                return new OperationResult { Success = false, Error = $"Error al iniciar {fileName}" };

            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try
            {
                await process.WaitForExitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[DriverService.cs] {ex.Message}"); }
                return new OperationResult { Success = false, Error = $"Timeout ejecutando {fileName}" };
            }

            await Task.WhenAll(outputTask, errorTask);
            var output = outputTask.Result;
            var error = errorTask.Result;

            if (process.ExitCode != 0)
            {
                if (process.ExitCode == 3010)
                {
                    _logger.LogWarning("Operación exitosa, pero se requiere REINICIO (ExitCode 3010).");
                    return new OperationResult { Success = true, Error = "Reinicio requerido" };
                }
                return new OperationResult { Success = false, Error = string.IsNullOrWhiteSpace(error) ? output : error };
            }

            return new OperationResult { Success = true, Message = output };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error ejecutando {File} {Args}", fileName, arguments);
            return new OperationResult { Success = false, Error = ex.Message };
        }
    }
}
