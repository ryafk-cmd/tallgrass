using Avalonia.Controls;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V135-3: the Collection > Item finder page. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowItemFinderTests : HeadlessTestBase
{
    private static SaveFile ItemFinderSave()
    {
        var sav = BlankSaveFile.Get(GameVersion.E, "TALL");
        var names = GameInfo.Strings.GetItemStrings(sav.Context, sav.Version);
        var bag = sav.Inventory;
        var main = bag.Pouches.First(p => p.Type == InventoryType.Items);
        main.Items[0].Index = Array.IndexOf(names, "Potion");
        main.Items[0].Count = 7;
        bag.CopyTo(sav);
        return sav;
    }

    [Fact]
    public async Task TheItemFinderPageSearchesTheSavesInTheLibraryAndSaysWhatItCannotSeeAndClassicPlayersSeeTheButtonToo()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, ""); // this page is a Comfort feature and a fresh library defaults to Classic
            var stamp = Path.Combine(library, "finder-test.sav");
            File.WriteAllBytes(stamp, new byte[64]);
            var window = new MainWindow(library, _ => { })
            {
                ItemFinderLoad = _ => ItemFinderSave(),
                ItemFinderSources = () => [new ItemFinderSource("Emerald", "finder-test.sav", stamp, () => File.ReadAllBytes(stamp))],
            };
            window.Show();
            window.GoTo(AppPage.Pokemon);
            Assert.True(window.FindControl<Button>("ItemFinderButton")!.IsEffectivelyVisible);

            // Empty query: the invitation, with the count of stacks ready.
            window.GoTo(AppPage.ItemFinder);
            var page = window.ItemFinderPage!;
            await page.Pending;
            Assert.Equal("1 save read from your library.", page.Status);
            Assert.Contains("Find an item", page.ResultTexts);
            Assert.Empty(page.HitNames);

            // A hit: the item, its total and the place in the bag.
            page.Type("potion");
            Assert.Equal(["Potion"], page.HitNames);
            Assert.Contains(page.ResultTexts, t => t.StartsWith("Potion", StringComparison.Ordinal));
            Assert.Contains("Emerald  -  bag, Items", page.ResultTexts);

            // No match: said in words, never a blank page.
            page.Type("zzzz");
            Assert.Empty(page.HitNames);
            Assert.Contains("No match", page.ResultTexts);

            // A save that cannot be read is named, not dropped silently.
            window.ItemFinderSources = () => [new ItemFinderSource("Broken", "broken.sav", stamp, () => null)];
            window.GoTo(AppPage.Pokemon);
            window.GoTo(AppPage.ItemFinder);
            page = window.ItemFinderPage!;
            await page.Pending;
            page.Type("potion");
            Assert.Contains(page.ResultTexts, t => t.Contains("Could not read the save of", StringComparison.Ordinal));
            window.Close();

            // V200-6: always on, so a Classic player sees the button too and the link opens the page.
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.GoTo(AppPage.Pokemon);
            Assert.True(classic.FindControl<Button>("ItemFinderButton")!.IsVisible);
            classic.GoTo(AppPage.ItemFinder);
            Assert.Equal(AppPage.ItemFinder, classic.CurrentPage);
            classic.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    private static readonly string[] FinderGames = ["Pokemon Emerald", "Pokemon Crystal", "Pokemon Red"];

    private static SaveFile ItemFinderPictureSave(GameVersion version, int potions)
    {
        var sav = BlankSaveFile.Get(version, "TALL");
        var names = GameInfo.Strings.GetItemStrings(sav.Context, sav.Version);
        var bag = sav.Inventory;
        var main = bag.Pouches.First(p => p.Type == InventoryType.Items);
        main.Items[0].Index = Array.IndexOf(names, "Potion");
        main.Items[0].Count = potions;
        main.Items[1].Index = Array.IndexOf(names, "Great Ball");
        main.Items[1].Count = 12;
        if (bag.Pouches.FirstOrDefault(p => p.Type == InventoryType.PCItems) is { } pc)
        {
            pc.Items[0].Index = Array.IndexOf(names, "Potion");
            pc.Items[0].Count = 3;
        }

        bag.CopyTo(sav);
        if (version != GameVersion.RD)
        {
            var pk = sav.BlankPKM;
            pk.Species = 25;
            pk.CurrentLevel = 5;
            pk.HeldItem = Array.IndexOf(GameInfo.Strings.GetItemStrings(pk.Context, GameVersion.Any), "Potion");
            pk.ResetPartyStats();
            sav.SetPartySlotAtIndex(pk, 0);
        }

        return sav;
    }

    /// <summary>V135-3 pictures (when TALLGRASS_PICS names a folder): the finder with no saves, an empty query, hits, a long result and no match, Dark and Light at 1100 and 1500.</summary>
    [Fact]
    public async Task ItemFinderPicturesAreSavedForTheReview()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var stamps = FinderGames.Select((g, i) =>
            {
                var path = Path.Combine(library, $"finder-{i}.sav");
                File.WriteAllBytes(path, [(byte)i, 1, 2, 3]);
                return new ItemFinderSource(g, $"finder-{i}.sav", path, () => File.ReadAllBytes(path));
            }).ToList();
            GameVersion[] versions = [GameVersion.E, GameVersion.C, GameVersion.RD];
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.35.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 800), (1500, 900) })
                {
                    var tag = $"{theme.ToString().ToLowerInvariant()}-{width}";
                    foreach (var (name, sources, query) in new (string, IReadOnlyList<ItemFinderSource>, string)[]
                    {
                        ("1-nosaves", [], ""), ("2-empty", stamps, ""), ("3-hits", stamps, "potion"), ("4-balls", stamps, "ball"), ("5-nomatch", stamps, "zzzz"),
                    })
                    {
                        var window = new MainWindow(library, _ => { })
                        {
                            Width = width,
                            Height = height,
                            ItemFinderLoad = bytes => ItemFinderPictureSave(versions[bytes[0]], 7 + bytes[0] * 20),
                            ItemFinderSources = () => sources,
                        };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(AppPage.ItemFinder);
                        var page = window.ItemFinderPage!;
                        await page.Pending;
                        page.Type(query);
                        SaveQaFrame(window, Path.Combine(folder, $"{name}-{tag}.png"));
                        window.Close();
                    }
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }
}
