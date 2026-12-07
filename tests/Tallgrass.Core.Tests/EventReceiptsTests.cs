using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V148-2: the events a save already received. No save here has received an event in the game, so the positive
/// cases set the received flag through PKHeX on scratch copies of the Platinum fixture and the blank Black save (plans/V148-2.md).</summary>
public class EventReceiptsTests : IDisposable
{
    private static readonly Func<bool> Closed = () => false;

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-receipts-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static SaveFile? Platinum(byte[] bytes) => new SAV4Pt(bytes);

    private static SaveFile? Black(byte[] bytes) => new SAV5BW(bytes);

    private static string Repo()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? "";
    }

    private static byte[]? Bytes(params string[] parts)
    {
        var path = Path.Combine(Repo(), Path.Combine(parts));
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    private string Rom(string name, byte[] save)
    {
        var rom = Path.Combine(root, name + ".nds");
        File.WriteAllBytes(rom, [0]);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), save);
        return rom;
    }

    private static EventCard FlaggableCard(int generation, SaveFile sav)
    {
        var max = ((IMysteryGiftFlags)FlagsOf(sav)).MysteryGiftReceivedFlagMax;
        return EventGallery.List(generation).First(c => c.CardId > 0 && c.CardId < max);
    }

    private static object FlagsOf(SaveFile sav) => sav switch
    {
        SAV4 s => s.Mystery,
        SAV5 s => s.Mystery,
        _ => throw new ArgumentException(sav.GetType().Name),
    };

    [Fact]
    public void TheGameMadePlatinumSaveHasReceivedNothingAndSaysMysteryGiftIsLocked()
    {
        if (Bytes("test-games", "fixtures", "platinum-d1-4.sav") is not { } bytes)
        {
            return; // test-games/ is Ryan's own folder; absent on a clean checkout
        }

        var rom = Rom("platinum", bytes);

        var receipts = EventReceipts.Read(rom, Platinum);

        Assert.Equal(4, receipts.Generation);
        Assert.Empty(receipts.ReceivedIds);
        Assert.Empty(receipts.SlotIds);
        Assert.Contains("not unlocked", receipts.Note);
        Assert.All(EventGallery.List(4).Take(50), c => Assert.Equal(EventMark.None, receipts.Mark(c)));
        Assert.Equal(bytes, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(rom)));
    }

    [Fact]
    public void AGen4FlagMarksItsCardReceivedAndOnlyInItsOwnGeneration()
    {
        if (Bytes("test-games", "fixtures", "platinum-d1-4.sav") is not { } bytes)
        {
            return;
        }

        var sav = new SAV4Pt(bytes);
        var card = FlaggableCard(4, sav);
        ((IMysteryGiftFlags)sav.Mystery).SetMysteryGiftReceivedFlag(card.CardId, true);
        var written = sav.Write().ToArray();
        var rom = Rom("platinum", written);

        var receipts = EventReceipts.Read(rom, Platinum);

        Assert.Equal(new[] { card.CardId }, receipts.ReceivedIds.ToArray());
        Assert.Null(receipts.Note);
        Assert.Equal(EventMark.Received, receipts.Mark(card));
        Assert.Equal(EventMark.None, receipts.Mark(card with { Generation = 5 }));
        Assert.Equal(EventMark.None, receipts.Mark(EventGallery.List(4).First(c => c.CardId != card.CardId)));
        Assert.Equal(written, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(rom)));
    }

    [Fact]
    public void ACardAddedThroughTheGalleryShowsAsInAGiftSlot()
    {
        if (Bytes("test-games", "fixtures", "platinum-d1-4.sav") is not { } bytes)
        {
            return;
        }

        var sav = new SAV4Pt(bytes) { IsMysteryGiftUnlocked = true };
        var rom = Rom("platinum", sav.Write().ToArray());
        var card = EventGallery.List(4).First(c => c.CardId >= 0 && EventGallery.Check(c.Key, rom, Platinum, Closed) is null);

        var added = EventGallery.Add(card.Key, rom, Platinum, gameRunning: Closed);
        var receipts = EventReceipts.Read(rom, Platinum);

        Assert.True(added.Ok, added.Message);
        Assert.Contains(card.CardId, receipts.SlotIds);
        Assert.Empty(receipts.ReceivedIds);
        Assert.Null(receipts.Note);
        Assert.Equal(EventMark.InSlot, receipts.Mark(card));
    }

    [Fact]
    public void AGen5FlagMarksItsCardReceived()
    {
        if (Bytes("artifacts", "ds-fw", "black", "game.sav") is not { } bytes)
        {
            return; // artifacts/ is a build output folder, absent on a clean checkout
        }

        var blank = EventReceipts.Read(Rom("black-blank", bytes), Black);
        Assert.Equal(5, blank.Generation);
        Assert.Empty(blank.ReceivedIds);

        var sav = new SAV5BW(bytes);
        var card = FlaggableCard(5, sav);
        ((IMysteryGiftFlags)sav.Mystery).SetMysteryGiftReceivedFlag(card.CardId, true);

        var receipts = EventReceipts.Read(Rom("black", sav.Write().ToArray()), Black);

        Assert.Equal(new[] { card.CardId }, receipts.ReceivedIds.ToArray());
        Assert.Equal(EventMark.Received, receipts.Mark(card));
        Assert.Equal(EventMark.None, receipts.Mark(card with { Generation = 4 }));
    }

    [Fact]
    public void NoSaveOrABlankSaveGivesTheNoSaveNote()
    {
        var missing = EventReceipts.Read(Path.Combine(root, "missing.nds"));
        var blankPath = Rom("firered-blank", Enumerable.Repeat((byte)0xFF, 128 * 1024).ToArray());

        var blank = EventReceipts.Read(blankPath);

        foreach (var receipts in new[] { missing, blank })
        {
            Assert.Contains("no save", receipts.Note);
            Assert.Empty(receipts.ReceivedIds);
            Assert.Empty(receipts.SlotIds);
            Assert.Equal(EventMark.None, receipts.Mark(EventGallery.List(4)[0]));
        }
    }
}
