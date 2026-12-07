using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V146-2: ribbon families for the ribbon card's glyph (see <see cref="RibbonHow.Kind"/>).</summary>
public enum RibbonKind
{
    Cool,
    Beauty,
    Cute,
    Smart,
    Tough,
    Contest,
    League,
    Battle,
    Memento,
    Event,
}

/// <summary>Task V145-5: authored "how to earn" text per ribbon and generation (sources in artifacts/V145-5/ribbon-research.md).
/// A ribbon with no line for a generation is not awarded by that generation's games (Gen 5 awards none; event, Wi-Fi and
/// transfer-only ribbons have no line at all and are listed only for their order).</summary>
public static partial class RibbonHow
{
    private static readonly string[] Contests = ["Cool", "Beauty", "Cute", "Smart", "Tough"];

    /// <summary>Ribbon id -> (generation, how) lines, in checklist order.</summary>
    private static readonly (string Name, (int Gen, string Text)[] Lines)[] Lines =
    [
        ("RibbonChampionG3", [(3, "Enter the Hall of Fame: Ever Grande City in Ruby, Sapphire or Emerald, Indigo Plateau in FireRed or LeafGreen.")]),
        ("RibbonChampionSinnoh", [(4, "Enter the Hall of Fame in Diamond, Pearl or Platinum.")]),
        ("RibbonLegend", [(4, "Beat Red on Mt. Silver in HeartGold or SoulSilver.")]),
        ("RibbonChampionKalos", [(6, "Enter the Hall of Fame in X or Y.")]),
        ("RibbonChampionG6Hoenn", [(6, "Enter the Hall of Fame in Omega Ruby or Alpha Sapphire.")]),
        ("RibbonChampionAlola", [(7, "Enter the Hall of Fame in Sun, Moon, Ultra Sun or Ultra Moon.")]),
        .. Contests.Select(c => ("RibbonCountG3" + c, new[] { (3, $"Win {c} contests in Ruby, Sapphire or Emerald, rank by rank up to Master Rank in Lilycove City.") })),
        ("RibbonArtist", [(3, "Win a Master Rank contest in Ruby, Sapphire or Emerald with a top score and accept the museum portrait.")]),
        .. Contests.SelectMany(G4Contest),
        .. Contests.Select(c => ("RibbonMaster" + OrasContest(c), new[] { (6, $"Win a Master Rank {c} Contest Spectacular in Omega Ruby or Alpha Sapphire.") })),
        ("RibbonContestStar", [(6, "Comes by itself once it holds all five Master Rank contest ribbons in Omega Ruby or Alpha Sapphire.")]),
        ("RibbonWinning", [(3, "Win 56 battles in a row in Level 50 mode at the Battle Tower (Ruby, Sapphire or Emerald).")]),
        ("RibbonVictory", [(3, "Win 56 battles in a row at the Battle Tower: Level 100 mode (Ruby, Sapphire) or Open Level (Emerald).")]),
        ("RibbonEarth", [(3, "Win all 100 battles at Mt. Battle in Colosseum or XD with the same party.")]),
        ("RibbonNational", [(3, "Purify it as a Shadow Pokémon in Colosseum or XD.")]),
        ("RibbonAbility", [(4, "Beat Tower Tycoon Palmer on battle 21 of a Single Battle streak at the Battle Tower (DPPt, HGSS).")]),
        ("RibbonAbilityGreat", [(4, "Beat Tower Tycoon Palmer on battle 49 of a Single Battle streak at the Battle Tower (DPPt, HGSS).")]),
        ("RibbonAbilityDouble", [(4, "Win 50 Double Battles in a row at the Battle Tower (DPPt, HGSS).")]),
        ("RibbonAbilityMulti", [(4, "Win 50 Multi Battles in a row with an in-game partner at the Battle Tower (DPPt, HGSS).")]),
        ("RibbonAbilityPair", [(4, "Win 50 Multi Battles in a row with a linked friend at the Battle Tower (DPPt, HGSS).")]),
        ("RibbonBattlerSkillful", [(6, "Beat a Battle Chatelaine on battle 20 of a Normal Battle Maison challenge (X, Y, OR, AS).")]),
        ("RibbonBattlerExpert", [(6, "Beat a Battle Chatelaine on battle 50 of a Super Battle Maison challenge (X, Y, OR, AS).")]),
        ("RibbonBattleRoyale", [(7, "Win a Master Rank Battle Royal at the Battle Royal Dome (Sun, Moon, Ultra Sun, Ultra Moon).")]),
        ("RibbonBattleTreeGreat", [(7, "Beat Red or Blue on battle 20 of a Normal Battle Tree challenge (Sun, Moon, Ultra Sun, Ultra Moon).")]),
        ("RibbonBattleTreeMaster", [(7, "Beat Red or Blue on battle 50 of a Super Battle Tree challenge (Sun, Moon, Ultra Sun, Ultra Moon).")]),
        ("RibbonEffort",
        [
            (3, "Max its effort values (510), lead the party and visit the Slateport Market (Ruby, Sapphire, Emerald)."),
            (4, "Max its effort values (510), lead the party: Sunyshore Market (DPPt) or Blackthorn City (HGSS)."),
            (6, "Max its effort values (510), lead the party: Pokémon Fan Club in Laverre City (X, Y) or Slateport Market (OR, AS)."),
            (7, "Max its effort values (510), lead the party and visit the Battle Royal Dome lobby on Royal Avenue."),
        ]),
        ("RibbonFootprint",
        [
            (4, "Max its friendship, lead the party and visit Dr. Footstep on Route 213 (Diamond, Pearl, Platinum)."),
            (6, "Raise it 30 levels above where you got it, then visit Shalour City (X, Y) or the Battle Resort (OR, AS)."),
            (7, "Raise it 30 levels above where you got it, then see the Breeder in the Hano Grand Resort lobby."),
        ]),
        ("RibbonBestFriends",
        [
            (6, "Max its Affection in Pokémon-Amie, lead the party: Bonnie at the Lumiose Gym (X, Y) or Mauville Hills (OR, AS)."),
            (7, "Max its Affection in Pokémon Refresh, lead the party and visit the Community Center in Malie City."),
        ]),
        ("RibbonTraining", [(6, "Supremely train it in Super Training, lead the party: Cafe Ultimo in Lumiose (X, Y) or Dewford Town (OR, AS).")]),
        Day("RibbonAlert", "Monday", "Monica on Route 40", "Hotel Ambrette"),
        Day("RibbonShock", "Tuesday", "Tuscany on Route 29", "Hotel Camphrier"),
        Day("RibbonDowncast", "Wednesday", "Wesley at the Lake of Rage", "Hotel Marine Snow in Geosenge Town"),
        Day("RibbonCareless", "Thursday", "Arthur on Route 36", "the Coumarine Hotel"),
        Day("RibbonRelax", "Friday", "Frieda on Route 32", "Hotel Couriway"),
        Day("RibbonSnooze", "Saturday", "Santos in Blackthorn City", "Hotel Cyllage"),
        Day("RibbonSmile", "Sunday", "Sunny on Route 37", "the Coumarine Hotel"),
        Shop("RibbonGorgeous", "$10,000", ""),
        Shop("RibbonRoyal", "$100,000", " once it holds the Gorgeous Ribbon"),
        Shop("RibbonGorgeousRoyal", "$999,999", " once it holds the Royal Ribbon"),

        // No line in any generation: retired with Wi-Fi, transfer-only, Gen 3 ranks kept on a moved Pokemon, events, never released.
        ("RibbonAbilityWorld", []),
        ("RibbonCountMemoryContest", []),
        ("RibbonCountMemoryBattle", []),
        .. Contests.SelectMany(c => new[] { "", "Super", "Hyper", "Master" }.Select(r => ("RibbonG3" + c + r, Array.Empty<(int, string)>()))),
        .. new[]
        {
            "RibbonCountry", "RibbonWorld", "RibbonChampionBattle", "RibbonChampionRegional", "RibbonChampionNational", "RibbonChampionWorld",
            "RibbonPremier", "RibbonClassic", "RibbonEvent", "RibbonBirthday", "RibbonSpecial", "RibbonSouvenir", "RibbonWishing", "RibbonRecord",
        }.Select(n => (n, Array.Empty<(int, string)>())),
    ];

