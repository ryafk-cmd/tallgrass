using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V17-4b: the Home hero shows only facts the app really has.</summary>
public sealed class HomeHeroTests
{
    private static (string Library, LibraryEntry Entry) LibraryWithRed()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-hero-").FullName;
        var rom = Path.Combine(dir, "src.gb");
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(header, 0x134);
        header[0x104] = 0xCE; header[0x105] = 0xED; header[0x106] = 0x66; header[0x107] = 0x66;
        File.WriteAllBytes(rom, header);
        var library = Path.Combine(dir, "library");
        var importer = new LibraryImporter(library);
        importer.Import(rom, _ => false);
        return (library, importer.ReadManifest().Single());
    }

    [Fact]
    public void NeverPlayedGameSaysSoAndHasNoSaveFacts()
    {
        var (library, entry) = LibraryWithRed();
        var hero = HomeHero.For(library, entry, DateTimeOffset.Now);
        Assert.Equal("Not played yet", hero.Detail);
        Assert.False(hero.CanResume);
        Assert.Equal(entry, hero.Entry);
        Assert.Empty(hero.Party);
        Assert.Null(hero.DexCaught);
        Assert.Equal("Play", hero.PlayLabel);
    }

    [Fact]
    public void PlayLabelIsResumeWithAQuickSaveAndContinueOtherwiseOnceStarted()
    {
        var (library, entry) = LibraryWithRed();
        var hero = HomeHero.For(library, entry, DateTimeOffset.Now);
        Assert.Equal("Resume", (hero with { CanResume = true }).PlayLabel);
        Assert.Equal("Continue", (hero with { Started = true }).PlayLabel);
    }

    [Fact]
    public void PlayedGameShowsHowLongAgoAndTakesItsAccentFromTheTable()
    {
        var (library, entry) = LibraryWithRed();
        var now = new DateTimeOffset(2026, 10, 3, 12, 0, 0, TimeSpan.Zero);
        var romPath = Path.Combine(library, entry.LibraryFileName);
        JournalRecorder.Begin(library, romPath, entry.Title, GameSystem.GameBoy, now.AddHours(-3)).End(now.AddHours(-2));
        var hero = HomeHero.For(library, entry, now);
        Assert.Equal("Played 2 hours ago", hero.Detail);
        Assert.Equal(GameAccent.For(entry.Title), hero.Accent);
        Assert.Matches("^#[0-9A-F]{6}$", hero.Accent);
    }

    [Fact]
    public void PlayedAndSessionsSumTheJournalForTheGamePage()
    {
        var (library, entry) = LibraryWithRed();
        var now = new DateTimeOffset(2026, 10, 3, 12, 0, 0, TimeSpan.Zero);
        var romPath = Path.Combine(library, entry.LibraryFileName);
        Assert.Equal(0, HomeHero.For(library, entry, now).Sessions);
        JournalRecorder.Begin(library, romPath, entry.Title, GameSystem.GameBoy, now.AddHours(-5)).End(now.AddHours(-4));
        JournalRecorder.Begin(library, romPath, entry.Title, GameSystem.GameBoy, now.AddHours(-3)).End(now.AddHours(-2).AddMinutes(-30));
        var hero = HomeHero.For(library, entry, now);
        Assert.Equal(2, hero.Sessions);
        Assert.Equal(TimeSpan.FromMinutes(90), hero.Played);
    }

    [Fact]
    public void GameLauncherSaysWhetherAGameIsRunningHereOrInAnotherCopy()
    {
        var (_, entry) = LibraryWithRed();
        var alive = true;
        var elsewhere = false;
        var clock = new DateTimeOffset(2026, 10, 5, 12, 0, 0, TimeSpan.Zero);
        var launcher = new GameLauncher(_ => () => alive, _ => elsewhere, () => clock, TimeSpan.Zero);
        Assert.False(launcher.IsRunning(entry));
        Assert.Equal(LaunchOutcome.Started, launcher.Launch(entry).Outcome);
        Assert.True(launcher.IsRunning(entry));
        alive = false;
        Assert.False(launcher.IsRunning(entry));
        elsewhere = true;
        Assert.True(launcher.IsRunning(entry));
    }

    [Fact]
    public void LastPlayedLookupReadsTheJournalOnceAndAnswersNullForAGameNeverPlayed()
    {
        var (library, entry) = LibraryWithRed();
        Assert.Null(LibraryCards.LastPlayedLookup(library)(entry));
        var now = new DateTimeOffset(2026, 10, 3, 12, 0, 0, TimeSpan.Zero);
        var romPath = Path.Combine(library, entry.LibraryFileName);
        JournalRecorder.Begin(library, romPath, entry.Title, GameSystem.GameBoy, now.AddHours(-3)).End(now.AddHours(-2));
        Assert.Equal(now.AddHours(-2), LibraryCards.LastPlayedLookup(library)(entry));
    }

    /// <summary>V200-13 (Manager, item B): the shot fixture's hero showed Blue "Not played yet" although Platinum had a save, because only a
    /// journal session counted. The lead is now the game "Recently played" puts first; the first title only when nothing was played.</summary>
    [Fact]
    public void HeroLeadsWithTheNewestSessionOrSaveAndTheFirstTitleOnlyWhenNothingWasPlayed()
    {
        static LibraryEntry Game(string title) => new(GameSystem.GameBoy, title, "", "USA", 1, title + ".gb", title, DateTimeOffset.UnixEpoch, title + ".gb");
        var (blue, platinum, red) = (Game("Pokémon Blue Version"), Game("Pokémon Platinum Version"), Game("Pokémon Red Version"));
        IReadOnlyList<LibraryEntry> all = [platinum, red, blue];
        var now = new DateTimeOffset(2026, 11, 11, 12, 0, 0, TimeSpan.Zero);
        DateTimeOffset? None(LibraryEntry _) => null;

        Assert.Equal(blue, ContinueCard.Lead(all, None, None)); // nothing played: the first title
        Assert.Equal(platinum, ContinueCard.Lead(all, None, e => e == platinum ? now.AddDays(-30) : null)); // a save, no session
        Assert.Equal(red, ContinueCard.Lead(all, e => e == red ? now.AddHours(-1) : null, e => e == platinum ? now.AddDays(-30) : null));
        Assert.Equal(platinum, ContinueCard.Lead(all, e => e == red ? now.AddDays(-2) : null, e => e == platinum ? now.AddHours(-1) : null));
        Assert.Null(ContinueCard.Lead([], None, None));
    }

    [Fact]
    public void UnknownTitleGetsTheDefaultAccentAndEmeraldItsOwn()
    {
        Assert.Equal(GameAccent.Default, GameAccent.For("Some Fan Hack"));
        Assert.Equal("#3DDC97", GameAccent.For("Pokémon Emerald"));
        Assert.Equal(GameAccent.Default, GameAccent.For(null));
        Assert.NotEqual(GameAccent.For("Pokémon Emerald"), GameAccent.For("Pokémon FireRed"));
    }

    [Fact]
    public void LastSavedLineSaysHowLongAgoAndIsNullWithNoSave()
    {
        var (library, entry) = LibraryWithRed();
        var now = new DateTimeOffset(2026, 10, 6, 12, 0, 0, TimeSpan.Zero);
        var hero = HomeHero.For(library, entry, now);
        Assert.Null(hero.DexSeen);
        Assert.Null(hero.SavePlayTime);
        Assert.Null(hero.LastSaved);
        Assert.Null(hero.LastSavedLine(now));
        Assert.Equal("just now", (hero with { LastSaved = now.AddSeconds(-30) }).LastSavedLine(now));
        Assert.Equal("12 min ago", (hero with { LastSaved = now.AddMinutes(-12) }).LastSavedLine(now));
        Assert.Equal("2 h ago", (hero with { LastSaved = now.AddHours(-2) }).LastSavedLine(now));
        Assert.Equal("yesterday", (hero with { LastSaved = now.AddHours(-30) }).LastSavedLine(now));
        Assert.Equal("5 days ago", (hero with { LastSaved = now.AddDays(-5) }).LastSavedLine(now));
    }

    [Fact]
    public void GameWithASaveButNoSessionSaysWhenItWasSavedNotNeverPlayed()
    {
        // LF2-5 d1: the hero said "Not played yet" beside "Last save 5 days ago" for a game played before Tallgrass.
        var (library, entry) = LibraryWithRed();
        var romPath = Path.Combine(library, entry.LibraryFileName);
        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        var sav = new PKHeX.Core.SAV1(PKHeX.Core.LanguageID.English, PKHeX.Core.GameVersion.RD) { Badges = 0b1 };
        var bytes = sav.Write(PKHeX.Core.BinaryExportSetting.None).ToArray();
        // A blank SAV1 is not detected from bytes (PKHeX reads Gen 1 by its party and box lists): end both empty lists with 0xFF.
        bytes[0x2F2D] = 0xFF;
        bytes[0x30C1] = 0xFF;
        bytes[0x260A] = 51; // wCurMap: Viridian Forest
        File.WriteAllBytes(savePath, bytes);
        var saved = new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);
        File.SetLastWriteTimeUtc(savePath, saved.UtcDateTime);
        var hero = HomeHero.For(library, entry, saved.AddDays(5));
        Assert.Equal(0, hero.Sessions);
        Assert.Equal("5 days ago", hero.LastSavedLine(saved.AddDays(5)));
        Assert.Equal(ContinueCard.Describe(TimeSpan.FromDays(5)), hero.Detail);
        Assert.Equal("Continue", hero.PlayLabel);

        // LF2-5: the place comes from the save; a hack's maps may not match the base game's names, so it never claims one.
        // This fake ROM's hash matches no known dump, so the importer files it as a hack (V1-15): no place for it as imported.
        Assert.True(entry.IsHack);
        Assert.Null(hero.Place);
        Assert.Equal("Viridian Forest", HomeHero.For(library, entry with { IsHack = false }, saved.AddDays(5)).Place);
        Assert.Null(HomeHero.For(library, entry with { IsHack = true }, saved.AddDays(5)).Place);
    }

    [Fact]
    public void BadgeSlotsAreEight() => Assert.Equal(8, HomeHero.BadgeSlots);
}
