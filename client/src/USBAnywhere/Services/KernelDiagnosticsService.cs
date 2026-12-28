// USBAnywhere - Kernel WPP/ETW Tracing & Diagnostic Bundle Service
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

using USBAnywhere.Models;

namespace USBAnywhere.Services;

public static class KernelDiagnosticsService
{
    public const string UdeTraceProviderGuid = "{ed18c9c5-8322-48ae-bf78-d01d898a1562}";
    public const string FilterTraceProviderGuid = "{90c336ed-69fb-43d6-b800-1552d72d200b}";

    public static string GetDefaultDiagnosticZipPath(string? preferredDirectory = null)
    {
        string? dir = !string.IsNullOrWhiteSpace(preferredDirectory) ? preferredDirectory : null;
        if (string.IsNullOrWhiteSpace(dir))
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            dir = !string.IsNullOrWhiteSpace(desktop) && Directory.Exists(desktop)
                ? desktop
                : Path.GetTempPath();
        }
        return Path.Combine(dir, $"USBAnywhere_Diagnostics_{DateTime.Now:yyyyMMdd_HHmmss}.zip");
    }

    public static string ExportDiagnosticBundle(
        string? outputZipPath = null,
        IEnumerable<string>? recentUiLogs = null,
        string? driverStatusText = null,
        IReadOnlyList<ConnectedDevice>? connectedDevices = null,
        IReadOnlyList<VhciPersistentDevice>? persistentDevices = null,
        string? logsDirectory = null,
        string? appVersion = null,
        bool? isPortableMode = null,
        IEnumerable<string>? extraSummaryLines = null)
    {
        string targetZip = string.IsNullOrWhiteSpace(outputZipPath)
            ? GetDefaultDiagnosticZipPath()
            : outputZipPath;

        string? parentDir = Path.GetDirectoryName(targetZip);
        if (!string.IsNullOrEmpty(parentDir))
            Directory.CreateDirectory(parentDir);

        string staging = Path.Combine(Path.GetTempPath(), $"USBAnywhere_diag_{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);

        try
        {
            var sb = new StringBuilder();
            string resolvedVersion = string.IsNullOrWhiteSpace(appVersion)
                ? (typeof(KernelDiagnosticsService).Assembly.GetName().Version?.ToString(3) ?? "unknown")
                : appVersion;
            string modeLabel = isPortableMode switch
            {
                true => "Portable",
                false => "Installed",
                null => "Unknown"
            };
            string resolvedLogsDir = !string.IsNullOrWhiteSpace(logsDirectory)
                ? logsDirectory
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "USBAnywhere", "logs");

            sb.AppendLine($"=== USBAnywhere Diagnostic Report ({DateTimeOffset.Now:O}) ===");
            sb.AppendLine($"Version: {resolvedVersion}");
            sb.AppendLine($"Mode: {modeLabel}");
            sb.AppendLine($"OS: {Environment.OSVersion} ({(Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit")})");
            sb.AppendLine($"Logs Directory: {RedactSensitiveText(resolvedLogsDir)}");
            sb.AppendLine($"Driver Status: {RedactSensitiveText(driverStatusText ?? "unknown")}");

            var hub = KernelConfigService.GetVirtualHubPortSettings();
            sb.AppendLine($"Virtual Hub Ports: USB 2.0={hub.Usb20Ports}, USB 3.0={hub.Usb30Ports}");

            sb.AppendLine($"Connected Devices: {connectedDevices?.Count ?? 0}");
            if (connectedDevices != null)
            {
                foreach (var d in connectedDevices)
                    sb.AppendLine($"  Port {d.Port}: {RedactSensitiveText(d.ServerIP)} / {d.BusId} ({d.VendorId}:{d.ProductId}) Serial='{MaskSerial(d.Serial)}' {RedactSensitiveText(d.Description)}");
            }

            sb.AppendLine($"Kernel Persistent Devices: {persistentDevices?.Count ?? 0}");
            if (persistentDevices != null)
            {
                foreach (var p in persistentDevices)
                    sb.AppendLine($"  {RedactSensitiveText(p.Host)}:{p.Service} {p.BusId} Serial='{MaskSerial(p.Serial)}' Mode={p.ReceiveMode} Once={p.AttachOnce}");
            }

            if (extraSummaryLines != null)
            {
                sb.AppendLine("Extra Diagnostics:");
                foreach (string line in extraSummaryLines)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                        sb.AppendLine($"  {RedactSensitiveText(line)}");
                }
            }

            if (recentUiLogs != null)
            {
                var redactedUi = recentUiLogs.Select(RedactSensitiveText);
                File.WriteAllText(Path.Combine(staging, "ui_activity.log"), string.Join(Environment.NewLine, redactedUi), new UTF8Encoding(false));
            }

            var includedLogs = new List<string>();
            var copyWarnings = new List<string>();
            if (Directory.Exists(resolvedLogsDir))
            {
                foreach (string logFile in Directory.GetFiles(resolvedLogsDir, "*.log").OrderByDescending(File.GetLastWriteTimeUtc).Take(3))
                {
                    string fileName = Path.GetFileName(logFile);
                    try
                    {
                        CopyFileSharedRedacted(logFile, Path.Combine(staging, fileName));
                        includedLogs.Add(fileName);
                    }
                    catch (Exception ex)
                    {
                        copyWarnings.Add($"{fileName}: {RedactSensitiveText(ex.Message)}");
                    }
                }
            }

            sb.AppendLine($"Included Log Files: {(includedLogs.Count > 0 ? string.Join(", ", includedLogs) : "none")}");
            if (copyWarnings.Count > 0)
            {
                sb.AppendLine("Log Copy Warnings:");
                foreach (string w in copyWarnings)
                    sb.AppendLine($"  {w}");
            }

            File.WriteAllText(Path.Combine(staging, "summary.txt"), sb.ToString(), new UTF8Encoding(false));
            File.WriteAllText(
                Path.Combine(staging, "hardware_fingerprint.json"),
                BuildHardwareFingerprintJson(resolvedVersion, connectedDevices, persistentDevices),
                new UTF8Encoding(false));

            if (File.Exists(targetZip))
                File.Delete(targetZip);
            ZipFile.CreateFromDirectory(staging, targetZip);
            return targetZip;
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); } catch { }
        }
    }

    public static string BuildHardwareFingerprintJson(
        string appVersion,
        IReadOnlyList<ConnectedDevice>? connectedDevices,
        IReadOnlyList<VhciPersistentDevice>? persistentDevices,
        DriverSafetyAdvisory? driverAdvisory = null)
    {
        var devices = new List<object>();
        if (connectedDevices != null)
        {
            foreach (var d in connectedDevices)
            {
                string vidPid = (!string.IsNullOrWhiteSpace(d.VendorId) && !string.IsNullOrWhiteSpace(d.ProductId))
                    ? $"{d.VendorId.Trim().ToLowerInvariant()}:{d.ProductId.Trim().ToLowerInvariant()}"
                    : string.Empty;
                var quirk = UsbQuirkDatabase.Resolve(vidPid, d.Description);
                devices.Add(new
                {
                    vid_pid = vidPid,
                    has_serial = !string.IsNullOrWhiteSpace(d.Serial),
                    receive_mode = quirk.ForceLowLatency ? "low-latency" : "zero-copy",
                    matched_quirk_id = quirk.MatchedQuirkId,
                    force_low_latency = quirk.ForceLowLatency,
                    no_prebind_reset = quirk.NoPrebindReset,
                    post_attach_hook = quirk.PostAttachHook
                });
            }
        }

        var payload = new
        {
            schema_version = 1,
            app_version = string.IsNullOrWhiteSpace(appVersion) ? "unknown" : appVersion,
            os_platform = "windows",
            os_build = Environment.OSVersion.Version.Build,
            persistent_count = persistentDevices?.Count ?? 0,
            driver_advisory = driverAdvisory == null
                ? null
                : new
                {
                    is_win11_25h2_or_newer = driverAdvisory.IsWin1125H2OrNewer,
                    has_known_mdl_bug_risk = driverAdvisory.HasKnownMdlBugRisk,
                    has_conflicting_filter_driver = driverAdvisory.HasConflictingFilterDriver
                },
            devices
        };

        return JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
    }

    public static async Task<OperationResult> CaptureKernelEtwSnapshotAsync(string outputEtlBasePath, int durationSeconds = 3, CancellationToken ct = default)
    {
        try
        {
            string logman = Path.Combine(Environment.SystemDirectory, "logman.exe");
            if (!File.Exists(logman))
                return OperationResult.Fail("logman.exe not found on system.");

            string sessionName = $"USBAnywhere_KernelTrace";
            string etlPath = outputEtlBasePath.EndsWith(".etl", StringComparison.OrdinalIgnoreCase)
                ? outputEtlBasePath
                : outputEtlBasePath + ".etl";

            await RunProcessAsync(logman, new[] { "stop", sessionName, "-ets" }, 3000, ct);
            var start = await RunProcessAsync(logman, new[] { "create", "trace", sessionName, "-p", UdeTraceProviderGuid, "0xF", "5", "-o", etlPath, "-ets" }, 5000, ct);
            if (start.ExitCode != 0)
                return OperationResult.Fail($"Unable to start ETW session (Administrator privileges may be required): {start.Error}");

            await RunProcessAsync(logman, new[] { "update", sessionName, "-p", FilterTraceProviderGuid, "0x3", "5", "-ets" }, 3000, ct);
            await Task.Delay(Math.Clamp(durationSeconds, 1, 15) * 1000, ct);
            await RunProcessAsync(logman, new[] { "stop", sessionName, "-ets" }, 5000, ct);

            return File.Exists(etlPath)
                ? OperationResult.Ok(etlPath)
                : OperationResult.Fail("ETW trace file was not created.");
        }
        catch (Exception ex)
        {
            return OperationResult.Fail(ex.Message);
        }
    }

    private static async Task<(int ExitCode, string Error)> RunProcessAsync(string exe, string[] args, int timeoutMs, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (string a in args)
            psi.ArgumentList.Add(a);

        using var proc = Process.Start(psi);
        if (proc == null)
            return (-1, "Failed to start process.");

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeoutMs);
        string err = await proc.StandardError.ReadToEndAsync(timeoutCts.Token);
        await proc.WaitForExitAsync(timeoutCts.Token);
        return (proc.ExitCode, err.Trim());
    }

    private static void CopyFileSharedRedacted(string sourcePath, string destinationPath)
    {
        using var src = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(src, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        using var dst = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var writer = new StreamWriter(dst, new UTF8Encoding(false));
        string? line;
        while ((line = reader.ReadLine()) != null)
            writer.WriteLine(RedactSensitiveText(line));
    }

    public static string MaskSerial(string? serial)
    {
        if (string.IsNullOrWhiteSpace(serial))
            return string.Empty;

        string s = serial.Trim();
        if (s.Length <= 6)
            return "****";
        if (s.Length <= 11)
            return $"****{s[^2..]}";
        return $"{s[..2]}****{s[^2..]}";
    }

    public static string RedactSensitiveText(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        string text = input;
        text = System.Text.RegularExpressions.Regex.Replace(
            text,
            @"[A-Za-z]:[\\/]+Users[\\/]+[^\\/\r\n""']+",
            @"%USERPROFILE%",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(
            text,
            @"/(?:home|Users)/[^/\s""']+",
            "~");
        text = System.Text.RegularExpressions.Regex.Replace(
            text,
            @"\\\\[A-Za-z0-9._-]+\\[^\s""']+",
            "[UNC_PATH]");
        text = System.Text.RegularExpressions.Regex.Replace(
            text,
            @"\b(?:192\.168\.\d{1,3}\.\d{1,3}|10\.\d{1,3}\.\d{1,3}\.\d{1,3}|172\.(?:1[6-9]|2\d|3[01])\.\d{1,3}\.\d{1,3}|169\.254\.\d{1,3}\.\d{1,3}|100\.(?:6[4-9]|[7-9]\d|1[01]\d|12[0-7])\.\d{1,3}\.\d{1,3})\b",
            "[LAN_IP]");
        text = System.Text.RegularExpressions.Regex.Replace(
            text,
            @"(?i)\b(?:fe80|fc[0-9a-f]{2}|fd[0-9a-f]{2}):[0-9a-f:]+\b",
            "[LAN_IP]");
        text = System.Text.RegularExpressions.Regex.Replace(
            text,
            @"(?i)\b(authorization)(\s*[:=]\s*)(?:(?:bearer|basic|token)\s+)?([^\s,;""']+)",
            "$1$2[REDACTED]");
        text = System.Text.RegularExpressions.Regex.Replace(
            text,
            @"(?i)\b(api[_-]?key|token|secret|password|pin)(\s*[:=]\s*)([^\s,;""']+)",
            "$1$2[REDACTED]");
        text = System.Text.RegularExpressions.Regex.Replace(
            text,
            @"https?://[^\s""']*hook[^\s""']*",
            "[REDACTED_WEBHOOK]",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(
            text,
            @"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b",
            "[EMAIL]");
        text = System.Text.RegularExpressions.Regex.Replace(
            text,
            @"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b",
            "[MAC]");
        return text;
    }

    public static string BuildRedactedMarkdownReport(
        string appName,
        string? appVersion,
        bool isPortableMode,
        string? driverStatusText,
        IReadOnlyList<ConnectedDevice>? connectedDevices,
        IReadOnlyList<VhciPersistentDevice>? persistentDevices,
        IEnumerable<string>? recentUiLogs,
        IEnumerable<string>? extraSummaryLines = null)
    {
        string version = string.IsNullOrWhiteSpace(appVersion)
            ? (typeof(KernelDiagnosticsService).Assembly.GetName().Version?.ToString(3) ?? "unknown")
            : appVersion;

        var sb = new StringBuilder();
        sb.AppendLine($"# {appName} Diagnostic Report");
        sb.AppendLine();
        sb.AppendLine($"- Generated: `{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ssZ}`");
        sb.AppendLine($"- Version: `{version}`");
        sb.AppendLine($"- Mode: `{(isPortableMode ? "Portable" : "Installed")}`");
        sb.AppendLine($"- OS: `{Environment.OSVersion}` (`{(Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit")}`)");
        sb.AppendLine($"- Runtime: `.NET {Environment.Version}`");
        sb.AppendLine();
        sb.AppendLine("## Driver & Virtual Hub");
        sb.AppendLine($"- Status: `{RedactSensitiveText(driverStatusText ?? "unknown")}`");
        try
        {
            var hub = KernelConfigService.GetVirtualHubPortSettings();
            sb.AppendLine($"- Virtual Hub Ports: USB 2.0=`{hub.Usb20Ports}`, USB 3.0=`{hub.Usb30Ports}`");
        }
        catch
        {
            sb.AppendLine("- Virtual Hub Ports: `unavailable`");
        }
        sb.AppendLine();
        sb.AppendLine($"## Connected Devices ({connectedDevices?.Count ?? 0})");
        if (connectedDevices == null || connectedDevices.Count == 0)
        {
            sb.AppendLine("_None_");
        }
        else
        {
            foreach (var d in connectedDevices)
            {
                string masked = MaskSerial(d.Serial);
                string desc = RedactSensitiveText(d.Description);
                string server = RedactSensitiveText(d.ServerIP);
                sb.AppendLine($"- Port `{d.Port}` | `{server}` / `{d.BusId}` | `{d.VendorId}:{d.ProductId}` | Serial: `{(masked.Length > 0 ? masked : "n/a")}` | {desc}");
            }
        }
        sb.AppendLine();
        sb.AppendLine($"## Kernel Persistent Devices ({persistentDevices?.Count ?? 0})");
        if (persistentDevices == null || persistentDevices.Count == 0)
        {
            sb.AppendLine("_None_");
        }
        else
        {
            foreach (var p in persistentDevices)
            {
                string masked = MaskSerial(p.Serial);
                string host = RedactSensitiveText(p.Host);
                sb.AppendLine($"- `{host}:{p.Service}` / `{p.BusId}` | Serial: `{(masked.Length > 0 ? masked : "n/a")}` | Mode=`{p.ReceiveMode}` | Once=`{p.AttachOnce}`");
            }
        }
        if (extraSummaryLines != null)
        {
            var cleanLines = extraSummaryLines
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Select(RedactSensitiveText)
                .ToList();
            if (cleanLines.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("## Configuration Flags");
                foreach (var line in cleanLines)
                    sb.AppendLine($"- {line}");
            }
        }
        sb.AppendLine();
        sb.AppendLine("## Recent Warnings / Activity");
        var tail = (recentUiLogs ?? Enumerable.Empty<string>())
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .TakeLast(15)
            .Select(RedactSensitiveText)
            .ToList();
        if (tail.Count == 0)
        {
            sb.AppendLine("_No recent entries_");
        }
        else
        {
            sb.AppendLine("```text");
            foreach (var line in tail)
                sb.AppendLine(line);
            sb.AppendLine("```");
        }
        return sb.ToString();
    }

    public static string SaveRedactedMarkdownReport(string markdown, string appFilePrefix = "USBAnywhere", string? diagnosticsDirectory = null)
    {
        string dir = !string.IsNullOrWhiteSpace(diagnosticsDirectory)
            ? diagnosticsDirectory
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "USBAnywhere", "diagnostics");
        Directory.CreateDirectory(dir);
        string safePrefix = string.IsNullOrWhiteSpace(appFilePrefix) ? "USBAnywhere" : appFilePrefix.Trim();
        string path = Path.Combine(dir, $"{safePrefix}_Diag_{DateTime.Now:yyyyMMdd_HHmmss}.md");
        File.WriteAllText(path, markdown ?? string.Empty, new UTF8Encoding(false));
        return path;
    }

    public static string BuildGitHubIssueUrl(string repoSlug, string appName, string version, string markdownReport)
    {
        string title = $"[Diagnostics] {appName} v{version}";
        const string footer = "\n\n_(Full masked report was copied to your clipboard — paste below if truncated.)_";
        string body = string.IsNullOrWhiteSpace(markdownReport) ? string.Empty : markdownReport;
        if (body.Length > 950)
        {
            int cut = 950;
            if (char.IsHighSurrogate(body[cut - 1]))
                cut--;
            body = body[..cut];
            if (CountTripleBackticks(body) % 2 == 1)
                body += "\n```";
            body += "...";
        }
        body += footer;

        string url = $"https://github.com/{repoSlug}/issues/new?title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(body)}";
        if (url.Length >= 1900)
        {
            string shortBody = footer.TrimStart();
            url = $"https://github.com/{repoSlug}/issues/new?title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(shortBody)}";
        }
        return url;
    }

    private static int CountTripleBackticks(string text)
    {
        int count = 0;
        int idx = 0;
        while ((idx = text.IndexOf("```", idx, StringComparison.Ordinal)) >= 0)
        {
            count++;
            idx += 3;
        }
        return count;
    }
}
