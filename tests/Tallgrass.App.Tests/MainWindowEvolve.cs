using Avalonia.Controls;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowBreedingSupport;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowEvolveSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V144-3: the Collection > Ready to evolve page. Runs on the shared headless session. Uses the
/// Breeding test helpers: BreedingMon builds a Gen 3 Pokemon at the given level (IVs do not matter here).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowEvolveTests : HeadlessTestBase
{
    [Fact]
    public async Task TheCollectionOpensReadyToEvolveWithReadyAndWaitingListsAndClassicPlayersSeeTheButtonToo()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, ""); // a Comfort feature; a fresh library defaults to Classic
            var window = new MainWindow(library, _ => { }) { EvolveSource = EvolveSampleSource() };
            window.Show();
            window.GoTo(AppPage.Pokemon);
            var button = window.FindControl<Button>("EvolveButton")!;
            Assert.True(button.IsEffectivelyVisible);
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AppPage.Evolve, window.CurrentPage);

            var page = window.EvolvePage!;
            await page.Ready;
            var texts = page.ResultTexts.ToList();
            Assert.Contains("ready to evolve", texts);
            Assert.Contains("Pokémon checked", texts);
            Assert.Contains("5", texts);                    // all five checked
            Assert.Contains("2", texts);                    // two ready, two waiting
            Assert.Contains("Ready now", texts);
            Assert.Contains("Needs an item, a trade or friendship", texts);
            Assert.Contains("Charmeleon at level 16", texts);
            Assert.Contains("Ivysaur at level 16", texts);
            Assert.Contains("Raichu with Thunder Stone", texts);
            Assert.Contains(texts, t => t.StartsWith("Alakazam ", StringComparison.Ordinal));
            Assert.Contains("Emerald, Box 1, slot 1 · Lv16", texts); // where the ready Charmander lives
            Assert.DoesNotContain(texts, t => t.StartsWith("FireRed, Box 1, slot 2", StringComparison.Ordinal)); // Charmander 12 is not ready
            Assert.True(texts.IndexOf("Ready now") < texts.IndexOf("Raichu with Thunder Stone")); // ready first, then waiting
            window.GoTo(AppPage.Pokemon);
            Assert.Empty(window.FindControl<StackPanel>("EvolvePanel")!.Children); // left behind, not kept alive
            window.Close();

            // Nothing to evolve: the stats still show, with the plain empty state.
            var none = new EvolveView(BreedingSourceOf(BreedingMon(4, 5, 12, "Emerald", 1, 31, 20, 10, 10, 10, 31)));
            await none.Ready;
            Assert.Contains("Nothing to evolve yet", none.ResultTexts);

            // V200-6: always on, so a Classic player sees the button too and the link opens the page.
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { }) { EvolveSource = EvolveSampleSource() };
            classic.Show();
            classic.GoTo(AppPage.Pokemon);
            Assert.True(classic.FindControl<Button>("EvolveButton")!.IsVisible);
            classic.GoTo(AppPage.Evolve);
            Assert.Equal(AppPage.Evolve, classic.CurrentPage);
            classic.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    private static readonly string[] EvolvePictureStates = ["1-lists", "2-none", "3-collection"];

    /// <summary>V144-3 pictures (when TALLGRASS_PICS names a folder): both lists, nothing to evolve and the Collection sub-nav, Dark and
    /// Light at 1100 and 1280.</summary>
    [Fact]
    public async Task EvolvePicturesAreSavedForTheReview()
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
            var none = BreedingSourceOf(BreedingMon(4, 5, 12, "Emerald", 1, 31, 20, 10, 10, 10, 31));
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.45.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 900), (1280, 900) })
                {
                    var tag = $"{theme.ToString().ToLowerInvariant()}-{width}";
                    foreach (var name in EvolvePictureStates)
                    {
                        var window = new MainWindow(library, _ => { })
                        {
                            Width = width, Height = height, EvolveSource = name == "2-none" ? none : EvolveSampleSource(), BreedingSprites = sprites,
                        };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(name == "3-collection" ? AppPage.Pokemon : AppPage.Evolve);
                        if (window.EvolvePage is { } page && name != "3-collection")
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

/// <summary>Helpers of MainWindowEvolveTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowEvolveSupport
{
    internal static Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> EvolveSampleSource() => BreedingSourceOf(
        BreedingMon(4, 5, 16, "Emerald", 1, 31, 20, 10, 10, 10, 31),   // Charmander 16: ready
        BreedingMon(4, 5, 12, "FireRed", 2, 31, 20, 10, 10, 10, 31),   // Charmander 12: not yet, in neither list
        BreedingMon(25, 3, 9, "Vault", 3, 31, 31, 31, 31, 31, 31),     // Pikachu: needs a Thunder Stone
        BreedingMon(64, 3, 20, "Ruby", 4, 31, 31, 31, 31, 31, 31),     // Kadabra: needs a trade
        BreedingMon(1, 3, 20, "Emerald", 5, 31, 31, 31, 31, 31, 31));  // Bulbasaur 20: ready (Ivysaur at 16)
}
