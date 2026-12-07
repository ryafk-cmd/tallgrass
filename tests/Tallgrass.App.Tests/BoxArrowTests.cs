using Avalonia.Automation;
using Avalonia.Controls;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V170-RL (minor 3 of reviews/phase-v1.70.md): the round box arrow on Collection home and the Vault is a 44 px button
/// with an accessible name for each direction, and it drops to :disabled when its box does not exist. Runs on the shared headless session (one
/// headless session).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class BoxArrowTests : HeadlessTestBase
{
    [Fact]
    public async Task TheBoxArrowIsA44PxRoundButtonNamedForItsDirectionThatDisablesAtTheEnds()
    {
        await Session.Dispatch(() =>
        {
            var previous = Ui.BoxArrow(forward: false, "TestPrev");
            var next = Ui.BoxArrow(forward: true);
            var panel = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
            panel.Children.Add(previous);
            panel.Children.Add(next);
            var window = new Window { Content = panel, Width = 300, Height = 200 };
            window.Show();

            Assert.Equal("Previous box", AutomationProperties.GetName(previous));
            Assert.Equal("Next box", AutomationProperties.GetName(next));
            Assert.Equal("TestPrev", previous.Name);
            Assert.Null(next.Name);
            Assert.Contains("icon", previous.Classes);
            Assert.Equal(44, previous.Bounds.Width);
            Assert.Equal(44, previous.Bounds.Height);
            Assert.Equal(44, next.Bounds.Width);
            Assert.Equal(44, next.Bounds.Height);

            // Disabled at either end of the boxes: the button keeps its size and gains the :disabled state.
            next.IsEnabled = false;
            Assert.Contains(":disabled", next.Classes);
            Assert.DoesNotContain(":disabled", previous.Classes);
            Assert.Equal(44, next.Bounds.Width);
            window.Close();
        }, CancellationToken.None);
    }
}
