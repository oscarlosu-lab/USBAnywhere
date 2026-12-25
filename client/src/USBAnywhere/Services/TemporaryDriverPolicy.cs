// USBAnywhere - github.com/oscarlosu-lab/USBAnywhere
// (c) 2025-2026 SnakeFoxu (OscarLosu) - GPL v3

using System;

namespace USBAnywhere.Services;

/// <summary>
/// Pure lifecycle policy for opt-in temporary driver mode.
/// Ensures pre-existing DriverStore packages (NO_INSTANCIADO) are never overwritten or deleted,
/// enables crash recovery via persisted ownership state, and prevents uninstalling while devices remain attached.
/// </summary>
public static class TemporaryDriverPolicy
{
    public static bool ShouldInstallOnStartup(bool temporaryDriverMode, string? driverStatus) =>
        temporaryDriverMode &&
        string.Equals(driverStatus?.Trim(), "FALTANTE", StringComparison.OrdinalIgnoreCase);

    public static bool ShouldRecoverOwnershipOnStartup(bool temporaryDriverMode, bool persistedOwnedByApp, string? driverStatus)
    {
        if (!temporaryDriverMode || !persistedOwnedByApp)
            return false;

        var normalized = driverStatus?.Trim();
        return string.Equals(normalized, "INSTALADO", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(normalized, "NO_INSTANCIADO", StringComparison.OrdinalIgnoreCase);
    }

    public static bool ShouldUninstallOnExit(bool temporaryDriverMode, bool installedThisSession, bool detachSucceeded) =>
        temporaryDriverMode && installedThisSession && detachSucceeded;
}
