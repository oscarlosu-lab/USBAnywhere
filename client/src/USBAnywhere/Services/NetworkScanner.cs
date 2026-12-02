// USBAnywhere - github.com/oscarlosu-lab/USBAnywhere
// (c) 2025-2026 SnakeFoxu (OscarLosu) - GPL v3

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using USBAnywhere.Services.Interfaces;
using USBAnywhere.Utils;

namespace USBAnywhere.Services;

/// <summary>
/// Network scanner - Parallel CIDR subnet scanning (TCP 3240 + Dynamic Control TCP/UDP 3241)
/// Part of USBAnywhere by SnakeFoxu (OscarLosu)
/// </summary>
public class NetworkScanner : INetworkScanner
{
    private const int UsbipPort = 3240;
    private const int ControlPort = 3241;
    private const int FirstTimeoutMs = 500;
    private const int MultiSubnetTimeoutMs = 350;
    private const int RetryTimeoutMs = 1200;
    private const int MaxTcpConcurrency = 96;
    private const int DefaultMaxHosts = 4094; // /20 window cap

    public async Task<List<string>> ScanNetworkAsync(string subnetSpec)
    {
        if (!TryParseSubnetSpec(subnetSpec, out _, out var broadcastAddress, out _, out _))
        {
            return new List<string>();
        }

        var hosts = EnumerateCandidateHosts(subnetSpec, DefaultMaxHosts);
        if (hosts.Count == 0)
        {
            return new List<string>();
        }

        var discovered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Fast UDP 3241 broadcast probe (real subnet broadcast + global broadcast) in parallel with TCP scan
        var udpTask = ProbeUdpBroadcastAsync(UIntToIPAddress(broadcastAddress), 600);

        bool allowSlowRetry = hosts.Count <= 254;
        int fastTimeoutMs = allowSlowRetry ? FirstTimeoutMs : MultiSubnetTimeoutMs;

        using var throttle = new SemaphoreSlim(MaxTcpConcurrency, MaxTcpConcurrency);
        var tasks = new List<Task<string?>>(hosts.Count);
        foreach (var ip in hosts)
        {
            tasks.Add(ScanHostThrottledAsync(ip, throttle, fastTimeoutMs, allowSlowRetry));
        }

        var results = await Task.WhenAll(tasks);
        foreach (var result in results)
        {
            if (!string.IsNullOrEmpty(result))
            {
                discovered.Add(result);
            }
        }

        var udpServers = await udpTask;
        foreach (var srv in udpServers)
        {
            discovered.Add(srv);
        }

        return discovered
            .OrderBy(ip => IPAddress.TryParse(ip, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetwork
                ? IPAddressToUInt(parsed)
                : uint.MaxValue)
            .ToList();
    }

    public static string BuildCidrFromInterface(IPAddress address, IPAddress? ipv4Mask)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return "192.168.1.0/24";
        }

