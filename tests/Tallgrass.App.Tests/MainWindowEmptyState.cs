using Avalonia.Controls;
using Tallgrass.Core;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Xunit;
using static Tallgrass.App.Tests.LinkWifiPanelSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V123-5c (problem 10): the shared empty-state card is a mark, a heading and one sentence. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowEmptyStateTests : HeadlessTestBase
{
    /// <summary>Task V123-5d (problem 12): the Wi-Fi "How it works" column is three numbered step tiles, each a lead line and a sentence.</summary>
    [Fact]
    public async Task TheWifiPanelShowsThreeNumberedStepTiles()
    {
        await Session.Dispatch(() =>
        {
            var (library, games) = WifiScratch();
            var panel = NewWifiPanel(library, games, new FakeWireProcess());
            var tiles = panel.GetLogicalDescendants().OfType<Border>().Where(b => b.Classes.Contains("wirestep")).ToList();

            Assert.Equal(3, tiles.Count);
            var numbers = tiles.Select(t => t.GetLogicalDescendants().OfType<TextBlock>().First(x => x.Classes.Contains("wirenumtext")).Text);
            Assert.Equal(["1", "2", "3"], numbers);
            Assert.All(tiles, t => Assert.Equal(3, t.GetLogicalDescendants().OfType<TextBlock>().Count()));
        }, CancellationToken.None);
    }

    /// <summary>Task V123-5d: a multi-line text box starts its text at the top (the shared style), a one-line box stays centred.</summary>
    [Fact]
    public async Task AMultiLineBoxStartsAtTheTopAndAOneLineBoxStaysCentred()
    {
        await Session.Dispatch(() =>
        {
            var note = new NoteWindow(NoteKind.Note, null, []);
            note.Show();
            Assert.Equal(Avalonia.Layout.VerticalAlignment.Top, note.TextBox.VerticalContentAlignment);
            note.Close();

            var bookmark = new NoteWindow(NoteKind.Bookmark, null, []);
            bookmark.Show();
            Assert.Equal(Avalonia.Layout.VerticalAlignment.Center, bookmark.TextBox.VerticalContentAlignment);
            bookmark.Close();
        }, CancellationToken.None);
    }

    /// <summary>Task V133-5/V133-6: a wrapped muted sentence in an empty row or empty state is body text (14/20), not caption, so it reads
    /// the same as the rest of the page; the empty card's text column stays left-aligned instead of centring in a stretched card.</summary>
    [Fact]
    public async Task EmptyRowsAndStatesUseBodyTextAndTheEmptyCardStaysLeft()
    {
        await Session.Dispatch(() =>
        {
            foreach (var control in new Avalonia.Controls.Control[] { Ui.EmptyRow("FloppyDisk", "Nothing here."), Ui.EmptyRow("FloppyDisk", "Nothing here.", stacked: true), Ui.EmptyState("Check", "Title", "Nothing here.") })
            {
                var words = control.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Text == "Nothing here.");
                Assert.Contains("body", words.Classes);
                Assert.Contains("muted", words.Classes);
                Assert.Equal(TextWrapping.Wrap, words.TextWrapping);
            }

            // V146-9: the card spans the page like every EmptyState card; only its text column stays left at a reading width.
            var card = Ui.EmptyCard("UsersThree", "Nothing yet", "Play a game once.", "Go to Home", AppPage.Home);
            Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, card.HorizontalAlignment);
            Assert.Contains("pagecard", card.Classes);
            var stack = Assert.IsType<StackPanel>(card.Child);
            Assert.Equal(Avalonia.Layout.HorizontalAlignment.Left, stack.HorizontalAlignment);
            Assert.Equal(576, stack.MaxWidth);
            Assert.Contains(stack.Children, c => c is Button { Content: "Go to Home" });
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheEmptyStateCardHoldsAHeadingAndOneSentence()
    {
        await Session.Dispatch(() =>
        {
            var card = Ui.EmptyState("Check", "No changes", "No changes to Pokémon or items.");
            var texts = card.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

            Assert.Contains("No changes", texts);
            Assert.Contains("No changes to Pokémon or items.", texts);
        }, CancellationToken.None);
    }
}
