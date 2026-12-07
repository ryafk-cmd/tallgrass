using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V119-4: export a game's save and import one back, always with a backup of the live save first.</summary>
public sealed class SaveTransferTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tg-xfer-" + Guid.NewGuid().ToString("N"));
    private readonly string _live;
    private readonly SaveHistory _history;

    public SaveTransferTests()
    {
        Directory.CreateDirectory(_root);
        _live = Path.Combine(_root, "red.sav");
        _history = new SaveHistory(Path.Combine(_root, "history"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
        }
    }

    private static SaveFile? Read(byte[] bytes) => bytes.Length == 0x8000 ? new SAV1(bytes, LanguageID.English, GameVersion.RD) : null;

    private static byte[] RedSave(string ot)
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = ot, TID16 = 17088 };
        return sav.Write().ToArray();
    }

    private string Offer(string name, byte[] bytes)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void ExportCopiesTheSaveAndRefusesAMissingSaveOrItsOwnFile()
    {
        var bytes = RedSave("RED");
        File.WriteAllBytes(_live, bytes);
        var dest = Path.Combine(_root, "out", "Red save.sav");

        Assert.Equal(bytes.Length, SaveTransfer.Export(_live, dest));
        Assert.Equal(bytes, File.ReadAllBytes(dest));

        Assert.Throws<IOException>(() => SaveTransfer.Export(_live, _live));
        Assert.Throws<FileNotFoundException>(() => SaveTransfer.Export(Path.Combine(_root, "none.sav"), dest));
        Assert.Equal("Pokémon Red save.sav", SaveTransfer.SuggestedExportName(new(GameSystem.GameBoy, "Pokémon: Red?", "", "USA", 1, "r.gb", "h", DateTimeOffset.UnixEpoch, "r.gb")).Replace(":", ""));
    }

    [Fact]
    public void ImportBacksUpTheLiveSaveBeforeItWritesTheNewOne()
    {
        var old = RedSave("OLD");
        var incoming = RedSave("NEW");
        File.WriteAllBytes(_live, old);
        var offered = Offer("friend.sav", incoming);

        var result = SaveTransfer.Import(_live, _history, offered, Read);

        Assert.True(result.Written);
        Assert.NotNull(result.BackedUp);
        Assert.Equal(incoming, File.ReadAllBytes(_live));
        Assert.Equal(old, File.ReadAllBytes(Path.Combine(_history.HistoryFolder, result.BackedUp!.FileName)));
        Assert.Contains(_history.ListVersions(), v => v.FileName == result.BackedUp.FileName);
    }

    [Fact]
    public void ImportIntoAGameWithoutASaveWritesItWithNothingToBackUp()
    {
        var incoming = RedSave("NEW");
        var result = SaveTransfer.Import(_live, _history, Offer("friend.sav", incoming), Read);

        Assert.True(result.Written);
        Assert.Null(result.BackedUp);
        Assert.Equal(incoming, File.ReadAllBytes(_live));
    }

    [Fact]
    public void ARefusedFileLeavesTheLiveSaveAndTheHistoryUntouched()
    {
        var old = RedSave("OLD");
        File.WriteAllBytes(_live, old);

        var wrongSize = SaveTransfer.Import(_live, _history, Offer("small.sav", new byte[0x2000]), Read);
        var empty = SaveTransfer.Import(_live, _history, Offer("empty.sav", []), Read);
        var missing = SaveTransfer.Import(_live, _history, Path.Combine(_root, "gone.sav"), Read);
        var junk = SaveTransfer.Import(_live, _history, Offer("junk.sav", new byte[0x8000]), _ => null);

        Assert.Equal(SaveImportProblem.WrongSize, wrongSize.Check.Problem);
        Assert.Equal(SaveImportProblem.Empty, empty.Check.Problem);
        Assert.Equal(SaveImportProblem.NotFound, missing.Check.Problem);
        Assert.Equal(SaveImportProblem.NotARecognisedSave, junk.Check.Problem);
        Assert.All(new[] { wrongSize, empty, missing, junk }, r => Assert.False(r.Written));
        Assert.Equal(old, File.ReadAllBytes(_live));
        Assert.Empty(_history.ListVersions());
    }

    [Fact]
    public void AFileForADifferentKindOfSaveIsRefusedAndAnUnrecognisedFileNeedsALiveSaveOfTheSameSize()
    {
        var redSav = new SAV1(LanguageID.English, GameVersion.RD);
        var goldSav = new SAV2(LanguageID.English, GameVersion.GD) { OT = "GOLD" };
        var gold = goldSav.Write().ToArray();
        File.WriteAllBytes(_live, new byte[gold.Length]); // same length, so only the kind of save differs
        var offered = Offer("gold.sav", gold);

        var wrongGame = SaveTransfer.Import(_live, _history, offered, b => b.AsSpan().SequenceEqual(gold) ? goldSav : redSav);

        Assert.Equal(SaveImportProblem.WrongGame, wrongGame.Check.Problem);
        Assert.False(wrongGame.Written);

        var noSaveYet = Path.Combine(_root, "other", "x.sav");
        Assert.Equal(SaveImportProblem.NotARecognisedSave, SaveTransfer.Check(noSaveYet, Offer("junk.sav", new byte[0x8000]), _ => null).Problem);
    }

    [Fact]
    public void ASaveOfAnotherHandheldIsRefusedWhenTheGameHasNoSaveYet()
    {
        var offered = Offer("gen1.sav", RedSave("ASH"));

        var wrong = SaveTransfer.Check(_live, offered, Read, GameSystem.GameBoyAdvance);
        Assert.Equal(SaveImportProblem.WrongSystem, wrong.Problem);
        Assert.True(SaveTransfer.Check(_live, offered, Read, GameSystem.GameBoy).Ok);
        Assert.False(SaveTransfer.Import(_live, _history, offered, Read, GameSystem.NintendoDS).Written);
        Assert.False(File.Exists(_live));
    }

    [Fact]
    public void ABrokenChecksumIsReportedButNotRefused()
    {
        var incoming = RedSave("NEW");
        incoming[0x2598] ^= 0xFF; // Gen 1 main checksum byte
        File.WriteAllBytes(_live, RedSave("OLD"));

        var check = SaveTransfer.Check(_live, Offer("bad.sav", incoming), Read);

        Assert.True(check.Ok);
        Assert.True(check.ChecksumsBroken);
    }
}
