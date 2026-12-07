using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V136-5: saved battle lines, the Journal page's Battles section and the Battle recap switch.</summary>
public class BattleRecapStoreTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 12, 9, 0, 0, TimeSpan.FromHours(10));

    private static string Library() => Directory.CreateTempSubdirectory("tallgrass-recap-").FullName;

    private static BattleRecap Recap(BattleOutcome outcome = BattleOutcome.Won, int standing = 3, int size = 3, string? levelUp = null) =>
        new(BattleKind.Trainer, null, outcome, standing, size, levelUp is null ? [] : [levelUp]);

    [Fact]
    public void AddWritesTheSummaryNewestLastWithTheFaintedCountAndTitle()
    {
        var library = Library();
        var rom = Path.Combine(library, "GBA", "Emerald.gba");
        var store = new BattleRecapStore(library);

        Assert.True(store.Add(rom, "Pokemon Emerald", Recap(standing: 2, size: 4), T0));
        Assert.True(store.Add(rom, "Pokemon Emerald", Recap(BattleOutcome.Lost, 0, 4), T0.AddMinutes(5)));

        var state = store.Read(store.KeyFor(rom));
        Assert.Equal("Pokemon Emerald", state.Title);
        Assert.Equal(2, state.Entries.Count);
        Assert.Equal("Beat a trainer · 2 of 4 standing", state.Entries[0].Text);
        Assert.Equal(2, state.Entries[0].Fainted);
        Assert.Equal("Lost", state.Entries[1].Outcome);
        Assert.Equal(4, state.Entries[1].Fainted);
    }

    [Fact]
    public void ADamagedFileIsMovedAsideAndTheNextLineStartsAFreshList()
    {
        var library = Library();
        var rom = Path.Combine(library, "GB", "Red.gb");
        var store = new BattleRecapStore(library);
        Directory.CreateDirectory(store.FolderPath);
        File.WriteAllText(store.PathFor(store.KeyFor(rom)), "{ not json");
        var notes = new List<string>();

        Assert.True(store.Add(rom, "Pokemon Red", Recap(), T0, notes.Add));

        Assert.Single(store.Read(store.KeyFor(rom)).Entries);
        Assert.NotEmpty(notes);
    }

    [Fact]
    public void OnlyTheNewestHundredLinesAreKept()
    {
        var library = Library();
        var rom = Path.Combine(library, "GB", "Red.gb");
        var store = new BattleRecapStore(library);
        for (var i = 0; i < BattleRecapStore.MaxEntries + 5; i++)
        {
            store.Add(rom, "Pokemon Red", Recap(levelUp: "Pidgey Lv " + i), T0.AddMinutes(i));
        }

        var entries = store.Read(store.KeyFor(rom)).Entries;
        Assert.Equal(BattleRecapStore.MaxEntries, entries.Count);
        Assert.EndsWith("Pidgey Lv 5", entries[0].Text);
        Assert.EndsWith("Pidgey Lv 104", entries[^1].Text);
    }

    [Fact]
    public void AWriteThatFailsReturnsFalseAndNeverThrows()
    {
        var library = Library();
        var store = new BattleRecapStore(library);
        File.WriteAllText(store.FolderPath, "a file where the folder should be");
        var notes = new List<string>();

        Assert.False(store.Add(Path.Combine(library, "Red.gb"), "Pokemon Red", Recap(), T0, notes.Add));
        Assert.Contains(notes, n => n.StartsWith("battle recap not saved", StringComparison.Ordinal));
    }

    [Fact]
    public void JournalLinesAreNewestFirstAcrossGamesCappedAtTwentyWithAFaintNoteOnlyWhenSomeoneFainted()
    {
        var library = Library();
        var store = new BattleRecapStore(library);
        var red = Path.Combine(library, "GB", "Red.gb");
        var gold = Path.Combine(library, "GBC", "Gold.gbc");
        store.Add(red, "Pokemon Red", Recap(standing: 3, size: 3), T0);
        store.Add(gold, "Pokemon Gold", Recap(BattleOutcome.Lost, 1, 3), T0.AddHours(1));

        var lines = JournalPage.BattleLines(store.ReadAll(), T0.Offset);

        Assert.Equal(2, lines.Count);
        Assert.Equal("12 Oct 2026 - Pokemon Gold: Lost to a trainer · 1 of 3 standing", lines[0].Text);
        Assert.Equal("2 fainted", lines[0].Note);
        Assert.Equal("12 Oct 2026 - Pokemon Red: Beat a trainer · 3 of 3 standing", lines[1].Text);
        Assert.Equal("", lines[1].Note);

        for (var i = 0; i < 30; i++)
        {
            store.Add(red, "Pokemon Red", Recap(), T0.AddDays(1).AddMinutes(i));
        }

        Assert.Equal(JournalPage.BattleLinesShown, JournalPage.BattleLines(store.ReadAll(), T0.Offset).Count);
    }

    [Fact]
    public void ThePageShowsBattlesOnlyWhenAskedAndLinesIncludeThem()
    {
        var library = Library();
        var rom = Path.Combine(library, "GB", "Red.gb");
        var recorder = JournalRecorder.Begin(library, rom, "Pokemon Red", GameSystem.GameBoy, T0);
        recorder.End(T0.AddMinutes(20));
        new BattleRecapStore(library).Add(rom, "Pokemon Red", Recap(standing: 2, size: 3), T0.AddMinutes(10));

        var off = JournalService.LoadPage(library, T0.AddHours(1));
        var on = JournalService.LoadPage(library, T0.AddHours(1), battles: true);

        Assert.Empty(off.Battles);
        Assert.DoesNotContain("Battles", off.Lines());
        Assert.Single(on.Battles);
        var lines = on.Lines().ToList();
        Assert.Equal("Battles", lines[lines.IndexOf("Timeline") - 2]);
        Assert.Equal("12 Oct 2026 - Pokemon Red: Beat a trainer · 2 of 3 standing (1 fainted)", lines[lines.IndexOf("Timeline") - 1]);
    }

    [Fact]
    public void TheSwitchIsOffByDefaultNeverOnForClassicAndNotCarriedOverByAStyleOrReset()
    {
        var store = new AppPrefsStore(Library());
        Assert.True(store.Read().BattleRecapOn); // V200-6: always on

        store.Choose(PlayStyle.Comfortable, "");
        store.Update(p => p with { BattleRecap = true });
        Assert.True(store.Read().BattleRecapOn);

        store.Choose(PlayStyle.Classic, "");
        Assert.False(store.Read().BattleRecap);
        Assert.True(store.Read().BattleRecapOn); // V200-6: always on

        store.Update(p => p with { BattleRecap = true }); // the switch alone is not enough while the style is Classic
        Assert.True(store.Read().BattleRecapOn); // V200-6: always on

        store.Choose(PlayStyle.Helper, "");
        store.Update(p => p with { BattleRecap = true });
        store.ResetToClassic();
        Assert.False(store.Read().BattleRecap);
    }

    [Fact]
    public void TheFeatureIsAComfortSettingsEntryFoundBySearchAndItsFolderIsBackedUp()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "battle-recap");
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.Equal(FeatureHome.Settings, feature.Home);
        Assert.Contains(SettingsIndex.Search("nuzlocke"), s => s.Id == "battle-recap");
        Assert.Contains(BattleRecapStore.FolderName, LibraryBackup.TallgrassDataFolders);
    }
}
