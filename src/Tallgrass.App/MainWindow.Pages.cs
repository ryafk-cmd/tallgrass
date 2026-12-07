using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V17-1b: the hubs and the pages under them. V200-14: three hubs (Home, Pokemon, Settings); the Tools page is gone
/// (step 2.7) and its pages live under a game's page, Home or Settings (plans/V200-12.md section 1).</summary>
internal enum AppPage
{
    Home,
    Pokemon,
    Settings,
    Journal,
    Vault,
    LivingDex,
    TrainerCard,
    TeamBuilder,
    EventGallery,
    Transfer,
    Screenshots,
    Year,
    SaveCompare,
    ItemFinder,
    Breeding,
    Duplicates,
    PokemonCompare,
    BoxTidy,
    Evolve,
    Friendship,
    EvPlanner,
    Balls,
    LinkRoom,
    Prints,
    SoulLink,
    RunRecipes,
    Tournament,
    LibraryCare,
    Profiles,
    Pokewalker,
    NuzlockeRun, // V200-32
}

/// <summary>V179-M: a MenuFlyout opened from inside a ThemeVariantScope (such as the game hero's dark scrim)
/// inherits that dark scope instead of the window's active theme. ScopedMenuFlyout scopes its presenter
/// to the host window's or application's actual theme variant so popup flyouts render in Light theme when the app is in Light theme.</summary>
internal sealed class ScopedMenuFlyout : MenuFlyout
{
    protected override Control CreatePresenter()
    {
        var presenter = base.CreatePresenter();
        var theme = (Target is not null ? TopLevel.GetTopLevel(Target)?.ActualThemeVariant : null)
            ?? Avalonia.Application.Current?.ActualThemeVariant
            ?? Avalonia.Styling.ThemeVariant.Dark;
        return new ThemeVariantScope
        {
            RequestedThemeVariant = theme,
            Child = presenter
        };
    }
}

/// <summary>Task V17-1b: the short "New in this update" lines per version. A version without an entry shows no card. V17-7 finalises
/// the 1.7.0 lines with the release.</summary>
internal static class ReleaseNotes
{
    /// <summary>V125-5: the lines come from CHANGELOG.md (embedded in Core), so every release has its card; the hand-written 1.7.0 lines
    /// only stand in if the changelog has none.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> All = Build();

    private static Dictionary<string, string[]> Build()
    {
        var notes = ChangelogNotes.Embedded();
        notes.TryAdd("1.7.0",
        [
            "A fixed bar with Play, Collection, Tools and Settings replaces the long row of buttons.",
            "The home screen has a Continue card that takes you back to the game you played last.",
            "Settings has a search box. A game's own settings stay on its page.",
            "Helper tools (party panel, Nuzlocke, shiny hunt) show in the pause menu only if you ask for them.",
        ]);
        return notes;
    }
}

public partial class MainWindow : ShellNavigator.IHost
{
    private ShellNavigator _shell = null!;

    /// <summary>The page on screen; the page table owns it (V200-13).</summary>
    internal AppPage _page => _shell.Current;
    /// <summary>V200-13: every app-prefs read and write goes through the one <see cref="PrefsService"/>.</summary>
    internal PrefsService Prefs => _services.Prefs;
    internal bool _settingsLoading;

    internal AppPage CurrentPage => _page;

    /// <summary>V182-2 tests: the file the Game page shows and its Play starts; null when no game is open.</summary>
    internal LibraryEntry? GamePageEntry => GameHub._gameHero?.Entry;

    internal static string HubName(AppPage hub) => hub switch
    {
        AppPage.Pokemon => "Pokémon",
        AppPage.Settings => "Settings",
        _ => "Home",
    };

    /// <summary>Wires the hub bar, the back button and the Settings controls. Called once from the constructor.</summary>
    private void InitPages()
    {
        _shell = new ShellNavigator(this, PageRows());
        UpgradeSwitchDiet();
        UpgradeAutoBackupDefault();
        NavPlayButton.Click += (_, _) =>
        {
            // V115-12b: the Home tab from an open game page goes back to the library, as a tab should.
            if (!GameHub.CloseGamePage())
            {
                Navigate(AppPage.Home);
            }
        };
        NavCollectionButton.Click += (_, _) => Navigate(AppPage.Pokemon);
        NavSettingsButton.Click += (_, _) => Navigate(AppPage.Settings);
        BackButton.Click += (_, _) =>
        {
            if (!GameHub.CloseGamePage())
            {
                GoBackFromPage();
            }
        };
        Closed += (_, _) =>
        {
            Home._heroShown = null; // the game accent belongs to this window's Home page
            // V200-13 (item E): clear the backdrop without loading any art. ApplyHeroAccent here started a hero load for the open game
            // page after the window had closed; in the headless tests its continuation never ran, so HeroArt.Pending stayed above 0
            // and every later wait for hero art ran its full 10 s (the High contrast test's 38 frames passed the 5 min hang limit).
            if (Avalonia.Application.Current is { } app)
            {
                Tallgrass.App.Theme.HubLook.ApplyAccent(app, null);
            }

            ShowAmbient(null);
        };
        // V115-12a (D-02): a game accent only applies in Dark, so a theme switch (Settings or Windows) must re-decide it at once;
        // otherwise Dark's accent stayed on Light's pages.
        ActualThemeVariantChanged += (_, _) => ApplyHeroAccent();
        SettingsPage.Wire();
    }

