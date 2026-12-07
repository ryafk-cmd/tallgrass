using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V143-5: the game page's lower zone is the card, so every section in it is a plain group (V142-6 scored the mix of
/// plain groups and Surface2 plates 3). Also writes a tall render of a Comfort hack page in Dark and Light
/// (test-results/visual/game-sections-1500-*.png) because the visual baselines stop at the fold, above these sections.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowGameSectionsTests : HeadlessTestBase
{
    private static readonly string[] GameSectionNames = ["NotesPanel", "CheatsPanel", "ReferencePanel", "HackHealthPanel", "PerformancePanel"];

    [Fact]
    public async Task EveryGamePageSectionIsAPlainGroupWithNoPlateOfItsOwn()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: true);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var window = new MainWindow(library, _ => { }) { Width = 1500, Height = 2600 };
                window.FreezeClockForTest("9:41 AM");
                window.Show();
                Ui.ApplyTheme(Avalonia.Application.Current!, theme);
                window.SelectCard(0);

                var sections = window.GameDetailBlocks.OfType<Border>().Where(b => b.Classes.Contains("gamesection")).ToList();
                var names = sections.Select(b => (b.Child as StackPanel)?.Name).ToList();
                foreach (var name in GameSectionNames)
                {
                    Assert.Contains(name, names);
                }

                Assert.All(sections, b => Assert.False(b.Classes.Contains("plate"), (b.Child as StackPanel)?.Name + " sits on a plate"));
                CaptureQaFrame(window).Save(Path.Combine(QaOutDir(), $"game-sections-1500-{theme.ToString().ToLowerInvariant()}.png"),
                    new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                window.Close();
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-14 look fix (look rule 8): every Game hub block under the hero, on every tab, sits on the ground: no zone surface,
    /// no glass or Surface2 plate, and every section heading is Subtitle 20/28 SemiBold (TextBlock.sectionhead).</summary>
    [Fact]
    public async Task GameHubSectionsAreHeadingsOnTheGroundWithNoPlate()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: true);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
            window.Show();
            window.SelectCard(0);
            var blocks = window.GameDetails.Children.Where(c => c.Name != "GameHero").ToList();
            var borders = blocks.OfType<Border>().Concat(blocks.SelectMany(b => b.GetLogicalDescendants().OfType<Border>())).ToList();
            Assert.DoesNotContain(borders, b => b.Classes.Contains("glass") || b.Classes.Contains("plate") || b.Classes.Contains("zone"));
            var zones = blocks.SelectMany(b => b.GetLogicalDescendants().OfType<Grid>().Prepend(b as Grid)).OfType<Grid>()
                .Where(g => g.Name?.EndsWith("Zone", StringComparison.Ordinal) == true).ToList();
            Assert.NotEmpty(zones);
            Assert.All(zones, z => Assert.Empty(z.Children.OfType<Border>())); // no surface or wash under the sections
            var sections = borders.Where(b => b.Classes.Contains("gamesection")).ToList();
            Assert.NotEmpty(sections);
            Assert.All(sections, s => Assert.Contains("sectionhead", ((StackPanel)s.Child!).Children[0].Classes));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-13 step 1.9 (look rule 8): no bordered stats box in the hero: no Border with an edge and no glass plate in any game
    /// page's hero, the facts row included.</summary>
    [Fact]
    public async Task NoGameHeroHasABorderedStatsBox()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var journal = new JournalStore(library);
            var start = new DateTimeOffset(2026, 10, 20, 18, 0, 0, TimeSpan.Zero);
            foreach (var entry in new LibraryImporter(library).ReadManifest())
            {
                // a session each, so every hero has a facts row (sessions, saved states)
                journal.Save(new JournalGameState
                {
                    GameId = journal.KeyFor(Path.Combine(library, entry.LibraryFileName)),
                    Title = entry.Title,
                    System = "x",
                    Sessions = [new JournalSession { Start = JournalSession.Format(start), End = JournalSession.Format(start.AddMinutes(30)) }],
                });
            }

            var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
            window.Show();
            var withFacts = 0;
            for (var i = 0; i < window.CoverGrid!.CardViews.Count; i++)
            {
                window.SelectCard(i);
                window.UpdateLayout();
                var hero = window.GameDetails.Children.OfType<Border>().Single(b => b.Name == "GameHero");
                var borders = hero.GetVisualDescendants().OfType<Border>().ToList();
                Assert.DoesNotContain(borders, b => b.Classes.Contains("glass"));
                // The system and status chips are pill labels with a hairline, not a box of stats.
                Assert.DoesNotContain(borders, b => b.BorderThickness != default && b.BorderBrush is not null && !b.Classes.Contains("chip"));
                withFacts += window.GameDetails.Children.Count(c => c.Name == "GameStats" || c is Border { Child.Name: "GameStats" }); // V200-19 LF D3: under the hero
                window.GoTo(AppPage.Home);
            }

            Assert.True(withFacts > 0, "no game page showed its facts row");
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
