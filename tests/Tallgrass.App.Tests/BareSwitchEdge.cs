using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V162-RL (review minor 9 of V162-4): a label-less ToggleSwitch with the "bare" class ends on the card's right edge; without it Avalonia's 12 dip text gap leaves it short.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class BareSwitchEdgeTests : HeadlessTestBase
{
    [Fact]
    public async Task ALabelLessSwitchWithTheBareClassEndsOnTheEdgeOfItsRow()
    {
        await Session.Dispatch(() =>
        {
            double Gap(bool bare)
            {
                var toggle = new ToggleSwitch { OnContent = null, OffContent = null, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right };
                if (bare)
                {
                    toggle.Classes.Add("bare");
                }

                var row = new Grid { Width = 400, Height = 60, Children = { toggle } };
                var window = new Window { Width = 500, Height = 200, Content = row };
                window.Show();
                var knobs = toggle.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "SwitchKnobBounds");
                var right = knobs.TranslatePoint(new Point(knobs.Bounds.Width, 0), row)!.Value.X;
                window.Close();
                return row.Bounds.Width - right;
            }

            var plain = Gap(bare: false);
            var bareGap = Gap(bare: true);
            Assert.True(plain >= 10, $"without the class the gap is {plain} (expected the 12 dip text gap)");
            Assert.InRange(bareGap, -2, 2);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