    /// <summary>V200-4: the start-up check opens the Library the way the Home tab does.</summary>
    internal void OpenLibraryForTrace() => Navigate(AppPage.Home);

    /// <summary>V200-4: the start-up check leaves the Library first (Settings since V200-14 step 2.7), so its open is a real one from
    /// another page.</summary>
    internal void LeaveLibraryForTrace() => Navigate(AppPage.Settings);

    /// <summary>V200-4: cover cards in the Library grid (0 before it is built).</summary>
    internal int LibraryCardCount => _coverGrid?.CardViews.Count ?? 0;

    /// <summary>V200-4: Library cards whose picture has been decoded and shown (not the plain loading tile).</summary>
    internal int LibraryCoversShown => _coverGrid?.CardViews.Count(v => v.Picture != CoverPicture.Loading) ?? 0;

    /// <summary>V200-13: moves to a page through the one page table (<see cref="ShellNavigator"/>).</summary>
    internal void Navigate(AppPage page) => _shell.Navigate(page);

    /// <summary>V200-14 step 2.3: a game page's contextual action opens its sub-page with this game chosen; Back returns to this game.</summary>
    internal void OpenFromGame(LibraryEntry game, AppPage page)
    {
        _shell.OpenFromGame(game, page);
        if (_page == AppPage.Home)
        {
            ReopenGamePage(game); // the page's Extra is off: back to this game's page
        }
    }

    /// <summary>Back from a sub-page: to the game page it was opened from, else to the page's hub (a Pokémon page: the tab it was opened
    /// from, V200-14 step 2.5).</summary>
    private void GoBackFromPage()
    {
        var back = _shell.BackOf(_page);
        if (back == AppPage.Pokemon)
        {
            back = PokemonArea.LastTab;
        }

        var game = back == AppPage.Home ? _shell.HubGame : null;
        Navigate(back);
        if (back == AppPage.Settings && _page == AppPage.Settings)
        {
            SettingsPage.ShowSection("library"); // V200-14 step 2.6: Library care and Profiles are rows of Library and saves
        }

        if (game is not null && _page == AppPage.Home)
        {
            ReopenGamePage(game);
        }
    }

    /// <summary>Shows a game's page on Home as picking its card would (Home rebuilds its cards, which drops the pick).</summary>
    private void ReopenGamePage(LibraryEntry game)
    {
        var entry = AllEntries().FirstOrDefault(e => e.LibraryFileName == game.LibraryFileName) ?? game;
        if (_coverGrid is not null)
        {
            _coverGrid.SelectEntry(entry);
        }
        else
        {
            _controller.Select(entry);
            ShowGameDetails(entry);
        }
    }

    /// <summary>The game a sub-page was just opened for, when it was opened from that game's page (null otherwise).</summary>
    private LibraryEntry? OpenedFor(AppPage leaving) => leaving == AppPage.Home ? _shell.HubGame : null;

