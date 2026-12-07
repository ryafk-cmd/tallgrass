namespace Tallgrass.Core;

/// <summary>Task V119-5: what a Quick jump row opens. The order is the order of the groups on screen.</summary>
public enum QuickJumpKind
{
    Game,
    Page,
    Setting,
    Vault,
}

/// <summary>One thing Quick jump can open. <see cref="Key"/> is what the app needs to open it (a library file name, a page id from
/// <see cref="QuickJumpIndex.PageIds"/>, a setting id, a Vault entry id); <see cref="Detail"/> is the grey second line; <see cref="Keywords"/>
/// are searched but never shown.</summary>
public sealed record QuickJumpItem(QuickJumpKind Kind, string Key, string Title, string Detail = "", string Keywords = "");

/// <summary>A search result: the item and the positions in its title to draw bold (the letters the query matched).</summary>
public sealed record QuickJumpHit(QuickJumpItem Item, IReadOnlyList<int> Matched);

/// <summary>
/// Task V119-5: the Quick jump (Ctrl+K) search. Built once, when the overlay opens, from data already in memory: the library list, the
/// feature catalogue, the settings index and the Vault's index file. It never loads a save (JournalService.Load reads every one), so a
/// keystroke costs a few string compares. Ranking: title starts with the query, then a word of the title does, then the title contains it,
/// then every typed word is somewhere in the title, detail or keywords.
/// </summary>
public sealed class QuickJumpIndex
{
    public const int MaxRows = 8;

    /// <summary>The pages Quick jump can open, in the order they list when nothing is typed. "hub:*" are the three hubs; the rest are
    /// <see cref="FeatureCatalogue"/> ids whose home is a page of their own.</summary>
    public static readonly IReadOnlyList<string> PageIds =
    [
        "hub:home", "hub:pokemon", "hub:settings",
        "journal", "vault", "living-dex", "trainer-card", "team-builder", "event-gallery", "transfer", "screenshot-gallery", "year-in-review", "save-compare", "item-finder", "breeding-tracker", "vault-duplicates", "pokemon-compare", "box-tidy", "evolve-ready", "friendship-tracker", "ev-planner", "ball-tracker",
        "link-room", "prints", "soul-link", "run-recipes", "couch-tournament", "library-care", "profiles", "pokewalker",
    ];

    private static readonly (string Id, string Title, string Keywords)[] Hubs =
    [
        ("hub:home", "Home", "play library games continue"),
        ("hub:pokemon", "Pokémon", "collection journal vault dex trainer team"),
        ("hub:settings", "Settings", "options preferences theme"),
    ];

    /// <summary>V200-14 2.1: the 1.x hub ids keep working (hub:play is hub:home, hub:collection is hub:pokemon; step 2.7: hub:tools is
    /// hub:home, the Tools page is gone); any other id is itself.</summary>
    public static string PageId(string id) => id switch
    {
        "hub:play" => "hub:home",
        "hub:collection" => "hub:pokemon",
        "hub:tools" => "hub:home",
        _ => id,
    };

    /// <summary>The grey line under a page: where it lives ("Pokémon page"; V200-14 step 2.7 names the three hubs and a game's page).</summary>
    private static string HomeTitle(FeatureHome home) => home switch
    {
        FeatureHome.Home => "Home",
        FeatureHome.Pokemon => "Pokémon page",
        FeatureHome.Settings => "Settings page",
        FeatureHome.GamePage => "A game's page",
        _ => "Pause menu",
    };

    private readonly IReadOnlyList<QuickJumpItem> items;

    public QuickJumpIndex(IEnumerable<QuickJumpItem> items) => this.items = [.. items];

    public int Count => items.Count;

    /// <summary>Everything Quick jump knows. <paramref name="gameDetail"/> is the grey line under a game (its console); a page is left out
    /// when <paramref name="pageAvailable"/> says the app cannot open it now, and a setting when <paramref name="settingAvailable"/> says
    /// the Settings page does not offer its row (V200-25a review: a hidden row would land on "no match").</summary>
    public static QuickJumpIndex Build(
        IEnumerable<LibraryEntry> games,
        Func<LibraryEntry, string> gameDetail,
        IEnumerable<VaultEntry> vault,
        Func<string, bool>? pageAvailable = null,
        Func<string, bool>? settingAvailable = null)
    {
        var list = new List<QuickJumpItem>();
        var library = games as IReadOnlyList<LibraryEntry> ?? [.. games];
        foreach (var game in library)
        {
            list.Add(new QuickJumpItem(QuickJumpKind.Game, game.LibraryFileName, game.Title, gameDetail(game)));
        }

        foreach (var id in PageIds)
        {
            if (pageAvailable is null || pageAvailable(id))
            {
                list.Add(PageItem(id));
            }
        }

        foreach (var setting in SettingsIndex.All)
        {
            if (settingAvailable is not null && !settingAvailable(setting.Id))
            {
                continue;
            }

            var where = setting.Scope == SettingScope.PerGame && setting.Where.Length > 0
                ? setting.Where
                : "Settings, " + SettingsIndex.SectionOf(setting.Id).Title;
            list.Add(new QuickJumpItem(QuickJumpKind.Setting, setting.Id, setting.Title, where, setting.Keywords + " " + setting.Description));
        }

        foreach (var mon in vault)
        {
            var name = string.IsNullOrWhiteSpace(mon.Nickname) ? mon.SpeciesName : mon.Nickname;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var detail = $"Vault, Lv {mon.Level}" + (mon.IsShiny ? ", shiny" : "") + (string.IsNullOrWhiteSpace(mon.FromGame) ? "" : $", from {VaultService.FromGameTitle(mon.FromGame, library)}"); // V200-11: never the ROM file stem
            list.Add(new QuickJumpItem(QuickJumpKind.Vault, mon.Id, name, detail, mon.SpeciesName + " " + mon.OriginalTrainer));
        }

        return new QuickJumpIndex(list);
    }

