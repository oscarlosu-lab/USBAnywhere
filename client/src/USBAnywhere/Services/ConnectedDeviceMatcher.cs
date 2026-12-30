using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using USBAnywhere.Models;

namespace USBAnywhere.Services;

/// <summary>
/// Resolves connected-device matches across hub nodes, favorites, and live VHCI port entries,
/// even when a server is referenced by hostname vs IP or via a local TLS loopback tunnel.
/// </summary>
public static class ConnectedDeviceMatcher
{
    private static readonly Regex HubHeaderHostRegex = new(
        @"🖥️\s+(\[[0-9a-fA-F:]+\](?::\d+)?|[a-zA-Z0-9\.\-:]+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal static bool HostsEquivalent(string a, string b)
    {
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            return true;

        if (Utils.InputValidator.TryParseHostAndPort(a, out var ha, out var pa) &&
            Utils.InputValidator.TryParseHostAndPort(b, out var hb, out var pb))
        {
            return string.Equals(ha, hb, StringComparison.OrdinalIgnoreCase) && pa == pb;
        }
        return false;
    }

    public static string ResolveServerIp(string? deviceServerIp, string? parentHubHeader, string? parentHubTag = null)
    {
        if (!string.IsNullOrWhiteSpace(deviceServerIp))
            return deviceServerIp.Trim();

        if (!string.IsNullOrWhiteSpace(parentHubTag))
            return parentHubTag.Trim();

        if (!string.IsNullOrWhiteSpace(parentHubHeader))
        {
            var match = HubHeaderHostRegex.Match(parentHubHeader);
            if (match.Success)
                return match.Groups[1].Value.Trim();
        }

        return string.Empty;
    }

    public static bool IsMatch(ConnectedDevice? candidate, string? serverIp, string? busId)
    {
        if (candidate == null) return false;
        var targetBus = (busId ?? string.Empty).Trim();
        var candBus = (candidate.BusId ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(targetBus) || !string.Equals(candBus, targetBus, StringComparison.OrdinalIgnoreCase))
            return false;

        var targetIp = (serverIp ?? string.Empty).Trim();
        var candIp = (candidate.ServerIP ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(targetIp) || string.IsNullOrEmpty(candIp))
            return false;

        return HostsEquivalent(candIp, targetIp);
    }

    public static ConnectedDevice? FindMatch(
        IEnumerable<ConnectedDevice>? connectedDevices,
        string? serverIp,
        string? busId)
    {
        if (connectedDevices == null) return null;
        var targetBus = (busId ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(targetBus)) return null;

        var list = connectedDevices.Where(d => d != null).ToList();
        var targetIp = (serverIp ?? string.Empty).Trim();

        // 1. Exact ServerIP + BusId match (normalizing optional default :3240)
        if (!string.IsNullOrEmpty(targetIp))
        {
            var exact = list.FirstOrDefault(d =>
                string.Equals((d.BusId ?? string.Empty).Trim(), targetBus, StringComparison.OrdinalIgnoreCase) &&
                HostsEquivalent((d.ServerIP ?? string.Empty).Trim(), targetIp));
            if (exact != null) return exact;
        }

        // 2. Host containment or TLS loopback alias with matching BusId (must be unique)
        var sameBus = list.Where(d =>
            string.Equals((d.BusId ?? string.Empty).Trim(), targetBus, StringComparison.OrdinalIgnoreCase)).ToList();

        if (sameBus.Count == 0) return null;

        if (!string.IsNullOrEmpty(targetIp))
        {
            var hostCandidates = sameBus.Where(d =>
            {
                var candIp = (d.ServerIP ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(candIp)) return false;
                return candIp.Contains(targetIp, StringComparison.OrdinalIgnoreCase) ||
                       targetIp.Contains(candIp, StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(candIp, "127.0.0.1", StringComparison.Ordinal) ||
                       string.Equals(targetIp, "127.0.0.1", StringComparison.Ordinal);
            }).ToList();

            if (hostCandidates.Count == 1)
                return hostCandidates[0];
        }

        // 3. Unique BusId fallback when only one connected device has that BusId
        return sameBus.Count == 1 ? sameBus[0] : null;
    }
}
