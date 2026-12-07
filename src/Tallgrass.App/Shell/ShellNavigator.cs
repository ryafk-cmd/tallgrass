using Avalonia.Controls;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>V200-13 step 1.4: the page table and the one way to move between pages. Each <see cref="AppPage"/> has one row: its parent
/// hub, whether it is a Comfort-only page (and which Extra gates it), the panels that show it, what is dropped when it is left and what
/// it builds when it opens. The window supplies the rows and an <see cref="IHost"/> for the steps that are its own (scroll memory, the
/// fade, the bar and Back button, the game view); the order of the steps is the order Navigate always had.</summary>
internal sealed class ShellNavigator
{
    /// <summary>The window side of a page change.</summary>
    internal interface IHost
    {
        /// <summary>False keeps the current page (a backup or restore is still running on it).</summary>
        bool CanLeave(AppPage leaving, AppPage page);

        /// <summary>Before <see cref="Current"/> changes (the leaving page's scroll position is remembered here).</summary>
        void Leaving(AppPage leaving, AppPage page);

        /// <summary>After <see cref="Current"/> changes and before any panel is shown (dex line, fade, accent, scroll).</summary>
        void Entering(AppPage leaving, AppPage page);

        /// <summary>After the page's panels are shown: the entry buttons, the bar, the Back button and the game view.</summary>
        void ShowChrome(AppPage leaving, AppPage page, AppPage hub);

        /// <summary>Whether an Extra is on (Comfort-only pages open only while theirs is).</summary>
        bool Offered(string featureId);
    }

    /// <summary>One page: the panels it shows, what it drops when left and what it builds when opened (given the page it came from).</summary>
    internal sealed record Row(AppPage Page, Control[] Panels, Action? ClearOnLeave = null, Action<AppPage>? Open = null);

    /// <summary>The static half of the table: parent hub, Comfort-only, and the Extra that gates opening the page (null = always).</summary>
    internal static readonly IReadOnlyDictionary<AppPage, (AppPage Parent, bool ComfortOnly, string? Gate)> Pages =
        new Dictionary<AppPage, (AppPage, bool, string?)>
        {
            [AppPage.Home] = (AppPage.Home, false, null),
            [AppPage.Pokemon] = (AppPage.Pokemon, false, null),
            [AppPage.Settings] = (AppPage.Settings, false, null),
            [AppPage.Journal] = (AppPage.Pokemon, false, null),
            [AppPage.Vault] = (AppPage.Pokemon, false, null),
            [AppPage.LivingDex] = (AppPage.Pokemon, false, null),
            [AppPage.TrainerCard] = (AppPage.Pokemon, false, null),
            [AppPage.TeamBuilder] = (AppPage.Pokemon, false, null),
            [AppPage.EventGallery] = (AppPage.Pokemon, false, null),
            [AppPage.Transfer] = (AppPage.Pokemon, false, null),
            [AppPage.Screenshots] = (AppPage.Pokemon, false, null),
            [AppPage.Year] = (AppPage.Pokemon, true, "year-in-review"),
            [AppPage.SaveCompare] = (AppPage.Pokemon, true, null),
            [AppPage.ItemFinder] = (AppPage.Pokemon, true, null),
            [AppPage.Breeding] = (AppPage.Pokemon, true, null),
            [AppPage.Duplicates] = (AppPage.Pokemon, true, null),
            [AppPage.PokemonCompare] = (AppPage.Pokemon, true, null),
            [AppPage.BoxTidy] = (AppPage.Pokemon, true, null),
            [AppPage.Evolve] = (AppPage.Pokemon, true, null),
            [AppPage.Friendship] = (AppPage.Pokemon, true, null),
            [AppPage.EvPlanner] = (AppPage.Pokemon, true, null),
            [AppPage.Balls] = (AppPage.Pokemon, true, null),
            // V200-14 step 2.7: the Tools page is gone; these open from a game page (Back returns to it), else their parent is Home.
            [AppPage.LinkRoom] = (AppPage.Home, false, null),
            [AppPage.Prints] = (AppPage.Home, false, null),
            [AppPage.SoulLink] = (AppPage.Home, false, null),
            [AppPage.RunRecipes] = (AppPage.Home, true, "run-recipes"),
            [AppPage.Tournament] = (AppPage.Home, true, "couch-tournament"),
            [AppPage.LibraryCare] = (AppPage.Settings, false, null), // V200-14 step 2.6: Settings > Library and saves rows
            [AppPage.Profiles] = (AppPage.Settings, false, null),
            [AppPage.Pokewalker] = (AppPage.Home, false, null),
            [AppPage.NuzlockeRun] = (AppPage.Home, false, null), // V200-32: opens from a game page only
        };

