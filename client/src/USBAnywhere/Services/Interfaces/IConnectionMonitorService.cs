// USBAnywhere - github.com/oscarlosu-lab/USBAnywhere
// (c) 2025-2026 SnakeFoxu (OscarLosu) - GPL v3

using USBAnywhere.Models;

namespace USBAnywhere.Services.Interfaces;

public interface IConnectionMonitorService : IDisposable
{
    event EventHandler<ConnectionLostEventArgs>? ConnectionLost;
    event EventHandler<ConnectionRestoredEventArgs>? ConnectionRestored;
    event EventHandler<DisconnectedByOwnerEventArgs>? DisconnectedByOwner;

    /// <summary>
    /// Reports whether a streaming session is active. While it is not (or when unset),
    /// "only-during-stream" favorites are not reconnected in the background.
    /// </summary>
    Func<bool>? StreamActiveProvider { get; set; }

    void Start();
    void Stop();
    void PauseForSleep();
    int TryBeginResume();
    void CompleteResume(int epoch, bool start = false);
    void AddDevice(string serverIP, string busId, bool autoReconnect = true, string? receiveMode = null, bool initiallyConnected = true, string? hardwareId = null, bool matchByHardwareId = true);
    (string? ReceiveMode, bool MatchByHardwareId)? GetDeviceOptions(string serverIP, string busId);
    void RemoveDevice(string serverIP, string busId);
    void ClearAll();
}

public class ConnectionLostEventArgs : EventArgs
{
    public string ServerIP { get; set; } = string.Empty;
    public string BusId { get; set; } = string.Empty;
}

public class ConnectionRestoredEventArgs : EventArgs
{
    public string ServerIP { get; set; } = string.Empty;
    public string BusId { get; set; } = string.Empty;
    public string? PreviousBusId { get; set; }
}

public class DisconnectedByOwnerEventArgs : EventArgs
{
    public string ServerIP { get; set; } = string.Empty;
    public string BusId { get; set; } = string.Empty;
    public string? Message { get; set; }
}
