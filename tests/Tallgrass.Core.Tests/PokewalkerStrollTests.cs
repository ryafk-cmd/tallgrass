using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V18-3: Pokewalker strolls on a blank HeartGold save, through the library's real layout and the Vault's
/// save-safety path (backup first, read-back).</summary>
public class PokewalkerStrollTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 3, 9, 0, 0, TimeSpan.FromHours(10));

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-walker-").FullName;

    private string Library => Path.Combine(root, "library");

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static SaveFile? LoadHg(byte[] bytes) => new SAV4HGSS(bytes);

    // A parameterless SAV4HGSS has an empty buffer (Write() throws), so build it on a zeroed 512 KB image.
    private static SAV4HGSS BlankHg() => new(new byte[0x80000]) { OT = "ASH", TID16 = 1234, SID16 = 4321, Version = GameVersion.HG, Language = (int)LanguageID.English };

    private (string Rom, string Save) Game(bool unlockField = true)
    {
        var rom = VaultTests.Import(root, "WALKER");
        var sav = BlankHg();
        var flags = new bool[SAV4HGSS.PokewalkerCourseFlagCount];
        flags[0] = unlockField;
        sav.SetPokewalkerCoursesUnlocked(flags);
        var pk = sav.BlankPKM;
        pk.Species = 16; // Pidgey
        pk.CurrentLevel = 10;
        pk.EXP = Experience.GetEXP(10, pk.PersonalInfo.EXPGrowth);
        pk.OriginalTrainerName = sav.OT;
        pk.TID16 = sav.TID16;
        pk.SID16 = sav.SID16;
        pk.PID = 0xABCDEF01;
        pk.ResetPartyStats();
        sav.SetBoxSlotAtIndex(pk, 0, 0);
        var save = LibrarySavePaths.BatterySavePath(rom);
        File.WriteAllBytes(save, sav.Write().ToArray());
        return (rom, save);
    }

    [Fact]
    public void StrollReturnsStepsAsExpWattsPokemonAndItems()
    {
        var (rom, savePath) = Game();
        var before = File.ReadAllBytes(savePath);
        var start = PokewalkerService.Start(Library, rom, 0, 0, 0, T0, LoadHg, () => false, new Random(7));
        Assert.True(start.Ok, start.Message);
        Assert.Equal(before, File.ReadAllBytes(savePath)); // starting never touches the save

        var result = PokewalkerService.Return(Library, rom, T0.AddHours(2), LoadHg, null, () => false, new Random(7), TimeSpan.FromHours(2));
        Assert.True(result.Ok, result.Message);
        Assert.Equal(6000, result.Steps);
        Assert.True(result.LeveledUp);
        Assert.Equal(300, result.Watts);

        var after = new SAV4HGSS(File.ReadAllBytes(savePath));
        var pidgey = after.GetBoxSlotAtIndex(0, 0);
        Assert.Equal(11, pidgey.CurrentLevel); // one level at most, however many steps
        Assert.Equal(300u, after.PokewalkerWatts);
        Assert.Equal(3, result.Caught!.Count);
        var found = Enumerable.Range(1, 29).Select(i => after.GetBoxSlotAtIndex(0, i)).Where(p => p.Species != 0).ToList();
        Assert.Equal(3, found.Count);
        Assert.All(found, p => Assert.Equal(233, p.MetLocation));
        Assert.InRange(result.Items!.Count, 0, 3);
        Assert.NotNull(result.Backup);
        Assert.True(File.Exists(Path.Combine(LibrarySavePaths.HistoryFolder(rom), result.Backup!)));
        Assert.Null(new PokewalkerStore(Library).Read(new PokewalkerStore(Library).KeyFor(rom)));
    }

    [Fact]
    public void SettledRecordIsClearedWithoutPayingAgain()
    {
        var (rom, savePath) = Game();
        Assert.True(PokewalkerService.Start(Library, rom, 0, 0, 0, T0, LoadHg, () => false, new Random(7)).Ok);
        var store = new PokewalkerStore(Library);
        var id = store.KeyFor(rom);
        var record = store.Read(id)!;
        record.Settled = true;
        store.Save(record);
        var before = File.ReadAllBytes(savePath);

        var result = PokewalkerService.Return(Library, rom, T0.AddHours(2), LoadHg, null, () => false, new Random(7), TimeSpan.FromHours(2));

        Assert.False(result.Ok);
        Assert.Contains("already", result.Message);
        Assert.Equal(before, File.ReadAllBytes(savePath));
        Assert.Null(store.Read(id));
    }

    [Fact]
    public void RecordThatCannotBeDeletedIsMarkedSettledAfterPaying()
    {
        var (rom, savePath) = Game();
        Assert.True(PokewalkerService.Start(Library, rom, 0, 0, 0, T0, LoadHg, () => false, new Random(7)).Ok);
        var store = new PokewalkerStore(Library);
        var id = store.KeyFor(rom);

        // Reading with FileShare.Read keeps the record from being deleted (Windows), as an antivirus scan or backup tool might.
        using (new FileStream(store.PathFor(id), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var first = PokewalkerService.Return(Library, rom, T0.AddHours(2), LoadHg, null, () => false, new Random(7), TimeSpan.FromHours(2));
            Assert.True(first.Ok, first.Message);
            var paid = File.ReadAllBytes(savePath);

            var second = PokewalkerService.Return(Library, rom, T0.AddHours(3), LoadHg, null, () => false, new Random(7), TimeSpan.FromHours(3));
            Assert.False(second.Ok);
            Assert.Equal(paid, File.ReadAllBytes(savePath)); // never paid twice
        }
    }

    [Fact]
    public void ExpIsCappedAtOneLevelAndShortStrollsGiveLittle()
    {
        var (rom, savePath) = Game();
        Assert.True(PokewalkerService.Start(Library, rom, 0, 0, 0, T0, LoadHg, () => false, new Random(1)).Ok);
        var result = PokewalkerService.Return(Library, rom, T0, LoadHg, null, () => false, new Random(1), TimeSpan.FromMinutes(6));
        Assert.True(result.Ok, result.Message);
        Assert.Equal(300, result.Steps);
        var growth = PersonalTable.HGSS.GetFormEntry(16, 0).EXPGrowth;
        Assert.Equal((int)(Experience.GetEXP(11, growth) - Experience.GetEXP(10, growth)), result.ExpGained); // capped at one level
        Assert.Empty(result.Caught!); // fewer than 500 steps: no radar search
        var after = new SAV4HGSS(File.ReadAllBytes(savePath));
        Assert.Equal(15u, after.PokewalkerWatts);
    }

    [Fact]
    public void LockedCourseGameOpenAndSecondStrollAreRefused()
    {
        var (rom, savePath) = Game(unlockField: false);
        var before = File.ReadAllBytes(savePath);
        Assert.False(PokewalkerService.Start(Library, rom, 0, 0, 0, T0, LoadHg, () => false).Ok);
        Assert.False(PokewalkerService.Start(Library, rom, 0, 0, 5, T0, LoadHg, () => false).Ok);
        Assert.Equal(VaultService.GameRunningMessage, PokewalkerService.Start(Library, rom, 0, 0, 0, T0, LoadHg, () => true).Message);
        Assert.Equal(before, File.ReadAllBytes(savePath));

        var (rom2, _) = Game();
        Assert.True(PokewalkerService.Start(Library, rom2, 0, 0, 0, T0, LoadHg, () => false).Ok);
        Assert.False(PokewalkerService.Start(Library, rom2, 0, 0, 0, T0, LoadHg, () => false).Ok);
        Assert.Equal(VaultService.GameRunningMessage, PokewalkerService.Return(Library, rom2, T0, LoadHg, null, () => true).Message);
    }

    [Fact]
    public void ReturnWithTheWalkerMissingChangesNothing()
    {
        var (rom, savePath) = Game();
        Assert.True(PokewalkerService.Start(Library, rom, 0, 0, 0, T0, LoadHg, () => false).Ok);
        var sav = new SAV4HGSS(File.ReadAllBytes(savePath));
        sav.SetBoxSlotAtIndex(sav.BlankPKM, 0, 0);
        File.WriteAllBytes(savePath, sav.Write().ToArray());
        var before = File.ReadAllBytes(savePath);
        var result = PokewalkerService.Return(Library, rom, T0.AddHours(1), LoadHg, null, () => false, null, TimeSpan.FromHours(1));
        Assert.False(result.Ok);
        Assert.Equal(before, File.ReadAllBytes(savePath));
        Assert.Null(new PokewalkerStore(Library).Read(new PokewalkerStore(Library).KeyFor(rom)));
    }

    [Fact]
    public void PlayTimeIsClippedAtTheStrollStart()
    {
        var rom = VaultTests.Import(root, "CLIP");
        var rec = JournalRecorder.Begin(Library, rom, "Clip", GameSystem.GameBoy, T0.AddHours(-1));
        rec.End(T0.AddHours(1)); // 2 hours, half before the start
        var played = PokewalkerService.PlayedSince(Library, rom, T0);
        Assert.Equal(TimeSpan.FromHours(1), played);
        Assert.Equal(3000, PokewalkerService.StepsFor(played));
        Assert.Equal(PokewalkerService.MaxSteps, PokewalkerService.StepsFor(TimeSpan.FromHours(100)));
    }

    [Fact]
    public void WalkerPokemonAreLegalForEveryCourse()
    {
        var sav = BlankHg();
        var rng = new Random(3);
        var bad = new List<string>();
        foreach (var course in PokewalkerData.Courses)
        {
            foreach (var member in course.Groups.SelectMany(g => g))
            {
                var pk = PokewalkerService.NewWalkerPokemon(sav, member, rng)!;
                var la = new LegalityAnalysis(pk);
                if (!la.Valid)
                {
                    bad.Add($"{course.Name}/{member.Name} Lv{member.Level}: {la.Report().Split('\n').FirstOrDefault(l => l.Contains("Invalid", StringComparison.Ordinal))}");
                }
            }
        }

        Assert.True(bad.Count == 0, string.Join("\n", bad.Take(8)));
    }
}