    /// <summary>V200-13: this window's rows of the page table: the panels each page shows, what it drops when left, what it builds when opened.</summary>
    private IEnumerable<ShellNavigator.Row> PageRows() =>
    [
        new(AppPage.Home, [PlayControls, HomeCardsPanel, HomeShelvesHost, ShelvesPanel], Open: leaving =>
        {
            // V200-4: Play while the library is already showing keeps its cover cards when the games are the same ones (they were
            // built for this page a moment ago); coming from another page builds them fresh.
            Home.BuildShelves(keepCards: leaving == AppPage.Home);
            var libraryY = GameHub._libraryScrollY; // V159-RL: re-showing an open game page must not overwrite where Back returns the library to
            ShowGameDetails(_controller.Selected);
            GameHub._libraryScrollY = libraryY;
            RefreshDexStatus();
        }),
        new(AppPage.Pokemon, [CollectionPanel], () => { CollectionGridHost.Children.Clear(); PokemonArea._collectionGrid = null; }, _ => PokemonArea.OpenCollection()),
        new(AppPage.Settings, [SettingsPanel, SettingsSidebar], Open: _ => SettingsPage.LoadSettingsPage()),
        // V200-14 step 2.3: the Game hub's sub-pages open with the game chosen when its page opened them (OpenedFor).
        new(AppPage.Journal, [JournalPanel], Open: leaving => PokemonArea.BuildJournal(OpenedFor(leaving))),
        new(AppPage.Vault, [VaultPanel], () => { VaultPanel.Children.Clear(); PokemonArea._vaultView = null; }, _ => PokemonArea.OpenVault()),
        new(AppPage.LivingDex, [LivingDexPanel], () => { LivingDexPanel.Children.Clear(); PokemonArea._livingDexView = null; }, _ => PokemonArea.OpenLivingDex()),
        new(AppPage.TrainerCard, [TrainerCardPanel], () => { TrainerCardPanel.Children.Clear(); PokemonArea._trainerCardView = null; }, _ => PokemonArea.OpenTrainerCard()),
        new(AppPage.TeamBuilder, [TeamBuilderPanel], () => { TeamBuilderPanel.Children.Clear(); PokemonArea._teamBuilderView = null; }, _ => PokemonArea.OpenTeamBuilder()),
        new(AppPage.EventGallery, [EventGalleryPanel], () => { EventGalleryPanel.Children.Clear(); PokemonArea._eventGalleryView = null; }, _ => PokemonArea.OpenEventGallery()),
        new(AppPage.Transfer, [TransferPanel], () => { TransferPanel.Children.Clear(); PokemonArea._transferView = null; }, leaving =>
        {
            PokemonArea.OpenTransfer();
            if (OpenedFor(leaving) is { } game)
            {
                PokemonArea._transferView?.PresetGame(game);
            }
        }),
        new(AppPage.Screenshots, [ScreenshotsPanel], () => { ScreenshotsPanel.Children.Clear(); _screenshotsView = null; }, leaving => OpenScreenshots(OpenedFor(leaving))),
        new(AppPage.Year, [YearPanel], () => { YearPanel.Children.Clear(); PokemonArea._yearView = null; }, _ => PokemonArea.OpenYear()),
        new(AppPage.SaveCompare, [SaveComparePanel], () => { SaveComparePanel.Children.Clear(); PokemonArea._saveCompareView = null; }, leaving =>
        {
            PokemonArea.OpenSaveCompare();
            if (OpenedFor(leaving) is { } game)
            {
                PokemonArea._saveCompareView?.PresetGame(game);
            }
        }),
        new(AppPage.ItemFinder, [ItemFinderPanel], () => { ItemFinderPanel.Children.Clear(); PokemonArea._itemFinderView = null; }, _ => PokemonArea.OpenItemFinder()),
        new(AppPage.Breeding, [BreedingPanel], () => { BreedingPanel.Children.Clear(); PokemonArea._breedingView = null; }, _ => PokemonArea.OpenBreeding()),
        new(AppPage.Duplicates, [DuplicatesPanel], () => { DuplicatesPanel.Children.Clear(); PokemonArea._duplicatesView = null; }, _ => PokemonArea.OpenDuplicates()),
        new(AppPage.PokemonCompare, [PokemonComparePanel], () => { PokemonComparePanel.Children.Clear(); PokemonArea._compareView = null; }, _ => PokemonArea.OpenCompare()),
        new(AppPage.BoxTidy, [BoxTidyPanel], () => { BoxTidyPanel.Children.Clear(); PokemonArea._boxTidyView = null; }, _ => PokemonArea.OpenBoxTidy()),
        new(AppPage.Evolve, [EvolvePanel], () => { EvolvePanel.Children.Clear(); PokemonArea._evolveView = null; }, _ => PokemonArea.OpenEvolve()),
        new(AppPage.Friendship, [FriendshipPanel], () => { FriendshipPanel.Children.Clear(); PokemonArea._friendshipView = null; }, _ => PokemonArea.OpenFriendship()),
        new(AppPage.EvPlanner, [EvPlannerPanel], () => { EvPlannerPanel.Children.Clear(); PokemonArea._evPlannerView = null; }, _ => PokemonArea.OpenEvPlanner()),
        new(AppPage.Balls, [BallsPanel], () => { BallsPanel.Children.Clear(); PokemonArea._ballsView = null; }, _ => PokemonArea.OpenBalls()),
        new(AppPage.LinkRoom, [LinkRoomPanel], Open: _ => OpenLinkRoom()),
        new(AppPage.Prints, [PrintsPanel], Open: _ => OpenPrints()),
        new(AppPage.SoulLink, [SoulLinkPanel], Open: leaving =>
        {
            OpenSoulLink();
            if (OpenedFor(leaving) is { } game)
            {
                _soulLinkView?.PresetGame(game);
            }
        }),
        new(AppPage.RunRecipes, [RunRecipesPanel], () => { RunRecipesPanel.Children.Clear(); _runRecipesView = null; }, leaving =>
        {
            OpenRunRecipes();
            if (OpenedFor(leaving) is { } game)
            {
                _runRecipesView?.PresetGame(game);
            }
        }),
        new(AppPage.NuzlockeRun, [NuzlockeRunPanel], () => { NuzlockeRunPanel.Children.Clear(); _nuzlockeRunView = null; }, leaving =>
        {
            if (OpenedFor(leaving) is { } game)
            {
                OpenNuzlockeRun(game);
            }
        }),
        new(AppPage.Tournament, [TournamentPanel], () => { TournamentPanel.Children.Clear(); _tournamentView = null; }, _ => OpenTournament()),
        new(AppPage.LibraryCare, [LibraryCarePanel], () => { LibraryCarePanel.Children.Clear(); _libraryCareView = null; _wholeBackupView = null; }, _ => OpenLibraryCare()),
        new(AppPage.Profiles, [ProfilesPanel], () => { ProfilesPanel.Children.Clear(); _profilesView = null; }, _ => OpenProfiles()),
        new(AppPage.Pokewalker, [PokewalkerPanel], Open: leaving =>
        {
            OpenPokewalker();
            if (OpenedFor(leaving) is { } game)
            {
                _pokewalkerView?.PresetGame(game);
            }
        }),
    ];

    bool ShellNavigator.IHost.CanLeave(AppPage leaving, AppPage page)
    {
        if (_libraryBusy && leaving == AppPage.LibraryCare && page != AppPage.LibraryCare)
        {
            ShowStatus("Your library is being backed up or restored; stay on this page until it finishes.");
            return false;
        }

        // V200-19 I1: other pages (Library care, Profiles, the Vault, the Link Room) write into the library the move is copying.
        if (_stopLibraryMove is not null && leaving == AppPage.Settings && page != AppPage.Settings)
        {
            ShowStatus("The library is moving; stay on this page until it finishes (or press Stop).");
            return false;
        }

        return true;
    }

