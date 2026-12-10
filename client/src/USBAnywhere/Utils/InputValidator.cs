// USBAnywhere - github.com/oscarlosu-lab/USBAnywhere
// (c) 2025-2026 SnakeFoxu (OscarLosu) - GPL v3

using System.Net;
using System.Text.RegularExpressions;

namespace USBAnywhere.Utils;

/// <summary>
/// Input validation. Every value that ends up in a process command line
/// MUST pass through here first (the app runs elevated).
/// </summary>
public static class InputValidator
{
    // Hostname labels: alnum, inner hyphens. No leading '-' (prevents option injection).
    private static readonly Regex HostRegex = new(
        @"^(?=.{1,253}$)[A-Za-z0-9]([A-Za-z0-9\-]{0,61}[A-Za-z0-9])?(\.[A-Za-z0-9]([A-Za-z0-9\-]{0,61}[A-Za-z0-9])?)*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // USB bus id, e.g. "3-1", "1-2.4"
    private static readonly Regex BusIdRegex = new(
        @"^[0-9]{1,4}(-[0-9]{1,4})*(\.[0-9]{1,4})*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex PortRegex = new(
        @"^[0-9]{1,3}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex MacAddressRegex = new(
        @"^([0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex VidPidRegex = new(
        @"^(?:vid:pid=)?[0-9A-Fa-f]{4}:[0-9A-Fa-f]{4}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>IPv4/IPv6 literal or RFC-1123 hostname (never starting with '-').</summary>
    public static bool IsValidHost(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Contains('%')) return false;
        if (IPAddress.TryParse(value, out _)) return !value.StartsWith('-');
        return HostRegex.IsMatch(value);
    }

    public static bool IsValidBusId(string? value) =>
        !string.IsNullOrEmpty(value) && BusIdRegex.IsMatch(value);

    public static bool IsValidPort(string? value) =>
        !string.IsNullOrEmpty(value) && PortRegex.IsMatch(value);

    public static bool IsValidMacAddress(string? value) =>
        !string.IsNullOrWhiteSpace(value) && MacAddressRegex.IsMatch(value.Trim());

    public static bool IsValidVidPid(string? value) =>
        !string.IsNullOrWhiteSpace(value) && VidPidRegex.IsMatch(value.Trim());

    public static bool IsValidCliServerTarget(string? value) =>
        IsValidHost(value) || IsValidMacAddress(value);

    public static bool IsValidCliDeviceTarget(string? value) =>
        IsValidBusId(value) || IsValidVidPid(value);

    public static string NormalizeMacAddress(string value) =>
        value.Trim().Replace('-', ':').ToLowerInvariant();

    public static string NormalizeVidPid(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith("vid:pid=", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[8..];
        return trimmed.ToLowerInvariant();
    }

    /// <summary>SSH user name (POSIX-ish): must not start with '-'.</summary>
    public static bool IsValidSshUser(string? value) =>
        !string.IsNullOrEmpty(value) && Regex.IsMatch(value, @"^[A-Za-z0-9_][A-Za-z0-9_\-\.]{0,31}$");

    /// <summary>
    /// Escapes CR/LF so a user-supplied value cannot forge extra log lines.
    /// Display only: never use the result for validation or command lines.
    /// </summary>
    public static string ForLog(string? value) =>
        value is null ? string.Empty : value.Replace("\r", "\\r").Replace("\n", "\\n");
}
