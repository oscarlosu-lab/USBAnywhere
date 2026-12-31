namespace USBAnywhere.Services;

/// <summary>
/// Pure, deterministic policy controlling when automatic update banners are shown.
/// </summary>
public static class UpdatePromptPolicy
{
    public static readonly TimeSpan DefaultAutoCheckCooldown = TimeSpan.FromHours(12);
    public static readonly TimeSpan DefaultPostponeDuration = TimeSpan.FromHours(24);

    public static string NormalizeVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;
        return raw.Trim().TrimStart('v', 'V');
    }

    public static bool IsNewerVersion(string? currentVersion, string? latestVersion)
    {
        var current = ParseCoreVersion(currentVersion);
        var latest = ParseCoreVersion(latestVersion);
        if (current is null || latest is null)
            return false;
        return latest > current;
    }

    public static bool ShouldRunAutomaticCheck(
        bool autoCheckEnabled,
        DateTime? lastCheckUtc,
        DateTime nowUtc,
        TimeSpan? cooldown = null)
    {
        if (!autoCheckEnabled)
            return false;
        if (lastCheckUtc is null)
            return true;
        if (nowUtc < lastCheckUtc.Value)
            return true;
        return (nowUtc - lastCheckUtc.Value) >= (cooldown ?? DefaultAutoCheckCooldown);
    }

    public static bool ShouldPromptForUpdate(
        string? currentVersion,
        string? latestVersion,
        bool autoCheckEnabled,
        string? skippedVersion,
        DateTime? snoozeUntilUtc,
        DateTime nowUtc,
        bool isManualCheck)
    {
        if (!IsNewerVersion(currentVersion, latestVersion))
            return false;

        if (isManualCheck)
            return true;

        if (!autoCheckEnabled)
            return false;

        if (snoozeUntilUtc is not null && nowUtc < snoozeUntilUtc.Value)
            return false;

        var normSkipped = NormalizeVersion(skippedVersion);
        var normLatest = NormalizeVersion(latestVersion);
        if (normSkipped.Length > 0 && string.Equals(normLatest, normSkipped, StringComparison.OrdinalIgnoreCase))
            return false;

        return true;
    }

    public static DateTime CreateSnoozeUntil(DateTime nowUtc, TimeSpan? duration = null)
    {
        return nowUtc.Add(duration ?? DefaultPostponeDuration);
    }

    private static Version? ParseCoreVersion(string? raw)
    {
        var normalized = NormalizeVersion(raw);
        if (normalized.Length == 0)
            return null;
        int dash = normalized.IndexOf('-');
        if (dash >= 0)
            normalized = normalized[..dash];
        int plus = normalized.IndexOf('+');
        if (plus >= 0)
            normalized = normalized[..plus];

        if (!normalized.Contains('.'))
            normalized += ".0";
        if (!Version.TryParse(normalized, out var parsed))
            return null;

        return new Version(
            Math.Max(0, parsed.Major),
            Math.Max(0, parsed.Minor),
            Math.Max(0, parsed.Build),
            Math.Max(0, parsed.Revision));
    }
}
