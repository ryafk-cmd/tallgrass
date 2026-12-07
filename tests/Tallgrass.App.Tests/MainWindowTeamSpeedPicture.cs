using Avalonia.Controls;
using Avalonia.Headless;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowProfilesPictureSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V152-2: pictures of the Team builder report card with the Speed order section (Comfort on), a team of the four scratch
/// Pokemon. Written to test-results/visual/v152-2-team-speed-*.png (copied into artifacts/V152-2/after by hand); headless renders,
/// nothing is compared. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowTeamSpeedPictureTests : HeadlessTestBase
{
    [Fact]
    public async Task TheTeamBuilderReportCardIsPicturedWithSpeedOrder()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), Gen1, reportCard: true, moveCoverage: true, speedOrder: true);
            await view.Ready;
            for (var i = 0; i < 4; i++)
            {
                view.AddFromPool(i);
            }

            Assert.NotNull(view.Report);
            Assert.NotEmpty(view.Report!.SpeedOrder);
            var outDir = QaOutDir();
            foreach (var (look, variant) in new[] { ("dark", Avalonia.Styling.ThemeVariant.Dark), ("light", Avalonia.Styling.ThemeVariant.Light) })
            {
                foreach (var width in ProfilePictureWidths)
                {
                    var host = new StackPanel { Margin = new Avalonia.Thickness(24) };
                    host.Children.Add(view);
                    var window = new Window { Width = width, Height = 1700, Content = new ScrollViewer { Content = host } };
                    window.RequestedThemeVariant = variant;
                    window.Show();
                    var file = Path.Combine(outDir, $"v152-2-team-speed-{look}-{width}.png");
                    SaveQaFrame(window, file);
                    host.Children.Clear();
                    window.Close();
                    Assert.True(new FileInfo(file).Length > 8000);
                }
            }

            return 0;
        }, CancellationToken.None);
    }
}
