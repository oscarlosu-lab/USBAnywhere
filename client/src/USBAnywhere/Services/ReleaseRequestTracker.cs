using USBAnywhere.Services.Interfaces;

namespace USBAnywhere.Services;

public enum ReleaseRequestOutcomeKind
{
    Accepted,
    Declined,
    Expired
}

public sealed record PendingReleaseRequest(
    string ServerIP,
    string BusId,
    string RequestId,
    string HolderName,
    string DeviceName,
    DateTime CreatedAtUtc);

public sealed record ReleaseRequestOutcome(
    PendingReleaseRequest Request,
    ReleaseRequestOutcomeKind Kind);

/// <summary>
/// Tracks outgoing USB release requests and polls GetReleaseRequestStatusAsync until each
/// request is accepted, declined, or expires.
/// </summary>
public sealed class ReleaseRequestTracker
{
    public static readonly TimeSpan DefaultMaxAge = TimeSpan.FromSeconds(150);
    public static readonly TimeSpan[] DefaultPostAcceptRefreshDelays =
    {
        TimeSpan.Zero,
        TimeSpan.FromSeconds(3),
        TimeSpan.FromSeconds(8)
    };

    private readonly object _lock = new();
    private readonly List<PendingReleaseRequest> _pending = new();
    private readonly Func<DateTime> _utcNow;

    public ReleaseRequestTracker(Func<DateTime>? utcNow = null)
    {
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    public int Count
    {
        get
        {
            lock (_lock) return _pending.Count;
        }
    }

    public bool Track(string serverIp, string busId, string requestId, string? holderName, string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(serverIp) || string.IsNullOrWhiteSpace(busId) || string.IsNullOrWhiteSpace(requestId))
            return false;

        var id = requestId.Trim();
        lock (_lock)
        {
            if (_pending.Any(r => string.Equals(r.RequestId, id, StringComparison.OrdinalIgnoreCase)))
                return false;

            _pending.Add(new PendingReleaseRequest(
                serverIp.Trim(),
                busId.Trim(),
                id,
                string.IsNullOrWhiteSpace(holderName) ? "?" : holderName.Trim(),
                string.IsNullOrWhiteSpace(deviceName) ? busId.Trim() : deviceName.Trim(),
                _utcNow()));
            return true;
        }
    }

    public async Task<List<ReleaseRequestOutcome>> PollAllAsync(
        IUsbipService usbip,
        TimeSpan? maxAge = null,
        CancellationToken ct = default)
    {
        List<PendingReleaseRequest> snapshot;
        lock (_lock)
        {
            if (_pending.Count == 0)
                return new List<ReleaseRequestOutcome>();
            snapshot = _pending.ToList();
        }

        var ttl = maxAge ?? DefaultMaxAge;
        var outcomes = new List<ReleaseRequestOutcome>();
        var finishedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var req in snapshot)
        {
            if (ct.IsCancellationRequested)
                break;

            var status = (await usbip.GetReleaseRequestStatusAsync(req.ServerIP, req.RequestId, ct) ?? "unknown")
                .Trim()
                .ToLowerInvariant();

            ReleaseRequestOutcomeKind? kind = status switch
            {
                "accepted" or "approved" => ReleaseRequestOutcomeKind.Accepted,
                "declined" or "rejected" => ReleaseRequestOutcomeKind.Declined,
                "expired" or "not_found" or "error" => ReleaseRequestOutcomeKind.Expired,
                _ => (_utcNow() - req.CreatedAtUtc) >= ttl ? ReleaseRequestOutcomeKind.Expired : null
            };

            if (kind.HasValue)
            {
                outcomes.Add(new ReleaseRequestOutcome(req, kind.Value));
                finishedIds.Add(req.RequestId);
            }
        }

        if (finishedIds.Count > 0)
        {
            lock (_lock)
            {
                _pending.RemoveAll(r => finishedIds.Contains(r.RequestId));
            }
        }

        return outcomes;
    }

    /// <summary>
    /// Refreshes device state after a release request is accepted using a bounded backoff schedule
    /// (covering older v4.0.0 holders that reply "accepted" right before detaching). Stops as soon
    /// as the device appears free, the schedule finishes, or <paramref name="ct"/> is cancelled.
    /// </summary>
    public static async Task<int> RefreshUntilFreeAsync(
        Func<CancellationToken, Task<bool>> refreshAndCheckFreeAsync,
        IReadOnlyList<TimeSpan>? delays = null,
        Func<TimeSpan, CancellationToken, Task>? delayAsync = null,
        CancellationToken ct = default)
    {
        var schedule = delays ?? DefaultPostAcceptRefreshDelays;
        var waitFn = delayAsync ?? ((span, token) => Task.Delay(span, token));
        int attempts = 0;

        foreach (var delay in schedule)
        {
            if (ct.IsCancellationRequested)
                break;

            if (delay > TimeSpan.Zero)
            {
                try
                {
                    await waitFn(delay, ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            if (ct.IsCancellationRequested)
                break;

            attempts++;
            if (await refreshAndCheckFreeAsync(ct))
                break;
        }

        return attempts;
    }
}
