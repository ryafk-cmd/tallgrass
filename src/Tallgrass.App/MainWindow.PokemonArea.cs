using PKHeX.Core;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>V200-14 step 2.4: the Pokémon area's page code is <see cref="PokemonAreaView"/>; the window keeps the XAML click handlers, the
/// test seams the pages read and one-line forwarders for its tests and the other pages.</summary>
public partial class MainWindow
{
    private PokemonAreaView? _pokemonAreaView;

    internal PokemonAreaView PokemonArea => _pokemonAreaView ??= new PokemonAreaView(this);

    /// <summary>Completes when the Collection hub's count lines have been filled (tests await it).</summary>
    internal Task HubCountsReady => PokemonArea.HubCountsReady;

    /// <summary>Test-only: completes once the Journal page shows its content (it reads every game's journal off the UI thread).</summary>
    internal Task JournalReady => PokemonArea.JournalReady;

    /// <summary>Test view: the game the Journal page was opened for (null: every game).</summary>
    internal LibraryEntry? JournalGame => PokemonArea._journalFor;

    /// <summary>The count line last set for a Collection page ("LivingDexCount", "VaultCount", ...); tests read it.</summary>
    internal string NavCount(string name) => PokemonArea.NavCount(name);

    internal void MoveToVault(DexHolding holding) => PokemonArea.MoveToVault(holding);

    internal void OpenVaultFor(LibraryEntry game) => PokemonArea.OpenVaultFor(game);

    internal void OpenCompareWith(string leftKey, string rightKey) => PokemonArea.OpenCompareWith(leftKey, rightKey);

