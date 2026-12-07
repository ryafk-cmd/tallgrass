using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-14 step 2.5: the Pokémon area. Four tabs (Dex, Vault, Team, Trainer card) under one header, each its own page with no
/// Back bar; every action of plans/V200-12.md rows 5, 7, 10, 11, 13 and 15-23 is reachable from its tab, and Back from the page it opens
/// returns to Pokémon on the same tab. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class PokemonAreaTests : HeadlessTestBase
{
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static ToggleButton Tab(MainWindow window, string name) => window.FindControl<ToggleButton>(name)!;

    [Fact]
    public async Task TheFourTabsOpenTheirPagesUnderOneHeaderWithNoBackBar()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            window.GoTo(AppPage.Pokemon);
            var header = window.FindControl<StackPanel>("PokemonHeader")!;
            Assert.True(header.IsVisible);
            Assert.Equal(["Dex", "Vault", "Team", "Trainer card"],
                window.FindControl<StackPanel>("PokemonTabs")!.Children.OfType<ToggleButton>().Select(b => (string)b.Content!));

            foreach (var (page, name) in PokemonAreaView.Tabs)
            {
                Click(Tab(window, name));
                Assert.Equal(page, window.CurrentPage);
                Assert.True(header.IsVisible);
                Assert.False(window.FindControl<StackPanel>("BackBar")!.IsVisible);
                Assert.True(window.FindControl<ToggleButton>("NavCollectionButton")!.IsChecked);
                Assert.All(PokemonAreaView.Tabs, t => Assert.Equal(t.Page == page, Tab(window, t.Button).IsChecked));
            }

            // A tab is not a sub-page: Esc stays on it.
            Click(Tab(window, "PokemonTabVault"));
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.Equal(AppPage.Vault, window.CurrentPage);

            window.GoTo(AppPage.Home);
            Assert.False(header.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EachActionIsReachableFromItsTabAndBackReturnsToPokemonOnTheSameTab()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).TurnAllExtrasOn();
            var window = new MainWindow(library, _ => { });
            window.Show();

            foreach (var (button, on, _, opens) in PokemonAreaView.Actions)
            {
                foreach (var (tab, _) in PokemonAreaView.Tabs)
                {
                    window.GoTo(tab);
                    var action = window.FindControl<Button>(button)!;
                    Assert.Equal(on is null || on == tab, action.IsEffectivelyVisible);
                    if (!action.IsEffectivelyVisible)
                    {
                        continue;
                    }

                    Assert.Contains("subnav", action.Classes);
                    Click(action);
                    Assert.Equal(opens, window.CurrentPage);
                    Assert.True(window.FindControl<StackPanel>("BackBar")!.IsVisible);
                    Assert.Equal("Back to Pokémon", window.BackButton.Content);
                    Click(window.BackButton);
                    Assert.Equal(tab, window.CurrentPage);
                }
            }

            // Plan rows 17-19: the Vault tab's own buttons (Duplicates, Compare, Tidy boxes); Back comes to the Vault tab.
            foreach (var (name, opens) in new[] { ("VaultFindDuplicatesButton", AppPage.Duplicates), ("VaultCompareTwoButton", AppPage.PokemonCompare), ("VaultTidyBoxesButton", AppPage.BoxTidy) })
            {
                window.GoTo(AppPage.Vault);
                Click(window.VaultPage!.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == name));
                Assert.Equal(opens, window.CurrentPage);
                Click(window.BackButton);
                Assert.Equal(AppPage.Vault, window.CurrentPage);
            }

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnExtraThatIsOffHidesItsActionAndTabPagesDropTheirRepeatedTitle()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { }); // a new player: the Extras are off
            window.Show();
            window.GoTo(AppPage.TrainerCard);
            Assert.True(window.FindControl<Button>("JournalButton")!.IsEffectivelyVisible);
            Assert.False(window.FindControl<Button>("YearButton")!.IsEffectivelyVisible); // year-in-review is an Extra

            // The lit tab names the page, so the Vault's own "Vault" title is hidden; its one-line explanation stays.
            window.GoTo(AppPage.Vault);
            var titles = window.VaultPage!.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("h1")).ToList();
            Assert.All(titles, t => Assert.False(t.IsVisible));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
