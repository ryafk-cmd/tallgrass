using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>V200-14 step 2.3: the Game hub's tabs (plans/V200-12.md section 1).</summary>
internal enum GameTab
{
    Overview,
    Saves,
    Pokemon,
    Connect,
    Settings,
}

/// <summary>V200-14 step 2.2: the Game page (moved out of MainWindow unchanged): the hero, the facts, the party and save panels, the
/// journey strip, the lower sections and the game's own rows (cover, clock, comfort). The XAML stays in MainWindow.axaml, so the view
/// reads the window's named controls; the window keeps one-line forwarders for its tests and the other pages.</summary>
internal sealed class GameHubView
{
    private readonly MainWindow _w;

    internal GameHubView(MainWindow window) => _w = window;

    private GameSettingsTabView? _settingsTab;

    /// <summary>V200-14 step 2.8: the Game settings tab's cards (this game's controls and screen, game performance).</summary>
    internal GameSettingsTabView SettingsTab => _settingsTab ??= new GameSettingsTabView(_w);

    /// <summary>Task V14-5: the game's milestones, re-evaluated from its save when the save changed since the last look.</summary>
    private MilestoneState MilestonesOf(LibraryEntry entry)
    {
        try
        {
            return MilestoneService.Refresh(_w._libraryRoot, entry.System, Path.Combine(_w._libraryRoot, entry.LibraryFileName),
                log: AppDiagnostics.Log.Info);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException)
        {
            AppDiagnostics.Log.Error($"milestones for {entry.Title} could not be read", ex);
            return new MilestoneState();
        }
    }

    /// <summary>Task V14-5: the game page under the shelves: the selected game's milestones with their unlock dates (locked ones say so).</summary>
    internal void ShowGameDetails(LibraryEntry? entry, bool bringIntoView = false)
    {
        _w.GameDetails.Children.Clear();
        // V115-12b (D-08): remember where the library was scrolled, so Back puts the player where they left it.
        if (entry is not null && !_w.GameDetails.IsVisible)
        {
            _libraryScrollY = _w.PageScroll.Offset.Y;
        }

        _w.GameDetails.IsVisible = entry is not null;
        _gameHero = null;
        _gameArt = null;
        _gameColumns = null;
        _gameLower = null;
        _partyDetail = null;
        _partyLayout = null;
        _gameHeroSide = null;
        _gameHeroColumn = null;
        ApplyGameView();
        if (entry is null)
        {
            _w.ApplyHeroAccent();
            return;
        }

        // Task V17-4c1: the game page opens with the Hub hero (art, title, one Continue, an Options menu); the rest follows below.
        _gameHero = HomeHero.For(_w._libraryRoot, entry, DateTimeOffset.Now, AppDiagnostics.Log.Info);
        _w.ApplyHeroAccent();
        // LF2-5: the facts (play time, Pokedex, last save, sessions, saved states) sit in the hero's glass strip, not a card under it.
        var stateFolder = LibrarySavePaths.StatesFolderFor(
            Path.Combine(_w._libraryRoot, entry.LibraryFileName), entry.System, ContinueCard.PrinterOn(_w._libraryRoot));
        var slotNow = DateTimeOffset.Now;
        var numbered = GameSlots.Numbered(stateFolder, slotNow);
        var auto = GameSlots.Auto(stateFolder, slotNow);
        _w.GameDetails.Children.Add(BuildGameHero(_gameHero));
        // V200-19 LF D3 (look rule 7): the facts (play time, Pokedex, last save, sessions) sit on the ground just under the hero, as
        // Steam's play bar, so the hero's lower left holds only the title and Play.
        if (BuildGameFacts(_gameHero, numbered.Count + (auto is null ? 0 : 1)) is { } facts)
        {
            facts.Margin = new Avalonia.Thickness(32, 0, 0, 16);
            _w.GameDetails.Children.Add(facts);
        }

        // V200-36: a tracked game in another language says so before any run starts; it never blocks Play.
        if (LiveMap.LanguageNotice(entry.GameCode) is { } languageNotice)
        {
            var notice = Ui.Hint(languageNotice);
            notice.Name = "LanguageNotice";
            notice.Margin = new Avalonia.Thickness(32, 0, 32, 16);
            _w.GameDetails.Children.Add(notice);
        }
        // V200-14 step 2.3: the hub's tabs sit under the hero; each block below belongs to one tab. The same game keeps its tab when the
        // page is shown again (Back from a sub-page, a refresh after play); another game opens on Overview.
        _tabOf.Clear();
        if (_tabGame != entry.LibraryFileName)
        {
            _tab = GameTab.Overview;
            _tabGame = entry.LibraryFileName;
        }

        var tabStrip = new StackPanel { Name = "GameTabs", Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Avalonia.Thickness(0, 0, 0, 12) };
        _w.GameDetails.Children.Add(tabStrip);
        if (BuildNuzlockeStrip(entry) is { } nuzlockeStrip)
        {
            _w.GameDetails.Children.Add(InTab(nuzlockeStrip, GameTab.Overview));
        }

        if (BuildJourneyTimeline(_gameHero) is { } timeline)
        {
            _w.GameDetails.Children.Add(InTab(timeline, GameTab.Overview));
        }

        // LF2-5 step b: party and save states share one grid that FitGameColumns splits 7/5 on a wide window.
        var columns = new Grid { Name = "GameColumns", ColumnSpacing = 24 };
        if (entry.System is not GameSystem.Nintendo3DS
            && BuildPartyPanel(GameParty.FromGame(entry.System, Path.Combine(_w._libraryRoot, entry.LibraryFileName)), sprites:
                _w.BreedingSprites ?? new SpriteImages(SpriteLibrary.ForLibrary(_w._libraryRoot, _w.AllEntries(), SpriteLibrary.DefaultCacheRoot))) is { } party)
        {
            columns.Children.Add(InTab(party, GameTab.Pokemon));
            _partyDetail = party.GetLogicalDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "PartyDetail");
            _partyLayout = _partyDetail?.Parent as StackPanel;
        }

        // Task V17-4c4: the save slots (thumbnails; pressing one starts the game from that state, the auto-save is the normal resume).
        // V200-24 (24b): a state with no stamp, or another core's, carries an "Older version" / "Different version" badge.
        var stampNow = StateStamp.ForSystem(AppContext.BaseDirectory, entry.System, VelopackUpdateSource.CurrentVersion);
        if (BuildSavesPanel(numbered, auto,
                slot => _w.LaunchGame(entry, slot == SaveStateManager.AutoSlot ? null : slot),
                FeatureCatalogue.GamePageHas("state-timeline", entry) && _w.Offered("state-timeline"),
                slot => StateStamp.BadgeFor(StateStamp.Read(stateFolder, slot), stampNow)) is { } saves)
        {
            columns.Children.Add(InTab(saves, GameTab.Saves));
        }

        if (columns.Children.Count > 0)
        {
            _w.GameDetails.Children.Add(columns);
            _gameColumns = columns;
        }
        else if (BuildGameFacts(_gameHero, numbered.Count + (auto is null ? 0 : 1)) is null)
        {
            // LF2-5 step c: nothing saved yet, so the page says what will show here instead of ending under the hero.
            _w.GameDetails.Children.Add(InTab(Ui.StartPanel(), GameTab.Overview));
        }

        // The cover cards carry no hack facts, so the page says them (they sat on the old shelf tile until V17-6c3b).
        foreach (var line in HackTileInfo.For(entry, _w._tileManifest, _w._tileCatalogue)?.Lines ?? [])
        {
            _w.GameDetails.Children.Add(InTab(Ui.Text(line, "tiny", "muted"), GameTab.Overview));
        }

        // V17-8b N2: the milestones sit in a card like the journey and party panels, not as plain small text.
        // V115-G3: one section kit with the cover, clock and comfort cards (h3 heading, one spacing, a real star glyph).
        // LF2-5 step c: the sections sit in one glass zone with the game's accent wash. Step d1: they are groups, not cards, 24 apart,
        // and the panel's own TwoColumnWidth picks one or two columns (a 1200-window gate never split at Ryan's 125% scale).
        _gameLower = new FlowColumnsPanel { Name = "GameLower", Spacing = 24, MaxColumns = 2 };
        _gameLower.Children.Add(Ui.Section("Milestones", "MilestonesPanel",
            [.. MilestoneView.Rows(MilestonesOf(entry)).Select(row => Ui.MilestoneLine(row.Line, row.Unlocked))]));
        _w.GameDetails.Children.Add(InTab(Ui.Zone("GameLowerZone", _gameLower), GameTab.Overview));

