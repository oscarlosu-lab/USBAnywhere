using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using USBAnywhere.Models;

namespace USBAnywhere.Services;

public sealed class StreamingSessionMonitor
{
    public const int DefaultGameStreamBasePort = 47989;
    public static readonly int[] GameStreamActiveUdpPorts = { 47998, 47999, 48000 };

    public static int[] ComputeGameStreamUdpPorts(int basePort = DefaultGameStreamBasePort)
    {
        int p = basePort is >= 1024 and <= 65520 ? basePort : DefaultGameStreamBasePort;
        return new[] { p + 9, p + 10, p + 11 };
    }

    private readonly object _lock = new();
    private bool _isStreamActive;
    private string _activeProvider = string.Empty;
    private bool _manualOverrideActive;

    public bool IsStreamActive { get { lock (_lock) return _isStreamActive; } }
    public string ActiveProvider { get { lock (_lock) return _activeProvider; } }
    public bool IsManualOverrideActive { get { lock (_lock) return _manualOverrideActive; } }

    public event EventHandler<string>? StreamStarted;
    public event EventHandler<string>? StreamStopped;

    public static string? DetectStreamingProvider(IEnumerable<string> runningProcessNames)
    {
        var names = new HashSet<string>(
            runningProcessNames.Select(n => Path.GetFileNameWithoutExtension(n).Trim()),
            StringComparer.OrdinalIgnoreCase);

        if (names.Contains("apollo")) return "apollo";
        if (names.Contains("vibepollo")) return "vibepollo";
        if (names.Contains("vibeshine")) return "vibeshine";
        if (names.Contains("sunshine")) return "sunshine";
        if (names.Contains("parsecd") || names.Contains("parsec")) return "parsec";
        if (names.Contains("streaming_client")) return "steam_remote_play";
        return null;
    }

    public static IReadOnlyCollection<int> GetActiveLocalUdpPorts()
    {
        try
        {
            return IPGlobalProperties.GetIPGlobalProperties()
                .GetActiveUdpListeners()
                .Select(ep => ep.Port)
                .ToArray();
        }
        catch
        {
            return Array.Empty<int>();
        }
    }

    /// <summary>
    /// Detects an actually active streaming session rather than an idle background Windows service.
    /// Sunshine, Apollo, and Vibepollo keep their daemon running 24/7, but only bind UDP media/control
    /// ports (47998-48000) while a Moonlight/Artemis session is live.
    /// </summary>
    public static string? DetectActiveStreamingProvider(
        IEnumerable<string> runningProcessNames,
        IEnumerable<int> activeLocalUdpPorts,
        int gameStreamBasePort = DefaultGameStreamBasePort)
    {
        var names = new HashSet<string>(
            runningProcessNames.Select(n => Path.GetFileNameWithoutExtension(n).Trim()),
            StringComparer.OrdinalIgnoreCase);

        if (names.Contains("streaming_client"))
            return "steam_remote_play";

        string? gameStreamDaemon = null;
        if (names.Contains("vibepollo") || names.Contains("vibepollosvc") || names.Contains("vibepollo_dualsense_haptics"))
            gameStreamDaemon = "vibepollo";
        else if (names.Contains("apollo") || names.Contains("apollosvc"))
            gameStreamDaemon = "apollo";
        else if (names.Contains("vibeshine"))
            gameStreamDaemon = "vibeshine";
        else if (names.Contains("sunshine") || names.Contains("sunshinesvc"))
            gameStreamDaemon = "sunshine";

        var udpSet = activeLocalUdpPorts as HashSet<int> ?? new HashSet<int>(activeLocalUdpPorts);
        int matchedUdpPorts = 0;
        foreach (var port in ComputeGameStreamUdpPorts(gameStreamBasePort))
        {
            if (udpSet.Contains(port))
                matchedUdpPorts++;
        }

        if (gameStreamDaemon != null && matchedUdpPorts >= 1)
            return gameStreamDaemon;

        if (gameStreamDaemon == null && matchedUdpPorts >= 2)
            return "sunshine";

        if (names.Contains("parsec"))
            return "parsec";

        return null;
    }

    public void SetStreamState(bool active, string? provider = null)
    {
        ApplyState(active, provider, manualOverride: null);
    }

    public void SetManualStreamState(bool active, string? provider = null)
    {
        ApplyState(active, provider, manualOverride: active);
    }

    public void UpdateDetectedStreamState(bool active, string? provider = null)
    {
        lock (_lock)
        {
            if (_manualOverrideActive)
                return;
        }
        ApplyState(active, provider, manualOverride: null);
    }

