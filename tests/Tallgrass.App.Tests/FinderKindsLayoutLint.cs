using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowReferenceSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V159-RL (review minor 9): the 19-screen layout lint never opens the Pokemon finder, so the three v1.59 kinds got no automated C2 check.
/// This runs the same lint on an Emerald game page with the finder on each new kind, at the narrowest and a wide size.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class FinderKindsLayoutLintTests : HeadlessTestBase
{
    private static readonly string[] V159FinderKinds = ["Held item", "EVs given", "Type matchup"];
    private static readonly (int, int)[] V159FinderSizes = [(1100, 720), (1280, 800)];

    /// <summary>V200-14 step 2.3: hits the game page's own baseline lists (QaBaselines/layout.txt, screen "game") belong to that
    /// baseline, not to the finder: today the "Pokémon" tab, whose accent the lint reads as the ink top.</summary>
    private static readonly HashSet<string> GameBaselined =
    [
        .. File.ReadAllLines(Path.Combine(QaBaseline.RepoRoot(), "tests", "Tallgrass.App.Tests", "QaBaselines", "layout.txt"))
            .Where(l => l.StartsWith("game|", StringComparison.Ordinal))
            .Select(l => l["game|".Length..l.LastIndexOf('|')]),
    ];

    private static bool NotGameBaselined(LayoutHit hit) => !GameBaselined.Contains(hit.Rule + "|" + hit.Path);

    [Fact]
    [Trait("Suite", "QaVisual")]
    public async Task TheFinderWithEachV159KindPassesTheLayoutLint()
    {
        var hits = new List<LayoutHit>();
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            foreach (var kindName in V159FinderKinds)
            {
                foreach (var (width, height) in V159FinderSizes)
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height }.WithQaProfiles();
                    window.Show();
                    window.SelectCard(0);
                    window.SelectGameTab(GameTab.Pokemon); // V200-14 step 2.3: the finder lives on the Pokémon tab
                    var panel = ReferencePanel(window)!;
                    var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
                    var value = Named<ComboBox>(panel, "ReferenceFinderValue");
                    kind.SelectedIndex = kind.ItemsSource!.Cast<string>().ToList().IndexOf(kindName);
                    Assert.True(kind.SelectedIndex >= 0, kindName + " must be offered for Emerald in Comfort");
                    value.SelectedIndex = 0;
                    var matches = Named<WrapPanel>(panel, "ReferenceMatches");
                    Assert.NotEmpty(matches.Children);
                    var pixels = new QaPixels(CaptureQaFrame(window));
                    hits.AddRange(LayoutLint.Run(window, pixels, "finder-" + kindName.Replace(' ', '-').ToLowerInvariant(), width, tv: false).Where(NotGameBaselined));
                    window.Close();
                }
            }
        }, CancellationToken.None);

        Assert.True(hits.Count == 0, "Layout lint hits on the finder:\n" + string.Join("\n", hits.Select(h => h.ToString())));
    }

    /// <summary>V160-1: the Type finder with its second Type box shown (Fire and Flying, with the Sort box beside the value box) must not run past the card at the narrowest size.</summary>
    [Fact]
    [Trait("Suite", "QaVisual")]
    public async Task TheTypeFinderWithASecondTypePassesTheLayoutLint()
    {
        var hits = new List<LayoutHit>();
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            foreach (var (width, height) in V159FinderSizes)
            {
                var window = new MainWindow(library, _ => { }) { Width = width, Height = height }.WithQaProfiles();
                window.Show();
                window.SelectCard(0);
                window.SelectGameTab(GameTab.Pokemon); // V200-14 step 2.3: the finder lives on the Pokémon tab
                var panel = ReferencePanel(window)!;
                var kind = Named<ComboBox>(panel, "ReferenceFinderKind");
                var value = Named<ComboBox>(panel, "ReferenceFinderValue");
                var second = Named<ComboBox>(panel, "ReferenceFinderSecondType");
                kind.SelectedIndex = kind.ItemsSource!.Cast<string>().ToList().IndexOf("Type");
                value.SelectedItem = "Fire";
                second.SelectedItem = "Flying";
                Assert.True(second.IsVisible);
                Assert.NotEmpty(Named<WrapPanel>(panel, "ReferenceMatches").Children);
                var pixels = new QaPixels(CaptureQaFrame(window));
                hits.AddRange(LayoutLint.Run(window, pixels, "finder-two-types", width, tv: false).Where(NotGameBaselined));
                window.Close();
            }
        }, CancellationToken.None);

        Assert.True(hits.Count == 0, "Layout lint hits on the two-type finder:\n" + string.Join("\n", hits.Select(h => h.ToString())));
    }
}