    /// <summary>The page row for an id of <see cref="PageIds"/>. A feature's title loses its bracket ("Transfer (Pal Park...)" is "Transfer");
    /// the bracket stays searchable.</summary>
    public static QuickJumpItem PageItem(string id)
    {
        id = PageId(id);
        if (Hubs.FirstOrDefault(h => h.Id == id) is { Id: not null } hub)
        {
            return new QuickJumpItem(QuickJumpKind.Page, id, hub.Title, "Page", hub.Keywords);
        }

        var feature = FeatureCatalogue.Find(id) ?? throw new ArgumentException($"Quick jump page '{id}' is not a feature id", nameof(id));
        var open = feature.Title.IndexOf(" (", StringComparison.Ordinal);
        var title = open > 0 ? feature.Title[..open] : feature.Title;
        return new QuickJumpItem(QuickJumpKind.Page, id, title, HomeTitle(feature.Home), feature.Title);
    }

    /// <summary>The best <paramref name="max"/> items for <paramref name="query"/>, shown group by group (Games, Pages, Settings, Vault) and
    /// best first inside a group. <paramref name="only"/> keeps one group (the Tab filter). Nothing typed lists the pages, or the first games /
    /// settings / Vault Pokemon of the filter by name, so a controller can reach everything without a keyboard.</summary>
    public IReadOnlyList<QuickJumpHit> Search(string? query, QuickJumpKind? only = null, int max = MaxRows)
    {
        var text = (query ?? "").Trim();
        var pool = items.Where(i => only is null || i.Kind == only);
        if (text.Length == 0)
        {
            var open = only is null ? pool.Where(i => i.Kind == QuickJumpKind.Page) : pool.OrderBy(i => i.Title, StringComparer.OrdinalIgnoreCase);
            return [.. open.Take(max).Select(i => new QuickJumpHit(i, []))];
        }

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var scored = new List<(QuickJumpItem Item, int Score, IReadOnlyList<int> Matched)>();
        foreach (var item in pool)
        {
            if (Score(item, text, words) is { } found)
            {
                scored.Add((item, found.Score, found.Matched));
            }
        }

        return [.. scored
            .OrderBy(s => s.Score).ThenBy(s => s.Item.Kind).ThenBy(s => s.Item.Title.Length).ThenBy(s => s.Item.Title, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .OrderBy(s => s.Item.Kind).ThenBy(s => s.Score).ThenBy(s => s.Item.Title.Length).ThenBy(s => s.Item.Title, StringComparer.OrdinalIgnoreCase)
            .Select(s => new QuickJumpHit(s.Item, s.Matched))];
    }

    private static (int Score, IReadOnlyList<int> Matched)? Score(QuickJumpItem item, string text, string[] words)
    {
        var title = item.Title;
        var at = title.IndexOf(text, StringComparison.OrdinalIgnoreCase);
        if (at == 0)
        {
            return (0, Span(0, text.Length));
        }

        if (at > 0)
        {
            for (var i = at; i >= 0; i = title.IndexOf(text, i + 1, StringComparison.OrdinalIgnoreCase))
            {
                if (!char.IsLetterOrDigit(title[i - 1]))
                {
                    return (1, Span(i, text.Length));
                }
            }

            return (2, Span(at, text.Length));
        }

        var everywhere = item.Title + " " + item.Detail + " " + item.Keywords;
        if (!words.All(w => everywhere.Contains(w, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var matched = new SortedSet<int>();
        foreach (var word in words)
        {
            if (title.IndexOf(word, StringComparison.OrdinalIgnoreCase) is var w and >= 0)
            {
                matched.UnionWith(Span(w, word.Length));
            }
        }

        return (3, [.. matched]);
    }

    private static int[] Span(int start, int length) => [.. Enumerable.Range(start, length)];
}
