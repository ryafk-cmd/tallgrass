using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V143-6b: in Light a secondary button ("Reset to classic") draws the ControlEdge edge, since its Surface2 fill on Back is 1.04:1;
/// V146-6a TGU-11: Dark (and HighContrast) draw it too (docs/design-system.md rule 6), and card-like buttons (hubcard, cover) stay edgeless in both. V146-1: an unchecked chip takes the same edge.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class SecondaryButtonEdgeTests : HeadlessTestBase
{
    [Fact]
    public async Task ALightSecondaryButtonHasTheControlEdgeAndCardsDoNot()
    {
        await Session.Dispatch(() =>
        {
            foreach (var variant in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
            {
                var secondary = new Button { Content = "Reset to classic" };
                var hubcard = new Button { Content = "Hub card", Classes = { "hubcard" } };
                var cover = new Button { Content = "Cover", Classes = { "cover" } };
                var filter = new ToggleButton { Content = "Filter" };
                var filterOn = new ToggleButton { Content = "Filter", IsChecked = true };
                var chip = new ToggleButton { Content = "GBA", Classes = { "chip" } };
                var chipOn = new ToggleButton { Content = "GB", Classes = { "chip" }, IsChecked = true };
                var window = new Window { Width = 400, Height = 300, RequestedThemeVariant = variant, Content = new StackPanel { Children = { secondary, hubcard, cover, filter, filterOn, chip, chipOn } } };
                window.Show();
                Assert.True(window.TryFindResource("TgControlEdgeBrush", window.ActualThemeVariant, out var token));
                var edge = Assert.IsAssignableFrom<ISolidColorBrush>(token).Color;
                Assert.Equal(edge, EdgeOf(secondary));
                Assert.NotEqual(edge, EdgeOf(hubcard));
                Assert.NotEqual(edge, EdgeOf(cover));
                Assert.Equal(edge, EdgeOf(filter));
                Assert.NotEqual(edge, EdgeOf(filterOn));
                Assert.Equal(edge, EdgeOf(chip)); // V146-1 item 2: Light pills were faint without it
                Assert.NotEqual(edge, EdgeOf(chipOn));
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    private static Color EdgeOf(Button button)
    {
        var presenter = button.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
        return presenter.BorderBrush is ISolidColorBrush brush ? brush.Color : Colors.Transparent;
    }
}
