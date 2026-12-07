using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.CoverCardViewSupport;
using static Tallgrass.App.Tests.TvViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-7: the library's tile panel (equal columns that fill the width, one tile size). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class CoverTilePanelTests : HeadlessTestBase
{
    [Theory]
    [InlineData(1020, 6, 160)]
    [InlineData(1240, 7, 166.86)]
    [InlineData(832, 6, 128.67)] // V200-13: the row of an 880 DIP (1100 px) window: 161 px covers
    [InlineData(1200, 7, 161.14)] // the row of a 1280 DIP (1600 px) window: 201 px covers
    [InlineData(1500, 7, 204)]
    [InlineData(300, 2, 144)]
    public void TheTilePanelFillsTheRowWithAsManyColumnsAsFit(double width, int columns, double tile)
    {
        Assert.Equal(columns, CoverTilePanel.ColumnsFor(width));
        Assert.Equal(tile, CoverTilePanel.TileWidthFor(width), 0.01);
    }

    [Fact]
    public async Task TheTilePanelGivesEveryTileInARowTheSameSizeAndLeftAlignsTheLastRow()
    {
        await Session.Dispatch(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), "tallgrass-cover-panel-" + Guid.NewGuid().ToString("N"));
            var panel = new CoverTilePanel();
            string[] titles = ["Pokémon Emerald Version", "Pokémon Platinum Version", "Pokémon Gold Version with a rather long hack title that wraps", "Pokémon Red Version", "Pokémon Crystal Version", "Pokémon Ruby Version", "Pokémon Sapphire Version", "Pokémon Silver Version"];
            for (var i = 0; i < titles.Length; i++)
            {
                panel.Children.Add(new CoverCardView(root, CoverCardFor(TvGame(GameSystem.GameBoyAdvance, titles[i])), i));
            }

            var window = new Window { Width = 1240, Height = 800, Content = panel };
            window.Show();
            window.UpdateLayout();
            try
            {
                var views = panel.Children.OfType<CoverCardView>().ToList();
                var columns = CoverTilePanel.ColumnsFor(1240);
                Assert.True(views.Count > columns);
                Assert.All(views, v => Assert.InRange(v.Bounds.Width, CoverTilePanel.TileWidthFor(1240) - 1, CoverTilePanel.TileWidthFor(1240) + 1));
                Assert.Single(views.Take(columns).Select(v => Math.Round(v.Bounds.Height)).Distinct());
                Assert.Single(views.Take(columns).Select(v => Math.Round(v.NameHeight)).Distinct());
                Assert.True(views[columns].NameHeight < views[0].NameHeight, $"one-line row name {views[columns].NameHeight} vs wrapped row {views[0].NameHeight}");
                var picture = Math.Round(CoverTilePanel.TileWidthFor(1240) * CoverTilePanel.PictureRatio);
                Assert.True(views[0].Bounds.Height >= picture + 8 + 24 + 16, $"tile height {views[0].Bounds.Height}"); // V200-10: 2:3 cover, then name and one line under it
                Assert.Equal(0, views[0].Bounds.X);
                Assert.InRange(views[columns - 1].Bounds.Right, 1239, 1241);
                Assert.Equal(0, views[columns].Bounds.X);
                Assert.True(views[columns].Bounds.Y > views[0].Bounds.Bottom);
            }
            finally
            {
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

public sealed partial class CoverTilePanelTests
{
    /// <summary>LF2-4, V200-13 1.8: the Home hero follows the window height (37.5% rounded to the 4-px grid, 216-288 DIPs; 240 before a
    /// first layout), so 640 DIP (1100 x 800 px at 125 %) gives the planned 300 px hero and a whole shelf row still fits in the first view.</summary>
    [Theory]
    [InlineData(0, 240)]
    [InlineData(400, 216)]
    [InlineData(640, 240)]
    [InlineData(720, 272)]
    [InlineData(2000, 288)]
    public void TheHomeHeroHeightFollowsTheWindowHeight(double windowHeight, double hero) =>
        Assert.Equal(hero, MainWindow.HomeHeroHeight(windowHeight));

    /// <summary>LF2-5 (board HubGame): the game page hero is 40% of the window height on the 4-px grid, 320-360 DIPs.</summary>
    [Theory]
    [InlineData(0, 320)]
    [InlineData(600, 320)]
    [InlineData(850, 340)]
    [InlineData(1080, 360)]
    public void TheGameHeroHeightFollowsTheWindowHeight(double windowHeight, double hero) =>
        Assert.Equal(hero, MainWindow.GameHeroHeight(windowHeight));

    /// <summary>LF2-5: the hero's facts strip says the save's own play time, caught and seen, when the save was written and the small
    /// sessions/saved-states line; nothing at all for a game with no facts.</summary>
    [Fact]
    public async Task TheGameFactsStripSaysOnlyWhatTheSaveHas()
    {
        await Session.Dispatch(() =>
        {
            var entry = new LibraryEntry(GameSystem.GameBoy, "Pokémon Red", "", "", 1, "red.gb", "", DateTimeOffset.Now, "red.gb");
            var bare = new HomeHero(entry, GameAccent.Default, "Not played yet", false, null, null, null, []);
            Assert.Null(MainWindow.BuildGameFacts(bare, 0));

            var full = bare with
            {
                DexCaught = 142, DexSeen = 171, SavePlayTime = TimeSpan.FromMinutes(41 * 60 + 12), Played = TimeSpan.FromHours(3),
                LastSaved = DateTimeOffset.Now.AddHours(-2), Sessions = 1,
            };
            var texts = MainWindow.BuildGameFacts(full, 2)!.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("PLAY TIME", texts);
            Assert.Contains(JournalPage.Duration(TimeSpan.FromMinutes(41 * 60 + 12)), texts);
            Assert.Contains("142", texts);
            Assert.Contains("caught · 171 seen", texts);
            Assert.Contains("2 h ago", texts);
            Assert.Contains("1 session", texts);
            Assert.Contains("2 saved states", texts);
            var place = MainWindow.BuildGameFacts(full with { Place = "Route 110 - Seaside Cycling Road South Entrance" }, 2)!
                .GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Text == "Route 110 - Seaside Cycling Road South Entrance");
            Assert.Equal(TextTrimming.CharacterEllipsis, place.TextTrimming);
            Assert.Equal("Route 110 - Seaside Cycling Road South Entrance", ToolTip.GetTip(place));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
