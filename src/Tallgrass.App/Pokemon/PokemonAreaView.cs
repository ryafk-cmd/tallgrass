using Avalonia.Controls;
using Avalonia.Layout;
using PKHeX.Core;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>V200-14 step 2.4: the Pokémon area (moved out of MainWindow unchanged): the species grid and its page counts, the Vault, Dex
/// list, Trainer card, Team builder, Event gallery, Transfer and Journal pages, and the small Pokémon pages (Balls ... Year). The XAML stays
/// in MainWindow.axaml, so the view reads the window's named controls; the window keeps one-line forwarders, its test seams and the
/// XAML click handlers.</summary>
internal sealed class PokemonAreaView
{
    private readonly MainWindow _w;

    internal PokemonAreaView(MainWindow window) => _w = window;

    /// <summary>V200-14 step 2.5: the Pokémon area's tabs in order (plans/V200-12.md section 1): each is a page of its own.</summary>
    internal static readonly (AppPage Page, string Button)[] Tabs =
        [(AppPage.Pokemon, "PokemonTabDex"), (AppPage.Vault, "PokemonTabVault"), (AppPage.TeamBuilder, "PokemonTabTeam"), (AppPage.TrainerCard, "PokemonTabTrainerCard")];

    /// <summary>The actions row (plan rows 5, 7, 10, 11, 13, 15-23): the button, the tab that shows it (null: every tab) and the Extra
    /// that gates it (null: always). Duplicates, Compare and Tidy boxes are the Vault page's own buttons.</summary>
    internal static readonly (string Button, AppPage? Tab, string? Feature, AppPage Opens)[] Actions =
    [
        ("LivingDexButton", AppPage.Pokemon, null, AppPage.LivingDex),
        ("EventGalleryButton", AppPage.Pokemon, null, AppPage.EventGallery),
        ("EvolveButton", AppPage.Pokemon, "evolve-ready", AppPage.Evolve),
        ("BallsButton", AppPage.Pokemon, "ball-tracker", AppPage.Balls),
        ("TransferButton", AppPage.Vault, null, AppPage.Transfer),
        ("BreedingButton", AppPage.TeamBuilder, "breeding-tracker", AppPage.Breeding),
        ("FriendshipButton", AppPage.TeamBuilder, "friendship-tracker", AppPage.Friendship),
        ("EvPlannerButton", AppPage.TeamBuilder, "ev-planner", AppPage.EvPlanner),
        ("JournalButton", AppPage.TrainerCard, null, AppPage.Journal),
        ("YearButton", AppPage.TrainerCard, "year-in-review", AppPage.Year),
        ("ItemFinderButton", null, "item-finder", AppPage.ItemFinder),
    ];

    /// <summary>Whether a page is one of the Pokémon tabs (no Back bar; the header shows over it).</summary>
    internal static bool IsTab(AppPage page) => Tabs.Any(t => t.Page == page);

    /// <summary>The tab last shown: Back from a Pokémon page returns to it.</summary>
    internal AppPage LastTab { get; private set; } = AppPage.Pokemon;

    /// <summary>The header over the tabs: shown on a tab only, its tab lit, the open tab's offered actions in the row.</summary>
    internal void ShowChrome(AppPage page)
    {
        var tab = IsTab(page);
        _w.PokemonHeader.IsVisible = tab;
        if (tab)
        {
            LastTab = page;
        }

        foreach (var (_, button) in Tabs)
        {
            _w.FindControl<Avalonia.Controls.Primitives.ToggleButton>(button)!.IsChecked = Tabs.First(t => t.Button == button).Page == page;
        }

        foreach (var (name, on, feature, _) in Actions)
        {
            _w.FindControl<Button>(name)!.IsVisible = (on is null || on == LastTab) && (feature is null || _w.Offered(feature));
        }
    }

    /// <summary>A tab page's own title says what the lit tab already says, so it is hidden; its one-line explanation stays.</summary>
    private static T AsTab<T>(T page) where T : Panel
    {
        if (page.Children.FirstOrDefault() is StackPanel { Children: [TextBlock title, ..] } && title.Classes.Contains("h1"))
        {
            title.IsVisible = false;
        }

        return page;
    }

