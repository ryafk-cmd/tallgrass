using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowSaveCompareSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V163-RL minor 5: the Save compare "Not stored" badge tile (a game whose save keeps no badge count) is a word
/// value on one line, with the same row height as its number tiles. Writes test-results/visual/save-compare-notstored-*.png.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowSaveCompareNotStoredTests : HeadlessTestBase
{
    [Fact]
    public async Task TheSaveCompareBadgeTileSaysNotStoredOnOneLineInBothThemes()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var rom = Path.Combine(library, entry.LibraryFileName);
            var live = LibrarySavePaths.BatterySavePath(rom);
            File.WriteAllBytes(live, new byte[32768]);
            new SaveHistory(LibrarySavePaths.HistoryFolder(rom)).SnapshotSaveEnd(live);

            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var window = new MainWindow(library, _ => { })
                {
                    Width = 1100,
                    Height = 800,
                    SaveCompareReader = c => SeededCompareSnapshot(newer: c.Label == SaveCompareService.NowLabel) with { BadgeCount = null },
                };
                window.FreezeClockForTest("9:41 AM");
                window.Show();
                Ui.ApplyTheme(Avalonia.Application.Current!, theme);
                window.GoTo(AppPage.Pokemon);
                window.GoTo(AppPage.SaveCompare);
                var page = window.SaveComparePage!;
                await page.Pending;

                Assert.False(page.Diff!.Badges.Stored);
                var block = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Not stored" && t.Classes.Contains("statword"));
                var number = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "+2h 15m");
                CaptureQaFrame(window).Save(Path.Combine(QaOutDir(), $"save-compare-notstored-{theme.ToString().ToLowerInvariant()}.png"),
                    new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                Assert.True(block.Bounds.Height > 0 && block.Bounds.Height < number.Bounds.Height * 1.5, $"Not stored is {block.Bounds.Height} tall, a number tile {number.Bounds.Height}");
                window.Close();
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }
}