    /// <summary>V200-14 step 2.5: a Pokémon tab (Dex, Vault, Team, Trainer card) opens its page; the Tag names the page.</summary>
    private void OnPokemonTabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Avalonia.Controls.Control { Tag: string page })
        {
            Navigate(Enum.Parse<AppPage>(page));
        }
    }

    private void OnJournalClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => ToggleJournal();

    /// <summary>Task V15-6: the Vault page replaces the shelves (like the Journal) until "Back to library". It is rebuilt from the
    /// saves each time it opens, so a game just played shows what it holds now.</summary>
    internal void ToggleVault() => Navigate(_page == AppPage.Vault ? AppPage.Pokemon : AppPage.Vault);

    private void OnLivingDexClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => ToggleLivingDex();

    /// <summary>Task V15-7: the Living Dex page replaces the shelves (like the Journal and the Vault) until "Back to library"; it
    /// reads the saves and the Vault again each time it opens.</summary>
    internal void ToggleLivingDex() => Navigate(_page == AppPage.LivingDex ? AppPage.Pokemon : AppPage.LivingDex);

    /// <summary>Task V111-3: the Trainer card and Hall of Fame page; it reads every game's save again each time it opens.</summary>
    internal void ToggleTrainerCard() => Navigate(_page == AppPage.TrainerCard ? AppPage.Pokemon : AppPage.TrainerCard);

    internal TrainerCardView? TrainerCardScreen => PokemonArea._trainerCardView;

    /// <summary>Task V111-4: the Team builder page; it reads every save and the Vault again each time it opens.</summary>
    internal void ToggleTeamBuilder() => Navigate(_page == AppPage.TeamBuilder ? AppPage.Pokemon : AppPage.TeamBuilder);

    internal TeamBuilderView? TeamBuilderScreen => PokemonArea._teamBuilderView;

    private void OnEventGalleryClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => ToggleEventGallery();

    /// <summary>Task V111-7: the Event gallery page; it reads the chosen game's save only when a card is checked or added.</summary>
    internal void ToggleEventGallery() => Navigate(_page == AppPage.EventGallery ? AppPage.Pokemon : AppPage.EventGallery);

    internal EventGalleryView? EventGalleryScreen => PokemonArea._eventGalleryView;

    private void OnTransferClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => ToggleTransfer();

    /// <summary>Task V112-4: the Transfer page (Pal Park, Poke Transfer); it reads a save only when a game or Pokemon is picked.</summary>
    internal void ToggleTransfer() => Navigate(_page == AppPage.Transfer ? AppPage.Pokemon : AppPage.Transfer);

    internal TransferView? TransferScreen => PokemonArea._transferView;

    /// <summary>The Collection page has just read the dex, so Home's status takes that fresher number.</summary>
    internal void TakeDexStatusFrom(LivingDexInput input)
    {
        _dexStatusLine = DexStatusOf(input) ?? _dexStatusLine;
    }

    internal CollectionGridView? CollectionPage => PokemonArea._collectionGrid;

    /// <summary>Test-only: replaces the save loader the Living Dex page uses (constructed test saves are not auto-detected).</summary>
    internal Func<byte[], PKHeX.Core.SaveFile?>? _livingDexLoadSave;

    internal LivingDexView? LivingDexPage => PokemonArea._livingDexView;

    /// <summary>Test-only: replaces the "is a game open" check the Vault page uses.</summary>
    internal Func<bool>? _gameRunningOverride;

    internal VaultView? VaultPage => PokemonArea._vaultView;

    /// <summary>Task V15-2: the Journal page replaces the shelves (and the game page) until "Back to library". The page is rebuilt
    /// from the stores each time it opens, so a game just played shows up at once.</summary>
    internal void ToggleJournal() => Navigate(_page == AppPage.Journal ? AppPage.Pokemon : AppPage.Journal);

    internal BallsView? BallsPage => PokemonArea._ballsView;

    /// <summary>Test seam: the Pokemon the tracker reads and how each is read, instead of the library's saves and Vault.</summary>
    internal Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)>? BallsSource { get; set; }

    private void OnBallsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Navigate(_page == AppPage.Balls ? AppPage.Pokemon : AppPage.Balls);

    internal BoxTidyView? BoxTidyPage => PokemonArea._boxTidyView;

    internal BreedingView? BreedingPage => PokemonArea._breedingView;

    /// <summary>Test seam: the Pokemon the tracker compares and how each is read, instead of the library's saves and Vault.</summary>
    internal Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)>? BreedingSource { get; set; }

    /// <summary>Test seam (V143-6): the box icons the Breeding rows use, instead of the library's own Gen 3 ROM.</summary>
    internal SpriteImages? BreedingSprites { get; set; }

    /// <summary>Test seam (V145-4): each Gen 2 to 4 game's daycare, instead of the library's saves.</summary>
    internal Func<IReadOnlyList<(string Game, DaycareReport Report)>>? DaycareSource { get; set; }

    private void OnBreedingClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Navigate(_page == AppPage.Breeding ? AppPage.Pokemon : AppPage.Breeding);

    /// <summary>Test seam (V146-4b): the pair finder's games, instead of the library's.</summary>
    internal IReadOnlyList<(string Title, GameVersion? Version)>? BreedingGames { get; set; }

    internal CompareView? ComparePage => PokemonArea._compareView;

    /// <summary>Test seam: the Pokemon the page offers and how each is read, instead of the library's saves and Vault.</summary>
    internal Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)>? CompareSource { get; set; }

    internal DuplicatesView? DuplicatesPage => PokemonArea._duplicatesView;

    /// <summary>Test seam: the Pokemon the finder compares and how each is read, instead of the library's saves and Vault.</summary>
    internal Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)>? DuplicatesSource { get; set; }

    internal EvPlannerView? EvPlannerPage => PokemonArea._evPlannerView;

    /// <summary>Test seam: the Pokemon the planner reads, how each is read and the game it is trained in, instead of the library's saves
    /// and Vault.</summary>
    internal Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read, Func<TeamPoolMon, PKM, GameVersion?> Game)>? EvPlannerSource { get; set; }

    private void OnEvPlannerClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Navigate(_page == AppPage.EvPlanner ? AppPage.Pokemon : AppPage.EvPlanner);

    internal EvolveView? EvolvePage => PokemonArea._evolveView;

    /// <summary>Test seam: the Pokemon the finder matches and how each is read, instead of the library's saves and Vault.</summary>
    internal Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)>? EvolveSource { get; set; }

    private void OnEvolveClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Navigate(_page == AppPage.Evolve ? AppPage.Pokemon : AppPage.Evolve);

    internal FriendshipView? FriendshipPage => PokemonArea._friendshipView;

    /// <summary>Test seam: the Pokemon the tracker reads and how each is read, instead of the library's saves and Vault.</summary>
    internal Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)>? FriendshipSource { get; set; }

    private void OnFriendshipClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Navigate(_page == AppPage.Friendship ? AppPage.Pokemon : AppPage.Friendship);

    internal ItemFinderView? ItemFinderPage => PokemonArea._itemFinderView;

    /// <summary>Test seam: the saves the finder reads, instead of the library's.</summary>
    internal Func<IReadOnlyList<ItemFinderSource>>? ItemFinderSources { get; set; }

    /// <summary>Test seam: how save bytes become a save (a blank PKHeX save cannot be re-read from bytes). Set before the first visit.</summary>
    internal Func<byte[], PKHeX.Core.SaveFile?>? ItemFinderLoad { get; set; }

    private void OnItemFinderClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Navigate(_page == AppPage.ItemFinder ? AppPage.Pokemon : AppPage.ItemFinder);

    internal SaveCompareView? SaveComparePage => PokemonArea._saveCompareView;

    /// <summary>Test seam: reads a snapshot from a seeded source instead of PKHeX.</summary>
    internal Func<CompareChoice, SaveSnapshot?>? SaveCompareReader { get; set; }

    internal YearView? YearPage => PokemonArea._yearView;

    private void OnYearClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Navigate(_page == AppPage.Year ? AppPage.Pokemon : AppPage.Year);

    /// <summary>Test seam: feeds the page a seeded model instead of reading the journal.</summary>
    internal Func<YearPeriodKind, YearInReviewModel>? YearModelLoader { get; set; }
}