    /// <summary>PKHeX's English names repeat across generations ("Beauty Master" is Gen 3, Gen 4 and ORAS); these keep them apart.</summary>
    private static readonly Dictionary<string, string> Labels = BuildLabels();

    /// <summary>How to earn <paramref name="name"/> in the games of generation <paramref name="gen"/>; empty when none awards it.</summary>
    public static string For(string name, int gen) =>
        Lines.FirstOrDefault(l => l.Name == name).Lines?.FirstOrDefault(l => l.Gen == gen).Text ?? "";

    /// <summary>Display name: an authored label where PKHeX's repeats (Gen 3/4/6 contest masters), else PKHeX's English name.</summary>
    public static string Label(string name) =>
        Labels.TryGetValue(name, out var label) ? label
        : GameInfo.Strings.Ribbons.GetNameSafe(name, out var pk) && pk.Length > 0 ? GenSpaced().Replace(pk, "Gen $1") // PKHeX writes "(Gen3)"; ours read "(Gen 3)"
        : name.Replace("Ribbon", "", StringComparison.Ordinal);

    [System.Text.RegularExpressions.GeneratedRegex(@"\bGen(\d)")]
    private static partial System.Text.RegularExpressions.Regex GenSpaced();

    /// <summary>Checklist position: table order, unknown ids last.</summary>
    public static int Order(string name)
    {
        var i = Array.FindIndex(Lines, l => l.Name == name);
        return i < 0 ? int.MaxValue : i;
    }

    private static readonly HashSet<string> League =
        ["RibbonChampionG3", "RibbonChampionSinnoh", "RibbonLegend", "RibbonChampionKalos", "RibbonChampionG6Hoenn", "RibbonChampionAlola"];