    /// <summary>The library entry a journal key belongs to (null when its ROM has left the library).</summary>
    private LibraryEntry? EntryForJournalKey(string key)
    {
        var milestones = new MilestoneStore(_w._libraryRoot);
        return _w.AllEntries().FirstOrDefault(e => milestones.KeyFor(Path.Combine(_w._libraryRoot, e.LibraryFileName)) == key);
    }

    internal void OpenVault()
    {
        _w.VaultPanel.Children.Clear();
        var entries = _w.AllEntries();
        var comfort = _w.Offered("vault-editor"); // V200-6: merged into the Vault, always on
        _vaultView = new VaultView(_w._libraryRoot, entries, _w.GameOpenCheck(), AppDiagnostics.Log.Info, syncing: () => _w.Syncing,
            sprites: new SpriteImages(SpriteLibrary.ForLibrary(_w._libraryRoot, entries, SpriteLibrary.DefaultCacheRoot)), editor: comfort, filters: comfort,
            findDuplicates: comfort ? () => _w.Navigate(AppPage.Duplicates) : null,
            compareTwo: comfort ? () => _w.Navigate(AppPage.PokemonCompare) : null, ribbons: _w.Offered("ribbon-checklist"), stats: comfort,
            tidyBoxes: comfort ? () => _w.Navigate(AppPage.BoxTidy) : null, stars: comfort, moves: comfort, ability: comfort, origin: comfort, characteristic: _w.Offered("stat-characteristic"));
        _w.VaultPanel.Children.Add(AsTab(_vaultView));
    }

    internal void OpenLivingDex()
    {
        _w.LivingDexPanel.Children.Clear();
        _livingDexView = new LivingDexView(_w._libraryRoot, _w.AllEntries(), _w._livingDexLoadSave, AppDiagnostics.Log.Info, _w.Offered("dex-planner"));
        _w.LivingDexPanel.Children.Add(_livingDexView);
    }

    internal LivingDexView? _livingDexView;

    internal void OpenTrainerCard()
    {
        _w.TrainerCardPanel.Children.Clear();
        _trainerCardView = new TrainerCardView(_w._libraryRoot, _w.AllEntries());
        _w.TrainerCardPanel.Children.Add(AsTab(_trainerCardView));
    }

    internal TrainerCardView? _trainerCardView;

    internal void OpenTeamBuilder()
    {
        _w.TeamBuilderPanel.Children.Clear();
        var comfort = _w.Offered("team-report-card"); // V200-6: merged into the Team builder, always on
        var entries = _w.AllEntries();
        _teamBuilderView = new TeamBuilderView(_w._libraryRoot, entries, _w._livingDexLoadSave, reportCard: comfort, whoCanLearn: comfort, showdownImport: comfort,
            sprites: new SpriteImages(SpriteLibrary.ForLibrary(_w._libraryRoot, entries, SpriteLibrary.DefaultCacheRoot)), savePicture: comfort ? _w.SaveTeamPictureAsync : null,
            moveCoverage: comfort, speedOrder: comfort, tryMove: comfort, countModifiers: comfort, battleConditions: comfort,
            varyingPower: comfort);
        _w.TeamBuilderPanel.Children.Add(AsTab(_teamBuilderView));
    }

    internal TeamBuilderView? _teamBuilderView;

    internal void OpenEventGallery()
    {
        _w.EventGalleryPanel.Children.Clear();
        _eventGalleryView = new EventGalleryView(_w._libraryRoot, _w.AllEntries(), _w.GameOpenCheck(), _w._livingDexLoadSave, AppDiagnostics.Log.Info,
            received: _w.Offered("event-received"));
        _w.EventGalleryPanel.Children.Add(_eventGalleryView);
    }

    internal EventGalleryView? _eventGalleryView;

    internal void OpenTransfer()
    {
        _w.TransferPanel.Children.Clear();
        _transferView = new TransferView(_w._libraryRoot, _w.AllEntries(), _w.GameOpenCheck(), _w._livingDexLoadSave, AppDiagnostics.Log.Info);
        _w.TransferPanel.Children.Add(_transferView);
    }

    internal TransferView? _transferView;

