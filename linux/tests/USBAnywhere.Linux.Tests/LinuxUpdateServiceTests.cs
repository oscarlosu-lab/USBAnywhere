using USBAnywhere.Linux.Services;
using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Linux.Tests;

public class LinuxUpdateServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ParseLatestReleaseJson_ExtractsLinuxAssetAndSums()
    {
        const string json = """
        {
          "tag_name": "v4.2.0",
          "html_url": "https://github.com/oscarlosu-lab/USBAnywhere/releases/tag/v4.2.0",
          "assets": [
            { "name": "USBAnywhere-4.2.0-x86_64.AppImage", "browser_download_url": "https://github.com/oscarlosu-lab/USBAnywhere/releases/download/v4.2.0/USBAnywhere-4.2.0-x86_64.AppImage" },
            { "name": "SHA256SUMS.txt", "browser_download_url": "https://github.com/oscarlosu-lab/USBAnywhere/releases/download/v4.2.0/SHA256SUMS.txt" }
          ]
        }
        """;

        var info = LinuxUpdateService.ParseLatestReleaseJson(json, "4.0.0");
        Assert.True(info.UpdateAvailable);
        Assert.Equal("4.2.0", info.LatestVersion);
        Assert.Equal("USBAnywhere-4.2.0-x86_64.AppImage", info.AssetName);
        Assert.NotNull(info.Sha256SumsUrl);
    }

    [Fact]
    public void ParseExpectedSha256_MatchesExactAsset()
    {
        const string sums = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa  USBAnywhere-4.2.0-x86_64.AppImage\n";
        Assert.Equal(
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            LinuxUpdateService.ParseExpectedSha256(sums, "USBAnywhere-4.2.0-x86_64.AppImage"));
        Assert.Null(LinuxUpdateService.ParseExpectedSha256(sums, "other.AppImage"));
    }

    [Fact]
    public void UpdatePromptPolicy_SnoozeAndSkipBehaveAsExpected()
    {
        var snooze = UpdatePromptPolicy.CreateSnoozeUntil(Now);
        Assert.False(UpdatePromptPolicy.ShouldPromptForUpdate("4.0.0", "v4.2.0", true, "", snooze, Now.AddHours(23), false));
        Assert.True(UpdatePromptPolicy.ShouldPromptForUpdate("4.0.0", "v4.2.0", true, "", snooze, Now.AddHours(24), false));
        Assert.False(UpdatePromptPolicy.ShouldPromptForUpdate("4.0.0", "v4.2.0", true, "4.2.0", null, Now, false));
        Assert.True(UpdatePromptPolicy.ShouldPromptForUpdate("4.0.0", "v4.3.0", true, "4.2.0", null, Now, false));
    }
}
