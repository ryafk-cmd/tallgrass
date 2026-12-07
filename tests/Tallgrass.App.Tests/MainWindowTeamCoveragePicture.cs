using Avalonia.Controls;
using Avalonia.Headless;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowProfilesPictureSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V151-1: pictures of the Team builder report card with the Move coverage section (Comfort on), a team of the four scratch
/// Pokemon. Written to test-results/visual/v151-4-team-coverage-*.png (copied into artifacts/V151-1/after by hand); headless renders,
/// nothing is compared. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowTeamCoveragePictureTests : HeadlessTestBase
{
    [Fact]
    public async Task TheTeamBuilderReportCardIsPicturedWithMoveCoverage()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = new TeamBuilderView(library, new LibraryImporter(library).ReadManifest(), Gen1, reportCard: true, moveCoverage: true);
            await view.Ready;
            for (var i = 0; i < 4; i++)
            {
                view.AddFromPool(i);
            }

            Assert.NotNull(view.Report);
            Assert.True(view.Report!.MembersWithMoves > 0);
            var outDir = QaOutDir();
            foreach (var (look, variant) in new[] { ("dark", Avalonia.Styling.ThemeVariant.Dark), ("light", Avalonia.Styling.ThemeVariant.Light) })
            {
                foreach (var width in ProfilePictureWidths)
                {
                    var host = new StackPanel { Margin = new Avalonia.Thickness(24) };
                    host.Children.Add(view);
                    var window = new Window { Width = width, Height = 1500, Content = new ScrollViewer { Content = host } };
                    window.RequestedThemeVariant = variant;
                    window.Show();
                    var file = Path.Combine(outDir, $"v151-4-team-coverage-{look}-{width}.png");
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