    private readonly IHost _host;
    private readonly Dictionary<AppPage, Row> _rows;

    public ShellNavigator(IHost host, IEnumerable<Row> rows)
    {
        _host = host;
        _rows = rows.ToDictionary(r => r.Page);
        var missing = Pages.Keys.Where(p => !_rows.ContainsKey(p)).ToList();
        if (missing.Count > 0)
        {
            throw new ArgumentException("No row for " + string.Join(", ", missing), nameof(rows));
        }
    }

    /// <summary>The page on screen (Home first).</summary>
    public AppPage Current { get; private set; } = AppPage.Home;

    /// <summary>The window's rows (tests).</summary>
    internal IReadOnlyCollection<Row> Rows => _rows.Values;

    /// <summary>The hub a page sits under; a hub is its own.</summary>
    public static AppPage HubOf(AppPage page) => Pages.TryGetValue(page, out var row) ? row.Parent : page;

    /// <summary>Comfort pages a Classic player never opens; Navigate and Quick jump share this list (V144-1).</summary>
    public static bool ComfortOnly(AppPage page) => Pages.TryGetValue(page, out var row) && row.ComfortOnly;

    /// <summary>Task V200-6: the Comfort-only pages that are now Extras stay closed while their Extra is off; the rest are always on.</summary>
    public bool PageOffered(AppPage page) => Pages[page].Gate is not { } gate || _host.Offered(gate);

    /// <summary>V200-14 step 2.3: the sub-pages whose parent is the Game hub they were opened from (plans/V200-12.md section 1, rows 5,
    /// 11, 12, 14, 24-28, 31). Opened from a game page, Back returns to that game; opened elsewhere they keep the parent above (Pokémon
    /// for rows 5, 11, 12, 14; Home for the rest since the Tools page went in step 2.7).</summary>
    internal static readonly IReadOnlySet<AppPage> GameHubPages = new HashSet<AppPage>
    {
        AppPage.Journal, AppPage.Transfer, AppPage.Screenshots, AppPage.SaveCompare, AppPage.LinkRoom, AppPage.Prints, AppPage.SoulLink,
        AppPage.RunRecipes, AppPage.Tournament, AppPage.Pokewalker, AppPage.NuzlockeRun,
    };

    /// <summary>Whether a page is one of the Game hub's sub-pages.</summary>
    public static bool UnderGameHub(AppPage page) => GameHubPages.Contains(page);

    /// <summary>The game whose page opened the current sub-page (null when it was not opened from a game page). Moving between the Game
    /// hub's own sub-pages keeps it (Link Room to Tournament); any other page drops it.</summary>
    public LibraryEntry? HubGame { get; private set; }

    /// <summary>Where Back goes from a page: the game page it was opened from (Home shows it), else the page's hub.</summary>
    public AppPage BackOf(AppPage page) => HubGame is not null && UnderGameHub(page) ? AppPage.Home : HubOf(page);

    /// <summary>Where a request for a page lands: a Comfort-only page that is not offered falls back to its hub (a Classic player never
    /// lands there from a stale link or quick jump). V200-14 (migration table, "Comfort-page fallback"): a Game hub sub-page falls back to
    /// Home, which shows the game page it came from when there is one.</summary>
    public AppPage Resolve(AppPage page) => ComfortOnly(page) && !PageOffered(page) ? (UnderGameHub(page) ? AppPage.Home : HubOf(page)) : page;

    /// <summary>V200-14 step 2.3: opens a Game hub sub-page for <paramref name="game"/> (a contextual action on its page).</summary>
    public void OpenFromGame(LibraryEntry game, AppPage page) => Navigate(page, game);

    /// <summary>Moves to a page: shows its panels (and only its panels), lights its hub in the bar, and builds what the page needs.
    /// Pages under a hub get a Back button that returns to the hub; the bar itself never changes.</summary>
    public void Navigate(AppPage page) => Navigate(page, null);

    private void Navigate(AppPage page, LibraryEntry? game)
    {
        page = Resolve(page);
        var leaving = Current;
        if (!_host.CanLeave(leaving, page))
        {
            return;
        }

        HubGame = game ?? (UnderGameHub(page) && UnderGameHub(leaving) ? HubGame : null);
        _host.Leaving(leaving, page);
        Current = page;
        _host.Entering(leaving, page);
        if (leaving != page)
        {
            _rows[leaving].ClearOnLeave?.Invoke();
        }

        foreach (var row in _rows.Values)
        {
            foreach (var panel in row.Panels)
            {
                panel.IsVisible = row.Page == page;
            }
        }

        _host.ShowChrome(leaving, page, BackOf(page));
        _rows[page].Open?.Invoke(leaving);
    }
}
