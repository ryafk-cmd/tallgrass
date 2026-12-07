using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V142-6c: in Light the chosen chip's Selected wash (#E6F3EC) sat on Surface2 (#EEF2EF), so the Link Room's Trade / Battle and
/// This PC / Wi-Fi showed no choice. A chosen chip carries the accent edge; an unchosen chip keeps the same 1 px edge, unseen.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowChipChoiceTests : HeadlessTestBase
{
    [Fact]
    public async Task AChosenChipShowsItsChoiceWithTheAccentEdge()
    {
        await Session.Dispatch(() =>
        {
            var on = new ToggleButton { Content = "Trade", IsChecked = true };
            var off = new ToggleButton { Content = "Battle", IsChecked = false };
            on.Classes.Add("chip");
            off.Classes.Add("chip");
            var window = new Window { Width = 400, Height = 200, Content = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { on, off } } };
            window.Show();
            window.UpdateLayout();

            Assert.True(Application.Current!.TryGetResource("TgAccentBrush", Application.Current.ActualThemeVariant, out var res));
            var accent = ((ISolidColorBrush)res!).Color;
            ContentPresenter Presenter(ToggleButton b) => b.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
            Assert.Equal(accent, ((ISolidColorBrush)Presenter(on).BorderBrush!).Color);
            Assert.NotEqual(accent, ((ISolidColorBrush)on.Foreground!).Color); // label stays Text ink (accent on the Light wash: 4.37:1 before 15 Oct, 5.47:1 now)
            Assert.NotEqual(accent, (Presenter(off).BorderBrush as ISolidColorBrush)?.Color);
            Assert.Equal(new Thickness(1), on.BorderThickness);
            Assert.Equal(on.BorderThickness, off.BorderThickness); // no 1 px jump when the choice moves
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
