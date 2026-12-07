using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V119-2: pins and the Ready badge. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowPinsTests : HeadlessTestBase
{
    [Fact]
    public async Task ComfortPlayersGetAPinStarARowAndAReadyChipAndPinningMovesTheGameToThePinnedRow()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            var grid = window.CoverGrid!;
            Assert.Empty(grid.PinnedViews);
            Assert.All(grid.CardViews, c => Assert.False(c.IsPinned));
            Assert.All(grid.CardViews, c => Assert.Null(c.ReadyText)); // the test game has no save: "No save yet" is a Game page hint, not a card chip

            window.SelectCard(0);
            var pin = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "GamePinButton");
            Assert.Equal("☆ Pin", pin.Content);
            Assert.Contains(window.GetVisualDescendants().OfType<Border>(), b => b.Name == "GameReadyChip");

            window.TogglePin(grid.CardViews[0].Card.Entry);
            Assert.Equal("★ Pinned", pin.Content);
            Assert.Single(grid.PinnedViews);
            Assert.Equal("PinnedCard0", grid.PinnedViews[0].Name);
            Assert.True(grid.CardViews[0].IsPinned);
            Assert.True(File.Exists(Path.Combine(library, PinStore.FileName)));

            window.TogglePin(grid.CardViews[0].Card.Entry);
            Assert.Empty(grid.PinnedViews);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClassicPlayersNowGetThePinStarAndReadyChipToo()
    {
        await Session.Dispatch(() =>
        {
            // V200-6: pins are always on, so an upgraded Classic player (ComfortFeatures false) gets them too.
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            Assert.False(new AppPrefsStore(library).Read().ComfortFeatures);
            var grid = window.CoverGrid!;
            Assert.Empty(grid.PinnedViews);
            Assert.All(grid.CardViews, c => Assert.Null(c.ReadyText));

            window.SelectCard(0);
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => b.Name == "GamePinButton");
            Assert.Contains(window.GetVisualDescendants().OfType<Border>(), b => b.Name == "GameReadyChip");
            window.TogglePin(grid.CardViews[0].Card.Entry);
            Assert.Single(grid.PinnedViews);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
