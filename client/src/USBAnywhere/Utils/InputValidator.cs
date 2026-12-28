// USBAnywhere - github.com/oscarlosu-lab/USBAnywhere
// (c) 2025-2026 SnakeFoxu (OscarLosu) - GPL v3

using System.Globalization;
using System.Net;
using System.Net.Sockets;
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

    // USB bus id, e.g. "3-1", "1-2.4", "usbip-vudc.0"
    private static readonly Regex BusIdRegex = new(
        @"^(?:[0-9]{1,4}(?:-[0-9]{1,4})*(?:\.[0-9]{1,4})*|usbip-vudc\.[0-9]{1,3})$",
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

    public const int DefaultUsbipPort = 3240;

    /// <summary>IPv4/IPv6 literal or RFC-1123 hostname (never starting with '-').</summary>
    public static bool IsValidHost(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Contains('%')) return false;
        if (IPAddress.TryParse(value, out _)) return !value.StartsWith('-');
        return HostRegex.IsMatch(value);
    }

    public static bool IsValidTcpPort(int port) => port is >= 1 and <= 65535;

    /// <summary>
    /// Parses "host", "host:port", bare IPv6, or "[ipv6]:port" (never allowing leading '-' or zone IDs).
    /// </summary>
    public static bool TryParseHostAndPort(string? value, out string host, out int port, int defaultPort = DefaultUsbipPort)
    {
        host = string.Empty;
        port = defaultPort;
        if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Contains('%') || value.StartsWith('-'))
            return false;

        if (value.StartsWith('['))
        {
            int closeIdx = value.IndexOf(']');
            if (closeIdx <= 1) return false;
            string inner = value[1..closeIdx];
            if (!IPAddress.TryParse(inner, out var ip6) || ip6.AddressFamily != AddressFamily.InterNetworkV6)
                return false;

            if (closeIdx == value.Length - 1)
            {
                host = inner;
                port = defaultPort;
                return true;
            }

            if (value[closeIdx + 1] != ':') return false;
            string portText = value[(closeIdx + 2)..];
            if (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out int parsedPort) || !IsValidTcpPort(parsedPort))
                return false;

            host = inner;
            port = parsedPort;
            return true;
        }

        // Bare IPv6 literal (no port)
        if (IPAddress.TryParse(value, out var bareIp) && bareIp.AddressFamily == AddressFamily.InterNetworkV6)
        {
            host = value;
            port = defaultPort;
            return true;
        }

        int colonIdx = value.IndexOf(':');
        if (colonIdx < 0)
        {
            if (!IsValidHost(value)) return false;
            host = value;
            port = defaultPort;
            return true;
        }

        // Reject ambiguous multiple colons outside brackets
        if (value.IndexOf(':', colonIdx + 1) >= 0)
            return false;

        string left = value[..colonIdx];
        string right = value[(colonIdx + 1)..];
        if (!IsValidHost(left)) return false;
        if (!int.TryParse(right, NumberStyles.None, CultureInfo.InvariantCulture, out int p) || !IsValidTcpPort(p))
            return false;

        host = left;
        port = p;
        return true;
    }

    public static bool IsValidHostOrHostPort(string? value) =>
        TryParseHostAndPort(value, out _, out _);

    public static string FormatHostPort(string host, int port, int defaultPort = DefaultUsbipPort)
    {
        var cleanHost = (host ?? string.Empty).Trim();
        if (cleanHost.StartsWith('[') && cleanHost.EndsWith(']') && cleanHost.Length > 2)
            cleanHost = cleanHost[1..^1];

        if (port == defaultPort || !IsValidTcpPort(port))
            return cleanHost;

        return cleanHost.Contains(':') ? $"[{cleanHost}]:{port}" : $"{cleanHost}:{port}";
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
        IsValidHostOrHostPort(value) || IsValidMacAddress(value);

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
