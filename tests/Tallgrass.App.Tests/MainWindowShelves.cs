using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V119-3: own shelves on Home. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowShelvesTests : HeadlessTestBase
{
    [Fact]
    public async Task ComfortPlayersCanMakeAShelfAddAGameByHandAndSeeItOnHome()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            var grid = window.CoverGrid!;
            var entry = grid.CardViews[0].Card.Entry;
            Assert.True(Assert.IsType<MenuFlyout>(window.AllGamesMoreButton.Flyout).Items.OfType<MenuItem>().Single(i => i.Name == "NewShelfMenuItem").IsVisible);
            Assert.Empty(grid.ShelfNames);

            window.ApplyShelfEdit(null, new ShelfEdit("Faves", ShelfKind.Manual, new ShelfFilter(), false));
            Assert.Equal(["Faves"], grid.ShelfNames);
            Assert.Empty(grid.ShelfViews("Faves"));

            var menu = window.BuildShelfMenu(entry);
            Assert.NotNull(menu);
            var items = ((IEnumerable<Control>)menu!.ItemsSource!).OfType<MenuItem>().ToList();
            Assert.Equal(["Faves", "New shelf..."], items.Select(i => i.Header?.ToString()));

            var shelf = new ShelfStore(library).Read().Single();
            window.ToggleOnShelf(shelf.Id, entry, remove: false);
            Assert.Single(grid.ShelfViews("Faves"));
            Assert.Equal("✓ Faves", ((IEnumerable<Control>)window.BuildShelfMenu(entry)!.ItemsSource!).OfType<MenuItem>().First().Header);

            window.ToggleOnShelf(shelf.Id, entry, remove: true);
            Assert.Empty(grid.ShelfViews("Faves"));

            window.ApplyShelfEdit(shelf, new ShelfEdit("Faves", ShelfKind.Manual, new ShelfFilter(), true));
            Assert.Empty(grid.ShelfNames);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClassicPlayersSeeTheShelfButtonTheShelfRowAndTheAddToShelfMenu()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new ShelfStore(library).Create("Faves", ShelfKind.Manual, new ShelfFilter());
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            var grid = window.CoverGrid!;
            // V200-6: shelves are always on, for Classic too.
            Assert.True(Assert.IsType<MenuFlyout>(window.AllGamesMoreButton.Flyout).Items.OfType<MenuItem>().Single(i => i.Name == "NewShelfMenuItem").IsVisible);
            Assert.Contains("Faves", grid.ShelfNames);
            Assert.NotNull(window.BuildShelfMenu(grid.CardViews[0].Card.Entry));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task DeletingAShelfAsksOnceBeforeItGoes()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            var store = new ShelfStore(library);
            var shelf = store.Create("Faves", ShelfKind.Manual, new ShelfFilter());
            var dialog = new ShelfWindow(store, shelf, [], _ => false);
            dialog.Show();
            var delete = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(dialog).OfType<Button>().Single(b => b.Name == "ShelfDelete");
            delete.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(dialog.IsVisible);
            Assert.Contains("Click again", delete.Content as string);
            delete.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.False(dialog.IsVisible);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public void TheYearTotalShrinksSoALongReadingStillFitsTheCard()
    {
        Assert.Equal(176, YearCardRenderer.TotalFontSize("42h 10m"));
        Assert.True(YearCardRenderer.TotalFontSize("1234h 05m") < 176);
        Assert.True(YearCardRenderer.TotalFontSize(new string('9', 40)) >= 72);
    }

    [Fact]
    public async Task TheShelfDialogRefusesEmptyAndDuplicateNamesAndCountsFilterMatches()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            var store = new ShelfStore(library);
            store.Create("Faves", ShelfKind.Manual, new ShelfFilter());
            var games = new List<LibraryEntry> { new MainWindow(library, _ => { }).CoverGrid!.CardViews[0].Card.Entry };
            var dialog = new ShelfWindow(store, null, games, _ => false);
            dialog.Show();
            // LF4-2: the dialog heading is drawn by the shell; the window Title is blanked by the dialog style, so it must not be the source.
            Assert.Contains(Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(dialog).OfType<TextBlock>(), t => t.Text == "New shelf");
            Assert.False(dialog.SaveButton.IsEnabled);
            dialog.NameBox.Text = "faves";
            Assert.False(dialog.SaveButton.IsEnabled);
            dialog.NameBox.Text = "Roadtrip";
            Assert.True(dialog.SaveButton.IsEnabled);

            dialog.ChooseKind(ShelfKind.Filter);
            Assert.Equal("Matches all 1 games", dialog.MatchesText);
            dialog.ToggleSystem(games[0].System);
            Assert.Equal("Matches 1 game", dialog.MatchesText);
            dialog.ToggleSystem(games[0].System);
            dialog.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