    private void ApplyState(bool active, string? provider, bool? manualOverride)
    {
        var prov = string.IsNullOrWhiteSpace(provider) ? "sunshine" : provider.Trim().ToLowerInvariant();
        bool changed = false;
        lock (_lock)
        {
            if (manualOverride.HasValue)
                _manualOverrideActive = manualOverride.Value;

            if (_isStreamActive != active || (active && _activeProvider != prov))
            {
                _isStreamActive = active;
                _activeProvider = active ? prov : string.Empty;
                changed = true;
            }
        }
        if (changed)
        {
            if (active) StreamStarted?.Invoke(this, prov);
            else StreamStopped?.Invoke(this, prov);
        }
    }

    public static bool ShouldAutoConnectFavorite(FavoriteDevice favorite, bool isStreamActive)
    {
        if (string.Equals(favorite.AttachMode, "manual", StringComparison.OrdinalIgnoreCase))
            return false;
        if (string.Equals(favorite.AttachMode, "only-during-stream", StringComparison.OrdinalIgnoreCase))
            return isStreamActive;
        return favorite.AutoConnect;
    }

    public static List<FavoriteDevice> FilterFavoritesForStreamTransition(
        IEnumerable<FavoriteDevice> favorites,
        bool streamActive)
    {
        return favorites
            .Where(f => string.Equals(f.AttachMode, "only-during-stream", StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>
    /// Ensures a stream-managed favorite is tracked by the connection monitor so a mid-stream
    /// controller power-cycle or USB re-enumeration recovers automatically.
    /// </summary>
    public static void RegisterStreamAttachedFavorite(
        Interfaces.IConnectionMonitorService monitor,
        FavoriteDevice favorite,
        string resolvedIp,
        string resolvedBusId,
        string? effectiveReceiveMode)
    {
        monitor.AddDevice(
            resolvedIp,
            resolvedBusId,
            autoReconnect: true,
            receiveMode: effectiveReceiveMode,
            initiallyConnected: true,
            hardwareId: favorite.HardwareId,
            matchByHardwareId: favorite.MatchByHardwareId);
        monitor.Start();
    }

    /// <summary>
    /// Removes a stream-managed favorite from the connection monitor before detaching it at stream end
    /// so it does not trigger a false ConnectionLost notification or race the next stream start.
    /// </summary>
    public static void UnregisterStreamAttachedFavorite(
        Interfaces.IConnectionMonitorService monitor,
        string serverIp,
        string busId)
    {
        monitor.RemoveDevice(serverIp, busId);
    }

    /// <summary>
    /// Decides whether a device detached on system suspend should be automatically reattached on resume.
    /// "only-during-stream" favorites only restore while a stream is active (including when moved to a new
    /// BusId and matched by HardwareId, without affecting an identical twin when the favorite's own BusId
    /// is still present in the suspended batch). "manual", "always", and non-favorite devices keep
    /// existing resume behavior so a device the user had connected stays connected after sleep.
    /// </summary>
    public static bool ShouldRestoreAfterResume(
        IEnumerable<FavoriteDevice> favorites,
        string serverIp,
        string busId,
        bool isStreamActive,
        string? hardwareId = null,
        IEnumerable<(string ServerIP, string BusId, string? HardwareId)>? batchDevices = null)
    {
        if (isStreamActive)
            return true;

        var sameHost = favorites
            .Where(f => ConnectedDeviceMatcher.HostsEquivalent(f.ServerIP, serverIp))
            .ToList();

        var exact = sameHost.FirstOrDefault(f =>
            string.Equals(f.BusId, busId, StringComparison.OrdinalIgnoreCase));
        if (exact != null)
            return !string.Equals(exact.AttachMode, "only-during-stream", StringComparison.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(hardwareId))
            return true;

        string normalizedHw = hardwareId.Trim();
        var moved = sameHost.FirstOrDefault(f =>
            f.MatchByHardwareId &&
            string.Equals(f.AttachMode, "only-during-stream", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(f.HardwareId, normalizedHw, StringComparison.OrdinalIgnoreCase));
        if (moved == null)
            return true;

        // If the favorite's own BusId is also present in the same suspended batch with the same HardwareId,
        // this entry is a separate identical twin — leave its resume behavior alone.
        bool favoriteStillInBatch = batchDevices != null && batchDevices.Any(d =>
            ConnectedDeviceMatcher.HostsEquivalent(d.ServerIP, serverIp) &&
            string.Equals(d.BusId, moved.BusId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(d.HardwareId?.Trim(), normalizedHw, StringComparison.OrdinalIgnoreCase));
        return favoriteStillInBatch;
    }
}
