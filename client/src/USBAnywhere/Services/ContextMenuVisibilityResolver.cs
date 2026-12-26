namespace USBAnywhere.Services;

public enum TreeNodeKind
{
    RootOrEmpty,
    Server,
    AvailableDevice,
    ConnectedDevice,
    FavoriteDevice
}

public sealed record ContextMenuVisibilityState(
    bool ShowConnect,
    bool ShowDisconnect,
    bool ShowAddFavorite,
    bool ShowRemoveFavorite,
    bool ShowAttachMode,
    bool ShowRemoveServer,
    bool ShowProperties,
    bool ShowRename,
    bool ShowSetSerial,
    bool ShowToggleKernelPersist,
    bool ShowStopAttachRetries,
    bool ShowConfigureHubPorts,
    bool ShowExportDiagnostics,
    bool ShowSepConnect,
    bool ShowSepFavorite,
    bool ShowSepTools,
    string? CheckedAttachMode,
    bool ShowRequestRelease = false);

public static class ContextMenuVisibilityResolver
{
    public static ContextMenuVisibilityState Resolve(
        TreeNodeKind kind,
        bool isConnected,
        bool isFavorite,
        string? attachMode = null,
        bool isInUseByOther = false)
    {
        bool showConnect = false;
        bool showDisconnect = false;
        bool showRequestRelease = false;
        bool showAddFavorite = false;
        bool showRemoveFavorite = false;
        bool showAttachMode = false;
        bool showRemoveServer = false;
        bool showProperties = false;
        bool showRename = false;
        bool showSetSerial = false;
        bool showToggleKernelPersist = false;
        bool showStopAttachRetries = false;
        bool showConfigureHubPorts = false;
        bool showExportDiagnostics = false;

        switch (kind)
        {
            case TreeNodeKind.AvailableDevice:
                showConnect = !isConnected;
                showDisconnect = isConnected;
                showRequestRelease = !isConnected && isInUseByOther;
                showAddFavorite = !isFavorite;
                showRemoveFavorite = isFavorite;
                showAttachMode = isFavorite;
                showProperties = true;
                showRename = true;
                showSetSerial = true;
                showToggleKernelPersist = true;
                showStopAttachRetries = !isConnected;
                break;

            case TreeNodeKind.ConnectedDevice:
                showDisconnect = true;
                showRemoveFavorite = isFavorite;
                showAttachMode = isFavorite;
                break;

            case TreeNodeKind.FavoriteDevice:
                showConnect = !isConnected;
                showDisconnect = isConnected;
                showRemoveFavorite = true;
                showAttachMode = true;
                break;

            case TreeNodeKind.Server:
                showRemoveServer = true;
                showExportDiagnostics = true;
                break;

            case TreeNodeKind.RootOrEmpty:
            default:
                showStopAttachRetries = true;
                showConfigureHubPorts = true;
                showExportDiagnostics = true;
                break;
        }

        bool hasG1 = showConnect || showDisconnect || showRequestRelease;
        bool hasG2 = showAddFavorite || showRemoveFavorite || showAttachMode;
        bool hasG3 = showRemoveServer || showProperties || showRename || showSetSerial || showToggleKernelPersist || showStopAttachRetries;
        bool hasG4 = showConfigureHubPorts || showExportDiagnostics;

        bool showSepConnect = hasG1 && (hasG2 || hasG3 || hasG4);
        bool showSepFavorite = hasG2 && (hasG3 || hasG4);
        bool showSepTools = hasG3 && hasG4;

        string? checkedAttachMode = showAttachMode ? NormalizeAttachMode(attachMode) : null;

        return new ContextMenuVisibilityState(
            ShowConnect: showConnect,
            ShowDisconnect: showDisconnect,
            ShowAddFavorite: showAddFavorite,
            ShowRemoveFavorite: showRemoveFavorite,
            ShowAttachMode: showAttachMode,
            ShowRemoveServer: showRemoveServer,
            ShowProperties: showProperties,
            ShowRename: showRename,
            ShowSetSerial: showSetSerial,
            ShowToggleKernelPersist: showToggleKernelPersist,
            ShowStopAttachRetries: showStopAttachRetries,
            ShowConfigureHubPorts: showConfigureHubPorts,
            ShowExportDiagnostics: showExportDiagnostics,
            ShowSepConnect: showSepConnect,
            ShowSepFavorite: showSepFavorite,
            ShowSepTools: showSepTools,
            CheckedAttachMode: checkedAttachMode,
            ShowRequestRelease: showRequestRelease);
    }

    private static string NormalizeAttachMode(string? attachMode)
    {
        if (string.Equals(attachMode, "only-during-stream", StringComparison.OrdinalIgnoreCase))
            return "only-during-stream";
        if (string.Equals(attachMode, "manual", StringComparison.OrdinalIgnoreCase))
            return "manual";
        return "always";
    }
}
