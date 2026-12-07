using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-13 step 1.4: the page table. Every <see cref="AppPage"/> has one row; going to a page shows that page's panels and
/// no other page's; a Comfort-only page whose Extra is off falls back to its hub.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class ShellNavigatorTests : HeadlessTestBase
{
    private static readonly AppPage[] Hubs = [AppPage.Home, AppPage.Pokemon, AppPage.Settings];

    [Fact]
    public void EveryPageHasOneRowAndEveryParentIsAHub()
    {
        var pages = Enum.GetValues<AppPage>();
        Assert.Equal(pages.Length, ShellNavigator.Pages.Count);
        foreach (var page in pages)
        {
            var parent = ShellNavigator.HubOf(page);
            Assert.Contains(parent, Hubs);
            Assert.Equal(Hubs.Contains(page), parent == page); // a hub is its own parent, a page never is
            if (ShellNavigator.ComfortOnly(page))
            {
                Assert.DoesNotContain(page, Hubs);
            }
        }

        Assert.Equal(13, pages.Count(ShellNavigator.ComfortOnly));
        Assert.Equal(AppPage.Home, ShellNavigator.HubOf(AppPage.RunRecipes)); // V200-14 step 2.7: opened from no game
        Assert.Equal(AppPage.Pokemon, ShellNavigator.HubOf(AppPage.Year));
    }

    [Fact]
    public async Task EachPageShowsItsOwnPanelsAndNoOtherPagesPanels()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            new AppPrefsStore(library).TurnAllExtrasOn(); // the Extra-gated pages (Year, Run recipes, Tournament) open
            var window = new MainWindow(library, _ => { });
            window.Show();
            var rows = window.Shell.Rows;
            Assert.Equal(Enum.GetValues<AppPage>().Length, rows.Count);
            Assert.Equal(rows.Sum(r => r.Panels.Length), rows.SelectMany(r => r.Panels).Distinct().Count()); // no panel in two rows

            foreach (var page in Enum.GetValues<AppPage>())
            {
                window.GoTo(page);
                Assert.Equal(page, window.CurrentPage);
                foreach (var row in rows)
                {
                    foreach (var panel in row.Panels)
                    {
                        Assert.True(panel.IsVisible == (row.Page == page), $"{page}: {panel.Name} of {row.Page}");
                    }
                }
            }

            window.GoTo(AppPage.Home);
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AComfortPageWhoseExtraIsOffFallsBackToItsHub()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            new AppPrefsStore(library).HideAllExtras();
            var window = new MainWindow(library, _ => { });
            window.Show();

            window.GoTo(AppPage.RunRecipes);
            Assert.Equal(AppPage.Home, window.CurrentPage);
            window.GoTo(AppPage.Tournament);
            Assert.Equal(AppPage.Home, window.CurrentPage);
            window.GoTo(AppPage.Year);
            Assert.Equal(AppPage.Pokemon, window.CurrentPage);
            window.GoTo(AppPage.Breeding); // Comfort-only but always offered since V200-6
            Assert.Equal(AppPage.Breeding, window.CurrentPage);
            window.Close();
        }, CancellationToken.None);
    }
}
