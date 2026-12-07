using Avalonia.Controls;
using Avalonia.Media;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V143-6: a disabled switch's label uses the theme's disabled colour (3.75:1 on Light Back) in Light and Dark, not Fluent's ~2.5:1 grey.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class DisabledSwitchLabelTests : HeadlessTestBase
{
    [Fact]
    public async Task ADisabledSwitchLabelUsesTheDisabledToken()
    {
        await Session.Dispatch(() =>
        {
            foreach (var variant in new[] { Avalonia.Styling.ThemeVariant.Dark, Avalonia.Styling.ThemeVariant.Light })
            {
                var toggle = new ToggleSwitch { Content = "Helper tools in the pause menu", IsEnabled = false };
                var window = new Window { Width = 400, Height = 120, RequestedThemeVariant = variant, Content = toggle };
                window.Show();
                Assert.True(window.TryFindResource("TgDisabledBrush", window.ActualThemeVariant, out var token));
                var want = Assert.IsAssignableFrom<ISolidColorBrush>(token).Color;
                var got = Assert.IsAssignableFrom<ISolidColorBrush>(toggle.Foreground).Color;
                Assert.Equal(want, got);
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
