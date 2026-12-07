using System.Text.Json;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>V200-13 step 1.3: the one <see cref="AppPrefs.KeptByReset"/> list replaces the two hand-copied ones in Choose and Reset to
/// classic; every field on it survives both paths, and what each path did with the other fields is unchanged.</summary>
public sealed class KeptByResetTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tallgrass-kept-" + Guid.NewGuid().ToString("N"));

    public KeptByResetTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>Every kept field set away from its default, plus a few that are not kept.</summary>
    private static AppPrefs Everything() => AppPrefs.For(PlayStyle.Helper, "1.9.0") with
    {
        Theme = ThemeChoice.Light,
        TextSize = TextSizeChoice.Larger,
        Display = new DisplayPrefs().WithFilter(GameSystem.GameBoy, HandheldFilter.Lcd),
        PkhexPath = "C:/pk/PKHeX.exe",
        TvMode = true,
        ReduceMotion = true,
        MicaBackdrop = true,
        ColourSafeMarks = true,
        IntroCards = false,
        AutoBackupKeep = 9,
        AutoBackupFolder = "D:/backups",
        AutoBackupDays = 7,
        AutoBackupChosen = true,
        TourPending = true,
        UiSounds = true,
        CouchMode = true,
        SoulLink = true,
        LastLinkPair = new LinkPairMemory("a.gb", "b.gb", true),
        LastSoulLinkRuns = new SoulLinkRunsMemory("r1", "r2"),
        ExtrasOn = ["party-panel"],
        SwitchDiet = 1,
    };

    private static string Field(AppPrefs prefs, string name) =>
        JsonSerializer.Serialize(typeof(AppPrefs).GetProperty(name)!.GetValue(prefs));

    [Fact]
    public void EveryKeptFieldIsSetAwayFromItsDefaultInTheTestPrefs()
    {
        var from = Everything();
        foreach (var name in AppPrefs.KeptByResetFields)
        {
            Assert.NotEqual(Field(new AppPrefs(), name), Field(from, name));
        }
    }

    [Fact]
    public void KeptByResetCopiesTheListedFieldsAndNothingElse()
    {
        var from = Everything();
        var to = AppPrefs.For(PlayStyle.Classic, "2.0.0");
        var kept = AppPrefs.KeptByReset(from, to);
        foreach (var property in typeof(AppPrefs).GetProperties().Where(p => p.CanWrite))
        {
            var expected = AppPrefs.KeptByResetFields.Contains(property.Name) ? from : to;
            Assert.True(Field(expected, property.Name) == Field(kept, property.Name), property.Name);
        }
    }

    [Theory]
    [InlineData(PlayStyle.Classic)]
    [InlineData(PlayStyle.Comfortable)]
    [InlineData(PlayStyle.Helper)]
    public void ChooseKeepsEveryListedFieldAndItsOwnExtras(PlayStyle style)
    {
        var store = new AppPrefsStore(_root);
        var from = Everything();
        store.Save(from);

        var after = store.Choose(style, "2.0.0");

        foreach (var name in AppPrefs.KeptByResetFields)
        {
            Assert.True(Field(from, name) == Field(after, name), name);
        }

        Assert.True(after.CouchMode);
        Assert.True(after.SoulLink);
        Assert.Equal(from.LastLinkPair, after.LastLinkPair);
        Assert.Equal(from.LastSoulLinkRuns, after.LastSoulLinkRuns);
        Assert.Equal(style, after.Style);
        Assert.Equal("2.0.0", after.LastSeenVersion);
        Assert.Equal(style != PlayStyle.Classic, after.UiSounds); // Classic drops the player's sounds, the others keep them (V115 review S2)
    }

    [Fact]
    public void ResetToClassicKeepsEveryListedFieldAndTurnsTheRestOff()
    {
        var store = new AppPrefsStore(_root);
        var from = Everything();
        store.Save(from);

        var after = store.ResetToClassic();

        foreach (var name in AppPrefs.KeptByResetFields)
        {
            Assert.True(Field(from, name) == Field(after, name), name);
        }

        Assert.Equal(PlayStyle.Classic, after.Style);
        Assert.Equal("1.9.0", after.LastSeenVersion);
        Assert.False(after.CouchMode);
        Assert.False(after.SoulLink);
        Assert.False(after.UiSounds);
        Assert.Null(after.LastLinkPair);
        Assert.Empty(after.ExtrasOn);
    }

    [Fact]
    public void ANeverAnsweredFileStillGetsTheTourOnChoose()
    {
        var store = new AppPrefsStore(_root);
        store.Save(new AppPrefs { TourPending = false });

        Assert.True(store.Choose(PlayStyle.Classic, "2.0.0").TourPending);
    }
}
