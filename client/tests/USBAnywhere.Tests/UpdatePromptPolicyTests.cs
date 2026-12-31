using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests;

public class UpdatePromptPolicyTests
{
    private static readonly DateTime Now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void SameOrOlderVersion_ReturnsFalse()
    {
        Assert.False(UpdatePromptPolicy.ShouldPromptForUpdate("4.0.0", "v4.0.0", true, "", null, Now, false));
        Assert.False(UpdatePromptPolicy.ShouldPromptForUpdate("4.1.0", "4.0.9", true, "", null, Now, true));
    }

    [Fact]
    public void NewerVersion_WithoutSnoozeOrSkip_ReturnsTrue()
    {
        Assert.True(UpdatePromptPolicy.ShouldPromptForUpdate("4.0.0", "v4.1.0", true, "", null, Now, false));
    }

    [Fact]
    public void ActiveSnooze_SuppressesAutoCheck_ExpiresAfter24Hours()
    {
        var snoozeUntil = UpdatePromptPolicy.CreateSnoozeUntil(Now);
        Assert.False(UpdatePromptPolicy.ShouldPromptForUpdate("4.0.0", "4.1.0", true, "", snoozeUntil, Now.AddHours(23), false));
        Assert.True(UpdatePromptPolicy.ShouldPromptForUpdate("4.0.0", "4.1.0", true, "", snoozeUntil, Now.AddHours(24), false));
    }

    [Fact]
    public void SkippedVersion_SuppressesOnlyThatVersion()
    {
        Assert.False(UpdatePromptPolicy.ShouldPromptForUpdate("4.0.0", "v4.1.0", true, "4.1.0", null, Now, false));
        Assert.True(UpdatePromptPolicy.ShouldPromptForUpdate("4.0.0", "v4.2.0", true, "4.1.0", null, Now, false));
    }

    [Fact]
    public void AutoCheckDisabled_SuppressesAutoCheck_ManualCheckOverridesAll()
    {
        var snoozeUntil = UpdatePromptPolicy.CreateSnoozeUntil(Now);
        Assert.False(UpdatePromptPolicy.ShouldPromptForUpdate("4.0.0", "4.1.0", false, "", null, Now, false));
        Assert.True(UpdatePromptPolicy.ShouldPromptForUpdate("4.0.0", "4.1.0", false, "4.1.0", snoozeUntil, Now, true));
    }

    [Fact]
    public void ShouldRunAutomaticCheck_RespectsCooldown()
    {
        Assert.False(UpdatePromptPolicy.ShouldRunAutomaticCheck(false, null, Now));
        Assert.True(UpdatePromptPolicy.ShouldRunAutomaticCheck(true, null, Now));
        Assert.False(UpdatePromptPolicy.ShouldRunAutomaticCheck(true, Now.AddHours(-11), Now));
        Assert.True(UpdatePromptPolicy.ShouldRunAutomaticCheck(true, Now.AddHours(-12), Now));
        Assert.True(UpdatePromptPolicy.ShouldRunAutomaticCheck(true, Now.AddHours(2), Now));
        Assert.True(UpdatePromptPolicy.IsNewerVersion("4.0.0", "v5"));
    }
}
