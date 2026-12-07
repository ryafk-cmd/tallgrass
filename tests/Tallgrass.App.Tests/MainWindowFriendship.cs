using Avalonia.Controls;
using Avalonia.VisualTree;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowBreedingSupport;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowEvolveSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V145-2: the Collection > Friendship page. Runs on the shared headless session. Uses the
/// Breeding test helpers (BreedingSourceOf, EmeraldSprites).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowFriendshipTests : HeadlessTestBase
{
    private static (TeamPoolMon Mon, PKM Pk) FriendMon(PKM pk, int species, int level, int friendship, string where, int slot)
    {
        pk.Species = (ushort)species;
        pk.CurrentLevel = (byte)level;
        if (pk.Format > 1)
        {
            pk.CurrentFriendship = (byte)friendship;
        }

        var holding = new DexHolding(species, false, true, where, level, Spot: $"Box 1, slot {slot}");
        return (new TeamPoolMon(TeamPoolMon.KeyOf(holding), holding), pk);
    }

    private static Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> FriendshipSampleSource() => BreedingSourceOf(
        FriendMon(new PK3(), 133, 20, 220, "Emerald", 1),   // Eevee 220: ready (Espeon and Umbreon)
        FriendMon(new PK3(), 42, 30, 180, "FireRed", 2),    // Golbat 180: 40 more to Crobat
        FriendMon(new PK3(), 172, 5, 120, "Vault", 3),      // Pichu 120: 100 more to Pikachu
        FriendMon(new PK3(), 6, 50, 255, "Ruby", 4),        // Charizard 255: at maximum
        FriendMon(new PK3(), 25, 22, 150, "Emerald", 5),    // Pikachu 150: evolves by a stone, so everyone else
        FriendMon(new PK1(), 25, 20, 0, "Red", 6));         // Gen 1: no friendship, counted in the hint

    [Fact]
    public async Task TheCollectionOpensFriendshipWithItsFourListsAndClassicPlayersSeeTheButtonToo()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, ""); // a Comfort feature; a fresh library defaults to Classic
            var window = new MainWindow(library, _ => { }) { FriendshipSource = FriendshipSampleSource() };
            window.Show();
            window.GoTo(AppPage.TeamBuilder); // V200-14 step 2.5: Friendship is an action of the Team tab
            var button = window.FindControl<Button>("FriendshipButton")!;
            Assert.True(button.IsEffectivelyVisible);
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AppPage.Friendship, window.CurrentPage);

            var page = window.FriendshipPage!;
            await page.Ready;
            var texts = page.ResultTexts.ToList();
            Assert.Contains("ready to evolve", texts);
            Assert.Contains("at maximum friendship", texts);
            Assert.Contains("5", texts); // five checked; the Gen 1 Pikachu is not
            Assert.Contains("Friendship 220 of 255", texts);
            Assert.Contains("Espeon with high friendship in the day", texts);
            Assert.Contains("Crobat with high friendship: 40 more to go", texts);
            Assert.Contains("Pikachu with high friendship: 100 more to go", texts);
            Assert.Contains("Emerald, Box 1, slot 1 · Lv20", texts); // where the ready Eevee lives
            Assert.Contains("1 Pokémon is not listed: Gen 1 games and eggs have no friendship.", texts);
            var order = FriendshipSections.Select(t => texts.IndexOf(t)).ToList();
            Assert.DoesNotContain(-1, order);
            Assert.Equal(order.Order(), order); // ready, growing, at maximum, everyone else
            Assert.True(texts.IndexOf("Crobat with high friendship: 40 more to go") < texts.IndexOf("Pikachu with high friendship: 100 more to go")); // closest first
            window.GoTo(AppPage.Pokemon);
            Assert.Empty(window.FindControl<StackPanel>("FriendshipPanel")!.Children); // left behind, not kept alive
            window.Close();

            // Only Gen 1 Pokemon: the plain empty state, and the hint says why.
            var none = new FriendshipView(BreedingSourceOf(FriendMon(new PK1(), 25, 20, 0, "Red", 1)));
            await none.Ready;
            Assert.Contains("No Pokémon with friendship yet", none.ResultTexts);
            Assert.Contains("1 Pokémon is not listed: Gen 1 games and eggs have no friendship.", none.ResultTexts);

            // V200-6: always on, so a Classic player sees the button too and the link opens the page.
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { }) { FriendshipSource = FriendshipSampleSource() };
            classic.Show();
            classic.GoTo(AppPage.TeamBuilder);
            Assert.True(classic.FindControl<Button>("FriendshipButton")!.IsVisible);
            classic.GoTo(AppPage.Friendship);
            Assert.Equal(AppPage.Friendship, classic.CurrentPage);
            classic.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>V182-4: Friendship and Ready to evolve rows draw a Gen 3 icon at the slot size (2x at scale 1), not the 32 px speck.</summary>
    [Fact]
    public async Task FriendshipAndEvolveRowsDrawSlotSizeIcons()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            var sprites = EmeraldSprites(library);
            if (sprites is null)
            {
                return 0;
            }

            foreach (Control view in new Control[] { new FriendshipView(FriendshipSampleSource(), sprites), new EvolveView(EvolveSampleSource(), sprites) })
            {
                var window = new Window { Width = 1100, Height = 900, Content = new ScrollViewer { Content = view } };
                window.Show();
                await (view is FriendshipView f ? f.Ready : ((EvolveView)view).Ready);
                await sprites.Idle();
                window.UpdateLayout(); // the filled slots measure on the next pass
                var icons = view.GetVisualDescendants().OfType<PixelImage>().Where(p => p.IsEffectivelyVisible).Select(p => p.Bounds.Width).ToList();
                window.Close();
                Assert.NotEmpty(icons);
                Assert.Equal(Enumerable.Repeat(64.0, icons.Count), icons);
            }

            return 0;
        }, CancellationToken.None);
    }

    private static readonly string[] FriendshipSections =["Ready to evolve by friendship", "Growing toward evolution", "At maximum friendship", "Everyone else"];

    private static readonly string[] FriendshipPictureStates = ["1-lists", "2-none", "3-collection"];

    /// <summary>V145-2 pictures (when TALLGRASS_PICS names a folder): the four lists, only Gen 1 Pokemon and the Collection sub-nav,
    /// Dark and Light at 1100 and 1280.</summary>
    [Fact]
    public async Task FriendshipPicturesAreSavedForTheReview()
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
            var none = BreedingSourceOf(FriendMon(new PK1(), 25, 20, 0, "Red", 1));
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.45.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 900), (1280, 900) })
                {
                    var tag = $"{theme.ToString().ToLowerInvariant()}-{width}";
                    foreach (var name in FriendshipPictureStates)
                    {
                        var window = new MainWindow(library, _ => { })
                        {
                            Width = width, Height = height, FriendshipSource = name == "2-none" ? none : FriendshipSampleSource(), BreedingSprites = sprites,
                        };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(name == "3-collection" ? AppPage.Pokemon : AppPage.Friendship);
                        if (window.FriendshipPage is { } page && name != "3-collection")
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