        AddTeamAndClockRows(entry);
        AddActions(entry);
        // V200-14 step 2.3: the sections are built in one list (the cards' own code adds to it), then the Pokémon and settings ones move
        // to their tab's zone in the same order.
        MoveSections(GameTab.Pokemon, "GamePokemonZone", "GamePokemonLower", PokemonSections);
        MoveSections(GameTab.Settings, "GameSettingsZone", "GameSettingsLower", SettingsSections);
        BuildTabStrip(tabStrip);
        ApplyTab();
        if (bringIntoView)
        {
            // V115-12b (D-08): a pick from the grid opens the page at its top; refreshes of an open page leave the scroll alone.
            Avalonia.Threading.Dispatcher.UIThread.Post(() => _w.PageScroll.Offset = default, Avalonia.Threading.DispatcherPriority.Background);
        }
    }

    internal double _libraryScrollY;

    /// <summary>V200-14 step 2.3: the tab labels in order (plans/V200-12.md section 1, "Game hub").</summary>
    internal static readonly (GameTab Tab, string Label)[] GameTabs =
        [(GameTab.Overview, "Overview"), (GameTab.Saves, "Saves"), (GameTab.Pokemon, "Pokémon"), (GameTab.Connect, "Connect"), (GameTab.Settings, "Game settings")];

    /// <summary>The sections the Pokémon tab and the Game settings tab take from the built list (the rest stay on Overview).</summary>
    private static readonly string[] PokemonSections = ["ReferencePanel"];

    private static readonly string[] SettingsSections =
        ["CoverPanel", "StoragePanel", "ClockPanel", "ComfortPanel", "OverridesPanel", "PerformancePanel", "MemoryWatchPanel", "CheatsPanel", "HackHealthPanel"];

    private GameTab _tab;
    private string? _tabGame;
    private readonly Dictionary<Control, GameTab> _tabOf = [];
    private readonly Dictionary<GameTab, ToggleButton> _tabButtons = [];

    /// <summary>The open tab of the game page.</summary>
    internal GameTab CurrentTab => _tab;

    /// <summary>The tabs this game's page shows (a tab with nothing in it is left out; Overview always shows).</summary>
    internal IReadOnlyList<GameTab> ShownTabs => [.. GameTabs.Select(t => t.Tab).Where(_tabButtons.ContainsKey)];

    private T InTab<T>(T control, GameTab tab) where T : Control
    {
        _tabOf[control] = tab;
        return control;
    }

    /// <summary>Moves the named sections out of the Overview list into their own tab's zone, keeping their order.</summary>
    private void MoveSections(GameTab tab, string zoneName, string panelName, string[] names)
    {
        var moving = _gameLower!.Children.Where(c => c is Border { Child: StackPanel { Name: { } n } } && names.Contains(n)).ToList();
        if (moving.Count == 0)
        {
            return;
        }

        var panel = new FlowColumnsPanel { Name = panelName, Spacing = 24, MaxColumns = 2 };
        foreach (var section in moving)
        {
            _gameLower.Children.Remove(section);
            panel.Children.Add(section);
        }

        _w.GameDetails.Children.Add(InTab(Ui.Zone(zoneName, panel), tab));
    }

    private readonly List<string> _actionIds = [];

    /// <summary>The contextual actions this game's page shows, by feature id, in page order (tests).</summary>
    internal IReadOnlyList<string> ActionIds => _actionIds;

    /// <summary>V200-14 step 2.3: the contextual actions (plans/V200-12.md section 1, rows 5, 11, 12, 14, 24-27, 31 and Randomize). Each
    /// opens its sub-page with this game chosen, and Back returns here; an Extra that is off, or a feature that does not work for this
    /// game, leaves its row out.</summary>
    private void AddActions(LibraryEntry entry)
    {
        _actionIds.Clear();
        bool On(string id) => _w.Offered(id) && (FeatureCatalogue.Find(id)?.WorksFor(entry) ?? true);
        var ds3 = entry.System is GameSystem.Nintendo3DS;

        var overview = new List<Control>();
        if (On("journal"))
        {
            overview.Add(ActionRow("journal", "Journal", "Your sessions and hours, with this game first.", () => _w.OpenFromGame(entry, AppPage.Journal)));
        }

        overview.Add(ActionRow("screenshots", "Pictures", "The screenshots you took of this game.", () => _w.OpenFromGame(entry, AppPage.Screenshots)));
        if (On("prints") && FeatureCatalogue.Find("game-boy-printer")?.WorksFor(entry) == true)
        {
            overview.Add(ActionRow("prints", "Printed pictures", "What your Game Boy games printed on the Game Boy Printer.", () => _w.OpenFromGame(entry, AppPage.Prints)));
        }

        _gameLower!.Children.Insert(Math.Min(1, _gameLower.Children.Count), Ui.Section("Journal and pictures", "GameOverviewActions", [.. overview]));

        if (On("save-compare") && !ds3)
        {
            AddActionZone(GameTab.Saves, "GameSavesZone", Ui.Section("Compare saves", "GameSavesActions",
                ActionRow("save-compare", "Compare two saves", "See what changed between two copies of this game's save.", () => _w.OpenFromGame(entry, AppPage.SaveCompare))));
        }

        var connect = new List<Control>();
        if (FeatureCatalogue.GamePageHas("link-with-another", entry))
        {
            connect.Add(ActionRow("link-room", "Link with another game", "Trade or battle with another game in your library, this one on the left.", () => _w.OpenLinkRoomWith(entry)));
        }

        if (On("transfer") && TransferView.Handles(entry))
        {
            connect.Add(ActionRow("transfer", "Move Pokémon to another game", "Pal Park or Poke Transfer, starting from this game.", () => _w.OpenFromGame(entry, AppPage.Transfer)));
        }

        if (new ShelfStore(_w._libraryRoot).HasNuzlockeRun(entry))
        {
            connect.Add(ActionRow("nuzlocke-run", "Nuzlocke run", "Fix a catch, death or route that live tracking missed.", () => _w.OpenFromGame(entry, AppPage.NuzlockeRun)));
        }

        if (On("soul-link"))
        {
            connect.Add(ActionRow("soul-link", "Soul Link", "Pair this game's Nuzlocke run with a run in another game.", () => _w.OpenFromGame(entry, AppPage.SoulLink)));
        }

        if (On("run-recipes") && !ds3)
        {
            connect.Add(ActionRow("run-recipes", "Run recipes", "Choose the rules for this game's next challenge run.", () => _w.OpenFromGame(entry, AppPage.RunRecipes)));
        }

        if (On("pokewalker"))
        {
            connect.Add(ActionRow("pokewalker", "Pokéwalker", "Send a Pokémon from this game for a walk and bring it back.", () => _w.OpenFromGame(entry, AppPage.Pokewalker)));
        }

        if (On("randomize") && RandomizerLauncher.CanRandomize(entry))
        {
            connect.Add(ActionRow("randomize", "Randomized copy", "Make a randomized copy of this game; it joins your library beside it.", () => CrashNet.SafeAsync(() => _w.RandomizeAsync(entry))));
        }

        if (connect.Count > 0)
        {
            AddActionZone(GameTab.Connect, "GameConnectZone", Ui.Section("Connect", "GameConnectActions", [.. connect]));
        }
    }

    /// <summary>Souldew B12: 1-click Nuzlocke and Soul Link inline status/action strip on Game Hub Overview. Strictly gated on the
    /// Nuzlocke or Soul Link Extra being on (never shown in Classic or default installs), and rendered directly on the ground (no card-in-card).</summary>
    private WrapPanel? BuildNuzlockeStrip(LibraryEntry entry)
    {
        var nuzlockeOn = _w.Offered("nuzlocke") && (FeatureCatalogue.Find("nuzlocke")?.WorksFor(entry) ?? false);
        var soulLinkOn = _w.Offered("soul-link");
        if (!nuzlockeOn && !soulLinkOn)
        {
            return null;
        }

        var store = new NuzlockeStore(_w._libraryRoot);
        var runId = NuzlockeRunView.RunIdFor(store, entry);
        NuzlockeState? run = null;
        if (runId is not null)
        {
            try
            {
                run = store.Read(runId);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException)
            {
                AppDiagnostics.Log.Error($"nuzlocke strip read for {entry.Title}", ex);
            }
        }

        var soulLink = soulLinkOn && runId is not null ? SoulLinkPanelModel.Find(_w._libraryRoot, runId) : null;
        if (!nuzlockeOn && soulLink is null)
        {
            return null;
        }

        var strip = new WrapPanel
        {
            Name = "GameNuzlockeStrip",
            Orientation = Orientation.Horizontal,
            ItemSpacing = 8,
            LineSpacing = 8,
            Margin = new Avalonia.Thickness(0, 0, 0, 12),
        };

        if (nuzlockeOn)
        {
            if (run is not null)
            {
                var alive = run.Mons.Count(m => m.Alive);
                var fainted = run.Mons.Count(m => !m.Alive);
                var summaryText = run.Failed
                    ? $"Nuzlocke (failed): {alive} alive · {fainted} fainted"
                    : $"Nuzlocke: {alive} alive · {fainted} fainted";
                var summary = Ui.Strong(summaryText);
                summary.Name = "GameNuzlockeSummary";
                summary.VerticalAlignment = VerticalAlignment.Center;
                strip.Children.Add(summary);

                var open = new Button { Content = "Open run", Name = "GameNuzlockeOpenButton", VerticalAlignment = VerticalAlignment.Center };
                open.Classes.Add("onzone");
                Avalonia.Automation.AutomationProperties.SetName(open, "Open Nuzlocke run");
                open.Click += (_, _) => _w.OpenFromGame(entry, AppPage.NuzlockeRun);
                strip.Children.Add(open);
            }
            else
            {
                var start = new Button { Content = "Start Nuzlocke", Name = "GameNuzlockeStartButton", VerticalAlignment = VerticalAlignment.Center };
                start.Classes.Add("onzone");
                Avalonia.Automation.AutomationProperties.SetName(start, "Start Nuzlocke run");
                start.Click += (_, _) => StartNuzlockeRun(entry);
                strip.Children.Add(start);
            }
        }

        if (soulLink is not null)
        {
            var pairs = soulLink.Link.Pairs.Count;
            var linkButton = new Button
            {
                Content = pairs > 0 ? $"Soul Link · {pairs} paired" : "Soul Link",
                Name = "GameSoulLinkButton",
                VerticalAlignment = VerticalAlignment.Center,
            };
            linkButton.Classes.Add("onzone");
            Avalonia.Automation.AutomationProperties.SetName(linkButton, "Open Soul Link");
            linkButton.Click += (_, _) => _w.OpenFromGame(entry, AppPage.SoulLink);
            strip.Children.Add(linkButton);
        }

        return strip;
    }

    private void StartNuzlockeRun(LibraryEntry entry)
    {
        try
        {
            var romPath = Path.Combine(_w._libraryRoot, entry.LibraryFileName);
            var map = ResolveLiveMap(entry, romPath);
            var gameId = $"{map?.Id ?? "nuzlocke"}-{Path.GetFileNameWithoutExtension(entry.LibraryFileName)}";
            var rules = NuzlockeRules.FromPreset("Classic");
            try
            {
                var recipe = new GameSettingsStore(_w._libraryRoot).Read(romPath).NextRunRecipe;
                if (!string.IsNullOrWhiteSpace(recipe))
                {
                    rules = new RunRecipeStore(_w._libraryRoot).CustomRules(recipe);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
            {
                AppDiagnostics.Log.Error($"nuzlocke recipe lookup for {entry.Title}", ex);
            }

            var state = new NuzlockeState
            {
                GameId = gameId,
                Active = true,
                Hack = entry.IsHack,
                Rules = rules,
            };
            new NuzlockeStore(_w._libraryRoot).Save(state);
            _w.OpenFromGame(entry, AppPage.NuzlockeRun);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error($"start nuzlocke run for {entry.Title}", ex);
        }
    }

    private static LiveMap? ResolveLiveMap(LibraryEntry entry, string romPath)
    {
        if (entry.GameCode.Length > 0 && LiveMap.All.FirstOrDefault(m => m.GameCodes.Contains(entry.GameCode, StringComparer.OrdinalIgnoreCase)) is { } byCode)
        {
            return byCode;
        }

        if (File.Exists(romPath))
        {
            try
            {
                return LiveMap.For(RomInfo.Identify(romPath));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        return null;
    }

    private void AddActionZone(GameTab tab, string zoneName, Control section)
    {
        var panel = new FlowColumnsPanel { Name = zoneName.Replace("Zone", "Lower", StringComparison.Ordinal), Spacing = 24, MaxColumns = 2 };
        panel.Children.Add(section);
        _w.GameDetails.Children.Add(InTab(Ui.Zone(zoneName, panel), tab));
    }

    /// <summary>One contextual action: its name and one line on the left, an Open button on the right (the Settings row pattern).</summary>
    private Grid ActionRow(string id, string title, string line, Action open)
    {
        _actionIds.Add(id);
        var words = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Ui.Strong(title));
        var hint = Ui.Hint(line);
        hint.TextWrapping = TextWrapping.Wrap;
        words.Children.Add(hint);
        var button = new Button { Content = "Open", Name = "GameAction" + id, VerticalAlignment = VerticalAlignment.Center };
        Avalonia.Automation.AutomationProperties.SetName(button, title);
        button.Click += (_, _) => open();
        Grid.SetColumn(button, 1);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
        row.Children.Add(words);
        row.Children.Add(button);
        return row;
    }

    private void BuildTabStrip(StackPanel strip)
    {
        _tabButtons.Clear();
        foreach (var (tab, label) in GameTabs)
        {
            if (tab != GameTab.Overview && !_tabOf.ContainsValue(tab))
            {
                continue;
            }

            var button = new ToggleButton { Content = label, Name = "GameTab" + tab };
            button.Classes.Add("nav");
            Avalonia.Automation.AutomationProperties.SetName(button, label + " tab");
            button.Click += (_, _) => SelectTab(tab);
            strip.Children.Add(button);
            _tabButtons[tab] = button;
        }

        if (!_tabButtons.ContainsKey(_tab))
        {
            _tab = GameTab.Overview;
        }
    }

    /// <summary>Opens one tab of the game page: its blocks show, the others hide, and its button is the lit one.</summary>
    internal void SelectTab(GameTab tab)
    {
        _tab = _tabButtons.ContainsKey(tab) ? tab : GameTab.Overview;
        ApplyTab();
    }

    private void ApplyTab()
    {
        foreach (var (control, tab) in _tabOf)
        {
            control.IsVisible = tab == _tab;
        }

        foreach (var (tab, button) in _tabButtons)
        {
            button.IsChecked = tab == _tab;
        }

        if (_gameColumns is { } columns)
        {
            columns.IsVisible = columns.Children.Any(c => c.IsVisible);
            FitGameColumns(_w.Bounds.Width);
        }
    }

    /// <summary>V115-12b (D-08): the game page is its own view. While one is open on the Play page the library (home cards, filters,
    /// cover grid) is hidden and the back bar reads "Back to Play"; with none open the library shows as before.</summary>
    internal void ApplyGameView()
    {
        var play = _w._page == AppPage.Home;
        var open = play && _w.GameDetails.IsVisible;
        _w.PlayControls.IsVisible = play && !open;
        _w.HomeCardsPanel.IsVisible = play && !open;
        _w.ShelvesPanel.IsVisible = play && !open;
        _w.HomeShelvesHost.IsVisible = play && !open;
        _w.BackBar.IsVisible = (ShellNavigator.HubOf(_w._page) != _w._page && !PokemonAreaView.IsTab(_w._page)) || open;
        if (open)
        {
            _w.BackButton.Content = "Back to " + MainWindow.HubName(AppPage.Home);
        }
    }

    /// <summary>Back from an open game page to the library (Esc, B, the back bar, the Play tab). False when none is open.</summary>
    internal bool CloseGamePage()
    {
        if (_w._page != AppPage.Home || !_w.GameDetails.IsVisible)
        {
            return false;
        }

        _w._controller.Select(null);
        ShowGameDetails(null);
        _w.NavPlayButton.IsChecked = true;
        var y = _libraryScrollY;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _w.PageScroll.Offset = new Avalonia.Vector(0, y), Avalonia.Threading.DispatcherPriority.Background);
        return true;
    }

    private DispatcherTimer? _playingWatch;

    /// <summary>V115-12b (D-40): after a start, check every 2 s whether the game still runs; when it closes, the open page refreshes (the
    /// facts, the Resume point and the Play button are new) and the watch stops.</summary>
    internal void WatchPlaying(LibraryEntry entry)
    {
        _playingWatch?.Stop();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => CrashNet.Safe(() =>
        {
            if (_w._launcher.IsRunning(entry))
            {
                return;
            }

            timer.Stop();
            if (_gameHero?.Entry.LibraryFileName == entry.LibraryFileName && _w._page == AppPage.Home && _w.GameDetails.IsVisible)
            {
                ShowGameDetails(entry);
            }
            else if (_w._page == AppPage.Home && !_w.GameDetails.IsVisible)
            {
                _w.Home.BuildHomeCards();
            }
        });
        _playingWatch = timer;
        timer.Start();
    }

    /// <summary>Task V14-6: the game page's "Copy team" button (Pokemon Showdown text of the newest save's party) and the game clock
    /// offset row. Only Game Boy Color games with a clock chip (Gold, Silver, Crystal and hacks on them) can shift it; the GBA and DS
    /// cores read the PC clock themselves, which the page says plainly.</summary>
    private void AddTeamAndClockRows(LibraryEntry entry)
    {
        var romPath = Path.Combine(_w._libraryRoot, entry.LibraryFileName);
        // Task V17-1b: the page offers only what works for this game (FeatureCatalogue): no "Copy team" for a 3DS game, no clock row
        // for a game without a shiftable clock.
        if (FeatureCatalogue.GamePageHas("change-cover", entry))
        {
            AddCoverRow(entry);
        }

        AddStorageRow(entry);
        if (FeatureCatalogue.GamePageHas("game-clock", entry))
        {
            AddClockOffsetRow(entry, romPath);
        }

        // V138-4: the Welcome-back recap, a Comfort card behind the Settings > Play switch; it hides itself when the game was played lately or nothing is known.
        if (FeatureCatalogue.GamePageHas("welcome-back", entry) && _w.ReadPrefs() is { WelcomeBackOn: true } welcomePrefs)
        {
            _w.AddWelcomeBackCard(entry, welcomePrefs.WelcomeBackDays);
        }

        // V139-2: the Weekday events card, a Comfort card behind the Settings > Play switch; it hides itself for a hack or a game with no table.
        if (FeatureCatalogue.GamePageHas("weekday-events", entry) && _w.ReadPrefs().WeekdayEventsOn)
        {
            _w.AddWeekdayEventsCard(entry, romPath);
        }

        // V139-4: the Legendary checklist card, a Comfort card behind the Settings > Play switch; no card for a hack, a 3DS game or a game with no table.
        if (FeatureCatalogue.GamePageHas("legendary-checklist", entry) && _w.ReadPrefs().LegendaryChecklistOn)
        {
            _w.AddLegendaryChecklistCard(entry, romPath);
        }

        // V140-5: the Missing TMs and key items card, a Comfort card behind the Settings > Play switch; no card for a hack, a 3DS game or a game with no table.
        if (FeatureCatalogue.GamePageHas("missing-items", entry) && _w.ReadPrefs().MissingItemsCardOn)
        {
            _w.AddMissingItemsCard(entry, romPath);
        }

        // V148-3: Comfort only, Emerald only; read from the newest save, never written. V149-1: beside the other progress cards, not last.
        if (FeatureCatalogue.GamePageHas("battle-records", entry) && _w.Offered("battle-records"))
        {
            _w.AddBattleRecordsCard(entry, romPath);
        }

        // V137-2: a Comfort card behind the Settings > Play switch, beside the clock card; a Classic player's page has none.
        if (FeatureCatalogue.GamePageHas("berry-timers", entry) && _w.ReadPrefs().BerryTimersOn)
        {
            _w.AddBerryTimersCard(entry, romPath);
        }

        if (FeatureCatalogue.GamePageHas("comfort-instant-text", entry))
        {
            AddComfortPanel(entry, romPath);
        }

        // V120-4: Core, every game; it does nothing until a row is set. Sits above the Comfort cards, which a Classic page lacks.
        if (FeatureCatalogue.GamePageHas("game-overrides", entry))
        {
            SettingsTab.AddOverridesCard(entry, romPath);
        }

        // V125-7: a Comfort card, so a Classic player's page has none.
        if (FeatureCatalogue.GamePageHas("game-performance", entry) && _w.Offered("game-performance"))
        {
            SettingsTab.AddPerformanceCard(entry, romPath);
        }

        // V136-3: a Helper card behind the Settings > Advanced switch; a Classic player's page has none.
        if (FeatureCatalogue.GamePageHas("memory-watch", entry) && _w.ReadPrefs().MemoryWatchOn)
        {
            SettingsTab.AddMemoryWatchCard(entry, romPath);
        }

        // V136-7: a Comfort card behind the Settings > Play switch; a Classic player's page has none.
        if (FeatureCatalogue.GamePageHas("next-goal", entry) && _w.ReadPrefs().NextGoalOn)
        {
            _w.AddNextGoalCard(entry, romPath);
        }

        // V140-3: a Comfort block under the Next goal card behind its own Settings > Play switch; no block for a hack, a 3DS game or a game with no table.
        if (FeatureCatalogue.GamePageHas("boss-preview", entry) && _w.ReadPrefs().BossPreviewOn)
        {
            _w.AddBossPreviewCard(entry, romPath);
        }

        // V120-2: a Comfort card, so a Classic player's page has none.
        if (FeatureCatalogue.GamePageHas("game-notes", entry) && _w.Offered("game-notes"))
        {
            _w.AddNotesCard(entry, romPath);
        }

        // V1201-5: Comfort only, Game Boy family only (the catalogue row's AppliesTo).
        if (FeatureCatalogue.GamePageHas("game-cheats", entry) && _w.Offered("game-cheats"))
        {
            SettingsTab.AddCheatsCard(entry, romPath);
        }

        // V120-3: also Comfort only.
        if (FeatureCatalogue.GamePageHas("pokemon-reference", entry) && _w.Offered("pokemon-reference"))
        {
            _w.AddReferenceCard(entry, romPath);
        }

        // V126-2: Comfort only, ROM hacks only; nothing runs until the player presses a button.
        if (FeatureCatalogue.GamePageHas("hack-health", entry) && _w.Offered("hack-health"))
        {
            _w.AddHackHealthCard(entry, romPath);
        }
    }

    /// <summary>Task V200-15: the game's disk use (game file, and its saves, save states and history), on the Game settings tab.
    /// Sizes only, read when the page opens.</summary>
    private void AddStorageRow(LibraryEntry entry)
    {
        string line;
        try
        {
            line = GameStorage.Measure(_w._libraryRoot, entry).Describe();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            line = "The game's disk use could not be read.";
        }

        var use = Ui.Text(line);
        use.Name = "GameStorageLine";
        use.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        var where = Ui.Hint("The library folder and how to move it are in Settings, Library.");
        where.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        _gameLower!.Children.Add(Ui.Section("Storage", "StoragePanel", use, where));
    }

    private void AddCoverRow(LibraryEntry entry)
    {
        var note = Ui.Hint(_w.CoverNote(entry));
        var change = new Button { Content = "Change cover", Name = "ChangeCoverButton" };
        change.Click += (_, _) => CrashNet.SafeAsync(async () => note.Text = await _w.ChooseCoverAsync(entry));
        // V200-10: a folder of the player's art, matched to every game by file name ("Emerald.png", "Emerald_hero.png").
        var folder = new Button { Content = "Match art from a folder", Name = "MatchArtButton" };
        folder.Click += (_, _) => CrashNet.SafeAsync(async () =>
        {
            if (await _w.MatchArtFolderAsync() is { Length: > 0 } line)
            {
                note.Text = line;
            }
        });
        var row = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 8 };
        row.Children.Add(change);
        row.Children.Add(folder);
        if (CustomCover.Exists(_w._libraryRoot, entry) || CustomArt.HasHero(_w._libraryRoot, entry))
        {
            var reset = new Button { Content = "Reset cover" };
            reset.Click += (_, _) =>
            {
                _w.ResetCover(entry);
                ShowGameDetails(entry);
            };
            row.Children.Add(reset);
        }

        _gameLower!.Children.Add(Ui.Section("Cover picture", "CoverPanel", row, note));
    }

    /// <summary>Task V19-2: the game's Comfort panel. Each switch is saved the moment it is ticked and applies the next time the game
    /// starts; both are off by default and only act while the comfort features are on in Settings (Comfortable or Helper style).</summary>
    private void AddComfortPanel(LibraryEntry entry, string romPath)
    {
        var settings = new GameSettingsStore(_w._libraryRoot);
        var current = new ComfortSwitches();
        try
        {
            current = settings.Read(romPath).Comfort;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("comfort switches could not be read", ex);
        }

        var comfortOn = _w.Offered("comfort-instant-text"); // V200-6: always on
        var note = Ui.Hint(comfortOn
            ? "Applies the next time you start this game. Only the running game changes: the game file and your save are never touched."
            : "Comfort features are off for your play style, so these do nothing yet. Choose Comfortable in Settings to use them.");
        var comfort = Ui.Section("Comfort", "ComfortPanel", note);
        var comfortRows = (StackPanel)comfort.Child!;
        var boxes = new List<(string Id, ToggleSwitch Box)>();
        foreach (var (id, text, on) in new[]
                 {
                     ("comfort-instant-text", "Instant text (messages print as fast as the game can draw them)", current.InstantText),
                     ("comfort-run-anywhere", "Run indoors (run in places where the game only lets you walk)", current.RunAnywhere),
                     ("comfort-skip-intro", "Skip the intro (start at the title screen)", current.SkipIntro),
                     ("comfort-fast-bars", "Fast HP and EXP bars (bars jump to the new value)", current.FastBars),
                     ("comfort-battle-animations", "Battle animations off (no move animations)", current.NoBattleAnimations),
                 })
        {
            if (!FeatureCatalogue.GamePageHas(id, entry))
            {
                continue;
            }

            var box = new ToggleSwitch { Content = text, IsChecked = on, Name = id, IsEnabled = comfortOn };
            var reverting = false;
            box.IsCheckedChanged += (_, _) =>
            {
                if (reverting)
                {
                    return;
                }

                bool Ticked(string key) => boxes.Any(b => b.Id == key && b.Box.IsChecked == true);
                try
                {
                    SaveComfort(romPath, new ComfortSwitches(
                        Ticked("comfort-instant-text"),
                        Ticked("comfort-run-anywhere"),
                        Ticked("comfort-skip-intro"),
                        Ticked("comfort-fast-bars"),
                        Ticked("comfort-battle-animations")));
                    note.Text = "Saved. Applies the next time you start this game.";
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
                {
                    AppDiagnostics.Log.Error("comfort switches could not be saved", ex);
                    reverting = true;
                    box.IsChecked = box.IsChecked != true;
                    reverting = false;
                    note.Text = $"Could not save that ({ex.Message}). It is back as it was; check that the Tallgrass folder is not read-only or full.";
                }
            };
            boxes.Add((id, box));
            comfortRows.Children.Add(box);
        }

        _gameLower!.Children.Add(comfort);
    }

    /// <summary>Stores a game's comfort switches; the Player reads them when the game starts.</summary>
    internal void SaveComfort(string romPath, ComfortSwitches comfort) => new GameSettingsStore(_w._libraryRoot).SaveComfort(romPath, comfort);

    private void AddClockOffsetRow(LibraryEntry entry, string romPath)
    {
        var settings = new GameSettingsStore(_w._libraryRoot);
        var (effective, source) = settings.EffectiveClockOffset(romPath, _w._tileManifest);
        var hours = new NumericUpDown { Minimum = -23, Maximum = 23, Increment = 1, FormatString = "0", Value = effective / 60, Width = 112 };
        var minutes = new NumericUpDown { Minimum = -59, Maximum = 59, Increment = 5, FormatString = "0", Value = effective % 60, Width = 112 };
        var note = Ui.Hint(source.StartsWith("base", StringComparison.Ordinal) ? $"Following the {source}." : "Applies the next time you start this game. Your PC clock is not changed.");
        void Changed(object? sender, NumericUpDownValueChangedEventArgs e)
        {
            SaveClockOffset(romPath, (int)(hours.Value ?? 0) * 60 + (int)(minutes.Value ?? 0));
            note.Text = "Saved. Applies the next time you start this game. Your PC clock is not changed.";
        }

        hours.ValueChanged += Changed;
        minutes.ValueChanged += Changed;
        var reset = new Button { Content = "Reset" };
        reset.Click += (_, _) =>
        {
            settings.Save(romPath, WithOffset(settings.Read(romPath), null));
            ShowGameDetails(entry);
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(new TextBlock { Text = "Offset", VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(hours);
        row.Children.Add(new TextBlock { Text = "h", VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(minutes);
        row.Children.Add(new TextBlock { Text = "min", VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(reset);
        _gameLower!.Children.Add(Ui.Section("Game clock", "ClockPanel", row, note));
    }

    private static GameSettings WithOffset(GameSettings settings, int? minutes)
    {
        settings.ClockOffsetMinutes = minutes;
        return settings;
    }

    /// <summary>Stores a game's own clock offset (minutes, may be negative); the Player applies it at the next start.</summary>
    internal void SaveClockOffset(string romPath, int minutes)
    {
        var settings = new GameSettingsStore(_w._libraryRoot);
        settings.Save(romPath, WithOffset(settings.Read(romPath), minutes));
    }

    /// <summary>Task V14-6: puts the game's party on the clipboard as Showdown text and returns the plain-English result line.</summary>
    internal async Task<string> CopyTeamAsync(LibraryEntry entry)
    {
        var result = ShowdownTeam.ForGame(entry.Title, entry.System, Path.Combine(_w._libraryRoot, entry.LibraryFileName));
        if (result.Text is null)
        {
            return result.Message;
        }

        var clipboard = TopLevel.GetTopLevel(_w)?.Clipboard;
        if (clipboard is null)
        {
            return "Could not reach the clipboard.";
        }

        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText(result.Text));
        await clipboard.SetDataAsync(data);
        return result.Message;
    }

    /// <summary>Task V15-3: asks for a folder (default Pictures\Tallgrass), writes the game's journey card PNG there and shows it in
    /// Explorer. Returns the plain-English result line. Reads the game's stores only; nothing of the game is changed.</summary>
    internal async Task<string> CreateJourneyCardAsync(LibraryEntry entry)
    {
        try
        {
            var folder = await _w.PickCardFolderAsync();
            if (folder is null)
            {
                return "No journey card made: no folder chosen.";
            }

            var path = JourneyCardRenderer.WriteCard(_w._libraryRoot, entry, folder, DateTimeOffset.Now, AppDiagnostics.Log.Info);
            _w.RevealFile(path);
            return $"{entry.Title}: journey card saved to {path}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException or InvalidOperationException or ArgumentException)
        {
            // Review L8: a corrupt thumbnail PNG, a journal from a newer Tallgrass or a store that cannot be read ends here, never in
            // the async void click handler (which would crash the app).
            AppDiagnostics.Log.Error($"journey card for {entry.Title} failed", ex);
            return $"{entry.Title}: the journey card could not be saved ({ex.Message}).";
        }
    }

    /// <summary>LF2-5 (board HubGame): the game page hero takes 40% of the window height on the 4-px grid, 320-360 DIPs.</summary>
    internal static double GameHeroHeight(double windowHeight) =>
        windowHeight <= 0 ? 320 : Math.Clamp(Math.Round(windowHeight * 0.40 / 4) * 4, 320, 360);

    internal Border? _gameHeroHost;

    /// <summary>V200-18: the open Game page's hero art (its art box is where the tile-to-hero move lands); null with no page open.</summary>
    internal HeroArtView? _gameArt;

    internal HomeHero? _gameHero;
    internal readonly List<string> _gameOptionLabels = [];

    /// <summary>V182-2: the hero's "Version" picker ("Rev 1 · saved 2 h ago"); picking one opens that file's Game page, so Play, saves,
    /// party and play time follow it. Nothing is copied between versions.</summary>
    private StackPanel BuildRevisionPicker(LibraryEntry entry, IReadOnlyList<LibraryEntry> versions)
    {
        var now = DateTimeOffset.Now;
        var labels = LibraryCards.VersionLabels(versions, _w._allEntries);
        var picker = new ComboBox
        {
            Name = "GameRevisionPicker",
            ItemsSource = versions.Select((v, i) => labels[i] + " · " + LibraryCards.SavedLine(LibraryCards.SavedAtOf(_w._libraryRoot, v), now)).ToList(),
            SelectedIndex = versions.ToList().IndexOf(entry),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        Avalonia.Automation.AutomationProperties.SetName(picker, "Version");
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedIndex >= 0 && versions[picker.SelectedIndex] is var pick && pick != entry)
            {
                _w._controller.Select(pick);
                ShowGameDetails(pick);
            }
        };
        var row = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Left };
        row.Children.Add(picker);
        row.Children.Add(Ui.Muted("Each version keeps its own save."));
        return row;
    }

    /// <summary>Task V17-4c1 (board HubGame): the Game page hero. The game's art under the scrim, its title and last-played line, one
    /// Continue (Resume when a resume point is current) and an Options menu holding the page's actions (Copy team, Journey card, each
    /// only where the game has it). LF2-5: hero 320-360 tall (GameHeroHeight), the title in display type (40/48), the 56-px Play with the last-played line in it, and
    /// the facts strip (play time, Pokedex, last save, sessions and saved states) inside the hero as one glass strip.</summary>
    private Border BuildGameHero(HomeHero hero)
    {
        var entry = hero.Entry;
        // V200-19 LF D1 (look rule 1): the art runs the hero's full height flush right on its blurred copy, as on Home, not an inset.
        var grid = _w.BuildHeroBackdrop(hero, out var artView, bleed: true);
        _gameArt = artView;
        var column = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Avalonia.Thickness(32, 24) };
        var chip = new Border { Child = Ui.Tiny(entry.System.DisplayName()) };
        chip.Classes.Add("chip");
        chip.HorizontalAlignment = HorizontalAlignment.Left;
        var chipRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Left };
        chipRow.Children.Add(chip);
        if (_w.BuildReadyChip(entry) is { } readyChip)
        {
            chipRow.Children.Add(readyChip);
        }

        column.Children.Add(chipRow);
        var title = Ui.Text(entry.Title, "display");
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.TextWrapping = TextWrapping.Wrap; // V200-11: two lines at most beside the art (the cap below sets its width)
        title.MaxLines = 2;
        column.Children.Add(title);
        // V182-2 (Comfort, off in Classic): a game with other versions in the library (a revision, region or copy) picks among them here.
        if (_w.Offered("group-revisions") && LibraryCards.VersionsOf(entry, _w._allEntries) is { Count: > 1 } versions)
        {
            column.Children.Add(BuildRevisionPicker(entry, versions));
        }

        if (hero.CanResume)
        {
            column.Children.Add(Ui.Muted(ContinueCard.ResumeLine));
        }

        var status = Ui.StatusLine();
        var playing = _w._launcher.IsRunning(entry);
        var play = new Button { Content = playing ? "Playing now" : hero.PlayLabel, Name = "GameContinueButton", IsEnabled = !playing };
        MainWindow.MakeHeroPlay(play, hero.Detail);
        play.Click += (_, _) => _w.LaunchGame(entry);

        var menu = new ScopedMenuFlyout();
        _gameOptionLabels.Clear();
        void AddOption(string label, Func<Task<string>> run)
        {
            var item = new MenuItem { Header = label, Name = "GameOption" + label.Replace(" ", "", StringComparison.Ordinal) };
            item.Click += (_, _) => CrashNet.SafeAsync(async () =>
            {
                status.Text = await run();
                status.IsVisible = true;
            });
            menu.Items.Add(item);
            _gameOptionLabels.Add(label);
        }

        if (FeatureCatalogue.GamePageHas("copy-team", entry))
        {
            AddOption("Copy team", () => CopyTeamAsync(entry));
        }

        if (FeatureCatalogue.GamePageHas("journey-card", entry))
        {
            AddOption("Journey card", () => CreateJourneyCardAsync(entry));
        }

        // V150-4: Comfort (off in Classic); the Team builder is its home, this is a second door to the game's own party.
        if (_w.Offered("copy-team") && entry.System is not GameSystem.Nintendo3DS && File.Exists(LibrarySavePaths.BatterySavePath(_w._libraryRoot, entry)))
        {
            AddOption("Team picture", () => _w.CreateTeamPictureAsync(entry));
        }

        if (FeatureCatalogue.GamePageHas("open-in-vault", entry) && File.Exists(LibrarySavePaths.BatterySavePath(_w._libraryRoot, entry)))
        {
            var vault = new MenuItem { Header = "Open in Vault", Name = "GameOptionOpenInVault" };
            vault.Click += (_, _) => _w.OpenVaultFor(entry);
            menu.Items.Add(vault);
            _gameOptionLabels.Add("Open in Vault");
        }

        _w.AddInputReplayOptions(menu, entry, status);
        _w.AddSaveOptions(menu, entry, status);

        if (FeatureCatalogue.GamePageHas("link-with-another", entry))
        {
            var link = new MenuItem { Header = "Link with another game", Name = "GameOptionLinkWithAnotherGame" };
            link.Click += (_, _) => _w.OpenLinkRoomWith(entry);
            menu.Items.Add(link);
            _gameOptionLabels.Add("Link with another game");
        }

        // V179-2: last, and in Classic too (a core feature); off with a reason while the game runs.
        menu.Items.Add(_w.BuildRemoveItem(entry, "GameOptionRemoveFromLibrary"));
        _gameOptionLabels.Add("Remove from library...");

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Avalonia.Thickness(0, 4, 0, 0) };
        buttons.Children.Add(play);
        if (_w.BuildGamePinButton(entry) is { } pinButton)
        {
            buttons.Children.Add(pinButton);
        }

        if (_gameOptionLabels.Count > 0)
        {
            buttons.Children.Add(new Button { Content = "Options ▾", Name = "GameOptionsButton", Flyout = menu, VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Avalonia.Thickness(24, 0) });
        }

        column.Children.Add(buttons);
        column.Children.Add(status);
        // V150-1: lines the art cap clears sideways or ends above. V200-19 LF D3 (look rule 7): the facts row left the hero for the band
        // under it (ShowGameDetails), so the title and Play are the hero's bottom-left lines.
        var lowerLines = new List<Control> { status };

        // LF2-5 step b: the hero's right 5/12 once held the party detail; V200-11 keeps it under the party cards (the art owns the right).
        var heroColumns = new Grid { ColumnDefinitions = new ColumnDefinitions("7*,5*"), Name = "GameHeroColumns" };
        Grid.SetColumnSpan(column, 2);
        heroColumns.Children.Add(column);
        var side = new Border { Name = "GameHeroSide", IsVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Avalonia.Thickness(0, 16, 32, 16) };
        Grid.SetColumn(side, 1);
        heroColumns.Children.Add(side);
        grid.Children.Add(heroColumns);
        _gameHeroColumn = column;
        _gameHeroSide = side;

        // V149-6: on a narrow window the title art ran under the title, so "EMERALD VERSION" read twice (never print text over title
        // art). The art's slot is narrowed until the art clears the title column (class "capped"); a wide window is unchanged.
        // V200-11: the art arrives off the UI thread, so the cap is wired when it shows; full-bleed hero art is never capped.
        // V200-13 (look rule 1): the slot keeps the art centred-right with even margins, so narrowing it never pins the art to an edge.
        Avalonia.Size lastSize = default;
        Action<Avalonia.Size>? cap = null;
        void WireCap(Border artBox)
        {
            if (artBox.Classes.Contains("full") || artBox.Child is not CrispImage { Source: not null } image || artBox.Parent is not CaptureSlot slot)
            {
                cap = null;
                return;
            }

            cap = size =>
            {
                GameHeroCapRuns++;
                var scaling = TopLevel.GetTopLevel(grid)?.RenderScaling ?? 1.0;
                Avalonia.Rect Art(double maxWidth) => CaptureSlot.Place(image, size, maxWidth, scaling, slot.Bleed);

                // The widest art (in 4 DIP steps) whose left edge clears a line of the title column by the gap.
                double Fit(double lineWidth)
                {
                    var need = column.Margin.Left + lineWidth + MainWindow.HeroArtGap;
                    var max = Math.Floor(size.Width * CaptureSlot.WidthShare); // whole DIPs: a flush-right art box rounds to the edge
                    if (!double.IsFinite(max))
                    {
                        return double.PositiveInfinity; // no width yet: nothing to clear (and the 4 DIP steps would never end)
                    }

                    while (max > 0 && Art(max).Width > 0 && Art(max).Left < need)
                    {
                        max -= 4;
                    }

                    return Math.Max(0, max);
                }

                // V200-11: the art takes the room right of the chips and buttons; the title (Display 40/48) wraps onto a second line
                // beside it when the column has the height for it, else the art shrinks to the room right of the one-line title.
                var oneLine = Tallgrass.App.Theme.TextMeasure.OneLineWidth(title);
                var lineHeight = Tallgrass.App.Theme.TextMeasure.LineHeight(title);
                var lines = Math.Max(1, title.TextLayout?.TextLines.Count ?? 1);
                var oneLineColumn = column.DesiredSize.Height - ((lines - 1) * lineHeight);
                var twoLinesFit = oneLineColumn + lineHeight <= size.Height - column.Margin.Top - column.Margin.Bottom;
                var room = Math.Min(Fit(chipRow.DesiredSize.Width), Fit(buttons.DesiredSize.Width));
                var titleRoom = Math.Max(0, Art(room).Left - MainWindow.HeroArtGap - column.Margin.Left);
                if (oneLine > titleRoom && (!twoLinesFit || oneLine > 2 * titleRoom * 0.92))
                {
                    room = Math.Min(room, Fit(oneLine));
                }

                // V150-1 (1.49 review minor 3): the status and facts lines sit lower; the art clears them sideways unless it ends above them.
                foreach (var line in lowerLines.Where(l => l.IsVisible))
                {
                    // V200-19 LF D1: full-height art always reaches the bottom, so a status line wraps left of the widest art instead of
                    // shrinking it (a long line would leave no art at all).
                    if (slot.Bleed && line is TextBlock text)
                    {
                        text.MaxWidth = Math.Max(0, (size.Width * (1 - CaptureSlot.WidthShare)) - column.Margin.Left - MainWindow.HeroArtGap);
                        continue;
                    }

                    var top = Avalonia.VisualExtensions.TranslatePoint(line, default, grid)?.Y ?? 0;
                    if (Art(room).Bottom > top)
                    {
                        room = Math.Min(room, Fit(line.DesiredSize.Width));
                    }
                }

                var capped = room < size.Width * CaptureSlot.WidthShare;
                slot.MaxArtWidth = capped ? room : double.PositiveInfinity;
                artBox.Classes.Set("capped", capped);
                var textRoom = Math.Max(0, Art(room).Left - MainWindow.HeroArtGap - column.Margin.Left);
                title.MaxWidth = oneLine <= textRoom ? double.PositiveInfinity : textRoom;
            };
            if (lastSize.Width > 0)
            {
                cap(lastSize);
            }
        }

        grid.SizeChanged += (_, e) =>
        {
            lastSize = e.NewSize;
            cap?.Invoke(e.NewSize);
        };
        // V150-1: a status line shown later grows the centred column, which re-checks the cap without a window resize (the
        // column, not the status line: the column is placed last, so the status line's place in the grid is final by then).
        column.SizeChanged += (_, _) => cap?.Invoke(grid.Bounds.Size);
        if (artView.ArtBox is { } shownBox)
        {
            WireCap(shownBox);
        }

        artView.ArtShown += WireCap;

        var host = new Border { Child = MainWindow.InDarkScope(grid), Height = GameHeroHeight(_w.Bounds.Height), Margin = new Avalonia.Thickness(0, 0, 0, 12) };
        host.Classes.Add("hero");
        host.Name = "GameHero";
        _gameHeroHost = host;
        return host;
    }

    /// <summary>LF2-5 (board HubGame): from this window width the game page splits 7/5 (party left, save states right) and the selected
    /// Pokemon's detail moves up into the hero's right 5/12; under it everything stacks as before.</summary>
    internal const double GameColumnsWidth = 1200;

    /// <summary>Test view (V200-13 item E): how many times the game hero's art cap has run in this window.</summary>
    internal int GameHeroCapRuns { get; private set; }

    /// <summary>Party and save states sit side by side only on a wide window and only when both are there.</summary>
    internal static bool GameColumnsSplit(double windowWidth, int panels) => windowWidth >= GameColumnsWidth && panels == 2;

    private StackPanel? _gameHeroColumn;
    private Border? _gameHeroSide;
    private Grid? _gameColumns;
    internal FlowColumnsPanel? _gameLower;
    internal Border? _partyDetail;
    private StackPanel? _partyLayout;

    /// <summary>Test-only: true while the party detail sits in the hero (never since V200-11).</summary>
    internal bool PartyDetailInHero => _gameHeroSide?.Child is not null && _gameHeroSide.Child == _partyDetail;

    /// <summary>Test-only: the game page's column split (column of the party host, column of the saves host), or null with no split grid.</summary>
    internal (int Party, int Saves)? GameColumnsOf => _gameColumns is { } columns
        ? (columns.Children.OfType<Border>().FirstOrDefault(b => b.Name == "PartyPanelHost") is { } p ? Grid.GetColumn(p) : -1,
           columns.Children.OfType<Border>().FirstOrDefault(b => b.Name == "SavesPanelHost") is { } s ? Grid.GetColumn(s) : -1)
        : null;

    /// <summary>LF2-5 step b: party and save states side by side at <see cref="GameColumnsWidth"/> and up (a lone panel spans the row),
    /// stacked under it; the party detail stays under the party cards (V200-11: the hero's right side is the game's art).</summary>
    internal void FitGameColumns(double windowWidth)
    {
        if (_gameColumns is not { } columns)
        {
            return;
        }

        var panels = columns.Children.OfType<Control>().ToList();
        // V200-14 step 2.3: party (Pokémon tab) and saves (Saves tab) show one at a time now, so only shown panels pair up.
        var pair = GameColumnsSplit(windowWidth, panels.Count(p => p.IsVisible));
        columns.ColumnDefinitions = pair ? new ColumnDefinitions("7*,5*") : new ColumnDefinitions("*");
        columns.RowDefinitions = pair ? new RowDefinitions("Auto") : new RowDefinitions(string.Join(",", panels.Select(_ => "Auto")));
        for (var i = 0; i < panels.Count; i++)
        {
            Grid.SetColumn(panels[i], pair ? i : 0);
            Grid.SetRow(panels[i], pair ? 0 : i);
        }

        if (_partyDetail is { } detail && _partyLayout is { } layout && _gameHeroSide is { } side)
        {
            // V200-11 (look rule 1): the hero's right side is the game's art, so the party detail stays under the party cards at every
            // width (at 1600 it covered the title capture). The hero side column stays for nothing else.
            if (side.Child == detail)
            {
                side.Child = null;
                layout.Children.Add(detail);
            }

            // The hero is 320-360 tall: the detail's lines sit closer there so four moves fit.
            if (detail.Child is StackPanel lines)
            {
                lines.Spacing = side.Child == detail ? 4 : 8;
            }
        }

        if (_gameHeroSide is { } heroSide && _gameHeroColumn is { } heroColumn)
        {
            heroSide.IsVisible = heroSide.Child is not null;
            Grid.SetColumnSpan(heroColumn, heroSide.IsVisible ? 1 : 2);
        }
    }

    /// <summary>LF2-5 (board HubGame): the hero's facts strip. Play time is the save's own clock when the save has one, else the time the
    /// journal counted; Pokedex caught and seen; when the save file was last written and, where the save names it, the place (trimmed,
    /// full name in the tip); sessions and saved states as one small line. A game with no save and no play yet gets no strip (step c's
    /// start state says so instead).</summary>
    internal static Border? BuildGameFacts(HomeHero hero, int saveSlots)
    {
        var cells = new List<Control>();
        void Add(string label, string value, string? extra = null)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            line.Children.Add(Ui.Text(value, "h3", "num"));
            if (extra is not null)
            {
                var more = Ui.Text(extra, "tiny", "dimmer", "num");
                more.VerticalAlignment = VerticalAlignment.Bottom;
                more.Margin = new Avalonia.Thickness(0, 0, 0, 4);
                more.MaxWidth = 360; // V149-6: 200 cut "Littleroot Town - Brendans House"
                more.TextTrimming = TextTrimming.CharacterEllipsis;
                ToolTip.SetTip(more, extra);
                line.Children.Add(more);
            }

            var cell = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            cell.Children.Add(Ui.Text(label.ToUpperInvariant(), "tiny", "dimmer", "strong"));
            cell.Children.Add(line);
            cells.Add(cell);
        }

        var clock = hero.SavePlayTime ?? (hero.Played > TimeSpan.Zero ? hero.Played : (TimeSpan?)null);
        if (clock is { } played)
        {
            Add("Play time", JournalPage.Duration(played));
        }

        if (hero.DexCaught is { } caught)
        {
            Add("Pokédex", caught.ToString(System.Globalization.CultureInfo.CurrentCulture),
                hero.DexSeen is { } seen ? "caught · " + seen.ToString(System.Globalization.CultureInfo.CurrentCulture) + " seen" : "caught");
        }

        if (hero.LastSavedLine(DateTimeOffset.Now) is { } saved)
        {
            Add("Last save", saved, hero.Place);
        }

        if (cells.Count == 0 && hero.Sessions == 0 && saveSlots == 0)
        {
            return null;
        }

        var small = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        small.Children.Add(Ui.Text(Plural(hero.Sessions, "session"), "tiny", "dimmer", "num"));
        small.Children.Add(Ui.Text(saveSlots == 0 ? "No saved states" : Plural(saveSlots, "saved state"), "tiny", "dimmer", "num"));
        cells.Add(small);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 20, Name = "GameStats" };
        for (var i = 0; i < cells.Count; i++)
        {
            if (i > 0)
            {
                var rule = new Border { Width = 1, Margin = new Avalonia.Thickness(0, 4) };
                rule.Classes.Add("wash");
                row.Children.Add(rule);
            }

            row.Children.Add(cells[i]);
        }

        // V200-13 (look rule 8): no bordered stats box in the hero; the facts sit straight on the hero with hairline rules between them.
        return new Border { Child = row, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Avalonia.Thickness(0, 8, 0, 0) };
    }

    private static string Plural(int count, string noun) =>
        count.ToString(System.Globalization.CultureInfo.CurrentCulture) + " " + noun + (count == 1 ? "" : "s");

    /// <summary>Task V17-4c2: the game page's journey strip under the hero: all eight badges named in order, earned ones lit in the
    /// game's accent, the next one ringed and marked. Only for games whose save reports badges (Gen 1-5); no save, no strip.</summary>
    internal static Border? BuildJourneyTimeline(HomeHero hero)
    {
        if (hero.Badges is null)
        {
            return null;
        }

        var slots = JourneyTimeline.For(hero.Entry.Title, hero.BadgeBits);
        var row = new Avalonia.Controls.Primitives.UniformGrid { Rows = 1, Columns = slots.Count };
        foreach (var slot in slots)
        {
            var diamond = new Border { HorizontalAlignment = HorizontalAlignment.Center };
            diamond.Classes.Add("badge");
            diamond.Classes.Add(slot.Earned ? "earned" : slot.IsNext ? "next" : "locked");
            var label = Ui.Text(slot.IsNext ? slot.Name + " · next" : slot.Name, "tiny", slot.Earned ? "strong" : "dimmer");
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var cell = new StackPanel { Spacing = 8, Name = "Badge" + slot.Name.Replace(" ", "", StringComparison.Ordinal) };
            cell.Children.Add(diamond);
            cell.Children.Add(label);
            row.Children.Add(cell);
        }

        var head = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new Avalonia.Thickness(0, 0, 24, 0) };
        head.Children.Add(Ui.Text("Journey", "sectionhead"));
        head.Children.Add(Ui.Text(slots.Count(s => s.Earned) + " of " + HomeHero.BadgeSlots + " badges", "tiny", "dimmer", "num"));
        var strip = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        strip.Children.Add(head);
        Grid.SetColumn(row, 1);
        strip.Children.Add(row);
        // V200-14 look fix (look rule 8): a heading and the badges on the ground, no glass plate.
        return new Border { Child = strip, Name = "JourneyTimeline", Margin = new Avalonia.Thickness(0, 0, 0, 12) };
    }

    /// <summary>Task V17-4c3 (board HubGame): the game page's party of six read from the newest save: nickname, "Species · Lv n", both
    /// types and an HP bar (green above half, amber above a fifth, else red) per button; picking one (click, focus or hover) fills the
    /// detail panel with its nature, ability and four moves with type and PP. No save, a 3DS game or an empty party: no panel.
    /// V200-14 look fix: each card leads with the species' front picture from <paramref name="sprites"/> (look rule 11).</summary>
    internal static Border? BuildPartyPanel(IReadOnlyList<PartyMember> party, int selected = 0, SpriteImages? sprites = null)
    {
        if (party.Count == 0)
        {
            return null;
        }

        // LF2-5 d3: grid spacing, not a right/bottom margin per card, so the last column ends flush with the hero edge.
        // Clamp columns to party size (1..3) so 1-2 Pokémon parties don't leave empty 1/3-2/3 gutters.
        var grid = new Avalonia.Controls.Primitives.UniformGrid { Columns = Math.Clamp(party.Count, 1, 3), ColumnSpacing = 12, RowSpacing = 12 };
        var detail = new StackPanel { Spacing = 8 };
        var detailHost = new Border { Child = detail, Name = "PartyDetail", VerticalAlignment = VerticalAlignment.Top };
        detailHost.Classes.Add("card"); // V200-14 look fix: one Pokémon is an object card (glass is for fixed overlays)
        var cards = new List<Border>();

        void Select(int index)
        {
            for (var i = 0; i < cards.Count; i++)
            {
                var on = i == index;
                cards[i].Classes.Set("sel", on);
                if (on)
                {
                    cards[i].BorderBrush = TypeLook.Brush(party[i].Types[0]);
                }
                else
                {
                    cards[i].ClearValue(Border.BorderBrushProperty);
                }
            }

            FillPartyDetail(detail, party[index]);
        }

        for (var i = 0; i < party.Count; i++)
        {
            var index = i;
            var mon = party[i];
            // V200-14 look fix (look rule 11): the species' front picture at 2x; V200-19 H2: the type emblem (no letter) only where
            // there is no picture (a Gen 5+ species, or no game to read one from).
            // V200-19 LF3 F1: in a fixed-width picture column (as Team's rows), so every card's name starts at one x.
            var slot = SpriteImages.PartyFrontInSlot(sprites, mon.SpeciesId, mon.Shiny, TypeLook.Emblem(mon.Types[0], SpriteImages.PartyFrontMin), out var picture);
            picture.Name = "PartyPicture" + index;
            var names = new StackPanel();
            var nameText = Ui.Text(mon.Nickname, "strong");
            nameText.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
            // LF3 F3: an unnamed Pokémon's name is the species already, so the line under it is the level alone
            var speciesText = Ui.Text(mon.Nickname == mon.Species ? "Lv " + mon.Level : mon.SpeciesLine, "tiny", "muted");
            speciesText.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
            names.Children.Add(nameText);
            names.Children.Add(speciesText);
            var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var type in mon.Types)
            {
                chips.Children.Add(TypeLook.Chip(type));
            }

            var side = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            side.Children.Add(names);
            side.Children.Add(chips);
            var top = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
            top.Children.Add(slot);
            Grid.SetColumn(side, 1);
            top.Children.Add(side);

            var ratio = Math.Max(mon.HpRatio, mon.Hp > 0 ? 0.02 : 0);
            var barFill = new Border { Background = TypeLook.HpFill(mon.HpBand), CornerRadius = new Avalonia.CornerRadius(3), Name = "PartyHp" + index };
            var bar = new Grid { Height = 6, ColumnDefinitions = new ColumnDefinitions { new(ratio, GridUnitType.Star), new(1 - ratio, GridUnitType.Star) } };
            var track = TypeLook.HpTrack();
            Grid.SetColumnSpan(track, 2);
            bar.Children.Add(track);
            bar.Children.Add(barFill);
            var hpRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
            hpRow.Children.Add(Ui.Text("HP", "tiny", "muted"));
            Grid.SetColumn(bar, 1);
            bar.VerticalAlignment = VerticalAlignment.Center;
            hpRow.Children.Add(bar);
            var hpText = Ui.Text(mon.Hp + " / " + mon.HpMax + (TypeLook.Marks ? " · " + TypeLook.HpWord(mon.HpBand) : ""), "tiny", "muted", "num");
            Grid.SetColumn(hpText, 2);
            hpRow.Children.Add(hpText);

            var body = new StackPanel { Spacing = 8 };
            body.Children.Add(top);
            body.Children.Add(hpRow);
            var card = new Border { Child = body };
            card.Classes.Add("partycard");
            cards.Add(card);
            // V200-14 look fix: a card with a disc (no picture) keeps its row's height beside the pictured ones.
            var button = new Button
            {
                Content = card, Name = "Party" + index, HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            };
            button.Classes.Add("party");
            Avalonia.Automation.AutomationProperties.SetName(button, $"{mon.Nickname}, {mon.Species}, level {mon.Level}");
            button.Click += (_, _) => Select(index);
            button.GotFocus += (_, _) => Select(index);
            button.PointerEntered += (_, _) => Select(index);
            grid.Children.Add(button);
        }

        Select(Math.Clamp(selected, 0, party.Count - 1));

        var layout = new StackPanel { Spacing = 12 };
        layout.Children.Add(grid);
        layout.Children.Add(detailHost);
        var panel = new StackPanel { Spacing = 12, Name = "PartyPanel", Margin = new Avalonia.Thickness(0, 0, 0, 12) };
        panel.Children.Add(Ui.Text("Party", "sectionhead"));
        panel.Children.Add(layout);
        var host = new Border { Child = panel, Name = "PartyPanelHost" };
        return host;
    }

    private static void FillPartyDetail(StackPanel detail, PartyMember mon)
    {
        detail.Children.Clear();
        detail.Children.Add(Ui.Text(mon.Nickname + (mon.Shiny ? " ★" : ""), "h3"));
        detail.Children.Add(Ui.Text(mon.SpeciesLine, "tiny", "muted"));
        if (mon.Nature is not null)
        {
            detail.Children.Add(Ui.Text("Nature " + mon.Nature, "small"));
        }

        if (mon.Ability is not null)
        {
            detail.Children.Add(Ui.Text("Ability " + mon.Ability, "small"));
        }

        detail.Children.Add(Ui.Text("Moves", "tiny", "muted"));
        foreach (var move in mon.Moves)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
            var chip = TypeLook.Chip(move.Type, 74);
            row.Children.Add(chip);
            var name = Ui.Text(move.Name, "small");
            Grid.SetColumn(name, 1);
            row.Children.Add(name);
            var pp = Ui.Text(move.PpMax > 0 ? move.Pp + "/" + move.PpMax : "", "tiny", "muted", "num");
            Grid.SetColumn(pp, 2);
            row.Children.Add(pp);
            detail.Children.Add(row);
        }
    }

    /// <summary>Task V17-4c4 (board HubGame "Save states"): the game page's save slots: a two-column grid of the numbered slots (ten since V200-24; a 93x62
    /// picture, "Slot n", when it was saved; an empty slot is dimmed and cannot be pressed), a Quick save button when F5 left one, and a wider
    /// Auto-save button under it. Pressing one starts the game from that state (<paramref name="load"/> gets the slot number; -2 is the
    /// auto-save). The board also names the place per slot ("Route 1"); no slot records one, so it is left out. No states: no panel.</summary>
    /// <param name="badge">Task V200-24 (24b): the version badge for a slot's state ("Older version", "Different version") or null; the
    /// grid and the timeline both show it on the card.</param>
    internal static Border? BuildSavesPanel(IReadOnlyList<GameSlot> slots, GameSlot? auto, Action<int> load, bool timeline = false, Func<int, string?>? badge = null)
    {
        if (slots.Count == 0 && auto is null)
        {
            return null;
        }

        Button SlotButton(string name, string label, GameSlot? slot, int slotNumber)
        {
            var thumb = new Border { Width = 93, Height = 62, CornerRadius = new Avalonia.CornerRadius(8), ClipToBounds = true };
            thumb.Classes.Add("slotthumb");
            if (slot?.ThumbnailPath is { } path && TryBitmap(path) is { } bitmap)
            {
                thumb.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
            }

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 4 };
            var title = new TextBlock { Text = timeline && slot is not null ? slot.Title : label, TextTrimming = TextTrimming.CharacterEllipsis };
            title.Classes.Add("strong");
            text.Children.Add(title);
            text.Children.Add(Ui.Text(timeline && slot?.Name is not null ? $"{slot.Label} · {slot.When}" : slot?.When ?? "Empty", "tiny", "muted"));
            var version = slot is null ? null : badge?.Invoke(slotNumber);
            if (version is not null)
            {
                var chip = new Border { Child = Ui.Tiny(version), Name = name + "Badge", HorizontalAlignment = HorizontalAlignment.Left };
                chip.Classes.Add("chip");
                text.Children.Add(chip);
            }

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
            row.Children.Add(thumb);
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            var card = new Border { Child = row, MinHeight = 78 };
            card.Classes.Add("partycard");
            var button = new Button { Content = card, Name = name, HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = slot is not null };
            button.Classes.Add("party");
            Avalonia.Automation.AutomationProperties.SetName(button, slot is null ? label + ", empty" : $"{label}, saved {slot.When}{(version is null ? "" : ", " + version)}");
            button.Click += (_, _) => load(slotNumber);
            return button;
        }

        if (timeline)
        {
            return BuildStateTimeline(slots, auto, SlotButton);
        }

        var grid = new Avalonia.Controls.Primitives.UniformGrid { Columns = 2, ColumnSpacing = 12, RowSpacing = 12 };
        for (var i = 0; i < SaveStateManager.SlotCount; i++)
        {
            grid.Children.Add(SlotButton("Slot" + i, "Slot " + (i + 1), slots.FirstOrDefault(s => s.Slot == i), i));
        }

        var panel = new StackPanel { Spacing = 12, Name = "SavesPanel", Margin = new Avalonia.Thickness(0, 0, 0, 12) };
        panel.Children.Add(Ui.Text("Save states", "sectionhead"));
        panel.Children.Add(grid);
        if (slots.FirstOrDefault(s => s.Slot == SaveStateManager.QuickSlot) is { } quick)
        {
            panel.Children.Add(SlotButton("QuickSave", "Quick save", quick, SaveStateManager.QuickSlot));
        }

        if (auto is not null)
        {
            panel.Children.Add(SlotButton("AutoSave", "Auto-save", auto, SaveStateManager.AutoSlot));
        }

        return new Border { Child = panel, Name = "SavesPanelHost" };
    }

    /// <summary>Minimum width in DIP at which the save-state timeline switches from 1 column to a 2-column grid.</summary>
    internal const double StateTimelineTwoColumnMin = 960;

    /// <summary>Task V126-4 (Comfort): the same states as one list, newest first, each with its picture and name ("Route 101 · Treecko Lv 7 · 2 badges"
    /// when the live reader named it, else its slot label) over "Slot 2 · 10 minutes ago". Empty slots are left out. Classic play style keeps the grid.
    /// Uses a 2-column grid at <see cref="StateTimelineTwoColumnMin"/> DIP and wider.</summary>
    private static Border BuildStateTimeline(IReadOnlyList<GameSlot> slots, GameSlot? auto, Func<string, string, GameSlot?, int, Button> slotButton)
    {
        var panel = new StackPanel { Spacing = 8, Name = "SavesPanel", Margin = new Avalonia.Thickness(0, 0, 0, 12) };
        panel.Children.Add(Ui.Text("Save states", "sectionhead"));
        panel.Children.Add(Ui.Hint("Newest first. Press one to start the game from it."));
        var grid = new ResponsiveColumnsGrid(StateTimelineTwoColumnMin) { ColumnSpacing = 12, RowSpacing = 8, Name = "SavesTimelineGrid" };
        var all = auto is null ? slots : [.. slots, auto];
        foreach (var slot in all.OrderByDescending(s => s.SavedAt ?? DateTimeOffset.MinValue))
        {
            var name = slot.Slot switch { SaveStateManager.QuickSlot => "QuickSave", SaveStateManager.AutoSlot => "AutoSave", _ => "Slot" + slot.Slot };
            grid.Children.Add(slotButton(name, slot.Label, slot, slot.Slot));
        }

        panel.Children.Add(grid);
        return new Border { Child = panel, Name = "SavesPanelHost" };
    }

    private sealed class ResponsiveColumnsGrid(double twoColumnMin) : Avalonia.Controls.Primitives.UniformGrid
    {
        protected override Avalonia.Size MeasureOverride(Avalonia.Size availableSize)
        {
            var desired = double.IsFinite(availableSize.Width) && availableSize.Width >= twoColumnMin && Children.Count > 1 ? 2 : 1;
            if (Columns != desired)
            {
                Columns = desired;
            }

            return base.MeasureOverride(availableSize);
        }
    }

    private static Avalonia.Media.Imaging.Bitmap? TryBitmap(string path)
    {
        try
        {
            return new Avalonia.Media.Imaging.Bitmap(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }
}
