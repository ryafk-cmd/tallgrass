using Avalonia.Controls;
using Avalonia.Interactivity;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task LF2-6: Collection opens on the Living Dex grid; the other six pages are a 44 px secondary nav row; Home shows
/// "owned N / total". Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class CollectionNavTests : HeadlessTestBase
{
    // V200-14 step 2.5: the Vault and the Team builder are Pokémon tabs now; the other old routes sit in the actions row of their tab.
    private static readonly (string Button, AppPage Page, AppPage Tab)[] CollectionRoutes =
    [
        ("JournalButton", AppPage.Journal, AppPage.TrainerCard),
        ("LivingDexButton", AppPage.LivingDex, AppPage.Pokemon),
        ("EventGalleryButton", AppPage.EventGallery, AppPage.Pokemon),
        ("TransferButton", AppPage.Transfer, AppPage.Vault),
    ];

    /// <summary>Waits for an off-thread load by pumping the UI thread. A plain await on these tasks let the headless Dispatch return early
    /// and the test passed without running its asserts (LF2-6, S331: a deliberately wrong assert still passed).</summary>
    private static void Pump(Func<Task> loadOf)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs(); // the page that starts the load may only be built on this pass
        var load = loadOf();
        for (var i = 0; i < 500 && !load.IsCompleted; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(20);
        }

        Assert.True(load.IsCompletedSuccessfully);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public async Task TheCollectionNavRowHoldsEveryOldRouteAsA44PxButtonAndEachStillOpensItsPage()
    {
        await Session.Dispatch(() =>
        {
            var (scratch, _, _) = Scratch();
            var window = new MainWindow(scratch, _ => { });
            window.Show();
            window.GoTo(AppPage.Pokemon);
            Assert.NotNull(window.CollectionPage);

            foreach (var (name, page, tab) in CollectionRoutes)
            {
                window.GoTo(tab);
                window.UpdateLayout();
                var button = window.FindControl<Button>(name);
                Assert.NotNull(button);
                Assert.Contains("subnav", button!.Classes);
                Assert.Equal(44, button.Bounds.Height);

                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(page, window.CurrentPage);
            }

            Pump(() => window.HubCountsReady);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCollectionBoxIsFiveWideInAnElevenHundredWindowAndSixWideAtTwelveEighty()
    {
        await Session.Dispatch(() =>
        {
            var (scratch, _, _) = Scratch();
            var window = new MainWindow(scratch, _ => { }) { Width = 1100, Height = 800 };
            window.Show();
            window.GoTo(AppPage.Pokemon);
            Pump(() => window.CollectionPage!.Ready);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal(5, window.CollectionPage!.BoxColumns);

            window.Width = 1280;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal(6, window.CollectionPage!.BoxColumns);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>LF2-6 pictures: the Collection page and Home with a library that has saves, Dark and Light at the four QA widths, saved
    /// under artifacts/lf2/6/after (git-ignored) for the commit to name.</summary>
    [Fact]
    [Trait("Suite", "QaVisual")]
    public async Task CollectionAndHomePicturesAreSavedForTheReview()
    {
        var outDir = Directory.CreateDirectory(Path.Combine(RepoRootDir(), "artifacts", "lf2", "6", "after")).FullName;
        await Session.Dispatch(() =>
        {
            var (scratch, _, _) = Scratch();
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(scratch).Save(AppPrefs.For(PlayStyle.Classic, "1.7.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 720), (1280, 800), (1500, 900), (1920, 1080) })
                {
                    var window = new MainWindow(scratch, _ => { }) { Width = width, Height = height };
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    Pump(() => window.DexStatusReady);
                    var tag = $"{width}-{theme.ToString().ToLowerInvariant()}";
                    SaveQaFrame(window, Path.Combine(outDir, $"home-{tag}.png"));
                    window.GoTo(AppPage.Pokemon);
                    Pump(() => window.CollectionPage!.Ready);
                    SaveQaFrame(window, Path.Combine(outDir, $"collection-{tag}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task HomeShowsTheOwnedStatusOnceTheDexIsReadAndHidesItOnOtherPages()
    {
        await Session.Dispatch(() =>
        {
            var (scratch, _, _) = Scratch();
            var window = new MainWindow(scratch, _ => { });
            window.Show();
            Pump(() => window.DexStatusReady);

            Assert.Matches(@"^\d+ / \d+ owned$", window.DexStatusText);
            window.GoTo(AppPage.Settings);
            Assert.Equal("", window.DexStatusText);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
