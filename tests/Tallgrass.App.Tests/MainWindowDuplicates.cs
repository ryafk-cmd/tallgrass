using Avalonia.Controls;
using Avalonia.LogicalTree;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowBreedingSupport;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowDuplicatesSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V144-2: the Collection > Duplicate finder page, opened from the Vault page. Runs on the shared headless session (one headless
/// session per process). Uses the Breeding test helpers: BreedingMon builds a Gen 3 Pokemon with the given IVs (OT and ID left blank).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowDuplicatesTests : HeadlessTestBase
{
    private static Button? FindDuplicatesButton(MainWindow window) =>
        window.VaultPage!.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "VaultFindDuplicatesButton");

    [Fact]
    public async Task TheVaultOpensTheDuplicateFinderWhichGroupsCopiesAndClassicPlayersSeeTheButtonToo()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, ""); // a Comfort feature; a fresh library defaults to Classic
            var window = new MainWindow(library, _ => { }) { DuplicatesSource = DuplicatesSampleSource() };
            window.Show();
            window.GoTo(AppPage.Vault);
            var button = FindDuplicatesButton(window)!;
            Assert.True(button.IsEffectivelyVisible);
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AppPage.Duplicates, window.CurrentPage);

            var page = window.DuplicatesPage!;
            await page.Ready;
            var texts = page.ResultTexts.ToList();
            Assert.Contains("2", texts);                  // two Pokemon held twice or more
            Assert.Contains("3", texts);                  // three extra copies (2 + 1)
            Assert.Contains("Pokémon compared", texts);
            Assert.Contains("Charmander", texts);
            Assert.Contains("Pikachu", texts);
            Assert.Contains("3 copies", texts);
            Assert.Contains("2 copies", texts);
            Assert.Contains("1. Emerald, Box 1, slot 1 · Lv12", texts); // where each copy lives, numbered for "Compare 1 and 2" (V146-1)
            Assert.DoesNotContain("FireRed, Box 1, slot 10 · Lv12", texts); // the near miss (Spe 30) is not a copy
            Assert.True(texts.IndexOf("Charmander") < texts.IndexOf("Pikachu")); // by species number
            window.GoTo(AppPage.Pokemon);
            Assert.Empty(window.FindControl<StackPanel>("DuplicatesPanel")!.Children); // left behind, not kept alive
            window.Close();

            // Nobody twice: the stats still show, with the plain empty state.
            var single = new DuplicatesView(BreedingSourceOf(BreedingMon(4, 5, 12, "Emerald", 1, 31, 20, 10, 10, 10, 31)));
            await single.Ready;
            Assert.Contains("No duplicates", single.ResultTexts);

            // V200-6: always on, so a Classic player sees the button too and the link opens the page.
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { }) { DuplicatesSource = DuplicatesSampleSource() };
            classic.Show();
            classic.GoTo(AppPage.Vault);
            Assert.NotNull(classic.VaultPage);
            Assert.NotNull(FindDuplicatesButton(classic));
            classic.GoTo(AppPage.Duplicates);
            Assert.Equal(AppPage.Duplicates, classic.CurrentPage);
            classic.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    private static readonly string[] DuplicatesPictureStates = ["1-groups", "2-none", "3-vault"];

    /// <summary>V144-2 pictures (when TALLGRASS_PICS names a folder): groups, no duplicates and the Vault button, Dark and Light at 1100 and 1280.</summary>
    [Fact]
    public async Task DuplicatesPicturesAreSavedForTheReview()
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
            var none = BreedingSourceOf(BreedingMon(4, 5, 12, "Emerald", 1, 31, 20, 10, 10, 10, 31), BreedingMon(25, 3, 9, "Ruby", 5, 31, 31, 31, 31, 31, 31));
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.45.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 900), (1280, 900) })
                {
                    var tag = $"{theme.ToString().ToLowerInvariant()}-{width}";
                    foreach (var name in DuplicatesPictureStates)
                    {
                        var window = new MainWindow(library, _ => { })
                        {
                            Width = width, Height = height, DuplicatesSource = name == "2-none" ? none : DuplicatesSampleSource(), BreedingSprites = sprites,
                        };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(name == "3-vault" ? AppPage.Vault : AppPage.Duplicates);
                        if (window.DuplicatesPage is { } page && name != "3-vault")
                        {
                            await page.Ready;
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

/// <summary>Helpers of MainWindowDuplicatesTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowDuplicatesSupport
{
    internal static Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> DuplicatesSampleSource() => BreedingSourceOf(
        BreedingMon(4, 5, 12, "Emerald", 1, 31, 20, 10, 10, 10, 31),
        BreedingMon(4, 5, 12, "Vault", 3, 31, 20, 10, 10, 10, 31),     // the same Charmander, moved into the Vault
        BreedingMon(4, 5, 12, "FireRed", 9, 31, 20, 10, 10, 10, 31),   // and a third copy
        BreedingMon(4, 5, 12, "FireRed", 10, 31, 20, 10, 10, 10, 30),  // near miss: Spe 30
        BreedingMon(25, 3, 9, "Emerald", 2, 31, 31, 31, 31, 31, 31),
        BreedingMon(25, 3, 9, "Ruby", 5, 31, 31, 31, 31, 31, 31));
}
