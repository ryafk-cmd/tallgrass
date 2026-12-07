using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowV1292PicturesTests : HeadlessTestBase
{
    /// <summary>V129-2: pictures of every QA screen (V133-5 widened it from 8 to all 19) in both themes at 1100 and 1500 wide; runs only when TALLGRASS_V129_2_PICS names the output folder.</summary>
    [Fact]
    public async Task V1292PicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V129_2_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        var names = new[] { "first-run", "home", "library-search", "game", "pokemon", "vault", "event-gallery", "transfer", "game-linkroom", "game-soullink", "settings-librarycare", "settings-play", "settings-controls", "settings-display", "settings-library", "settings-advanced", "settings-about", "tv" };
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                foreach (var (width, height) in new[] { (1500, 1000), (1100, 900) })
                {
                    foreach (var screen in QaScreens.Where(s => names.Contains(s.Name)))
                    {
                        // V134-3: the first-run screen has no prefs file (Answered false), as in the baseline pictures; before this it was a copy of Home.
                        var library = QaSampleLibrary(screen.Answered ? theme : null);
                        if (screen.Answered)
                        {
                            new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                        }

                        var window = new MainWindow(library, _ => { }) { Width = width, Height = screen.Name == "game" ? 1700 : height };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        if (!screen.Answered)
                        {
                            Ui.ApplyTheme(Avalonia.Application.Current!, theme);
                        }

                        screen.Open(window);
                        SaveQaFrame(window, Path.Combine(outDir, $"{screen.Name}-{width}-{theme.ToString().ToLowerInvariant()}.png"));
                        window.Close();
                    }
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
