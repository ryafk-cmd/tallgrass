using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V111-7: the official event gallery. Cards come from the PKHeX.Core data; adds are proved on a Gen 4 Platinum and a
/// Gen 5 Black blank save in a scratch folder (Gen 6/7 have no readable save here: UNVERIFIED).</summary>
public class EventGalleryTests : IDisposable
{
    private static readonly Func<bool> Closed = () => false;

    private static readonly Func<bool> Open = () => true;

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-events-").FullName;

    public void Dispose()
    {
        LibraryGuard.RomOpenHook = null;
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

    private static SAV4Pt? PlatinumSave(bool unlocked)
    {
        var path = Path.Combine(Repo(), "test-games", "fixtures", "platinum-d1-4.sav");
        if (!File.Exists(path))
        {
            return null;
        }

        var sav = new SAV4Pt(File.ReadAllBytes(path));
        sav.IsMysteryGiftUnlocked = unlocked;
        return sav;
    }

    private static SAV5BW? BlackSave()
    {
        var path = Path.Combine(Repo(), "artifacts", "ds-fw", "black", "game.sav");
        return File.Exists(path) ? new SAV5BW(File.ReadAllBytes(path)) : null;
    }

    private string Rom(string name, SaveFile sav)
    {
        var rom = Path.Combine(root, name + ".nds");
        File.WriteAllBytes(rom, [0]);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), sav.Write().ToArray());
        return rom;
    }

    private static int Slots(SaveFile sav)
    {
        var storage = ((IMysteryGiftStorageProvider)sav).MysteryGiftStorage;
        return Enumerable.Range(0, storage.GiftCountMax).Count(i => !storage.GetMysteryGift(i).IsEmpty);
    }

    private static string? FirstReceivable(int generation, string rom, Func<byte[], SaveFile?> load) =>
        EventGallery.List(generation).FirstOrDefault(c => EventGallery.Check(c.Key, rom, load, Closed) is null)?.Key;

    [Fact]
    public void ListsShippedCardsPerGenerationAndNoneForGen1To3()
    {
        foreach (var gen in new[] { 1, 2, 3 })
        {
            Assert.Empty(EventGallery.List(gen));
            Assert.Contains("no event cards", EventGallery.Note(gen));
        }

        foreach (var gen in new[] { 4, 5, 6, 7, 8, 9 })
        {
            var cards = EventGallery.List(gen);
            Assert.True(cards.Count > 50, $"Gen {gen} lists {cards.Count}");
            Assert.All(cards, c => Assert.Equal(gen, c.Generation));
            Assert.Equal($"G{gen}:0", cards[0].Key);
            Assert.Equal(cards.Count, cards.Select(c => c.Key).Distinct().Count());
        }

        Assert.Null(EventGallery.Note(4));
        Assert.Null(EventGallery.Note(7));
        Assert.NotNull(EventGallery.Note(8));
        Assert.Contains("Karrablast", EventGallery.List(5).First(c => c.Species == 588).Text);
    }

    [Fact]
    public void AddsACardToAGen4SaveAndKeepsABackup()
    {
        if (PlatinumSave(unlocked: true) is not { } sav)
        {
            return; // test-games/ is Ryan's own folder; absent on a clean checkout
        }

        var rom = Rom("platinum", sav);
        var key = FirstReceivable(4, rom, Platinum);
        Assert.True(key is not null, string.Join(" | ", EventGallery.List(4).Take(400).Select(c => EventGallery.Check(c.Key, rom, Platinum, Closed)).Distinct()));
        var before = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(rom));

        var result = EventGallery.Add(key!, rom, Platinum, gameRunning: Closed);

        Assert.True(result.Ok, result.Message);
        Assert.Contains("Mystery Gift slot 9", result.Message);
        var after = Platinum(File.ReadAllBytes(LibrarySavePaths.BatterySavePath(rom)))!;
        Assert.Equal(1, Slots(after));
        Assert.True(after.ChecksumsValid);
        Assert.NotNull(result.Backup);
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(LibrarySavePaths.HistoryFolder(rom), result.Backup!)));

        var second = EventGallery.Add(key!, rom, Platinum, gameRunning: Closed);
        Assert.True(second.Ok, second.Message);
        Assert.Equal(2, Slots(Platinum(File.ReadAllBytes(LibrarySavePaths.BatterySavePath(rom)))!));
    }

    [Fact]
    public void AddsACardToAGen5Save()
    {
        if (BlackSave() is not { } sav)
        {
            return; // artifacts/ is a build output folder, absent on a clean checkout
        }

        var rom = Rom("black", sav);
        var key = FirstReceivable(5, rom, Black);
        Assert.True(key is not null, string.Join(" | ", EventGallery.List(5).Take(3).Select(c => EventGallery.Check(c.Key, rom, Black, Closed))));

        var result = EventGallery.Add(key!, rom, Black, gameRunning: Closed);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(1, Slots(Black(File.ReadAllBytes(LibrarySavePaths.BatterySavePath(rom)))!));
    }

    [Fact]
    public void RefusesWithAReasonAndLeavesTheSaveAlone()
    {
        if (PlatinumSave(unlocked: false) is not { } locked)
        {
            return;
        }

        var rom = Rom("locked", locked);
        var bytes = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(rom));
        var gen4 = EventGallery.List(4).First(c => !(EventGallery.Check(c.Key, rom, Platinum, Closed) ?? "").Contains("cannot be received")).Key;

        Assert.Contains("A game is open", EventGallery.Check(gen4, rom, Platinum, Open));
        Assert.Contains("not unlocked", EventGallery.Check(gen4, rom, Platinum, Closed));
        Assert.Contains("is not an event card key", EventGallery.Check("nope", rom, Platinum, Closed));
        Assert.Contains("no event card G4:99999", EventGallery.Check("G4:99999", rom, Platinum, Closed));
        Assert.Contains("no save", EventGallery.Check(gen4, Path.Combine(root, "missing.nds"), Platinum, Closed));
        Assert.Contains("cannot be received", EventGallery.Check(EventGallery.List(5)[0].Key, rom, Platinum, Closed));
        Assert.False(EventGallery.Add(gen4, rom, Platinum, gameRunning: Closed).Ok);
        Assert.Equal(bytes, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(rom)));
    }

    [Fact]
    public void ASaveWithNoGiftSlotsIsRefused()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD);
        var rom = Rom("red", sav);

        var reason = EventGallery.Check(EventGallery.List(4)[0].Key, rom, b => new SAV1(b, LanguageID.English, GameVersion.RD), Closed);

        Assert.Contains("no Mystery Gift slots", reason);
    }

    [Fact]
    public void AFullGiftAlbumIsRefused()
    {
        if (BlackSave() is not { } sav)
        {
            return;
        }

        var rom = Rom("full", sav);
        var key = FirstReceivable(5, rom, Black)!;
        for (var i = 0; i < ((IMysteryGiftStorageProvider)sav).MysteryGiftStorage.GiftCountMax; i++)
        {
            Assert.True(EventGallery.Add(key, rom, Black, gameRunning: Closed).Ok);
        }

        Assert.Contains("is full", EventGallery.Check(key, rom, Black, Closed));
    }

    [Fact]
    public async Task ABusyLibraryRefusesTheWrite()
    {
        if (BlackSave() is not { } sav)
        {
            return;
        }

        var rom = Rom("busy", sav);
        var key = FirstReceivable(5, rom, Black)!;

        using var held = new ManualResetEventSlim();
        using var taken = new ManualResetEventSlim();
        var holder = Task.Run(() =>
        {
            using var gate = LibraryGuard.TryEnter();
            Assert.NotNull(gate);
            taken.Set();
            held.Wait();
        });
        taken.Wait();

        LibraryGuard.WaitHook = TimeSpan.FromMilliseconds(100);
        var result = EventGallery.Add(key, rom, Black, gameRunning: Closed);
        LibraryGuard.WaitHook = null;
        held.Set();
        await holder;

        Assert.False(result.Ok);
        Assert.Equal(LibraryGuard.BusyMessage, result.Message);
    }
}
