using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V1201-5: cheat codes per game (parser, store, session rules).</summary>
public class GameCheatsTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-cheats-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string Rom(string name)
    {
        var path = Path.Combine(root, name + ".gba");
        File.WriteAllBytes(path, [1, 2, 3, name.Length == 0 ? (byte)0 : (byte)name[0]]);
        return path;
    }

    [Fact]
    public void GameBoyFormatsAreRecognisedAndNormalised()
    {
        var shark = CheatParser.Parse(GameSystem.GameBoy, "01ffd0c0");
        Assert.True(shark.Ok);
        Assert.Equal(CheatType.GameShark, shark.Type);
        Assert.Equal(["01FFD0C0"], shark.Lines);

        var genie9 = CheatParser.Parse(GameSystem.GameBoyColor, "00a-17b-3be");
        Assert.Equal(CheatType.GameGenie, genie9.Type);
        Assert.Equal(["00A-17B-3BE"], genie9.Lines);

        var genie6 = CheatParser.Parse(GameSystem.GameBoy, "00A17B");
        Assert.Equal(["00A-17B"], genie6.Lines);

        var two = CheatParser.Parse(GameSystem.GameBoy, "01FFD0C0\r\n01FFD1C0\r\n\r\n");
        Assert.Equal(2, two.Lines.Count);
        Assert.Equal("Looks like a GameShark code for Game Boy. 2 lines.", two.Describe(GameSystem.GameBoy));
    }

    [Fact]
    public void AdvanceCodesAreTwoWordsAndGameGenieIsRefused()
    {
        var ar = CheatParser.Parse(GameSystem.GameBoyAdvance, "02001000000000ff");
        Assert.True(ar.Ok);
        Assert.Equal(["02001000 000000FF"], ar.Lines);
        Assert.False(CheatParser.Parse(GameSystem.GameBoyAdvance, "01FFD0C0").Ok);
        Assert.False(CheatParser.Parse(GameSystem.GameBoyAdvance, "00A-17B-3BE").Ok);
    }

    [Fact]
    public void BadCodesAreRefusedWithTheLineNumber()
    {
        Assert.Equal("Type or paste a code.", CheatParser.Parse(GameSystem.GameBoy, "  \n ").Error);
        Assert.Equal("Line 2 is not a valid code.", CheatParser.Parse(GameSystem.GameBoy, "01FFD0C0\n01FFD0G0").Error);
        Assert.Equal("Line 1 is not a valid code.", CheatParser.Parse(GameSystem.GameBoy, "01FFD").Error);
        Assert.Equal("Line 2 is not a valid code.", CheatParser.Parse(GameSystem.GameBoy, "01FFD0C0\n00A-17B-3BE").Error);
        Assert.Contains("40", CheatParser.Parse(GameSystem.GameBoy, string.Join('\n', Enumerable.Repeat("01FFD0C0", CheatParser.MaxLines + 1))).Error);
        Assert.False(CheatParser.Parse(GameSystem.NintendoDS, "01FFD0C0").Ok);
        Assert.False(CheatParser.Parse(GameSystem.Nintendo3DS, "01FFD0C0").Ok);
    }

    [Fact]
    public void CoreCodeJoinsLinesWithPlus()
    {
        var cheat = new GameCheat { Lines = ["01FFD0C0", "01FFD1C0"] };
        Assert.Equal("01FFD0C0+01FFD1C0", cheat.CoreCode);
    }

    [Fact]
    public void StoreRoundTripNewestFirstAndSwitchesStick()
    {
        var store = new GameCheatsStore(root);
        var rom = Rom("a");
        var t = DateTimeOffset.UtcNow;
        var first = store.Add(rom, GameSystem.GameBoy, "  Infinite money ", "01FFD0C0", null, t);
        var second = store.Add(rom, GameSystem.GameBoy, "Walk through walls", "00A-17B-3BE", null, t.AddMinutes(5));
        Assert.Equal(["Walk through walls", "Infinite money"], store.Read(rom).Select(c => c.Name));
        Assert.Empty(store.Enabled(rom));

        Assert.True(store.SetEnabled(rom, first.Id, true));
        Assert.Equal([first.Id], store.Enabled(rom).Select(c => c.Id));

        Assert.True(store.Update(rom, GameSystem.GameBoy, second.Id, "Walls", "00A-17B-3BF"));
        var edited = store.Read(rom)[0];
        Assert.Equal("Walls", edited.Name);
        Assert.Equal(second.Id, edited.Id);
        Assert.Equal(["00A-17B-3BF"], edited.Lines);

        Assert.Equal(1, store.TurnAllOff(rom));
        Assert.Empty(store.Enabled(rom));
        Assert.Equal(0, store.TurnAllOff(rom));

        Assert.True(store.Remove(rom, first.Id));
        Assert.False(store.Remove(rom, first.Id));
        Assert.False(store.SetEnabled(rom, first.Id, true));
        Assert.False(store.Update(rom, GameSystem.GameBoy, first.Id, "x", "01FFD0C0"));
        Assert.Single(store.Read(rom));
    }

    [Fact]
    public void LimitsAreEnforced()
    {
        var store = new GameCheatsStore(root);
        var rom = Rom("b");
        Assert.Throws<ArgumentException>(() => store.Add(rom, GameSystem.GameBoy, "   ", "01FFD0C0"));
        Assert.Throws<ArgumentException>(() => store.Add(rom, GameSystem.GameBoy, new string('x', GameCheatsStore.MaxNameLength + 1), "01FFD0C0"));
        Assert.Throws<ArgumentException>(() => store.Add(rom, GameSystem.GameBoy, "bad", "zzzz"));
        Assert.Null(store.LimitProblem(rom));
        for (var i = 0; i < GameCheatsStore.MaxCodes; i++)
        {
            store.Add(rom, GameSystem.GameBoy, "c" + i, "01FFD0C0");
        }

        Assert.Contains("50", store.LimitProblem(rom));
        Assert.Throws<ArgumentException>(() => store.Add(rom, GameSystem.GameBoy, "one more", "01FFD0C0"));
        Assert.Equal(GameCheatsStore.MaxCodes, store.Read(rom).Count);
    }

    [Fact]
    public void ACorruptFileIsMovedAsideAndReadsAsEmpty()
    {
        var store = new GameCheatsStore(root);
        var rom = Rom("c");
        Directory.CreateDirectory(store.FolderPath);
        File.WriteAllText(store.PathFor(rom), "{ not json");
        string? said = null;
        Assert.Empty(store.Read(rom, m => said = m));
        Assert.NotNull(said);
        Assert.True(File.Exists(store.PathFor(rom) + ".corrupt"));
        store.Add(rom, GameSystem.GameBoy, "fresh start", "01FFD0C0");
        Assert.Single(store.Read(rom));
    }

    [Fact]
    public void TwoGamesNeverShareAFileAndTheFolderIsInTheLibraryBackup()
    {
        var store = new GameCheatsStore(root);
        var a = Rom("alpha");
        var b = Rom("beta");
        Assert.NotEqual(store.PathFor(a), store.PathFor(b));
        store.Add(a, GameSystem.GameBoy, "only a", "01FFD0C0");
        Assert.Empty(store.Read(b));
        Assert.Contains(GameCheatsStore.FolderName, LibraryBackup.TallgrassDataFolders);
    }

    [Fact]
    public void SavesAndStatesAreNeverTouched()
    {
        var store = new GameCheatsStore(root);
        var rom = Rom("d");
        var sav = Path.ChangeExtension(rom, ".sav");
        var states = Path.Combine(root, "d.states");
        Directory.CreateDirectory(states);
        File.WriteAllBytes(sav, [9, 8, 7, 6]);
        File.WriteAllBytes(Path.Combine(states, "slot1.state"), [5, 4, 3]);
        File.SetAttributes(sav, FileAttributes.ReadOnly);
        var savBefore = File.ReadAllBytes(sav);
        var stateWritten = File.GetLastWriteTimeUtc(Path.Combine(states, "slot1.state"));

        var cheat = store.Add(rom, GameSystem.GameBoy, "x", "01FFD0C0");
        store.SetEnabled(rom, cheat.Id, true);
        store.TurnAllOff(rom);
        store.Remove(rom, cheat.Id);

        Assert.Equal(savBefore, File.ReadAllBytes(sav));
        Assert.Equal(stateWritten, File.GetLastWriteTimeUtc(Path.Combine(states, "slot1.state")));
        Assert.Equal([Path.Combine(states, "slot1.state")], Directory.GetFiles(states));
        File.SetAttributes(sav, FileAttributes.Normal);
    }

    [Fact]
    public void TrackersPauseOnceAnyCheatWasOnAndNotBefore()
    {
        var session = new CheatSession();
        Assert.False(CheatRules.PausesTrackers(session));
        session.Update(0);
        Assert.False(CheatRules.PausesTrackers(session));
        session.Update(1);
        Assert.True(CheatRules.PausesTrackers(session));
        session.Update(0);
        Assert.True(CheatRules.PausesTrackers(session));
    }

    [Fact]
    public void CheatsAreAComfortFeatureForHandheldsOnly()
    {
        var feature = FeatureCatalogue.Find("game-cheats");
        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.False(feature.OnForClassic);
        Assert.True(CheatParser.Supports(GameSystem.GameBoy));
        Assert.True(CheatParser.Supports(GameSystem.GameBoyColor));
        Assert.True(CheatParser.Supports(GameSystem.GameBoyAdvance));
        Assert.False(CheatParser.Supports(GameSystem.NintendoDS));
        Assert.False(CheatParser.Supports(GameSystem.Nintendo3DS));
        Assert.False(CheatParser.Supports(GameSystem.Unknown));
    }
}
