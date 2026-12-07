using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

public class SmdhInfoTests
{
    private const int TitlesOffset = 8;
    private const int TitleEntrySize = 0x200;

    private static byte[] BuildSmdh(params (int language, string title)[] titles)
    {
        var data = new byte[TitlesOffset + (16 * TitleEntrySize)];
        "SMDH"u8.CopyTo(data);
        // version/reserved (bytes 4-7) left zero; not read.
        foreach (var (language, title) in titles)
        {
            var offset = TitlesOffset + (language * TitleEntrySize);
            var bytes = Encoding.Unicode.GetBytes(title);
            bytes.CopyTo(data, offset);
        }

        return data;
    }

    [Fact]
    public void ReadsEnglishTitle()
    {
        var smdh = BuildSmdh((SmdhInfo.EnglishLanguageIndex, "Pokémon Sun"));
        Assert.Equal("Pokémon Sun", SmdhInfo.ReadTitle(smdh));
    }

    [Fact]
    public void FallsBackToJapaneseWhenEnglishIsEmpty()
    {
        var smdh = BuildSmdh((SmdhInfo.JapaneseLanguageIndex, "ポケモン サン"));
        Assert.Equal("ポケモン サン", SmdhInfo.ReadTitle(smdh));
    }

    [Fact]
    public void FallsBackToFirstNonEmptyLanguageWhenNeitherEnglishNorJapaneseSet()
    {
        var smdh = BuildSmdh((3, "Pokémon Sonne")); // German
        Assert.Equal("Pokémon Sonne", SmdhInfo.ReadTitle(smdh));
    }

    [Fact]
    public void PrefersEnglishOverJapaneseWhenBothSet()
    {
        var smdh = BuildSmdh((SmdhInfo.JapaneseLanguageIndex, "ポケモン サン"), (SmdhInfo.EnglishLanguageIndex, "Pokémon Sun"));
        Assert.Equal("Pokémon Sun", SmdhInfo.ReadTitle(smdh));
    }

    [Fact]
    public void ReadsASpecificLanguageIndexDirectly()
    {
        var smdh = BuildSmdh((2, "Pokémon Soleil")); // French
        Assert.Equal("Pokémon Soleil", SmdhInfo.ReadTitle(smdh, 2));
        Assert.Equal("", SmdhInfo.ReadTitle(smdh, SmdhInfo.EnglishLanguageIndex));
    }

    [Fact]
    public void OutOfRangeLanguageIndexReturnsEmpty()
    {
        var smdh = BuildSmdh((SmdhInfo.EnglishLanguageIndex, "Pokémon Sun"));
        Assert.Equal("", SmdhInfo.ReadTitle(smdh, -1));
        Assert.Equal("", SmdhInfo.ReadTitle(smdh, 16));
    }

    [Fact]
    public void NotAnSmdhBlobReturnsEmpty()
    {
        Assert.False(SmdhInfo.IsSmdh(new byte[16]));
        Assert.Equal("", SmdhInfo.ReadTitle(new byte[16]));
    }

    [Fact]
    public void TruncatedBlobReturnsEmptyRatherThanThrowing()
    {
        var truncated = "SMDH"u8.ToArray(); // magic only, nowhere near a full title entry
        Assert.True(SmdhInfo.IsSmdh(truncated));
        Assert.Equal("", SmdhInfo.ReadTitle(truncated));
        Assert.Equal("", SmdhInfo.ReadTitle(truncated, SmdhInfo.EnglishLanguageIndex));
    }

    [Fact]
    public void LongTitleIsNulTerminatedNotPaddingFilled()
    {
        // A real short description is padding-filled with 0x0000 after the NUL; verify we stop there
        // rather than including trailing NULs/garbage in the returned string.
        var smdh = BuildSmdh((SmdhInfo.EnglishLanguageIndex, "Short"));
        var title = SmdhInfo.ReadTitle(smdh, SmdhInfo.EnglishLanguageIndex);
        Assert.Equal("Short", title);
        Assert.DoesNotContain('\0', title);
    }
}
