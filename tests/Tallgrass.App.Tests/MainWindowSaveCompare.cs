using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowSaveCompareSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V121-5: the Collection > Save compare page. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowSaveCompareTests : HeadlessTestBase
{
    [Fact]
    public async Task TheSaveComparePageShowsOneCopyThenTheDiffBetweenTwoSwapsAndNeverWritesTheSave()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, ""); // V122-8: this page is a Comfort feature and a fresh library defaults to Classic
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var rom = Path.Combine(library, entry.LibraryFileName);
            var live = LibrarySavePaths.BatterySavePath(rom);
            var window = new MainWindow(library, _ => { }) { SaveCompareReader = c => SeededCompareSnapshot(newer: c.Label == SaveCompareService.NowLabel) };
            window.Show();

            // No save at all: the page says so and offers no pickers.
            window.GoTo(AppPage.Pokemon);
            Assert.Null(window.FindControl<Button>("SaveCompareButton")); // V200-14 step 2.5: Save compare lives on the Game hub (plan row 14)
            window.GoTo(AppPage.SaveCompare);
            Assert.Empty(window.SaveComparePage!.GameTitles);

            // One copy only: the empty state, no diff.
            File.WriteAllBytes(live, new byte[32768]);
            window.GoTo(AppPage.Pokemon);
            window.GoTo(AppPage.SaveCompare);
            var page = window.SaveComparePage!;
            await page.Pending;
            Assert.Single(page.Choices);
            Assert.Null(page.Diff);
            Assert.StartsWith("This game has one copy of its save so far", page.Note);

            // A kept copy and the live save: the diff reads older to newer.
            new SaveHistory(LibrarySavePaths.HistoryFolder(rom)).SnapshotSaveEnd(live);
            window.GoTo(AppPage.Pokemon);
            window.GoTo(AppPage.SaveCompare);
            page = window.SaveComparePage!;
            await page.Pending;
            Assert.Equal(2, page.Choices.Count);
            Assert.Equal(SaveCompareService.NowLabel, page.Choices[0].Label);
            Assert.NotNull(page.Diff);
            Assert.Equal(["Mudkip"], page.Diff!.Added.Select(m => m.Name));
            Assert.Equal(["Poochyena"], page.Diff.Gone.Select(m => m.Name));
            Assert.Contains("+1 and -1", page.TileValues);
            Assert.Contains("+2h 15m", page.TileValues);
            Assert.Contains("3 to 4", page.TileValues);
            Assert.Contains("Released or traded away. The save cannot say which.", page.ResultTexts);
            Assert.Contains("Lv 16 to 18", page.ResultTexts);

            // Swap flips the direction: Mudkip is now gone.
            page.Swap();
            await page.Pending;
            Assert.Equal(["Mudkip"], page.Diff!.Gone.Select(m => m.Name));

            // Comparing a copy with itself says nothing changed.
            page.Choose(0, 0);
            await page.Pending;
            Assert.True(page.Diff!.IsEmpty);
            Assert.StartsWith("These two copies are the same", page.Note);

            // V123-4: empty groups draw no card; a diff with no Pokemon or item change says "No changes" once.
            page.Choose(1, 0);
            await page.Pending;
            Assert.DoesNotContain("Changed (0)", page.ResultTexts);
            Assert.DoesNotContain("None", page.ResultTexts);
            Assert.DoesNotContain("No changes to Pokémon or items.", page.ResultTexts);
            window.SaveCompareReader = c => c.Label == SaveCompareService.NowLabel
                ? SeededCompareSnapshot(newer: false) with { Money = 4121 }
                : SeededCompareSnapshot(newer: false);
            window.GoTo(AppPage.Pokemon);
            window.GoTo(AppPage.SaveCompare);
            page = window.SaveComparePage!;
            await page.Pending;
            Assert.False(page.Diff!.IsEmpty);
            Assert.Contains("No changes to Pokémon or items.", page.ResultTexts);
            Assert.DoesNotContain("Added (0)", page.ResultTexts);
            Assert.DoesNotContain("None", page.ResultTexts);

            // Read-only: the live save was never touched.
            Assert.Equal(new byte[32768], File.ReadAllBytes(live));
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheSaveCompareGameBoxHasItsOwnFullWidthRowSoTheTitleIsNeverCutAndTheEmptyOlderBoxSaysWhy()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var entry = new LibraryImporter(library).ReadManifest().Single();
            File.WriteAllBytes(LibrarySavePaths.BatterySavePath(Path.Combine(library, entry.LibraryFileName)), new byte[32768]);
            var window = new MainWindow(library, _ => { }) { SaveCompareReader = c => SeededCompareSnapshot(newer: c.Label == SaveCompareService.NowLabel) };
            window.Show();
            window.GoTo(AppPage.SaveCompare);
            var page = window.SaveComparePage!;
            await page.Pending;
            window.UpdateLayout();
            var boxes = page.GetVisualDescendants().OfType<ComboBox>().ToList();
            var game = boxes.Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Game");
            var older = boxes.Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "From (older)");
            Assert.True(game.Bounds.Width > older.Bounds.Width * 1.9, $"game box {game.Bounds.Width} px, from box {older.Bounds.Width} px");
            var longest = new FormattedText("Pokémon HeartGold Version", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(game.FontFamily, game.FontStyle, game.FontWeight), game.FontSize, null); // the longest real game title
            Assert.True(game.Bounds.Width >= longest.Width + game.Padding.Left + game.Padding.Right + 24, $"game box {game.Bounds.Width} px, longest title {longest.Width} px"); // 24 px: the chevron
            Assert.Equal("No older copy yet", older.PlaceholderText); // one copy only: the older box is empty and says why
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ASaveThatCannotBeReadIsSaidInPlainWordsAndClassicPlayersSeeTheSaveCompareButtonToo()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, ""); // V122-8: this page is a Comfort feature and a fresh library defaults to Classic
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var rom = Path.Combine(library, entry.LibraryFileName);
            var live = LibrarySavePaths.BatterySavePath(rom);
            File.WriteAllBytes(live, new byte[32768]);
            new SaveHistory(LibrarySavePaths.HistoryFolder(rom)).SnapshotSaveEnd(live);
            var window = new MainWindow(library, _ => { }) { SaveCompareReader = _ => null };
            window.Show();
            window.GoTo(AppPage.SaveCompare);
            var page = window.SaveComparePage!;
            await page.Pending;
            Assert.Null(page.Diff);
            Assert.StartsWith("Could not read", page.Note);
            window.Close();

            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.GoTo(AppPage.Pokemon);
            Assert.Null(classic.FindControl<Button>("SaveCompareButton")); // V200-14 step 2.5: on the Game hub only
            classic.GoTo(AppPage.SaveCompare);
            Assert.Equal(AppPage.SaveCompare, classic.CurrentPage);
            classic.GoTo(AppPage.Pokemon);
            classic.GoTo(AppPage.Year); // V200-6: year-in-review is an Extra, off for a Classic player, so the link lands on Collection
            Assert.Equal(AppPage.Pokemon, classic.CurrentPage);
            classic.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of MainWindowSaveCompareTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowSaveCompareSupport
{
    internal static CompareMon CompareMonOf(string key, string name, int level) => new(key, 1, name, name, level, null, ["Tackle"]);

    internal static SaveSnapshot SeededCompareSnapshot(bool newer) => new(
        3, "RYAN", newer ? 9800 : 4120, TimeSpan.FromHours(newer ? 12.5 : 10.25), newer ? 4 : 3, newer ? 66 : 61, newer ? 66 : 58,
        newer ? [CompareMonOf("a", "Mudkip", 5), CompareMonOf("b", "Torchic", 18)] : [CompareMonOf("b", "Torchic", 16), CompareMonOf("c", "Poochyena", 12)],
        newer ? [new CompareItem("Potion", 3), new CompareItem("Pokeball", 18)] : [new CompareItem("Potion", 7)]);
}