    void ShellNavigator.IHost.Leaving(AppPage leaving, AppPage page)
    {
        if (leaving != page)
        {
            _pageOffsets[leaving] = PageScroll.Offset.Y; // V159-RL: the page keeps its place for when the player comes back to it
        }
    }

    void ShellNavigator.IHost.Entering(AppPage leaving, AppPage page)
    {
        ShowDexStatus(); // visible on Home only
        if (leaving != page)
        {
            PageFade.Play(PageHost);
            ApplyHeroAccent();
            // V159-4: a new page opens at its top, not where the last page was scrolled. V159-RL: Play (library or open game page) and a
            // hub reached by Back from one of its own pages come back where they were left.
            if (_pageOffsets.TryGetValue(page, out var back) && (page == AppPage.Home || ShellNavigator.HubOf(leaving) == page))
            {
                ScrollPageTo(back);
            }
            else
            {
                ScrollPageToTop();
            }
        }
    }

    void ShellNavigator.IHost.ShowChrome(AppPage leaving, AppPage page, AppPage hub)
    {
        // V115-12b (D-08): the game page is its own view, so the library panels are decided by GameHub.ApplyGameView once the page is built.
        SettingsPage.KeepSettingsSidebarInView();
        PokemonArea.ShowChrome(page);
        RefreshStudioHacks();

        NavPlayButton.IsChecked = hub == AppPage.Home;
        NavCollectionButton.IsChecked = hub == AppPage.Pokemon;
        NavSettingsButton.IsChecked = hub == AppPage.Settings;
        BackBar.IsVisible = hub != page && !PokemonAreaView.IsTab(page); // V200-14 step 2.5: a Pokémon tab is not a sub-page
        // V200-14 step 2.3: a sub-page opened from a game page goes back to that game, and says so.
        BackButton.Content = "Back to " + (hub == AppPage.Home && ShellNavigator.UnderGameHub(page) && _shell.HubGame is { } game ? game.Title : HubName(hub));
        RefreshProfileChip();

        GameDetails.IsVisible = false;
        GameHub.ApplyGameView();
    }

    bool ShellNavigator.IHost.Offered(string featureId) => Offered(featureId);

    /// <summary>V200-13 tests: the page table this window navigates with.</summary>
    internal ShellNavigator Shell => _shell;

    /// <summary>Test-only: go to a hub or page as a click would.</summary>
    internal void GoTo(AppPage page) => Navigate(page);

    // ---- Settings (V200-13 step 1.6: the page is SettingsPageController; these forward to it) ----------------------------------------

    private SettingsPageController? _settingsPage;

    internal SettingsPageController SettingsPage => _settingsPage ??= new SettingsPageController(this);

    internal void OpenSettingsSectionForTest(string id) => SettingsPage.OpenSettingsSectionForTest(id);

    internal double SettingsSidebarShift => SettingsPage.SettingsSidebarShift;

    internal bool SettingRowOffered(string id) => SettingsPage.SettingRowOffered(id);

    internal IReadOnlyDictionary<string, ToggleSwitch> ExtrasSwitches => SettingsPage.ExtrasSwitches;

    internal void SetPkhexPathForTest(string path) => SettingsPage.SetPkhexPathForTest(path);

    internal IReadOnlyList<string> VisibleSettingIds => SettingsPage.VisibleSettingIds;

    internal string BuildDiagnostics() => SettingsPage.BuildDiagnostics();

    internal Task CheckForUpdatesAsync() => SettingsPage.CheckForUpdatesAsync();

    internal ApplyNowResult RestartToUpdate() => SettingsPage.RestartToUpdate();

    private void OnCopyDiagnosticsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => SettingsPage.OnCopyDiagnosticsClick(sender, e);

    private void OnCopyStreamOverlayClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => SettingsPage.OnCopyStreamOverlayClick(sender, e);

    private void OnControllerSetupClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => SettingsPage.OnControllerSetupClick(sender, e);

    private void OnControllerSetupDsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => SettingsPage.OnControllerSetupDsClick(sender, e);

    private void OnCheckUpdatesClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => SettingsPage.OnCheckUpdatesClick(sender, e);

    private void OnRestartUpdateClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => SettingsPage.OnRestartUpdateClick(sender, e);

    private readonly Dictionary<AppPage, double> _pageOffsets = [];

    internal void ScrollPageToTop() => ScrollPageTo(0);

