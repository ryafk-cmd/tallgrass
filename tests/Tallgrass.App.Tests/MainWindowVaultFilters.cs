using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowVaultEditorSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V142-2: the Vault page's filter block (Pokerus, Hidden Power, ribbons; Comfort, off in Classic). The Core rules per
/// generation are in VaultFactsTests; these check the page: shown only when on and the Vault has Pokemon, greyed out with the reason
/// where no listed Pokemon has the field, the list narrowed, and the no-match line with Clear filters.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowVaultFiltersTests : HeadlessTestBase
{
    private static VaultView NewFilterView(string library, bool filters = true) =>
        new(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1, filters: filters, now: () => EditorNow);

    /// <summary>Puts a Gen 3 Pokemon file straight into the Vault folder (VaultService.List lists a file with no index entry).</summary>
    private static void PutGen3(string library, string file, ushort species, Action<PK3> set)
    {
        var pk = new PK3 { Species = species, CurrentLevel = 20, Language = (int)LanguageID.English, OriginalTrainerName = "TG", TID16 = 1, PID = 0x2B5A1C37, Move1 = 33 };
        pk.ClearNickname();
        set(pk);
        pk.ResetPartyStats();
        var bytes = new byte[pk.SIZE_PARTY];
        pk.WriteDecryptedDataParty(bytes);
        var folder = new VaultStore(library).FolderPath;
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, file), bytes);
    }

    private static int Cards(VaultView view, string species) => view.VaultRows.Count(r => r.StartsWith(species + " Lv", StringComparison.Ordinal));

    [Fact]
    public async Task TheFilterBlockIsThereOnlyWhenOnAndTheVaultHasPokemon()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            Assert.False(NewFilterView(library).FiltersShown); // empty Vault: nothing to filter
            Assert.True(VaultService.Deposit(library, red, 0, 0, EditorNow, Gen1).Ok);
            Assert.True(NewFilterView(library).FiltersShown);
            Assert.False(NewFilterView(library, filters: false).FiltersShown); // Classic
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AGen1OnlyVaultGreysOutAllThreeWithTheGenerationReason()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            Assert.True(VaultService.Deposit(library, red, 0, 0, EditorNow, Gen1).Ok);

            var reasons = NewFilterView(library).FilterReasons;

            Assert.Equal(VaultFacts.PokerusReason, reasons.Pokerus);
            Assert.Equal(VaultFacts.HiddenPowerReason, reasons.HiddenPower);
            Assert.Equal(VaultFacts.RibbonReason, reasons.Ribbons);
            Assert.Equal((0, true), NewFilterView(library).FilterLayout); // V143-1: one line, not three tall greyed rows
        }, CancellationToken.None);
    }

    [Fact]
    public async Task FiltersNarrowTheListAndANoMatchOffersClearFilters()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            Assert.True(VaultService.Deposit(library, red, 0, 0, EditorNow, Gen1).Ok); // Gen 1 Pikachu: matches no filter
            PutGen3(library, "carrier.pk3", 1, pk => { pk.PokerusStrain = 2; pk.PokerusDays = 3; });
            PutGen3(library, "ribboned.pk3", 4, pk => pk.RibbonChampionG3 = true);
            var view = NewFilterView(library);
            Assert.Equal((null, null, null), view.FilterReasons);
            Assert.Equal("", view.FilterCountText);

            view.PickFilters(pokerus: (int)VaultPokerusFilter.Carrying);
            Assert.Equal(1, Cards(view, "Bulbasaur"));
            Assert.Equal(0, Cards(view, "Charmander") + Cards(view, "Pikachu"));
            Assert.Equal("Showing 1 of 3. 1 is from a game without this field.", view.FilterCountText);

            view.PickFilters(ribbons: 1);
            Assert.Equal(1, Cards(view, "Charmander"));
            Assert.Equal(0, Cards(view, "Bulbasaur") + Cards(view, "Pikachu"));

            view.PickFilters(pokerus: (int)VaultPokerusFilter.Carrying, ribbons: 1);
            Assert.Contains("No Pokémon match these filters.", view.VaultRows);

            view.ClearFilters();
            Assert.Equal(3, Cards(view, "Pikachu") + Cards(view, "Bulbasaur") + Cards(view, "Charmander"));
            Assert.Equal("", view.FilterCountText);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task VaultFilterPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V142_2_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var tag = theme.ToString().ToLowerInvariant();
                var (mixed, red, _) = Scratch();
                Assert.True(VaultService.Deposit(mixed, red, 0, 0, EditorNow, Gen1).Ok);
                PutGen3(mixed, "carrier.pk3", 1, pk => { pk.PokerusStrain = 2; pk.PokerusDays = 3; });
                PutGen3(mixed, "ribboned.pk3", 4, pk => pk.RibbonChampionG3 = true);
                var (gen1Only, red1, _) = Scratch();
                Assert.True(VaultService.Deposit(gen1Only, red1, 0, 0, EditorNow, Gen1).Ok);
                foreach (var library in new[] { mixed, gen1Only })
                {
                    new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                }

                foreach (var (width, height) in new[] { (1100, 900), (1280, 900) })
                {
                    var window = Open(mixed, width, height);
                    SaveQaFrame(window, Path.Combine(outDir, $"filters-idle-{width}-{tag}.png"));
                    window.VaultPage!.PickFilters(pokerus: (int)VaultPokerusFilter.Carrying);
                    SaveQaFrame(window, Path.Combine(outDir, $"filters-carrying-{width}-{tag}.png"));
                    window.VaultPage!.PickFilters(pokerus: (int)VaultPokerusFilter.Carrying, ribbons: 1);
                    SaveQaFrame(window, Path.Combine(outDir, $"filters-nomatch-{width}-{tag}.png"));
                    window.Close();

                    window = Open(gen1Only, width, height);
                    SaveQaFrame(window, Path.Combine(outDir, $"filters-gen1-greyed-{width}-{tag}.png"));
                    window.Close();
                }
            }
        }, CancellationToken.None);

        static MainWindow Open(string library, int width, int height)
        {
            var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
            window.UseVersionForTest("1.7.0");
            window.FreezeClockForTest("9:41 AM");
            window.Show();
            window.GoTo(AppPage.Vault);
            return window;
        }
    }
}
