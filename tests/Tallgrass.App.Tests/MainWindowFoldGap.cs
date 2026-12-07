using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V142-6 (review v1.41 minor 3): a closed fold that ends a card left about 50 px of empty card under its title: the title was a
/// 44 px ghost button with no label correction, so its label sat 11 px high. The fold title is now the sm pill (32 px, label centred, as
/// every sm button), and a closed fold is exactly its title, so the card ends one card inset below it.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowFoldGapTests : HeadlessTestBase
{
    [Fact]
    public async Task AClosedFoldEndsItsCardAtTheCardsOwnInset()
    {
        await Session.Dispatch(() =>
        {
            var fold = Ui.Fold("48 more places", new TextBlock { Text = "Tin Tower 6F" });
            var body = new StackPanel { Spacing = 8, Children = { Ui.H3("Pokemon Crystal Version"), Ui.Text("Sprout Tower 2F"), fold } };
            var card = Ui.PageCard(body);
            var window = new Window { Width = 800, Height = 600, Content = new StackPanel { Children = { card } } };
            window.Show();
            window.UpdateLayout();

            var header = fold.GetVisualDescendants().OfType<Button>().First(b => b.Name == "FoldHeader");
            Assert.Equal(32, header.Bounds.Height);
            // V200-13: layout lint measured the sm label 2.3 px low with top 8 / bottom 0; sm now centres its label between even paddings.
            Assert.True(header.Padding.Top == header.Padding.Bottom && header.VerticalContentAlignment == Avalonia.Layout.VerticalAlignment.Center, $"label correction {header.Padding}");
            Assert.Equal(header.Bounds.Height, fold.Bounds.Height); // closed: nothing but the title, no spacing for the hidden rows
            var headerBottom = header.TranslatePoint(new Avalonia.Point(0, header.Bounds.Height), card)!.Value.Y;
            Assert.Equal(card.Padding.Bottom + card.BorderThickness.Bottom, card.Bounds.Height - headerBottom, 1);

            fold.Toggle();
            window.UpdateLayout();
            Assert.True(fold.Bounds.Height > header.Bounds.Height + 8, "open: the rows show under the title");
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
