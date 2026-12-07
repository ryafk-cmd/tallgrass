using Xunit;

namespace Tallgrass.Core.Tests;

public class MelonDsCoreOptionsTests
{
    [Theory]
    [InlineData("melonds_touch_mode", "Touch")]
    [InlineData("melonds_console_mode", "DS")]
    [InlineData("melonds_boot_directly", "enabled")]
    [InlineData("melonds_use_fw_settings", "disabled")]
    [InlineData("melonds_language", "English")]
    public void SetsExactlyTheExpectedValueForEachKey(string key, string expectedValue)
    {
        Assert.True(MelonDsCoreOptions.Variables.TryGetValue(key, out var value));
        Assert.Equal(expectedValue, value);
    }

    [Fact]
    public void SetsNoOtherKeys()
    {
        Assert.Equal(7, MelonDsCoreOptions.Variables.Count); // D1-3 added screen layout + gap
    }
}