    /// <summary>Task V17-4e2: the Collection hub shows the species grid; it reads the saves and the Vault each time the hub opens.</summary>
    internal void OpenCollection()
    {
        _w.CollectionGridHost.Children.Clear();
        _collectionGrid = new CollectionGridView(_w._libraryRoot, _w.AllEntries(), _w._livingDexLoadSave, AppDiagnostics.Log.Info,
            pkhexPath: () => _w.Services.Prefs.Current.PkhexPath, moveTo: MoveToVault,
            sprites: new SpriteImages(SpriteLibrary.ForLibrary(_w._libraryRoot, _w.AllEntries(), SpriteLibrary.DefaultCacheRoot)));
        _w.CollectionGridHost.Children.Add(_collectionGrid);
        HubCountsReady = RefreshHubCountsAsync(_collectionGrid);
    }

    /// <summary>Completes when the Collection hub's count lines have been filled (tests await it).</summary>
    internal Task HubCountsReady { get; private set; } = Task.CompletedTask;

    /// <summary>Task V115-13a: fills the count line under each hub card (read off the UI thread: the Journal reads saves).</summary>
    private async Task RefreshHubCountsAsync(CollectionGridView grid)
    {
        var root = _w._libraryRoot;
        var entries = _w.AllEntries();
        (int Vault, int Teams, string? Journal, int Games) counts;
        try
        {
            counts = await Task.Run(() =>
            {
                var journal = JournalService.Load(root, null, AppDiagnostics.Log.Info);
                return (VaultService.List(root, AppDiagnostics.Log.Info).Count, new TeamStore(root).List().Count,
                    CollectionHubCounts.JournalLine(journal.TotalPlayed, journal.TotalSessions), LivingDexService.Games(root, entries).Count);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the Collection hub counts could not be read", ex);
            return;
        }

        if (_w._page != AppPage.Pokemon || !ReferenceEquals(_collectionGrid, grid))
        {
            return;
        }

        SetHubCount("VaultCount", CollectionHubCounts.VaultLine(counts.Vault));
        SetHubCount("TeamBuilderCount", CollectionHubCounts.TeamsLine(counts.Teams));
        SetHubCount("JournalCount", counts.Journal);
        SetHubCount("TrainerCardCount", CollectionHubCounts.TrainerCardLine(counts.Games));
        await grid.Ready;
        if (grid.Input is { } input && ReferenceEquals(_collectionGrid, grid))
        {
            SetHubCount("LivingDexCount", CollectionHubCounts.LivingDexLine(CollectionHubCounts.DistinctSpecies(input)));
            _w.TakeDexStatusFrom(input);
        }
    }

    private readonly Dictionary<string, string> _navTips = [];

    /// <summary>LF2-6: a Pokémon page's count line is shown in its button's tooltip, under the button's own description (V200-14 step 2.5:
    /// the Vault, Team and Trainer card counts sit on their tabs).</summary>
    private void SetHubCount(string name, string? text)
    {
        var buttonName = name switch
        {
            "VaultCount" => "PokemonTabVault",
            "TeamBuilderCount" => "PokemonTabTeam",
            "TrainerCardCount" => "PokemonTabTrainerCard",
            _ => name.Replace("Count", "Button"),
        };
        if (_w.FindControl<Button>(buttonName) is not { } button)
        {
            return;
        }

        if (!_navTips.TryGetValue(button.Name!, out var basic))
        {
            basic = ToolTip.GetTip(button) as string ?? "";
            _navTips[button.Name!] = basic;
        }

        ToolTip.SetTip(button, string.IsNullOrEmpty(text) ? basic : basic.Length == 0 ? text : basic + Environment.NewLine + text);
        _navCounts[name] = text ?? "";
    }

    private readonly Dictionary<string, string> _navCounts = [];

    /// <summary>The count line last set for a Collection page ("LivingDexCount", "VaultCount", ...); tests read it.</summary>
    internal string NavCount(string name) => _navCounts.GetValueOrDefault(name, "");

    /// <summary>Task V17-4e3: Collection's Move to button. Opens the Vault, on the game that holds the Pokemon when it is in a save.</summary>
    internal void MoveToVault(DexHolding holding)
    {
        _w.Navigate(AppPage.Vault);
        if (holding.VaultFile is null)
        {
            _vaultView?.PickGameByTitle(holding.Where);
        }
    }

    /// <summary>LF3-7: the Game page's Open in Vault shows the Vault with that game's save already picked.</summary>
    internal void OpenVaultFor(LibraryEntry game)
    {
        _w.Navigate(AppPage.Vault);
        _vaultView?.PickGameByFile(game.LibraryFileName);
    }

    internal CollectionGridView? _collectionGrid;

    internal VaultView? _vaultView;

    private int _journalBuild;

    /// <summary>Test-only: completes once the Journal page shows its content (it reads every game's journal off the UI thread).</summary>
    internal Task JournalReady { get; private set; } = Task.CompletedTask;

    /// <summary>V200-14 step 2.3: the game whose page opened the Journal ("Journal" on its Overview tab): named in the header, its hours first.</summary>
    internal LibraryEntry? _journalFor;

    internal void BuildJournal(LibraryEntry? game = null)
    {
        _journalFor = game;
        _w.JournalPanel.Children.Clear();
        _w.JournalPanel.Children.Add(Ui.Loading("Loading..."));
        _w.JournalPanel.Children.Add(Ui.WithMargin(Tallgrass.App.Theme.Skeleton.Lines(5), 0, 8, 0, 0));
        JournalReady = BuildJournalAsync();
    }

    private async Task BuildJournalAsync()
    {
        var ticket = ++_journalBuild;
        JournalPageModel page;
        try
        {
            var now = DateTimeOffset.Now;
            var root = _w._libraryRoot;
            var battles = _w.ReadPrefs().BattleRecapOn;
            page = await Task.Run(() => JournalService.LoadPage(root, now, AppDiagnostics.Log.Info, battles: battles));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException or InvalidOperationException)
        {
            AppDiagnostics.Log.Error("the journal could not be read", ex);
            page = new JournalPageModel(true, "The journal could not be read. Your saves and games are untouched.", [], [], [], []);
        }

        if (ticket != _journalBuild || !_w.JournalPanel.IsVisible)
        {
            return; // closed or reopened while it was loading
        }

        _w.JournalPanel.Children.Clear();
        _w.JournalPanel.Children.Add(Ui.PageHeader("Journal", _journalFor is { } forGame ? $"{forGame.Title} first, then every game you played." : null));
        if (page.Empty)
        {
            // LF3-3: a journal with nothing played is a preview of the filled page (the names are the page's own sections); a read error stays a plain note.
            _w.JournalPanel.Children.Add(page.Headline == JournalPageModel.EmptyText
                ? Ui.EmptyPreview("Notebook", "Your journey starts here", page.Headline, "What the journal will show",
                    ["Sessions recorded", "Current and longest streak", "Badges you earn from play", "Hours per game", "The last 14 days", "Timeline"],
                    "Go to Home", Ui.GoToPage(AppPage.Home))
                : Ui.EmptyNote("Notebook", page.Headline));
            return;
        }

        // LF3-1a: the headline sits under the header; the stats are equal tiles below it, "Name: value" split into a number and a label.
        _w.JournalPanel.Children.Add(Ui.WithMargin(Ui.H2(page.Headline), 0, 8, 0, 0));
        var tiles = new List<Control>();
        foreach (var stat in page.Stats)
        {
            var split = stat.IndexOf(": ", StringComparison.Ordinal);
            var value = split > 0 ? stat[(split + 2)..] : stat;
            tiles.Add(Ui.StatTile(value, split > 0 ? stat[..split] : null, word: !value.Any(char.IsAsciiDigit))); // V163-3: "not recorded", "no play"
        }

        _w.JournalPanel.Children.Add(Ui.StatRow([.. tiles]));
        if (page.Badges is { Count: > 0 } badges)
        {
            _w.JournalPanel.Children.Add(JournalBadgesView.Build(badges));
        }

        var perGame = new List<Control>();
        var groups = page.Groups;
        if (_journalFor is { } first)
        {
            var key = new MilestoneStore(_w._libraryRoot).KeyFor(Path.Combine(_w._libraryRoot, first.LibraryFileName));
            groups = [.. groups.OrderBy(g => g.Games.Any(l => l.GameId == key) ? 0 : 1)]; // stable: the rest keep their order
        }

        foreach (var group in groups)
        {
            if (group.ShowHeading)
            {
                perGame.Add(Ui.WithMargin(Ui.Strong(group.Heading), 0, 6, 0, 0));
            }

            foreach (var game in group.Games)
            {
                var line = Ui.SmallWrapped(game.Label + ": " + game.Detail, VerticalAlignment.Center);
                var entry = game.GameId is null ? null : EntryForJournalKey(game.GameId);
                if (entry is null)
                {
                    line.Margin = new Avalonia.Thickness(12, 0, 0, 0);
                    perGame.Add(line);
                    continue;
                }

                // Task V15-3: a game still in the library gets a "Journey card" button on its journal line.
                var status = Ui.WithMargin(Ui.StatusLine(), 12, 0, 0, 0);
                var button = Ui.CompactButton("Journey card");
                button.VerticalAlignment = VerticalAlignment.Center;
                button.Click += (_, _) => CrashNet.SafeAsync(async () =>
                {
                    status.Text = await _w.CreateJourneyCardAsync(entry);
                    status.IsVisible = true;
                });
                line.Margin = new Avalonia.Thickness(12, 0, 0, 0);
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
                row.Children.Add(line);
                Grid.SetColumn(button, 1);
                row.Children.Add(button);
                perGame.Add(row);
                perGame.Add(status);
            }
        }

        _w.JournalPanel.Children.Add(Ui.PageSection("Hours per game", [.. perGame]));

        var dayRows = new List<Control>();
        foreach (var day in page.Days)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(Ui.WithWidth(Ui.Small(day.Label), 90));
            row.Children.Add(new Border { Width = Math.Max(day.Fraction * 240, day.Fraction > 0 ? 2 : 0), Height = 8, Classes = { "bar" }, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(Ui.Text(day.Hours, "small", "muted"));
            dayRows.Add(row);
        }

        _w.JournalPanel.Children.Add(Ui.PageSection("Last " + page.Days.Count + " days", [.. dayRows]));
        if (page.Battles.Count > 0)
        {
            // V136-5: newest first; the faint note ("2 fainted") sits under the line so a Nuzlocke player sees the cost at a glance.
            _w.JournalPanel.Children.Add(Ui.PageSection("Battles", [.. page.Battles.Select(BattleRow)]));
        }

        _w.JournalPanel.Children.Add(Ui.PageSection("Timeline", [.. page.Timeline.Select(line => (Control)Ui.SmallWrapped(line))]));
    }

    private static Control BattleRow(JournalBattleLine line)
    {
        var row = new StackPanel { Spacing = 4, Name = "JournalBattleRow" };
        row.Children.Add(Ui.SmallWrapped(line.Text));
        if (line.Note.Length > 0)
        {
            row.Children.Add(Ui.Text(line.Note, "tiny", "muted"));
        }

        return row;
    }

    // ---- Balls ----
    internal BallsView? _ballsView;

    internal void OpenBalls()
    {
        _w.BallsPanel.Children.Clear();
        var root = _w._libraryRoot;
        var entries = _w.AllEntries();
        var loadSave = _w._livingDexLoadSave;
        _ballsView = new BallsView(_w.BallsSource
            ?? (() => (TeamPool.Load(root, entries, loadSave, AppDiagnostics.Log.Info), m => TeamPool.Pokemon(root, m))),
            _w.BreedingSprites ?? new SpriteImages(SpriteLibrary.ForLibrary(root, entries, SpriteLibrary.DefaultCacheRoot)));
        _w.BallsPanel.Children.Add(_ballsView);
    }

    // ---- BoxTidy ----
    internal BoxTidyView? _boxTidyView;

    internal void OpenBoxTidy()
    {
        _w.BoxTidyPanel.Children.Clear();
        var entries = _w.AllEntries();
        _boxTidyView = new BoxTidyView(_w._libraryRoot, entries, _w.GameOpenCheck(), _w._livingDexLoadSave, AppDiagnostics.Log.Info,
            _w.BreedingSprites ?? new SpriteImages(SpriteLibrary.ForLibrary(_w._libraryRoot, entries, SpriteLibrary.DefaultCacheRoot)));
        _w.BoxTidyPanel.Children.Add(_boxTidyView);
    }

    // ---- Breeding ----
    internal BreedingView? _breedingView;

    internal void OpenBreeding()
    {
        _w.BreedingPanel.Children.Clear();
        var root = _w._libraryRoot;
        var entries = _w.AllEntries();
        var loadSave = _w._livingDexLoadSave;
        _breedingView = new BreedingView(root, _w.BreedingSource
            ?? (() => (TeamPool.Load(root, entries, loadSave, AppDiagnostics.Log.Info), m => TeamPool.Pokemon(root, m))),
            _w.BreedingSprites ?? new SpriteImages(SpriteLibrary.ForLibrary(root, entries, SpriteLibrary.DefaultCacheRoot)),
            _w.DaycareSource ?? (() => [.. DaycareReader.ReadLibrary(root, entries).Select(g => (g.Entry.Title, g.Report))]),
            _w.BreedingGames ?? PairFinderGames(entries));
        _w.BreedingPanel.Children.Add(_breedingView);
    }

    /// <summary>V146-4b: official Gen 3 to 7 games the pair finder covers (3DS added in V147-5), then 3DS games it cannot name, which it names as
    /// not covered; one per title.</summary>
    private static List<(string Title, GameVersion? Version)> PairFinderGames(IEnumerable<LibraryEntry> entries)
    {
        var official = entries.Where(e => !e.IsHack).ToList();
        var covered = official.Select(e => (e.Title, Version: DexPlanner.VersionOf(e) ?? DexPlanner.ThreeDsVersionOf(e)))
            .Where(g => g.Version is { } v && BreedingRules.For(v) is not null);
        var later = official.Where(e => e.System == GameSystem.Nintendo3DS).Select(e => (e.Title, Version: (GameVersion?)null));
        return [.. covered.Concat(later).DistinctBy(g => g.Title, StringComparer.OrdinalIgnoreCase)];
    }

    // ---- Compare ----
    internal CompareView? _compareView;

    private (string Left, string Right)? _compareKeys;

    /// <summary>Opens the page with two Pokemon (by <see cref="TeamPoolMon.Key"/>) already picked: the duplicate finder's Compare button.</summary>
    internal void OpenCompareWith(string leftKey, string rightKey)
    {
        _compareKeys = (leftKey, rightKey);
        _w.Navigate(AppPage.PokemonCompare);
    }

    internal void OpenCompare()
    {
        _w.PokemonComparePanel.Children.Clear();
        var root = _w._libraryRoot;
        var entries = _w.AllEntries();
        var loadSave = _w._livingDexLoadSave;
        var keys = _compareKeys;
        _compareKeys = null;
        _compareView = new CompareView(_w.CompareSource
            ?? (() => (TeamPool.Load(root, entries, loadSave, AppDiagnostics.Log.Info), m => TeamPool.Pokemon(root, m))),
            _w.BreedingSprites ?? new SpriteImages(SpriteLibrary.ForLibrary(root, entries, SpriteLibrary.DefaultCacheRoot)),
            keys?.Left, keys?.Right);
        _w.PokemonComparePanel.Children.Add(_compareView);
    }

    // ---- Duplicates ----
    internal DuplicatesView? _duplicatesView;

    internal void OpenDuplicates()
    {
        _w.DuplicatesPanel.Children.Clear();
        var root = _w._libraryRoot;
        var entries = _w.AllEntries();
        var loadSave = _w._livingDexLoadSave;
        _duplicatesView = new DuplicatesView(_w.DuplicatesSource
            ?? (() => (TeamPool.Load(root, entries, loadSave, AppDiagnostics.Log.Info), m => TeamPool.Pokemon(root, m))),
            _w.BreedingSprites ?? new SpriteImages(SpriteLibrary.ForLibrary(root, entries, SpriteLibrary.DefaultCacheRoot)),
            _w.Offered("pokemon-compare") ? OpenCompareWith : null);
        _w.DuplicatesPanel.Children.Add(_duplicatesView);
    }

    // ---- EvPlanner ----
    internal EvPlannerView? _evPlannerView;

    internal void OpenEvPlanner()
    {
        _w.EvPlannerPanel.Children.Clear();
        var root = _w._libraryRoot;
        var entries = _w.AllEntries();
        var loadSave = _w._livingDexLoadSave;
        _evPlannerView = new EvPlannerView(_w.EvPlannerSource
            ?? (() => (TeamPool.Load(root, entries, loadSave, AppDiagnostics.Log.Info), m => TeamPool.Pokemon(root, m), (m, pk) => GameOf(entries, m, pk))),
            _w.BreedingSprites ?? new SpriteImages(SpriteLibrary.ForLibrary(root, entries, SpriteLibrary.DefaultCacheRoot)));
        _w.EvPlannerPanel.Children.Add(_evPlannerView);
    }

    /// <summary>The game a Pokemon is trained in: its save's game (the library entry the holding names), or a Vault file's own game.</summary>
    private static GameVersion? GameOf(IEnumerable<LibraryEntry> entries, TeamPoolMon mon, PKM pk)
    {
        if (mon.Holding.VaultFile is not null)
        {
            var v = (GameVersion)pk.Version;
            return v is GameVersion.Any or GameVersion.Invalid ? null : v;
        }

        return entries.FirstOrDefault(e => e.Title == mon.Holding.Where) is { } entry ? DexPlanner.VersionOf(entry) : null;
    }

    // ---- Evolve ----
    internal EvolveView? _evolveView;

    internal void OpenEvolve()
    {
        _w.EvolvePanel.Children.Clear();
        var root = _w._libraryRoot;
        var entries = _w.AllEntries();
        var loadSave = _w._livingDexLoadSave;
        _evolveView = new EvolveView(_w.EvolveSource
            ?? (() => (TeamPool.Load(root, entries, loadSave, AppDiagnostics.Log.Info), m => TeamPool.Pokemon(root, m))),
            _w.BreedingSprites ?? new SpriteImages(SpriteLibrary.ForLibrary(root, entries, SpriteLibrary.DefaultCacheRoot)));
        _w.EvolvePanel.Children.Add(_evolveView);
    }

    // ---- Friendship ----
    internal FriendshipView? _friendshipView;

    internal void OpenFriendship()
    {
        _w.FriendshipPanel.Children.Clear();
        var root = _w._libraryRoot;
        var entries = _w.AllEntries();
        var loadSave = _w._livingDexLoadSave;
        _friendshipView = new FriendshipView(_w.FriendshipSource
            ?? (() => (TeamPool.Load(root, entries, loadSave, AppDiagnostics.Log.Info), m => TeamPool.Pokemon(root, m))),
            _w.BreedingSprites ?? new SpriteImages(SpriteLibrary.ForLibrary(root, entries, SpriteLibrary.DefaultCacheRoot)));
        _w.FriendshipPanel.Children.Add(_friendshipView);
    }

    // ---- ItemFinder ----
    private ItemFinderIndex? _itemFinderIndex;

    internal ItemFinderView? _itemFinderView;

    internal void OpenItemFinder()
    {
        _w.ItemFinderPanel.Children.Clear();
        var entries = _w.AllEntries();
        var root = _w._libraryRoot;
        _itemFinderIndex ??= new ItemFinderIndex(_w.ItemFinderLoad);
        _itemFinderView = new ItemFinderView(_itemFinderIndex, _w.ItemFinderSources ?? (() => ItemFinder.Sources(root, entries)));
        _w.ItemFinderPanel.Children.Add(_itemFinderView);
    }

    // ---- SaveCompare ----
    internal SaveCompareView? _saveCompareView;

    internal void OpenSaveCompare()
    {
        _w.SaveComparePanel.Children.Clear();
        _saveCompareView = new SaveCompareView(_w._libraryRoot, _w.AllEntries(), _w.SaveCompareReader);
        _w.SaveComparePanel.Children.Add(_saveCompareView);
    }

    // ---- Year ----
    internal YearView? _yearView;

    /// <summary>The seeded model when a test set one; otherwise the real read, on a background thread (it opens every save).</summary>
    private Task<YearInReviewModel> LoadYearAsync(YearPeriodKind kind) =>
        _w.YearModelLoader is { } seeded
            ? Task.FromResult(seeded(kind))
            : Task.Run(() => YearInReview.Load(_w._libraryRoot, kind, log: AppDiagnostics.Log.Info));

    internal void OpenYear()
    {
        _w.YearPanel.Children.Clear();
        _yearView = new YearView(LoadYearAsync, SaveYearCardAsync);
        _w.YearPanel.Children.Add(_yearView);
    }

    /// <summary>Asks for a folder (default Pictures\Tallgrass), writes the card there (never over an older one) and shows it in Explorer.</summary>
    private async Task<string> SaveYearCardAsync(byte[] png, string fileName)
    {
        var folder = await _w.PickCardFolderAsync("Where should the year in review picture go?");
        if (folder is null)
        {
            return "No picture saved: no folder chosen.";
        }

        var path = YearCardRenderer.WriteCard(png, folder, fileName);
        _w.RevealFile(path);
        return $"Saved to {path}";
    }
}