    private static readonly HashSet<string> Battle =
        ["RibbonWinning", "RibbonVictory", "RibbonEarth", "RibbonBattleRoyale", "RibbonBattleTreeGreat", "RibbonBattleTreeMaster", "RibbonCountMemoryBattle"];

    private static readonly HashSet<string> Mementos =
    [
        "RibbonEffort", "RibbonFootprint", "RibbonBestFriends", "RibbonTraining", "RibbonAlert", "RibbonShock", "RibbonDowncast", "RibbonCareless",
        "RibbonRelax", "RibbonSnooze", "RibbonSmile", "RibbonGorgeous", "RibbonRoyal", "RibbonGorgeousRoyal",
    ];

    /// <summary>Task V146-2: the family a ribbon belongs to, which picks its glyph colour and mark on the ribbon card. Contest ribbons
    /// go by category (Cool, Beauty, Cute, Smart, Tough), whatever the generation; everything not won in a game (events, Wi-Fi,
    /// championships, unknown ids) is <see cref="RibbonKind.Event"/>.</summary>
    public static RibbonKind Kind(string name) =>
        name.Contains("Cool", StringComparison.Ordinal) ? RibbonKind.Cool
        : name.Contains("Beauty", StringComparison.Ordinal) ? RibbonKind.Beauty
        : name.Contains("Cute", StringComparison.Ordinal) ? RibbonKind.Cute
        : name.Contains("Smart", StringComparison.Ordinal) || name.Contains("Clever", StringComparison.Ordinal) ? RibbonKind.Smart
        : name.Contains("Tough", StringComparison.Ordinal) ? RibbonKind.Tough
        : name is "RibbonArtist" or "RibbonContestStar" or "RibbonCountMemoryContest" ? RibbonKind.Contest
        : League.Contains(name) ? RibbonKind.League
        : Battle.Contains(name) || name.StartsWith("RibbonAbility", StringComparison.Ordinal) || name.StartsWith("RibbonBattler", StringComparison.Ordinal) ? RibbonKind.Battle
        : Mementos.Contains(name) ? RibbonKind.Memento
        : RibbonKind.Event;

    /// <summary>Every id the table names (tests check each is a real PKHeX ribbon).</summary>
    public static IEnumerable<string> Names => Lines.Select(l => l.Name);

    /// <summary>The four Super Contest ranks of one category (DPPt only); each rank is its own ribbon, won in turn.</summary>
    private static IEnumerable<(string, (int, string)[])> G4Contest(string contest) =>
        new[] { ("", "Normal"), ("Great", "Great"), ("Ultra", "Ultra"), ("Master", "Master") }.Select(r =>
            ("RibbonG4" + contest + r.Item1, new[] { (4, $"Win a {r.Item2} Rank {contest} Super Contest in Hearthome City (Diamond, Pearl, Platinum).") }));

    private static string OrasContest(string contest) => contest switch
    {
        "Cool" => "Coolness",
        "Cute" => "Cuteness",
        "Smart" => "Cleverness",
        "Tough" => "Toughness",
        _ => contest,
    };

    /// <summary>Weekday ribbons: Gen 4 (Julia in DPPt, a Week Sibling in HGSS) and Gen 6 (an XY hotel, the ORAS Ribbon Belle).</summary>
    private static (string, (int, string)[]) Day(string name, string day, string sibling, string hotel) => (name,
    [
        (4, $"On a {day}, lead the party: Julia in Sunyshore City (DPPt) or {sibling} (HGSS, once all seven Week Siblings are met)."),
        (6, $"On a {day}: the Tourist at {hotel} (X, Y; lead Pokémon) or the Ribbon Belle in Mauville Hills (OR, AS)."),
    ]);

    /// <summary>Ribbons bought from the Ribbon Syndicate (DPPt, Resort Area) and Ritzy Ribbon Retail (ORAS, Mauville City).</summary>
    private static (string, (int, string)[]) Shop(string name, string price, string needs) => (name,
    [
        (4, $"Buy for {price}{needs} at the Ribbon Syndicate in the Resort Area (Diamond, Pearl, Platinum)."),
        (6, $"Buy for {price}{needs} at Ritzy Ribbon Retail in Mauville City (Omega Ruby, Alpha Sapphire)."),
    ]);

    private static Dictionary<string, string> BuildLabels()
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in Contests)
        {
            labels["RibbonCountG3" + c] = $"{c} Contest (Gen 3)";
            labels["RibbonG3" + c] = $"{c} (Gen 3)";
            labels["RibbonG4" + c] = $"{c} (Gen 4)";
            foreach (var rank in new[] { "Super", "Hyper", "Master" })
            {
                labels["RibbonG3" + c + rank] = $"{c} {rank} (Gen 3)";
            }

            foreach (var rank in new[] { "Great", "Ultra", "Master" })
            {
                labels["RibbonG4" + c + rank] = $"{c} {rank} (Gen 4)";
            }

            labels["RibbonMaster" + OrasContest(c)] = $"{OrasContest(c)} Master (ORAS)";
        }

        return labels;
    }
}
