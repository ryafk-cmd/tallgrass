using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task LF2-1: the token roles of docs/design-system.md hold in the real theme: buttons are not pills (only nav and icon buttons are),
/// cards and settings rows follow the object/group rule, hint text is body size and captions stay metadata size.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class TokenRoleTests : HeadlessTestBase
{
    [Fact]
    public async Task TokenRolesHoldInTheLiveTheme()
    {
        await Session.Dispatch(() =>
        {
            var button = new Button { Content = "Add games" };
            var large = new Button { Content = "Play", Classes = { "primary", "lg" } };
            var nav = new ToggleButton { Content = "Play", Classes = { "nav" } };
            var icon = new Button { Content = "+", Classes = { "icon" } };
            var chip = new ToggleButton { Content = "GBA", Classes = { "chip" } };
            var card = new Border { Classes = { "card" } };
            var row = new Border { Classes = { "settingcard" } };
            var hint = new TextBlock { Text = "Explains a setting", Classes = { "hint" } };
            var small = new TextBlock { Text = "Content", Classes = { "small" } };
            var caption = new TextBlock { Text = "GBA · 2004", Classes = { "caption" } };
            var panel = new StackPanel { Children = { button, large, nav, icon, chip, card, row, hint, small, caption } };
            var window = new Window { Width = 600, Height = 600, Content = panel };
            window.Show();

            Assert.InRange(button.CornerRadius.TopLeft, 10, 12);
            Assert.InRange(large.CornerRadius.TopLeft, 10, 12);
            Assert.True(nav.CornerRadius.TopLeft >= 999, "nav is a pill");
            Assert.True(icon.CornerRadius.TopLeft >= 999, "icon button is round");
            Assert.True(chip.CornerRadius.TopLeft >= 999, "filter chip is a pill");
            Assert.Equal(12, card.CornerRadius.TopLeft);
            Assert.Equal(Resource<IBrush>(window, "TgObjectBrush"), card.Background);
            Assert.Equal(0, row.CornerRadius.TopLeft);
            Assert.Equal(new Thickness(0, 0, 0, 1), row.BorderThickness);
            Assert.True(row.Background is null || row.Background is ISolidColorBrush { Color.A: 0 }, "a settings row has no plate");
            Assert.True(hint.FontSize >= 14, "hint text is body size");
            Assert.True(small.FontSize >= 14, "small text is body size");
            Assert.Equal(13, caption.FontSize);

            Assert.InRange(Resource<CornerRadius>(window, "TgRadiusHero").TopLeft, 20, 24);
            Assert.InRange(Resource<CornerRadius>(window, "TgRadiusOverlay").TopLeft, 20, 24);

            window.Close();
        }, CancellationToken.None);
    }

    private static T Resource<T>(Window window, string key) =>
        window.TryFindResource(key, window.ActualThemeVariant, out var value) && value is T typed
            ? typed
            : throw new KeyNotFoundException(key);
}
