using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-14 step 2.7c (replaces ToolsIntentTests): the Tools page is gone, and each of the 17 features it held is reachable from
/// its new home, read from <see cref="FeatureCatalogue"/>: Home (the Hacks shelf and the All games menu), Settings (Library and saves
/// rows) or a game's page (its contextual actions; the Link Room's own features through its Link with another game action). Runs on
/// the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class ContextualActionsTests : HeadlessTestBase
{
    /// <summary>Each old Tools id, its new home, and what reaches it there: a control name on Home or Settings, or a game page action id.</summary>
    private static readonly (string Id, FeatureHome Home, string Reach)[] OldTools =
    [
        ("add-hack", FeatureHome.Home, "AddHackMenuItem"),
        ("patch-apply-anyway", FeatureHome.Home, "AddHackMenuItem"), // a question inside the Add a ROM hack flow
        ("studio-hacks", FeatureHome.Home, "StudioHacksMenuItem"), // shown only beside a Studio folder (StudioHacksViewTests)
        ("library-care", FeatureHome.Settings, "SettingsLibraryCareButton"),
        ("profiles", FeatureHome.Settings, "SettingsProfilesButton"),
        ("randomize", FeatureHome.GamePage, "randomize"),
        ("link-room", FeatureHome.GamePage, "link-room"),
        ("link-last-pair", FeatureHome.GamePage, "link-room"),
        ("couch-mode", FeatureHome.GamePage, "link-room"),
        ("ds-trade", FeatureHome.GamePage, "link-room"),
        ("link-table", FeatureHome.GamePage, "link-room"),
        ("link-wifi", FeatureHome.GamePage, "link-room"),
        ("couch-tournament", FeatureHome.GamePage, "link-room"), // the Link Room's "Set up a tournament"
        ("prints", FeatureHome.GamePage, "prints"),
        ("soul-link", FeatureHome.GamePage, "soul-link"),
        ("run-recipes", FeatureHome.GamePage, "run-recipes"),
        ("pokewalker", FeatureHome.GamePage, "pokewalker"),
    ];

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public void EachOldToolsFeatureHasItsNewHomeInTheCatalogue()
    {
        Assert.Equal(17, OldTools.Select(t => t.Id).Distinct().Count());
        Assert.All(OldTools, t => Assert.Equal(t.Home, FeatureCatalogue.Find(t.Id)?.Home));
    }

    [Fact]
    public async Task EachOldToolsFeatureIsReachableFromItsNewHome()
    {
        await Session.Dispatch(() =>
        {
            // The game page actions, over three games: Emerald (most), HeartGold (Pokewalker), Red (Game Boy Printer).
            var actions = new HashSet<string>();
            void Collect(string library)
            {
                new AppPrefsStore(library).TurnAllExtrasOn();
                var w = new MainWindow(library, _ => { });
                w.Show();
                w.SelectCard(0);
                actions.UnionWith(w.GameHub.ActionIds);
                w.Close();
            }

            var (emerald, entry) = GameHubActionsTests.EmeraldWithSaveAndRun();
            Collect(emerald);
            Collect(PokewalkerViewTests.NewLibraryWithHeartGold());
            Collect(NewLibraryWithOneRedGame());

            var window = new MainWindow(emerald, _ => { });
            window.Show();
            foreach (var (id, home, reach) in OldTools)
            {
                switch (home)
                {
                    case FeatureHome.Home:
                        Assert.True(window.FindControl<MenuItem>(reach) is not null, $"{id}: no {reach} on Home");
                        break;
                    case FeatureHome.Settings:
                        window.GoTo(AppPage.Settings);
                        window.OpenSettingsSectionForTest("library");
                        var row = window.FindControl<Button>(reach)!;
                        Assert.True(row.IsEffectivelyVisible, $"{id}: {reach} is not shown in Settings > Library and saves");
                        Click(row);
                        Assert.Equal(id == "profiles" ? AppPage.Profiles : AppPage.LibraryCare, window.CurrentPage);
                        break;
                    default:
                        Assert.True(actions.Contains(reach), $"{id}: no {reach} action on a game page");
                        break;
                }
            }

            // The Link Room's own features (last pair, couch mode, DS trade, Link Table, Wi-Fi, tournament) are inside it, opened from a game.
            window.GoTo(AppPage.Home);
            window.SelectCard(0);
            window.SelectGameTab(GameTab.Connect);
            Click(window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "GameActionlink-room"));
            Assert.Equal(AppPage.LinkRoom, window.CurrentPage);
            Assert.Equal("Back to " + entry.Title, window.BackButton.Content);
            Assert.Contains(window.GetLogicalDescendants().OfType<Button>(), b => b.Name == "LinkRoomTournamentButton");
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