        int prefix = CountPrefixBits(ipv4Mask);
        return $"{address}/{prefix}";
    }

    public static string FormatCidrDisplay(string subnetSpec)
    {
        if (!TryParseSubnetSpec(subnetSpec, out var networkAddress, out _, out int prefix, out _))
        {
            return subnetSpec?.Trim() ?? string.Empty;
        }

        return $"{UIntToIPAddress(networkAddress)}/{prefix}";
    }

    public static List<string> EnumerateCandidateHosts(string subnetSpec, int maxHosts = DefaultMaxHosts)
    {
        if (!TryParseSubnetSpec(subnetSpec, out var networkAddress, out var broadcastAddress, out _, out var anchorAddress))
        {
            return new List<string>();
        }

        if (broadcastAddress <= networkAddress + 1 || maxHosts <= 0)
        {
            return new List<string>();
        }

        uint firstUsable = networkAddress + 1;
        uint lastUsable = broadcastAddress - 1;
        ulong totalHosts = (ulong)lastUsable - firstUsable + 1;

        uint start = firstUsable;
        uint end = lastUsable;

        if (totalHosts > (ulong)maxHosts)
        {
            uint center = anchorAddress ?? firstUsable;
            uint half = (uint)(maxHosts / 2);
            start = center > firstUsable + half ? center - half : firstUsable;
            ulong candidateEnd = (ulong)start + (ulong)maxHosts - 1;
            if (candidateEnd > lastUsable)
            {
                end = lastUsable;
                start = end >= (uint)maxHosts - 1 && end - ((uint)maxHosts - 1) > firstUsable
                    ? end - ((uint)maxHosts - 1)
                    : firstUsable;
            }
            else
            {
                end = (uint)candidateEnd;
            }
        }

        var hosts = new List<string>((int)(end - start + 1));
        for (uint addr = start; addr <= end; addr++)
        {
            hosts.Add(UIntToIPAddress(addr).ToString());
        }

        return hosts;
    }

    public static bool TryParseSubnetSpec(
        string? subnetSpec,
        out uint networkAddress,
        out uint broadcastAddress,
        out int prefixLength,
        out uint? anchorAddress)
    {
        networkAddress = 0;
        broadcastAddress = 0;
        prefixLength = 24;
        anchorAddress = null;

        if (string.IsNullOrWhiteSpace(subnetSpec))
        {
            return false;
        }

        var trimmed = subnetSpec.Trim();
        int slashIdx = trimmed.IndexOf('/');
        if (slashIdx > 0)
        {
            var ipPart = trimmed[..slashIdx].Trim();
            var prefixPart = trimmed[(slashIdx + 1)..].Trim();
            if (!IPAddress.TryParse(ipPart, out var parsedIp) ||
                parsedIp.AddressFamily != AddressFamily.InterNetwork ||
                !int.TryParse(prefixPart, out int prefix) ||
                prefix < 8 ||
                prefix > 30)
            {
                return false;
            }

            uint ipVal = IPAddressToUInt(parsedIp);
            uint mask = prefix == 0 ? 0u : uint.MaxValue << (32 - prefix);
            networkAddress = ipVal & mask;
            broadcastAddress = networkAddress | ~mask;
            prefixLength = prefix;
            anchorAddress = ipVal;
            return true;
        }

        // Legacy 3-octet format: "192.168.1" -> "192.168.1.0/24"
        if (IPAddress.TryParse($"{trimmed}.1", out var legacyIp) &&
            legacyIp.AddressFamily == AddressFamily.InterNetwork)
        {
            uint ipVal = IPAddressToUInt(legacyIp);
            uint mask = 0xFFFFFF00u;
            networkAddress = ipVal & mask;
            broadcastAddress = networkAddress | ~mask;
            prefixLength = 24;
            anchorAddress = null;
            return true;
        }

        return false;
    }

    public static uint IPAddressToUInt(IPAddress ip)
    {
        var bytes = ip.GetAddressBytes();
        return ((uint)bytes[0] << 24)
             | ((uint)bytes[1] << 16)
             | ((uint)bytes[2] << 8)
             | bytes[3];
    }

    public static IPAddress UIntToIPAddress(uint ip)
    {
        var bytes = new byte[]
        {
            (byte)((ip >> 24) & 0xFF),
            (byte)((ip >> 16) & 0xFF),
            (byte)((ip >> 8) & 0xFF),
            (byte)(ip & 0xFF),
        };
        return new IPAddress(bytes);
    }

    private static int CountPrefixBits(IPAddress? ipv4Mask)
    {
        if (ipv4Mask == null || ipv4Mask.AddressFamily != AddressFamily.InterNetwork)
        {
            return 24;
        }

        uint mask = IPAddressToUInt(ipv4Mask);
        if (mask == 0)
        {
            return 24;
        }

        // Verify contiguous leading 1-bits
        int prefix = 0;
        bool seenZero = false;
        for (int bit = 31; bit >= 0; bit--)
        {
            bool isOne = (mask & (1u << bit)) != 0;
            if (isOne)
            {
                if (seenZero)
                {
                    return 24;
                }
                prefix++;
            }
            else
            {
                seenZero = true;
            }
        }

        return prefix is >= 8 and <= 30 ? prefix : 24;
    }

    private async Task<string?> ScanHostThrottledAsync(string ip, SemaphoreSlim throttle, int fastTimeoutMs, bool allowSlowRetry)
    {
        await throttle.WaitAsync();
        try
        {
            return await CheckServerWithRetryAsync(ip, fastTimeoutMs, allowSlowRetry);
        }
        finally
        {
            throttle.Release();
        }
    }

    private static async Task<List<string>> ProbeUdpBroadcastAsync(IPAddress subnetBroadcastIp, int timeoutMs)
    {
        var found = new List<string>();
        try
        {
            using var udp = new UdpClient();
            udp.EnableBroadcast = true;
            var probe = Encoding.UTF8.GetBytes("USBANYWHERE_DISCOVERY_PROBE");

            var subnetBroadcast = new IPEndPoint(subnetBroadcastIp, ControlPort);
            await udp.SendAsync(probe, probe.Length, subnetBroadcast);

            if (!subnetBroadcastIp.Equals(IPAddress.Broadcast))
            {
                var globalBroadcast = new IPEndPoint(IPAddress.Broadcast, ControlPort);
                await udp.SendAsync(probe, probe.Length, globalBroadcast);
            }

            using var cts = new CancellationTokenSource(timeoutMs);
            int packetCount = 0;
            while (!cts.IsCancellationRequested && packetCount < 256)
            {
                var res = await udp.ReceiveAsync(cts.Token);
                packetCount++;
                var text = Encoding.UTF8.GetString(res.Buffer);
                if (text.StartsWith("USBANYWHERE_SERVER:", StringComparison.OrdinalIgnoreCase))
                {
                    var ip = res.RemoteEndPoint.Address.ToString();
                    if (InputValidator.IsValidHost(ip))
                    {
                        found.Add(ip);
                    }
                }
            }
        }
        catch
        {
            // Expected timeout when UDP collection window completes
        }

        return found;
    }

    private async Task<string?> CheckServerWithRetryAsync(string ip, int fastTimeoutMs, bool allowSlowRetry)
    {
        var result = await CheckServerAsync(ip, UsbipPort, fastTimeoutMs)
                  ?? await CheckServerAsync(ip, ControlPort, fastTimeoutMs);
        if (result != null || !allowSlowRetry)
        {
            return result;
        }

        return await CheckServerAsync(ip, UsbipPort, RetryTimeoutMs);
    }

    private static async Task<string?> CheckServerAsync(string ip, int port, int timeoutMs)
    {
        try
        {
            using var client = new TcpClient();
            using var cts = new CancellationTokenSource(timeoutMs);
            await client.ConnectAsync(ip, port, cts.Token);
            if (client.Connected)
            {
                return ip;
            }
        }
        catch
        {
            // Expected timeout or connection refused on non-USB/IP hosts
        }

        return null;
    }
}
