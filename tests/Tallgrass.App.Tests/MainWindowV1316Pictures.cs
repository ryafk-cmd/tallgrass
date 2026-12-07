using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowV1316PicturesTests : HeadlessTestBase
{
    private static readonly int[] V1316Widths = [1100, 1500];

    /// <summary>V131-6: the Journal stat row with its five tiles (Last 7 days added in V131-2), filled and empty week, at 1100 and 1500 wide; runs only when TALLGRASS_V1316_PICS names the output folder.</summary>
    [Fact]
    public async Task V1316JournalStatRowPictures()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V1316_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                foreach (var width in V1316Widths)
                {
                    foreach (var (tag, week) in new[] { ("week", "Last 7 days: 2 hours"), ("quiet", "Last 7 days: no play") })
                    {
                        var library = QaSampleLibrary(theme);
                        new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = 400 };
                        window.Show();
                        var panel = new StackPanel { Margin = new Avalonia.Thickness(24) };
                        panel.Children.Add(Ui.H2("12 hours across 3 games"));
                        var tiles = new List<Control>();
                        foreach (var stat in new[] { "Sessions: 14", week, "Current streak: 2 days", "Longest streak: 5 days", "Last played: 3 Oct 2026" })
                        {
                            var split = stat.IndexOf(": ", StringComparison.Ordinal);
                            tiles.Add(split > 0 ? Ui.StatTile(stat[(split + 2)..], stat[..split]) : Ui.StatTile(stat));
                        }

                        panel.Children.Add(Ui.StatRow([.. tiles]));
                        window.Content = panel;
                        SaveQaFrame(window, Path.Combine(outDir, $"journal-{tag}-{width}-{theme.ToString().ToLowerInvariant()}.png"));
                        window.Close();
                    }
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
