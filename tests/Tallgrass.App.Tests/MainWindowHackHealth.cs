using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V126-2: the Game page's "Hack health" card (plans/V126-2.md).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowHackHealthTests : HeadlessTestBase
{
    private static StackPanel? HackHealthPanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "HackHealthPanel");

    [Fact]
    public async Task OnlyAHackGetsTheHackHealthCardForEveryPlayerAndItSaysNothingUntilAsked()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: true);
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.NotNull(HackHealthPanel(classic)); // V200-6: always on, for Classic too
            classic.Close();

            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var comfort = new MainWindow(library, _ => { });
            comfort.Show();
            comfort.SelectCard(0);
            var panel = HackHealthPanel(comfort)!;
            Assert.False(Named<TextBlock>(panel, "HackHealthVerdict").IsVisible, "nothing runs until the player asks");
            Assert.DoesNotContain(panel.GetLogicalDescendants().OfType<TextBlock>(), t => t.Name == "HackHealthFinding");
            Assert.True(Named<Button>(panel, "HackHealthCheckButton").IsEnabled);
            Assert.StartsWith("The start-up test plays a copy", Named<TextBlock>(panel, "HackHealthRule").Text);
            comfort.Close();

            var (official, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(official).Choose(PlayStyle.Comfortable, "");
            var plain = new MainWindow(official, _ => { });
            plain.Show();
            plain.SelectCard(0);
            Assert.Null(HackHealthPanel(plain));
            plain.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V126-2 pictures of the card after a check with a start-up test; runs only when TALLGRASS_V126_2_PICS names the output folder.</summary>
    [Fact]
    public async Task HackHealthCardPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V126_2_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(async () =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var (library, _) = NewLibraryWithEmerald(hack: true);
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 2200), (1280, 2200) })
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                    window.UseVersionForTest("1.7.0");
                    window.FreezeClockForTest("9:41 AM");
                    window.HackBootRunner = _ => [new HealthFinding("Boot", HealthLevel.Ok, "The picture was changing after 60 seconds, so the hack starts.")];
                    window.Show();
                    window.SelectCard(0);
                    SaveQaFrame(window, Path.Combine(outDir, $"hack-health-before-{width}-{theme.ToString().ToLowerInvariant()}.png"));
                    await window.RunHackHealth!(true);
                    SaveQaFrame(window, Path.Combine(outDir, $"hack-health-{width}-{theme.ToString().ToLowerInvariant()}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0; // a value makes this Dispatch<Task<int>>: awaited (a plain async lambda binds to Dispatch(Action))
        }, CancellationToken.None);
    }

    [Fact]
    public async Task HackHealthCheckFillsTheReportAndTheStartUpTestAddsItsLineWithoutTouchingTheFile()
    {
        await Session.Dispatch(async () =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: true);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            var booted = new List<string>();
            window.HackBootRunner = path =>
            {
                booted.Add(path);
                return [new HealthFinding("Boot", HealthLevel.Ok, "The picture changed while it ran.")];
            };
            window.Show();
            window.SelectCard(0);
            var before = File.ReadAllBytes(romPath);

            await window.RunHackHealth!(false);
            var panel = HackHealthPanel(window)!;
            var verdict = Named<TextBlock>(panel, "HackHealthVerdict");
            Assert.True(verdict.IsVisible);
            Assert.False(string.IsNullOrWhiteSpace(verdict.Text));
            var rows = panel.GetLogicalDescendants().OfType<TextBlock>().Count(t => t.Name == "HackHealthFinding");
            Assert.True(rows >= 3, "header, save, clock and base each say something");
            Assert.Empty(booted);
            Assert.Equal("The start-up test was not run.", Named<TextBlock>(panel, "HackHealthNote").Text);

            await window.RunHackHealth!(true);
            panel = HackHealthPanel(window)!;
            Assert.Single(booted);
            Assert.Contains(panel.GetLogicalDescendants().OfType<TextBlock>(), t => t.Name == "HackHealthFinding" && t.Text == "The picture changed while it ran.");
            Assert.Equal("", Named<TextBlock>(panel, "HackHealthNote").Text);
            Assert.True(Named<Button>(panel, "HackHealthBootButton").IsEnabled, "the buttons come back after a run");
            Assert.Equal(before, File.ReadAllBytes(romPath));
            window.Close();
            return 0; // a value makes this Dispatch<Task<int>>: awaited (a plain async lambda binds to Dispatch(Action))
        }, CancellationToken.None);
    }
}
