using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V168-3: a 3DS game with no captured picture showed its 48-px icon at x1 in a 186 x 124 library cover (39% of the tile),
/// reading as missing art. A cover lets the icon take up to 80% of its smaller side; the hero keeps half. Runs on the shared headless session for the
/// one headless session per process.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class SystemArtCardTests : HeadlessTestBase
{
    [Fact]
    public async Task ACoverDrawsANoPictureIconAtTwiceItsSizeWhileTheHeroShareKeepsItAtOnce()
    {
        await Session.Dispatch(() =>
        {
            using var icon = new WriteableBitmap(new PixelSize(48, 48), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            var cover = new SystemArtCard("#3A6EA5", icon, iconShare: SystemArtCard.CoverIconShare);
            var hero = new SystemArtCard("#3A6EA5", icon);
            var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(new Border { Width = 186, Height = 124, Child = cover });
            row.Children.Add(new Border { Width = 186, Height = 124, Child = hero });
            var window = new Window { Width = 400, Height = 200, Content = row };
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            Assert.Equal(1.0, window.RenderScaling);
            Assert.Equal(2, cover.IconScale);
            Assert.Equal(1, hero.IconScale);
            var drawn = Assert.Single(cover.Children.OfType<Image>(), i => i.Name == "SystemArtIcon");
            Assert.Equal(96, drawn.Width);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