    private void ScrollPageTo(double y) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() => PageScroll.Offset = new Avalonia.Vector(0, y), Avalonia.Threading.DispatcherPriority.Background);

    /// <summary>V200-6: the one-time switch-diet upgrade of this library's prefs, before anything reads them.</summary>
    private void UpgradeSwitchDiet()
    {
        try
        {
            IReadOnlyList<LibraryEntry> entries;
            try
            {
                entries = new LibraryImporter(_libraryRoot).ReadManifest();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or NewerSchemaException or CorruptManifestException)
            {
                // A damaged library.json is the library page's to report and recover; the upgrade just sees no games.
                entries = [];
            }

            var before = Prefs.Store.ReadRaw().SwitchDiet;
            var prefs = Prefs.Apply(s => s.UpgradeSwitchDiet(new PlayerSettingsStore(_libraryRoot), new GameSettingsStore(_libraryRoot), entries, entries.Count == 0 ? VersionForNotes : ""));
            if (before == 0)
            {
                AppDiagnostics.Log.Info($"switch diet: prefs upgraded ({prefs.ExtrasOn.Count} row extras on, style was {prefs.Style?.ToString() ?? "none"})");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error("the switch-diet upgrade could not run", ex);
        }
    }

    /// <summary>Task V125-1: the window ground is Mica only when the player asked, Windows grants it and neither Reduce motion nor high
    /// contrast is on; the page backdrop hides with it so the ground shows. Anything else keeps the solid Tallgrass ground.</summary>
    internal void ApplyBackdrop()
    {
        var prefs = ReadPrefs();
        _wantMica = WindowBackdrop.Wanted(prefs.MicaBackdrop, prefs.ReduceMotion, WindowBackdrop.HighContrastOn());
        if (!_backdropHooked)
        {
            _backdropHooked = true;
            PropertyChanged += (_, e) =>
            {
                if (e.Property == ActualTransparencyLevelProperty)
                {
                    SyncBackdrop();
                }
            };
        }

        WindowBackdrop.SetHint(this, _wantMica);
        SyncBackdrop();
    }

    private bool _wantMica;
    private bool _backdropHooked;

    private void SyncBackdrop()
    {
        var mica = _wantMica && WindowBackdrop.IsMica(this);
        WindowBackdrop.SetGround(this, mica);
        Ambient.UnderMica = mica;
    }

    internal static void ApplyReduceMotion(bool on)
    {
        PageFade.ReduceMotion = on;
        if (Avalonia.Application.Current is { } app)
        {
            Ui.ApplyReduceMotion(app, on);
        }
    }

    internal void ApplyTextSize(TextSizeChoice choice)
    {
        if (Avalonia.Application.Current is { } app)
        {
            Ui.ApplyTextSize(app, this, choice);
        }
    }

    internal void ApplyThemeFromPrefs() => ApplyTheme(ReadPrefs().Theme);

    internal static void ApplyTheme(ThemeChoice choice)
    {
        if (Avalonia.Application.Current is { } app)
        {
            Ui.ApplyTheme(app, choice);
        }
    }

    /// <summary>Test-only: the variant the app asked for (Default = follow Windows).</summary>
    internal static Avalonia.Styling.ThemeVariant? RequestedTheme => Avalonia.Application.Current?.RequestedThemeVariant;

    internal void SaveSetting(Func<AppPrefs> save)
    {
        try
        {
            save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error("settings could not be saved", ex);
            ShowStatus($"Could not save that setting ({ex.Message}). It will go back when you restart; check that the Tallgrass folder is not read-only or full.");
        }
    }

    /// <summary>Task V200-6: whether a catalogue entry is offered now (always on, an Extra that is on, or a merged entry whose target is).</summary>
    internal bool Offered(string featureId) => Extras.IsOn(ReadPrefs(), featureId);

    internal AppPrefs ReadPrefs()
    {
        try
        {
            return _services.Prefs.Current;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error("app-prefs.json could not be read", ex);
            return new AppPrefs();
        }
    }

    // ---- Home cards -----------------------------------------------------------------------------------------------------------------

    internal static string CurrentVersionForNotes() => VelopackUpdateSource.CurrentVersion.Split('-')[0];

    private string _versionOverride = "";

    /// <summary>Test-only: pretends the app runs this version (the real one comes from the assembly).</summary>
    internal void UseVersionForTest(string version) => _versionOverride = version;

    /// <summary>Test-only: the library filter in force (search and chips).</summary>
    internal LibraryFilter LibraryFilterForTest => _filter;

    internal string VersionForNotes => _versionOverride.Length > 0 ? _versionOverride : CurrentVersionForNotes();

    // ---- Home (V200-13 step 1.7: the page is HomeView; these forward to it) -----------------------------------------------------------

    private HomeView? _homeView;

    internal HomeView Home => _homeView ??= new HomeView(this);

    internal void RebuildHomeCardsForTest() => Home.RebuildHomeCardsForTest();

    internal ComboBox? HomeProfilePicker => Home.HomeProfilePicker;

    internal IReadOnlyList<string> HomeCardTexts => Home.HomeCardTexts;

    internal const double WhatsNewStripHeight = HomeView.WhatsNewStripHeight;

    internal static double HomeHeroHeight(double windowHeight) => HomeView.HomeHeroHeight(windowHeight);

    internal void ApplyShelfEdit(OwnShelf? shelf, ShelfEdit? edit) => Home.ApplyShelfEdit(shelf, edit);

    internal MenuItem? BuildShelfMenu(LibraryEntry entry) => Home.BuildShelfMenu(entry);

    internal void ToggleOnShelf(string shelfId, LibraryEntry entry, bool remove) => Home.ToggleOnShelf(shelfId, entry, remove);

    internal static Func<DateTime> TodayNow { get => HomeView.TodayNow; set => HomeView.TodayNow = value; }

    internal Task TodayCardReady => Home.TodayCardReady;

    internal static IEnumerable<Control> TodayRows(IReadOnlyList<TodayItem> items) => HomeView.TodayRows(items);

    private void OnShowTourClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Home.ShowIntro(HomeView.IntroRequest.Tour);

    private void OnShowWhatsNewClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Home.ShowIntro(HomeView.IntroRequest.News);

    // ---- Game page (V200-14 step 2.2: the page is GameHubView; these forward to it) -------------------------------------------------

    private GameHubView? _gameHubView;

    internal GameHubView GameHub => _gameHubView ??= new GameHubView(this);

    internal void ShowGameDetails(LibraryEntry? entry, bool bringIntoView = false) => GameHub.ShowGameDetails(entry, bringIntoView);

    /// <summary>V200-14 step 2.3: opens a tab of the open game page (tests, QA pictures).</summary>
    internal void SelectGameTab(GameTab tab) => GameHub.SelectTab(tab);

    internal static double GameHeroHeight(double windowHeight) => GameHubView.GameHeroHeight(windowHeight);

    internal static bool GameColumnsSplit(double windowWidth, int panels) => GameHubView.GameColumnsSplit(windowWidth, panels);

    internal static Border? BuildGameFacts(HomeHero hero, int saveSlots) => GameHubView.BuildGameFacts(hero, saveSlots);

    internal static Border? BuildJourneyTimeline(HomeHero hero) => GameHubView.BuildJourneyTimeline(hero);

    internal static Border? BuildPartyPanel(IReadOnlyList<PartyMember> party, int selected = 0, SpriteImages? sprites = null) =>
        GameHubView.BuildPartyPanel(party, selected, sprites);

    internal static Border? BuildSavesPanel(IReadOnlyList<GameSlot> slots, GameSlot? auto, Action<int> load, bool timeline = false, Func<int, string?>? badge = null) =>
        GameHubView.BuildSavesPanel(slots, auto, load, timeline, badge);

    internal int GameHeroCapRuns => GameHub.GameHeroCapRuns;

    internal bool PartyDetailInHero => GameHub.PartyDetailInHero;

    internal (int Party, int Saves)? GameColumnsOf => GameHub.GameColumnsOf;

    internal void SaveComfort(string romPath, ComfortSwitches comfort) => GameHub.SaveComfort(romPath, comfort);

    internal void SaveClockOffset(string romPath, int minutes) => GameHub.SaveClockOffset(romPath, minutes);

    internal Task<string> CopyTeamAsync(LibraryEntry entry) => GameHub.CopyTeamAsync(entry);

    internal Task<string> CreateJourneyCardAsync(LibraryEntry entry) => GameHub.CreateJourneyCardAsync(entry);

    internal void ApplyCheatEdit(GameSystem system, string romPath, GameCheat? existing, CheatEdit? edit) => GameHub.SettingsTab.ApplyCheatEdit(system, romPath, existing, edit);

    internal void TurnAllCheatsOff(string romPath) => GameHub.SettingsTab.TurnAllCheatsOff(romPath);

    // ---- Home hero (task V17-4b, board Main) ------------------------------------------------------------------------------------------

    private void FitHomeHero(double windowHeight)
    {
        if (Home._heroHost is not null)
        {
            Home._heroHost.Height = HomeView.HomeHeroHeight(windowHeight);
        }

        if (GameHub._gameHeroHost is not null)
        {
            GameHub._gameHeroHost.Height = GameHeroHeight(windowHeight);
        }
    }

    /// <summary>LF2-5: the game page re-fits its hero height and its 7/5 split when the window is resized.</summary>
    private void FitGamePage(Avalonia.Size size)
    {
        FitHomeHero(size.Height);
        GameHub.FitGameColumns(size.Width);
    }

    /// <summary>V200-13 (look rule 6): one accent, TgAccent, everywhere: Play and every accent control keep the theme's own, never a
    /// per-game colour. LF2-3: the ambient backdrop follows the game (the open game page, else the hero's) on Play and Collection, and
    /// clears everywhere else.</summary>
    internal void ApplyHeroAccent()
    {
        if (Avalonia.Application.Current is { } app)
        {
            Tallgrass.App.Theme.HubLook.ApplyAccent(app, null);
        }

        // V200-14 step 2.5 (look rule 5): every Pokémon-area page keeps the backdrop, of the game it was opened from when there is one.
        // Step 2.7 (known gap): a Game hub sub-page opened from a game (Link Room, Soul Link, Prints, Run recipes, Pokéwalker...) keeps
        // that game's backdrop too.
        var pokemonArea = ShellNavigator.HubOf(_page) == AppPage.Pokemon;
        var fromGame = ShellNavigator.UnderGameHub(_page) ? _shell.HubGame : null;
        ShowAmbient(fromGame ?? (_page is AppPage.Home || pokemonArea ? (GameHub._gameHero ?? Home._heroShown)?.Entry : null),
            neutralWash: ShellNavigator.HubOf(_page) != AppPage.Home);
    }

    /// <summary>LF2-3: a game's picture changed (play ended, a title capture landed): the ambient backdrop rebuilds from the new one.</summary>
    private void RefreshAmbient(LibraryEntry entry)
    {
        if (_ambientWanted is { } wanted && string.Equals(wanted.LibraryFileName, entry.LibraryFileName, StringComparison.OrdinalIgnoreCase))
        {
            Ambient.Invalidate();
            ApplyHeroAccent();
        }
    }

    /// <summary>V115-12a (D-02): a hero always sits on a dark scrim, so its content uses the Dark palette (light text, dark glass) in
    /// Light too; High contrast keeps its own palette.</summary>
    internal static Control InDarkScope(Control content)
    {
        var current = Avalonia.Application.Current?.ActualThemeVariant;
        return current == Tallgrass.App.Theme.TgThemeVariants.HighContrast
            ? content
            : new Avalonia.Controls.ThemeVariantScope { RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark, Child = content };
    }

    /// <summary>Test-only: the game page hero's Continue/Resume button, or null while no game page is open.</summary>
    internal Button? GameContinueButton => GameDetails.IsVisible
        ? GameDetails.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "GameContinueButton")
        : null;

    /// <summary>V149-6: the least gap between the game hero's title column and its title art.</summary>
    internal const double HeroArtGap = 32;

    /// <summary>V200-19 LF4 G2: the share of the Home hero's width its Play row (Play and the save's facts) may use: the bottom scrim's mask
    /// (TgHeroScrimMaskBrush) is full to here and the left scrim (TgHeroScrimLeftBrush) still over 60 % black, so the small dim fact
    /// labels keep 4.5:1 while letting the right-hand sharp art clear 40 % at 1100 wide.</summary>
    internal const double HeroScrimTextShare = 0.48;

    /// <summary>Test-only: every text of the game page's save slot panel (labels and when-lines); empty when none shown.</summary>
    internal IReadOnlyList<string> SavesLines => GameDetails.GetLogicalDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "SavesPanelHost") is { } panel
        ? [.. panel.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")]
        : [];

    /// <summary>Test-only: the named button of the save slot panel (Slot0..Slot9, QuickSave, AutoSave), or null.</summary>
    internal Button? SaveSlotButton(string name) => GameDetails.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Name == name);

    /// <summary>Test-only: every text of the game page's party panel (buttons then the detail panel, also when the detail sits in the
    /// hero); empty when none shown.</summary>
    internal IReadOnlyList<string> PartyLines => GameDetails.GetLogicalDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "PartyPanelHost") is { } panel
        ? [.. panel.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? ""),
           .. PartyDetailInHero ? GameHub._partyDetail!.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "") : []]
        : [];

    /// <summary>Test-only: the badge names of the game page's journey strip, in order, "·next" marking the next one; empty when none shown.</summary>
    internal IReadOnlyList<string> JourneyTimelineLines => GameDetails.Children.OfType<Border>().FirstOrDefault(b => b.Name == "JourneyTimeline") is { } strip
        ? [.. strip.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")]
        : [];

    /// <summary>The hero's art layers under the scrims; the Home hero and the Game page hero (task V17-4c1) both start from it. V200-11:
    /// the picture (hero art, cover or capture, never the DS/3DS banner icon stretched) is found and decoded off the UI thread by
    /// <see cref="HeroArtView"/>, on a blurred copy of itself; the scrims run 0 % to 85 % black over the lower half, plus a left layer
    /// under the title column.</summary>
    internal Grid BuildHeroBackdrop(HomeHero hero, bool bleed = false) => BuildHeroBackdrop(hero, out _, bleed);

    internal Grid BuildHeroBackdrop(HomeHero hero, out HeroArtView art, bool bleed = false)
    {
        var grid = new Grid();
        art = new HeroArtView(_libraryRoot, hero.Entry, hero.Accent, bleed);
        grid.Children.Add(art);
        var scrim = new Border { IsHitTestVisible = false };
        scrim.Classes.Add("scrim");
        grid.Children.Add(scrim);
        var scrimLeft = new Border { IsHitTestVisible = false };
        scrimLeft.Classes.Add("scrimleft");
        grid.Children.Add(scrimLeft);
        return grid;
    }

    /// <summary>LF2-3, V200-11: puts a game's blurred art on the window's page background (Dark only; Light and High contrast keep a
    /// plain ground); null clears it. The blur comes from <see cref="HeroArt"/>, off the UI thread; a game seen before shows at once.</summary>
    private void ShowAmbient(LibraryEntry? entry, bool neutralWash = false)
    {
        _ = neutralWash; // V200-11: the neutral (green or grey) wash is gone; a page with no game shows the plain ground
        _ambientWanted = entry;
        if (entry is null)
        {
            Ambient.Clear();
            return;
        }

        if (HeroArt.Last(_libraryRoot, entry) is { } seen)
        {
            Ambient.Show(seen.Key, seen.Ground, tint: true);
        }

        _ = ShowAmbientAsync(entry);
    }

    private LibraryEntry? _ambientWanted;

    private async Task ShowAmbientAsync(LibraryEntry entry)
    {
        var art = await HeroArt.LoadAsync(_libraryRoot, entry);
        if (ReferenceEquals(_ambientWanted, entry))
        {
            Ambient.Show(art.Key, art.Ground, tint: true);
        }
    }

    /// <summary>V200-19 LF A2: the party chip's sprite, at most this many epx, rounded down to a whole number of device pixels per game
    /// pixel (never under 1x).</summary>
    internal const double PartyChipSprite = 64;

    /// <summary>The one glass strip: party, badges, Pokedex count, trainer and the Continue button. Only facts the save really has.</summary>
    internal Border BuildHeroStrip(HomeHero hero, SpriteImages? sprites = null)
    {
        // V200-13: the facts step aside one by one (last first) when the text column, held clear of the capture, has no room for them.
        var facts = new FitRowPanel { Spacing = 28, TightSpacing = 8, VerticalAlignment = VerticalAlignment.Center, Name = "HeroFacts" };
        // V200-19 LF A2 (look rule 11): one chip per party Pokémon with its own sprite (whole-number scale) and level; a Pokémon with no
        // sprite in this library gets no chip (never a letter or level-only disc).
        foreach (var mon in hero.Party.Where(m => m.Species > 0))
        {
            var chip = new Border { Name = "HeroPartyChip" };
            chip.Classes.Add("partychip");
            chip.Classes.Add("tight");
            var noSprite = new Control();
            var sprite = SpriteImages.FrontOr(sprites, mon.Species, mon.Shiny, PartyChipSprite, noSprite, min: 0);
            if (ReferenceEquals(sprite, noSprite))
            {
                continue;
            }

            noSprite.AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => facts.Children.Remove(chip));
            sprite.VerticalAlignment = VerticalAlignment.Center;
            var level = Ui.Text("Lv " + mon.Level, "tiny", "num");
            level.VerticalAlignment = VerticalAlignment.Center;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            row.Children.Add(sprite);
            row.Children.Add(level);
            chip.Child = row;
            var name = mon.Name + " Lv " + mon.Level + (mon.Shiny ? " (shiny)" : "");
            ToolTip.SetTip(chip, name);
            Avalonia.Automation.AutomationProperties.SetName(chip, name);
            facts.Children.Add(chip);
        }

        if (hero.Badges is { } badges)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            for (var i = 0; i < HomeHero.BadgeSlots; i++)
            {
                var diamond = new Border();
                diamond.Classes.Add("badge");
                if (i < badges)
                {
                    diamond.Classes.Add("earned");
                }

                row.Children.Add(diamond);
            }

            var badgeBlock = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            badgeBlock.Children.Add(Ui.Text(badges + " of " + HomeHero.BadgeSlots + " badges", "tiny", "dimmer", "num"));
            badgeBlock.Children.Add(row);
            facts.Children.Add(badgeBlock);
        }

        if (hero.DexCaught is { } caught)
        {
            facts.Children.Add(StatBlock(caught.ToString(System.Globalization.CultureInfo.CurrentCulture), "caught"));
        }

        if (hero.Trainer is { } trainer)
        {
            facts.Children.Add(StatBlock(trainer, "trainer"));
        }

        if (hero.Played > TimeSpan.Zero)
        {
            facts.Children.Add(StatBlock(JournalPage.Duration(hero.Played), "played"));
        }

        var play =new Button { Content = hero.PlayLabel, Name = "ContinueButton", VerticalAlignment = VerticalAlignment.Center };
        MakeHeroPlay(play);
        play.Click += (_, _) => LaunchGame(hero.Entry);

        // V115-12a (D-01): a game with no facts yet (never played) gets just the button.
        // V200-13 (look rules 7 and 8): Play sits bottom-left, the facts beside it straight on the scrim: no bordered box in the hero.
        // A grid, not a row of fixed widths: the facts get only the room left beside Play inside the capped text column.
        var playRow = new Grid { ColumnDefinitions = new ColumnDefinitions(facts.Children.Count > 0 ? "Auto,*" : "Auto"), ColumnSpacing = 32, Name = "HeroPlayRow" };
        playRow.Children.Add(play);
        if (facts.Children.Count > 0)
        {
            Grid.SetColumn(facts, 1);
            playRow.Children.Add(facts);
        }

        return new Border { Child = playRow, HorizontalAlignment = HorizontalAlignment.Left };
    }

    /// <summary>V115-G3/G6: the big Play button of the home hero and the game page: cta + hero look, icon and label.
    /// Content stays the label string (tests and the screen reader read it). LF2-5: the game page's button is the plain cta (56 tall,
    /// radius 12, board HubGame) with the last-played line under its label.</summary>
    internal static void MakeHeroPlay(Button play, string? subtitle = null)
    {
        play.Classes.Add("cta");
        if (subtitle is null)
        {
            play.Classes.Add("hero");
        }
        else
        {
            // Two lines of text would make it 58 tall; the board's button is 56 (4-px grid), content centred.
            play.Height = 56;
            play.Padding = new Avalonia.Thickness(24, 0, 32, 0);
            play.VerticalContentAlignment = VerticalAlignment.Center;
        }

        play.ContentTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<object>((label, _) =>
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center };
            var icon = Ui.Icon("Play", subtitle is null ? 24 : 20, fill: true);
            icon.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(icon);
            var text = new TextBlock { Text = label?.ToString(), VerticalAlignment = VerticalAlignment.Center };
            if (subtitle is null)
            {
                row.Children.Add(text);
                return row;
            }

            text.Classes.Add("h3");
            var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            lines.Children.Add(text);
            lines.Children.Add(Ui.Text(subtitle, "tiny"));
            row.Children.Add(lines);
            return row;
        });
    }

    private static StackPanel StatBlock(string value, string label)
    {
        var block = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        block.Children.Add(Ui.Text(value, "h3", "num"));
        block.Children.Add(Ui.Text(label, "tiny", "dimmer"));
        return block;
    }

    /// <summary>Test-only: the text lines of the home cards, top to bottom (the tour or the news strip, the Continue card).</summary>
    internal IReadOnlyList<string> HomeCardLines => HomeCardsPanel.IsVisible
        ? [.. HomeCardsPanel.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")]
        : [];

    /// <summary>Test-only: press the home-card button with this name (TourSkipButton, WhatsNewDismissButton, ContinueButton).</summary>
    internal bool PressHomeCardButton(string name)
    {
        var button = HomeCardsPanel.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Name == name);
        button?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        return button is not null;
    }
}
