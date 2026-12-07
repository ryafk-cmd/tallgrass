using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowV1282PicturesTests : HeadlessTestBase
{
    /// <summary>V128-2: pictures of the Tools hub, the Link Room and the Game page card column in both themes at 1100 and 1500 wide; runs only when TALLGRASS_V128_2_PICS names the output folder.</summary>
    [Fact]
    public async Task V1282PicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V128_2_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light, ThemeChoice.HighContrast })
            {
                foreach (var (width, height) in new[] { (1500, 1000), (1100, 900) })
                {
                    var tag = $"{width}-{theme.ToString().ToLowerInvariant()}";
                    foreach (var (page, name) in new[] { (AppPage.LinkRoom, "linkroom"), (AppPage.Home, "game"), (AppPage.Tournament, "tournament") })
                    {
                        var library = QaSampleLibrary(theme);
                        new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = name == "game" ? 1700 : height };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(page);
                        if (name == "game")
                        {
                            window.SelectCard(0);
                        }

                        SaveQaFrame(window, Path.Combine(outDir, $"{name}-{tag}.png"));
                        window.Close();
                    }
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
