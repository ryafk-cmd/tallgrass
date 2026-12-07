using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V119-8: the Collection > Year in review page. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowYearTests : HeadlessTestBase
{
    internal static YearInReviewModel SeededYear(YearPeriodKind kind, bool empty = false) => new(
        kind, kind == YearPeriodKind.Year ? "Your year in Tallgrass" : "Your last 30 days", "1 Jan to 9 Oct 2026",
        new DateOnly(2026, 1, 1), new DateOnly(2026, 10, 9),
        empty ? TimeSpan.Zero : TimeSpan.FromHours(112.5), empty ? 0 : 61, empty ? 0 : 38,
        empty ? [] : [new YearGameLine("Pokemon Emerald", TimeSpan.FromHours(54)), new YearGameLine("Pokemon Red", TimeSpan.FromHours(31)), new YearGameLine("Pokemon Platinum", TimeSpan.FromHours(20))],
        empty ? 0 : 2, empty ? null : new DateOnly(2026, 3, 2), empty ? TimeSpan.Zero : TimeSpan.FromHours(6.5),
        empty ? 0 : 8, empty ? 0 : 3, empty ? 0 : 1, empty ? 0 : 1);

    [Fact]
    public async Task TheYearPageShowsAnEmptyStateThenASeededCardSwitchesItsPartsAndSavesAPicture()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, ""); // V122-8: this page is a Comfort feature and a fresh library defaults to Classic
            var folder = Path.Combine(library, "year-out");
            Directory.CreateDirectory(folder);
            var revealed = new List<string>();
            var window = new MainWindow(library, _ => { }) { RevealFile = revealed.Add, JourneyCardFolderPicker = () => Task.FromResult<string?>(folder), YearModelLoader = k => SeededYear(k, empty: true) };
            window.Show();

            // Empty: nothing recorded, so the empty text shows and the picture cannot be saved.
            window.GoTo(AppPage.TrainerCard); // V200-14 step 2.5: Year in review is an action of the Trainer card tab
            Assert.True(window.FindControl<Button>("YearButton")!.IsEffectivelyVisible);
            window.GoTo(AppPage.Year);
            var page = window.YearPage!;
            Assert.True(page.EmptyShown);
            Assert.False(page.CanSave);

            // Seeded: the preview is there and the four switches change what the card says.
            window.YearModelLoader = k => SeededYear(k);
            window.GoTo(AppPage.Pokemon);
            window.GoTo(AppPage.Year);
            page = window.YearPage!;
            Assert.False(page.EmptyShown);
            Assert.True(page.CanSave);
            Assert.Equal(YearPeriodKind.Year, page.Model.Kind);
            Assert.Equal(new YearCardOptions(true, true, true, true), page.Options);
            page.SetSwitch("Busiest", false);
            page.SetSwitch("Games", false);
            Assert.Equal(new YearCardOptions(false, true, false, true), page.Options);
            page.ChoosePeriod(YearPeriodKind.Last30Days);
            Assert.Equal(YearPeriodKind.Last30Days, page.Model.Kind);

            // Saving writes a 1080x1920 PNG into the chosen folder, and a second save never overwrites the first.
            await page.SaveAsync();
            var files = Directory.GetFiles(folder, "*.png");
            Assert.Single(files);
            var image = PngReader.Decode(File.ReadAllBytes(files[0]))!;
            Assert.Equal((1080, 1920), (image.Width, image.Height));
            Assert.Contains("Saved to", page.Status);
            await page.SaveAsync();
            Assert.Equal(2, Directory.GetFiles(folder, "*.png").Length);
            Assert.Equal(2, revealed.Count);
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClassicPlayersSeeNoYearButton()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Pokemon);
            Assert.False(window.FindControl<Button>("YearButton")!.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
