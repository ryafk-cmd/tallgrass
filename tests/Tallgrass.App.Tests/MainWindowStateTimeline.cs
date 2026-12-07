using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V126-4: the Game page's save state timeline (plans/V126-4.md).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowStateTimelineTests : HeadlessTestBase
{
    private static void PutState(string folder, string name, DateTimeOffset at, string? label)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, name + ".state"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(folder, name + ".meta"), at.ToString("O"));
        if (label is not null)
        {
            File.WriteAllText(Path.Combine(folder, name + ".label"), label);
        }
    }

    private static string EmeraldStatesFolder(string library, string romPath) =>
        LibrarySavePaths.StatesFolderFor(romPath, GameSystem.GameBoyAdvance, ContinueCard.PrinterOn(library));

    [Fact]
    public async Task TheGamePageShowsTheTimelineForEveryPlayer()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            var folder = EmeraldStatesFolder(library, romPath);
            var now = DateTimeOffset.Now;
            PutState(folder, "slot1", now.AddMinutes(-30), "Route 104 · Treecko Lv 9 · 1 badge");
            PutState(folder, "slot0", now.AddHours(-3), null);

            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var comfort = new MainWindow(library, _ => { });
            comfort.Show();
            comfort.SelectCard(0);
            var names = comfort.GetLogicalDescendants().OfType<Button>().Select(b => b.Name).Where(n => n?.StartsWith("Slot", StringComparison.Ordinal) == true).ToList();
            Assert.Equal(["Slot1", "Slot0"], names);
            Assert.Contains("Route 104 · Treecko Lv 9 · 1 badge", comfort.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
            comfort.Close();

            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            // V200-6: the state timeline is always on, so a Classic player gets it too instead of the slot grid.
            var grid = classic.GetLogicalDescendants().OfType<Button>().Select(b => b.Name).Where(n => n?.StartsWith("Slot", StringComparison.Ordinal) == true).ToList();
            Assert.Equal(["Slot1", "Slot0"], grid);
            Assert.Contains("Route 104 · Treecko Lv 9 · 1 badge", classic.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
            classic.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V126-4 pictures of the Game page with the timeline; runs only when TALLGRASS_V126_4_PICS names the output folder.</summary>
    [Fact]
    public async Task StateTimelinePicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V126_4_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(async () =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var (library, romPath) = NewLibraryWithEmerald(hack: false);
                var folder = EmeraldStatesFolder(library, romPath);
                var now = DateTimeOffset.Now;
                PutState(folder, "auto", now.AddSeconds(-20), "Petalburg Woods · Treecko Lv 12 · 1 badge");
                PutState(folder, "quick", now.AddMinutes(-42), "Route 104 · Treecko Lv 11 · 1 badge");
                PutState(folder, "slot0", now.AddHours(-5), null);
                PutState(folder, "slot2", now.AddDays(-2), "Rustboro City · Combusken Lv 18 · 2 badges");
                foreach (var style in new[] { PlayStyle.Comfortable, PlayStyle.Classic })
                {
                    new AppPrefsStore(library).Save(AppPrefs.For(style, "1.7.0") with { Theme = theme });
                    foreach (var (width, height) in new[] { (1100, 2200), (1280, 2200) })
                    {
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                        window.UseVersionForTest("1.7.0");
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.SelectCard(0);
                        SaveQaFrame(window, Path.Combine(outDir, $"timeline-{style.ToString().ToLowerInvariant()}-{width}-{theme.ToString().ToLowerInvariant()}.png"));
                        window.Close();
                    }
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }
}
