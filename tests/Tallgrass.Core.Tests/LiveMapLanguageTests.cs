using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-36: a tracked game in a language live tracking has no map for says so; a known code, or a game we never track, says nothing.</summary>
public class LiveMapLanguageTests
{
    [Theory]
    [InlineData("BPED")] // Emerald, German
    [InlineData("BPEF")] // Emerald, French
    [InlineData("BPRD")] // FireRed, German
    [InlineData("BPGS")] // LeafGreen, Spanish
    [InlineData("AXVI")] // Ruby, Italian
    [InlineData("AXPJ")] // Sapphire, Japanese
    [InlineData("CPUD")] // Platinum, German
    [InlineData("bped")]
    public void AnEuOrOtherLanguageCodeOfATrackedGameGetsTheNotice(string code)
    {
        Assert.Equal(LiveMap.LanguageNoticeText, LiveMap.LanguageNotice(code));
        Assert.Contains("live tracking does not support this language yet", LiveMap.LanguageNoticeText, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("BPEE")]
    [InlineData("BPRE")]
    [InlineData("BPGE")]
    [InlineData("AXVE")]
    [InlineData("AXPE")]
    [InlineData("CPUE")]
    public void AKnownCodeGetsNoNotice(string code) => Assert.Null(LiveMap.LanguageNotice(code));

    [Theory]
    [InlineData("")] // Game Boy games carry no code
    [InlineData("IPKE")] // HeartGold: never tracked, so not a language problem
    [InlineData("IPKD")]
    [InlineData("BPE")]
    [InlineData("BPEEX")]
    public void AGameLiveTrackingNeverCoversGetsNoNotice(string code) => Assert.Null(LiveMap.LanguageNotice(code));
}
