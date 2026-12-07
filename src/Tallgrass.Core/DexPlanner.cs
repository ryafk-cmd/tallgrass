using System.Collections.Concurrent;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>How a game of the library can supply a missing Pokemon. Shown only on request (the planner's "Show how"): it spoils where to
/// look. <see cref="Hidden"/> is what every entry carries until the caller asks for the reasons.</summary>
public enum DexReason
{
    /// <summary>The reasons were not requested.</summary>
    Hidden,

    /// <summary>A game in the library has it (or what it evolves from) in the wild, as a gift or in a trade, in every version of its set.</summary>
    Native,

    /// <summary>A game in the library has it, but a sibling version of that game does not (Red/Blue, FireRed/LeafGreen, Diamond/Pearl ...).</summary>
    VersionExclusive,

    /// <summary>It only evolves by trade: a game in the library has the Pokemon it evolves from, the trade is yours to make.</summary>
    TradeEvolution,

    /// <summary>Only your Gen 3 game has it; a later game of the library gets it through Pal Park (3 to 4, chained on to 5 by Poke Transfer).</summary>
    PalPark,

    /// <summary>Only your Gen 4 game has it; your Gen 5 game gets it through Poke Transfer.</summary>
    PokeTransfer,

    /// <summary>No game in the library has it.</summary>
    None,
}

/// <summary>One game of the library as the planner needs it: the title the page shows and the official version it is.</summary>
public sealed record DexPlannerGame(string Title, GameVersion Version);

/// <summary>What the library can do about one missing Pokemon. <see cref="Games"/> are the titles that can supply it (empty when none);
/// <see cref="Reason"/> and <see cref="Elsewhere"/> (official games that would supply it, not in the library) are filled only when the plan
/// was asked to reveal how. <see cref="NeedsTrade"/> is true for a species that only evolves by trade from one the library can supply.</summary>
public sealed record DexSupply(int Species, string Name, DexState State, IReadOnlyList<string> Games, DexReason Reason, IReadOnlyList<string> Elsewhere,
    bool NeedsTrade);

/// <summary>The four tiles of the planner. <see cref="CanSupply"/> + <see cref="NeedTrade"/> + <see cref="NoGame"/> = <see cref="Missing"/>.
/// Counts are the same whether or not the reasons are revealed.</summary>
public sealed record DexPlanCounts(int Missing, int CanSupply, int NeedTrade, int NoGame);

/// <summary>The Pokemon one game should be played for: every supplied species goes to exactly one game, the game that helps most first.</summary>
public sealed record DexGameGroup(string Game, IReadOnlyList<int> Species);

public sealed record DexPlan(DexScope Scope, bool RevealedHow, DexPlanCounts Counts, IReadOnlyList<DexSupply> Supplies, IReadOnlyList<DexGameGroup> Groups);

/// <summary>Task V121-3: the Dex planner. For each Pokemon the Living Dex lacks, says which games of the library can supply it, from PKHeX's
/// own encounter data (wild, static, in-game gift and in-game trade; eggs and event gifts do not count: an egg needs a parent you do not
/// have). Pure and offline: no save is opened and nothing is written. Spoiler-safe by default: reasons and "elsewhere" stay hidden.
/// Pal Park and Poke Transfer (task V15-5) mark a species only an older game of the library has, when a later game could receive it.
/// The Pal Park HM rule and the Poke Transfer held-item rule are not checked here (UNVERIFIED, knowledge/save-formats.md).</summary>
public static class DexPlanner
{
    private static readonly (GameVersion Version, string Name)[] Official =
    [
        (GameVersion.RD, "Red"), (GameVersion.GN, "Blue"), (GameVersion.YW, "Yellow"),
        (GameVersion.GD, "Gold"), (GameVersion.SI, "Silver"), (GameVersion.C, "Crystal"),
        (GameVersion.R, "Ruby"), (GameVersion.S, "Sapphire"), (GameVersion.E, "Emerald"), (GameVersion.FR, "FireRed"), (GameVersion.LG, "LeafGreen"),
        (GameVersion.D, "Diamond"), (GameVersion.P, "Pearl"), (GameVersion.Pt, "Platinum"), (GameVersion.HG, "HeartGold"), (GameVersion.SS, "SoulSilver"),
        (GameVersion.B, "Black"), (GameVersion.W, "White"), (GameVersion.B2, "Black 2"), (GameVersion.W2, "White 2"),
    ];

    /// <summary>Versions that share most of their Pokemon; a species one of them lacks is a version exclusive.</summary>
    private static readonly GameVersion[][] Pairs =
    [
        [GameVersion.RD, GameVersion.GN, GameVersion.YW], [GameVersion.GD, GameVersion.SI, GameVersion.C],
        [GameVersion.R, GameVersion.S, GameVersion.E], [GameVersion.FR, GameVersion.LG],
        [GameVersion.D, GameVersion.P, GameVersion.Pt], [GameVersion.HG, GameVersion.SS],
        [GameVersion.B, GameVersion.W], [GameVersion.B2, GameVersion.W2],
    ];

    private static readonly Lazy<HashSet<int>> TradeOnly = new(BuildTradeOnly);

    private static readonly ConcurrentDictionary<(int Species, GameVersion Version), Source> Cache = new();

    /// <summary>What one version offers for one species: <see cref="Any"/> = it or something it evolves from can be had; <see cref="Direct"/> = the
    /// species itself can be had.</summary>
    private readonly record struct Source(bool Any, bool Direct);

    /// <summary>Species whose only way to evolve is a trade (alone, holding an item, or for a given species).</summary>
    private static HashSet<int> BuildTradeOnly()
    {
        var last = LivingDex.Scopes[^1].Last;
        var tree = EvolutionTree.GetEvolutionTree(EntityContext.Gen5);
        var trade = new HashSet<int>();
        var other = new HashSet<int>();
        for (var from = 1; from <= last; from++)
        {
            foreach (var m in tree.Forward.GetForward((ushort)from, 0).Span)
            {
                if (m.Species is 0 || m.Species > last)
                {
                    continue;
                }

                (m.Method.ToString().StartsWith("Trade", StringComparison.Ordinal) ? trade : other).Add(m.Species);
            }
        }

        trade.ExceptWith(other);
        return trade;
    }

    /// <summary>V147-5: the version of an official 3DS game by the first 3 letters of its product code (Catalogue.cs: X EKJ, Y EK2, OR ECR,
    /// AS ECL, Sun BND, Moon BNE, Ultra Sun A2A, Ultra Moon A2B), else null. Kept apart from <see cref="VersionOf"/>, whose callers expect Gen 1-5.</summary>
    public static GameVersion? ThreeDsVersionOf(LibraryEntry entry) =>
        entry.IsHack || entry.System != GameSystem.Nintendo3DS || entry.GameCode.Length < 3 ? null : entry.GameCode[..3].ToUpperInvariant() switch
        {
            "EKJ" => GameVersion.X, "EK2" => GameVersion.Y, "ECR" => GameVersion.OR, "ECL" => GameVersion.AS,
            "BND" => GameVersion.SN, "BNE" => GameVersion.MN, "A2A" => GameVersion.US, "A2B" => GameVersion.UM,
            _ => null,
        };

    /// <summary>The official version of a library game, or null for a hack, a 3DS game or anything not recognised. Gen 3 to 5 go by game
    /// code, Game Boy games by the header title (Blue = PKHeX's Green, which has the international Blue's wild Pokemon).</summary>
    public static GameVersion? VersionOf(LibraryEntry entry)
    {
        if (entry.IsHack)
        {
            return null;
        }

        var code = entry.GameCode.Length >= 3 ? entry.GameCode[..3].ToUpperInvariant() : "";
        GameVersion? byCode = code switch
        {
            "AXV" => GameVersion.R, "AXP" => GameVersion.S, "BPE" => GameVersion.E, "BPR" => GameVersion.FR, "BPG" => GameVersion.LG,
            "ADA" => GameVersion.D, "APA" => GameVersion.P, "CPU" => GameVersion.Pt, "IPK" => GameVersion.HG, "IPG" => GameVersion.SS,
            "IRB" => GameVersion.B, "IRA" => GameVersion.W, "IRE" => GameVersion.B2, "IRD" => GameVersion.W2,
            _ => null,
        };
        if (byCode is not null || entry.System is not (GameSystem.GameBoy or GameSystem.GameBoyColor))
        {
            return byCode;
        }

        var t = (entry.Title + " " + entry.GameCode).ToUpperInvariant();
        return t.Contains("YELLOW", StringComparison.Ordinal) ? GameVersion.YW
            : t.Contains("RED", StringComparison.Ordinal) ? GameVersion.RD
            : t.Contains("BLUE", StringComparison.Ordinal) ? GameVersion.GN
            : t.Contains("CRYSTAL", StringComparison.Ordinal) ? GameVersion.C
            : t.Contains("GOLD", StringComparison.Ordinal) || t.Contains("GLD", StringComparison.Ordinal) ? GameVersion.GD
            : t.Contains("SILVER", StringComparison.Ordinal) || t.Contains("SLV", StringComparison.Ordinal) ? GameVersion.SI
            : null;
    }

    /// <summary>The planner's games from library entries (official Game Boy to DS dumps only), one per title.</summary>
    public static IReadOnlyList<DexPlannerGame> Games(IEnumerable<LibraryEntry> entries) =>
    [
        .. entries
            .Select(e => (e.Title, Version: VersionOf(e)))
            .Where(g => g.Version is not null)
            .DistinctBy(g => g.Title, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)
            .Select(g => new DexPlannerGame(g.Title, g.Version!.Value)),
    ];

    /// <summary>The plan for the species the Living Dex lacks in <paramref name="scope"/> (National when null). The filters are the Living Dex's own.
    /// <paramref name="superseded"/> (checked per missing Pokemon) stops a plan a newer request has replaced. With <paramref name="revealHow"/> false (the default) the reasons and the elsewhere lists are left out.</summary>
    public static DexPlan Plan(LivingDexInput input, IReadOnlyList<DexPlannerGame> games, DexScope? scope = null, bool shinyOnly = false, bool legalOnly = false,
        bool revealHow = false, Func<bool>? superseded = null)
    {
        var report = LivingDex.Build(input, shinyOnly, legalOnly);
        var picked = scope is null ? report[^1] : report.First(r => r.Scope == scope);
        var supplies = picked.Rows.Where(r => r.State != DexState.Owned).Select(r =>
        {
            if (superseded?.Invoke() == true)
            {
                throw new OperationCanceledException();
            }

            return Supply(r, games, revealHow);
        }).ToList();
        var counts = new DexPlanCounts(supplies.Count, supplies.Count(s => s.Games.Count > 0 && !s.NeedsTrade),
            supplies.Count(s => s.NeedsTrade), supplies.Count(s => s.Games.Count == 0));
        return new DexPlan(picked.Scope, revealHow, counts, supplies, Groups(supplies));
    }

    private static Source Look(int species, GameVersion version) => Cache.GetOrAdd((species, version), key =>
    {
        var sp = (ushort)key.Species;
        PKM pk = Generation(key.Version) switch
        {
            1 => new PK1 { Species = sp },
            2 => new PK2 { Species = sp },
            3 => new PK3 { Species = sp },
            4 => new PK4 { Species = sp },
            _ => new PK5 { Species = sp },
        };
        if (key.Species > pk.MaxSpeciesID)
        {
            return new Source(false, false);
        }

        var any = false;
        foreach (var enc in EncounterMovesetGenerator.GenerateEncounters(pk, ReadOnlyMemory<ushort>.Empty, [key.Version]))
        {
            var kind = enc.GetType().Name;
            if (enc is MysteryGift || kind.Contains("Egg", StringComparison.Ordinal) || kind.StartsWith("EncounterGift3", StringComparison.Ordinal)
                || kind.Contains("Entree", StringComparison.Ordinal) || IsTicketIsland(enc, key.Version))
            {
                continue;
            }

            any = true;
            if (enc.Species == key.Species)
            {
                return new Source(true, true);
            }
        }

        return new Source(any, false);
    });

    /// <summary>Navel Rock, Birth Island and Faraway Island are reached only with an event ticket (Mystic, Aurora, Old Sea Map), so what
    /// lives there (Mew, Lugia, Ho-Oh, Deoxys) is not something the cartridge gives on its own. PKHeX lists them as plain static encounters.</summary>
    private static bool IsTicketIsland(IEncounterTemplate enc, GameVersion version) =>
        enc is EncounterStatic3 st && version switch
        {
            GameVersion.FR or GameVersion.LG => st.Location is 174 or 187,
            GameVersion.E => st.Location is 200 or 201 or 211,
            _ => false,
        };

    private static int Generation(GameVersion v) => v switch
    {
        <= GameVersion.YW and >= GameVersion.RD => 1,
        GameVersion.GD or GameVersion.SI or GameVersion.C => 2,
        GameVersion.R or GameVersion.S or GameVersion.E or GameVersion.FR or GameVersion.LG => 3,
        GameVersion.D or GameVersion.P or GameVersion.Pt or GameVersion.HG or GameVersion.SS => 4,
        _ => 5,
    };

    private static DexSupply Supply(DexRow row, IReadOnlyList<DexPlannerGame> games, bool revealHow)
    {
        var species = row.Species;
        var tradeOnly = TradeOnly.Value.Contains(species);
        var anyGames = games.Where(g => Look(species, g.Version).Any).ToList();
        var directGames = anyGames.Where(g => Look(species, g.Version).Direct).ToList();

        var needsTrade = tradeOnly && anyGames.Count > 0 && directGames.Count == 0;
        var chosen = tradeOnly && directGames.Count > 0 ? directGames : anyGames;
        var reason = DexReason.None;
        if (anyGames.Count > 0)
        {
            reason = needsTrade ? DexReason.TradeEvolution
                : Route(species, chosen, games)
                ?? (chosen.Any(g => Pairs.Any(p => p.Contains(g.Version) && p.Any(m => !Look(species, m).Any))) ? DexReason.VersionExclusive : DexReason.Native);
        }

        var elsewhere = !revealHow || anyGames.Count > 0
            ? []
            : (IReadOnlyList<string>)[.. Official.Where(o => Look(species, o.Version).Any).Select(o => o.Name)];
        return new DexSupply(species, row.Name, row.State, [.. chosen.Select(g => g.Title)], revealHow ? reason : DexReason.Hidden, elsewhere, needsTrade);
    }

    /// <summary>PalPark / PokeTransfer when every game that has the species is older than a library game that does not.</summary>
    private static DexReason? Route(int species, List<DexPlannerGame> chosen, IReadOnlyList<DexPlannerGame> games)
    {
        var top = chosen.Max(g => Generation(g.Version));
        var receivers = games.Where(g => Generation(g.Version) > top && !Look(species, g.Version).Any).ToList();
        return top switch
        {
            3 when receivers.Any(g => Generation(g.Version) == 4) => DexReason.PalPark,
            4 when receivers.Any(g => Generation(g.Version) == 5) => DexReason.PokeTransfer,
            _ => null,
        };
    }

    private static List<DexGameGroup> Groups(List<DexSupply> supplies)
    {
        var order = supplies.SelectMany(s => s.Games).GroupBy(g => g, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase).Select(g => g.Key).ToList();
        var byGame = order.ToDictionary(g => g, _ => new List<int>(), StringComparer.Ordinal);
        foreach (var s in supplies.Where(s => s.Games.Count > 0))
        {
            byGame[order.First(g => s.Games.Contains(g, StringComparer.Ordinal))].Add(s.Species);
        }

        return [.. order.Select(g => new DexGameGroup(g, byGame[g])).Where(g => g.Species.Count > 0)];
    }
}
