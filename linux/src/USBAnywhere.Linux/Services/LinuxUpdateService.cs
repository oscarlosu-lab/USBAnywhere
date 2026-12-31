using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using USBAnywhere.Services;

namespace USBAnywhere.Linux.Services;

public sealed record LinuxUpdateInfo(
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string? DownloadUrl,
    string? AssetName,
    string? Sha256SumsUrl,
    string? HtmlUrl);

/// <summary>
/// GitHub Releases update checker for USBAnywhere Linux with policy-driven banner gating and SHA-256 verification.
/// </summary>
public sealed class LinuxUpdateService
{
    public const string DefaultRepo = "oscarlosu-lab/USBAnywhere";

    private readonly HttpClient _httpClient;
    private readonly string _currentVersion;

    public LinuxUpdateService(HttpClient? httpClient = null, string? currentVersion = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _currentVersion = string.IsNullOrWhiteSpace(currentVersion)
            ? GetAssemblyVersion()
            : currentVersion.Trim();
    }

    public static string GetAssemblyVersion()
    {
        return Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "4.0.1";
    }

    public async Task<LinuxUpdateInfo> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        var apiUrl = $"https://api.github.com/repos/{DefaultRepo}/releases/latest";
        using var req = new HttpRequestMessage(HttpMethod.Get, apiUrl);
        req.Headers.UserAgent.ParseAdd($"USBAnywhere-Linux/{_currentVersion}");
        using var res = await _httpClient.SendAsync(req, ct);
        if (res.StatusCode == HttpStatusCode.NotFound)
        {
            return new LinuxUpdateInfo(false, _currentVersion, _currentVersion, null, null, null, null);
        }

        res.EnsureSuccessStatusCode();
        var json = await res.Content.ReadAsStringAsync(ct);
        return ParseLatestReleaseJson(json, _currentVersion);
    }

    public static LinuxUpdateInfo ParseLatestReleaseJson(string json, string currentVersion)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var tag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
        var htmlUrl = root.TryGetProperty("html_url", out var htmlProp) ? htmlProp.GetString() : null;
        var latest = UpdatePromptPolicy.NormalizeVersion(tag);
        var current = UpdatePromptPolicy.NormalizeVersion(currentVersion);

        string? downloadUrl = null;
        string? assetName = null;
        string? sumsUrl = null;

        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nProp) ? nProp.GetString() : null;
                var url = asset.TryGetProperty("browser_download_url", out var uProp) ? uProp.GetString() : null;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                    continue;

                if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                {
                    sumsUrl = url;
                }
                else if (IsLinuxAssetCandidate(name) && downloadUrl is null)
                {
                    assetName = name;
                    downloadUrl = url;
                }
            }
        }

        bool isNewer = UpdatePromptPolicy.IsNewerVersion(current, latest);
        return new LinuxUpdateInfo(
            isNewer,
            current,
            string.IsNullOrWhiteSpace(latest) ? current : latest,
            downloadUrl,
            assetName,
            sumsUrl,
            htmlUrl);
    }

    public static string? ParseExpectedSha256(string sha256SumsContent, string assetName)
    {
        foreach (var rawLine in sha256SumsContent.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = rawLine.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) continue;
            var candidateName = parts[1].TrimStart('*', ' ').Trim();
            if (string.Equals(candidateName, assetName, StringComparison.OrdinalIgnoreCase))
                return parts[0].Trim().ToLowerInvariant();
        }
        return null;
    }

    private static readonly string[] AllowedHosts = ["github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com"];

    public static bool IsTrustedDownloadUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort) return false;
        if (uri.AbsolutePath.Contains("..", StringComparison.Ordinal)) return false;
        return AllowedHosts.Any(h => uri.Host.Equals(h, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<(bool Success, string? Error)> DownloadAndVerifyOrOpenAsync(LinuxUpdateInfo info, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(info.DownloadUrl) || string.IsNullOrWhiteSpace(info.AssetName))
        {
            if (IsTrustedDownloadUrl(info.HtmlUrl))
            {
                OpenExternalUrl(info.HtmlUrl!);
                return (true, null);
            }
            return (false, "No release download URL available.");
        }

        if (!IsTrustedDownloadUrl(info.DownloadUrl) || !IsTrustedDownloadUrl(info.Sha256SumsUrl))
        {
            return (false, "Untrusted or missing release download/checksum URL.");
        }

        string? tempDir = null;
        try
        {
            var sumsText = await _httpClient.GetStringAsync(info.Sha256SumsUrl, ct);
            var expected = ParseExpectedSha256(sumsText, info.AssetName);
            if (string.IsNullOrWhiteSpace(expected))
                return (false, $"Checksum entry not found for {info.AssetName}.");

            tempDir = Directory.CreateTempSubdirectory("usbanywhere-upd-").FullName;
            var safeName = Path.GetFileName(info.AssetName);
            var targetPath = Path.Combine(tempDir, safeName);

            await using (var src = await _httpClient.GetStreamAsync(info.DownloadUrl, ct))
            await using (var dst = new FileStream(targetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await src.CopyToAsync(dst, ct);
            }

            await using var verifyStream = File.OpenRead(targetPath);
            var actualBytes = await SHA256.HashDataAsync(verifyStream, ct);
            var actual = Convert.ToHexStringLower(actualBytes);

            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                TryDeleteDirectory(tempDir);
                return (false, "SHA-256 verification failed.");
            }

            if (OperatingSystem.IsLinux() && safeName.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase))
            {
                File.SetUnixFileMode(targetPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                    UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                    UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                Process.Start(new ProcessStartInfo { FileName = targetPath, UseShellExecute = false });
                return (true, null);
            }

            Process.Start(new ProcessStartInfo { FileName = targetPath, UseShellExecute = true });
            return (true, null);
        }
        catch (Exception ex)
        {
            TryDeleteDirectory(tempDir);
            return (false, ex.Message);
        }
    }

    private static void TryDeleteDirectory(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return;
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
    }

    private static bool IsLinuxAssetCandidate(string name)
    {
        return name.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".deb", StringComparison.OrdinalIgnoreCase)
            || name.Contains("linux", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase);
    }

    private static void OpenExternalUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return;

        Process.Start(new ProcessStartInfo
        {
            FileName = uri.ToString(),
            UseShellExecute = true
        });
    }
}
