// USBAnywhere - github.com/oscarlosu-lab/USBAnywhere
// (c) 2025-2026 SnakeFoxu (OscarLosu) - GPL v3

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using USBAnywhere.Models;
using USBAnywhere.Utils;

namespace USBAnywhere.Services;

/// <summary>
/// Resolves CLI --connect / --attach server targets (IP, hostname, paired name, MAC)
/// and device targets (BusId or VID:PID) into concrete IP + BusId pairs.
/// </summary>
public static class CliTargetResolver
{
    private static readonly Regex ArpLineRegex = new(
        @"^\s*(\d{1,3}(?:\.\d{1,3}){3})\s+([0-9a-fA-F]{2}(?:[-:][0-9a-fA-F]{2}){5})\s+",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string? ResolveMacFromArpTable(string? arpOutput, string macAddress)
    {
        if (string.IsNullOrWhiteSpace(arpOutput) || !InputValidator.IsValidMacAddress(macAddress))
            return null;

        string targetMac = InputValidator.NormalizeMacAddress(macAddress);
        using var reader = new StringReader(arpOutput);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            var match = ArpLineRegex.Match(line);
            if (!match.Success) continue;

            string ip = match.Groups[1].Value;
            string entryMac = InputValidator.NormalizeMacAddress(match.Groups[2].Value);
            if (string.Equals(entryMac, targetMac, StringComparison.OrdinalIgnoreCase) &&
                IPAddress.TryParse(ip, out _))
            {
                return ip;
            }
        }
        return null;
    }

    public static async Task<string?> ResolveServerAddressAsync(
        string serverTarget,
        AppConfig? config,
        Func<Task<string>>? arpOutputProvider = null,
        Func<string, Task<IPAddress[]>>? dnsResolver = null)
    {
        string trimmed = serverTarget?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmed)) return null;

        if (InputValidator.IsValidMacAddress(trimmed))
        {
            string arpText = arpOutputProvider != null
                ? await arpOutputProvider()
                : await ReadSystemArpTableAsync();
            return ResolveMacFromArpTable(arpText, trimmed);
        }

        int explicitPort = InputValidator.DefaultUsbipPort;
        string rawHost = trimmed;
        if (InputValidator.TryParseHostAndPort(trimmed, out var parsedHost, out var parsedPort))
        {
            rawHost = parsedHost;
            explicitPort = parsedPort;
        }

        if (IPAddress.TryParse(rawHost, out _))
            return InputValidator.FormatHostPort(rawHost, explicitPort);

        if (config != null)
        {
            var paired = config.PairedServers.FirstOrDefault(p =>
                string.Equals(p.ServerName, rawHost, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.Host, rawHost, StringComparison.OrdinalIgnoreCase));
            if (paired != null && InputValidator.IsValidHost(paired.Host))
            {
                int effectivePort = explicitPort != InputValidator.DefaultUsbipPort
                    ? explicitPort
                    : (InputValidator.IsValidTcpPort(paired.UsbipPort) ? paired.UsbipPort : InputValidator.DefaultUsbipPort);
                return InputValidator.FormatHostPort(paired.Host, effectivePort);
            }

            var fav = config.Favorites.FirstOrDefault(f =>
                !string.IsNullOrWhiteSpace(f.ServerHostname) &&
                string.Equals(f.ServerHostname, rawHost, StringComparison.OrdinalIgnoreCase));
            if (fav != null && InputValidator.TryParseHostAndPort(fav.ServerIP, out var favHost, out var favPort))
            {
                int effectivePort = explicitPort != InputValidator.DefaultUsbipPort ? explicitPort : favPort;
                return InputValidator.FormatHostPort(favHost, effectivePort);
            }
        }

        if (!InputValidator.IsValidHost(rawHost))
            return null;

        try
        {
            var addresses = dnsResolver != null
                ? await dnsResolver(rawHost)
                : await Dns.GetHostAddressesAsync(rawHost);
            var ipv4 = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            if (ipv4 != null) return InputValidator.FormatHostPort(ipv4.ToString(), explicitPort);
            var first = addresses.FirstOrDefault();
            if (first != null) return InputValidator.FormatHostPort(first.ToString(), explicitPort);
        }
        catch (Exception)
        {
            // Fall back to the raw hostname so downstream usbip/TCP layers can attempt resolution if applicable
        }

        return InputValidator.FormatHostPort(rawHost, explicitPort);
    }

    public static string? ResolveDeviceBusId(string deviceTarget, IEnumerable<UsbDevice>? devices)
    {
        string trimmed = deviceTarget?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmed)) return null;

        if (InputValidator.IsValidBusId(trimmed))
            return trimmed;

        if (!InputValidator.IsValidVidPid(trimmed) || devices == null)
            return null;

        string targetVidPid = InputValidator.NormalizeVidPid(trimmed);
        foreach (var dev in devices)
        {
            string candidate = !string.IsNullOrWhiteSpace(dev.HardwareId)
                ? dev.HardwareId.Trim()
                : (!string.IsNullOrWhiteSpace(dev.VendorId) && !string.IsNullOrWhiteSpace(dev.ProductId)
                    ? $"{dev.VendorId}:{dev.ProductId}"
                    : string.Empty);

            if (!string.IsNullOrEmpty(candidate) &&
                string.Equals(candidate, targetVidPid, StringComparison.OrdinalIgnoreCase) &&
                InputValidator.IsValidBusId(dev.BusId))
            {
                return dev.BusId;
            }
        }

        return null;
    }

    private static async Task<string> ReadSystemArpTableAsync()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "arp.exe"),
                Arguments = "-a",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return string.Empty;
            var readTask = proc.StandardOutput.ReadToEndAsync();
            var completed = await Task.WhenAny(readTask, Task.Delay(3000));
            if (completed != readTask)
            {
                try { proc.Kill(); } catch (Exception) { }
                return string.Empty;
            }
            return await readTask;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }
}
