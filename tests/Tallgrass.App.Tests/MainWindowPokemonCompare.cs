using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowDuplicatesSupport;
using static Tallgrass.App.Tests.MainWindowBreedingSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V145-3: the Collection > Compare two Pokemon page, opened from the Vault page and the duplicate finder. Part of
/// MainWindowTests. Uses the duplicate finder's sample: three copies of one Charmander, a near miss
/// (Speed IV 30) and two Pikachu.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowPokemonCompareTests : HeadlessTestBase
{
    private static Button? CompareTwoButton(MainWindow window) =>
        window.VaultPage!.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "VaultCompareTwoButton");

    [Fact]
    public async Task TheVaultOpensCompareTwoWhichMarksDifferencesAndTheDuplicateFinderLinksInto()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, ""); // a Comfort feature; a fresh library defaults to Classic
            var window = new MainWindow(library, _ => { }) { CompareSource = DuplicatesSampleSource(), DuplicatesSource = DuplicatesSampleSource() };
            window.Show();
            window.GoTo(AppPage.Vault);
            var button = CompareTwoButton(window)!;
            Assert.True(button.IsEffectivelyVisible);
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AppPage.PokemonCompare, window.CurrentPage);

            var page = window.ComparePage!;
            await page.Ready;
            Assert.Equal(6, page.Choices.Count);
            Assert.Equal("Charmander · Emerald, Box 1, slot 1 · Lv12", page.Choices[0]); // by name, then place
            Assert.Equal("Charmander · FireRed, Box 1, slot 10 · Lv12", page.Choices[1]);
            Assert.StartsWith("Pikachu", page.Choices[5], StringComparison.Ordinal);
            Assert.Contains("Pick two Pokémon", page.ResultTexts);

            // The near miss: only the Speed IV (and the Hidden Power it feeds) differs.
            page.Pick(0, 1);
            await page.Pending;
            var c = page.Comparison!;
            Assert.Contains(c.Rows, r => r.Group == PokemonCompare.Ivs && r.Label == "Speed" && r.Differs);
            Assert.DoesNotContain(c.Rows, r => r.Group == PokemonCompare.Ivs && r.Label == "HP" && r.Differs);
            var texts = page.ResultTexts.ToList();
            Assert.Contains("Different", texts);
            Assert.Contains(c.Differences == 1 ? "difference" : "differences", texts);
            Assert.Contains("fields compared", texts);

            // Charmander against Pikachu: species differs.
            page.Pick(0, 5);
            await page.Pending;
            Assert.Contains(page.Comparison!.Rows, r => r.Label == "Species" && r.Differs);
            window.GoTo(AppPage.Pokemon);
            Assert.Empty(window.FindControl<StackPanel>("PokemonComparePanel")!.Children); // left behind, not kept alive

            // The duplicate finder's Compare opens the group's first two copies, already picked: the same Pokemon, nothing differs.
            window.GoTo(AppPage.Duplicates);
            await window.DuplicatesPage!.Ready;
            var link = window.DuplicatesPage.GetLogicalDescendants().OfType<Button>().First(b => b.Name == "DuplicatesCompareButton");
            Assert.Equal("Compare 1 and 2", link.Content); // V146-1: three copies, so the button says which two it opens
            Assert.Contains(window.DuplicatesPage.ResultTexts, t => t.StartsWith("3. ", StringComparison.Ordinal));
            link.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AppPage.PokemonCompare, window.CurrentPage);
            page = window.ComparePage!;
            await page.Ready;
            var (left, right) = page.Picked;
            Assert.True(left >= 0 && right >= 0 && left != right);
            Assert.StartsWith("Charmander", page.Choices[left], StringComparison.Ordinal);
            Assert.StartsWith("Charmander", page.Choices[right], StringComparison.Ordinal);
            Assert.Equal(0, page.Comparison!.Differences);
            window.Close();

            // V200-6: always on, so a Classic player gets the Vault button too and the link opens the page.
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { }) { CompareSource = DuplicatesSampleSource() };
            classic.Show();
            classic.GoTo(AppPage.Vault);
            Assert.NotNull(classic.VaultPage);
            Assert.NotNull(CompareTwoButton(classic));
            classic.GoTo(AppPage.PokemonCompare);
            Assert.Equal(AppPage.PokemonCompare, classic.CurrentPage);
            classic.Close();
            var plain = new DuplicatesView(DuplicatesSampleSource());
            await plain.Ready;
            Assert.DoesNotContain(plain.GetLogicalDescendants().OfType<Button>(), b => b.Name == "DuplicatesCompareButton");
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    private static readonly string[] ComparePictureStates = ["1-differ", "2-pick", "3-species", "4-vault"];

    /// <summary>V145-3 pictures (when TALLGRASS_PICS names a folder): a near miss, nothing picked, two species and the Vault buttons,
    /// Dark and Light at 1100 and 1280.</summary>
    [Fact]
    public async Task ComparePicturesAreSavedForTheReview()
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
            var sprites = EmeraldSprites(library);
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.45.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 900), (1280, 900) })
                {
                    var tag = $"{theme.ToString().ToLowerInvariant()}-{width}";
                    foreach (var name in ComparePictureStates)
                    {
                        var window = new MainWindow(library, _ => { })
                        {
                            Width = width, Height = height, CompareSource = DuplicatesSampleSource(), BreedingSprites = sprites,
                        };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(name == "4-vault" ? AppPage.Vault : AppPage.PokemonCompare);
                        if (window.ComparePage is { } page && name != "4-vault")
                        {
                            await page.Ready;
                            if (name != "2-pick")
                            {
                                page.Pick(0, name == "1-differ" ? 1 : 5);
                                await page.Pending;
                            }
                        }

                        if (sprites is not null)
                        {
                            await sprites.Idle();
                        }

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
