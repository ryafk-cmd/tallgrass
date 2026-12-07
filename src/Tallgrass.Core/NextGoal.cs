using System.Text;
using System.Text.Json;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One gym badge on the next-goal card: its name, the town the gym is in, and whether the save holds it.</summary>
public sealed record NextGoalBadge(string Name, string Town, bool Owned);

/// <summary>One field move (Cut, Surf ...): <see cref="KnownBy"/> lists the party species that know it (empty = nobody in the party),
/// <see cref="BadgeName"/> is the badge that lets the player use it outside battle, and <see cref="Usable"/> is true only when a party
/// member knows the move and the save holds that badge.</summary>
public sealed record NextGoalMove(string Move, IReadOnlyList<string> KnownBy, string BadgeName, bool BadgeOwned)
{
    public bool Known => KnownBy.Count > 0;

    public bool Usable => Known && BadgeOwned;
}

/// <summary>
/// Task V136-6: the facts behind the game page's next-goal card, every one read from the save and nothing guessed.
/// <see cref="Detailed"/> is false for a game with no gym list (Diamond, Pearl, Platinum, Black, White ...): only the badge count is
/// shown then. <see cref="NextGym"/> is the first gym, in the game's usual order, whose badge the save lacks (null when all are held);
/// a player who took the gyms in another order still sees only gyms the save does not hold.
/// </summary>
public sealed record NextGoalFacts(
    string Game, int BadgesOwned, int BadgesTotal, bool Detailed,
    IReadOnlyList<NextGoalBadge> Badges, NextGoalBadge? NextGym, IReadOnlyList<NextGoalMove> Moves);

/// <summary>What the game page shows: the facts, or (when null) one plain sentence saying why there are none.</summary>
public sealed record NextGoalResult(NextGoalFacts? Facts, string Message);

public static class NextGoal
{
    private sealed record Gym(int Bit, string Badge, string Town);

    private sealed record Hm(int Move, int Badge);

    private sealed record GameData(string Id, string Name, IReadOnlyList<string> Versions, IReadOnlyList<Gym> Gyms, IReadOnlyList<Hm> Hms);

    private static readonly Lazy<IReadOnlyList<GameData>> Embedded = new(Load);

    // Games without a gym list: the badge count only (8 badges each).
    private static readonly Dictionary<GameVersion, string> BadgesOnly = new()
    {
        [GameVersion.D] = "Diamond", [GameVersion.P] = "Pearl", [GameVersion.Pt] = "Platinum", [GameVersion.DP] = "Diamond / Pearl",
        [GameVersion.DPPt] = "Diamond / Pearl / Platinum",
        [GameVersion.B] = "Black", [GameVersion.W] = "White", [GameVersion.B2] = "Black 2", [GameVersion.W2] = "White 2",
        [GameVersion.BW] = "Black / White", [GameVersion.B2W2] = "Black 2 / White 2",
    };

    /// <summary>The ids of the games that have a gym list, in file order (for tests and the plan).</summary>
    public static IReadOnlyList<string> DetailedGameIds => Embedded.Value.Select(g => g.Id).ToList();

    /// <summary>The facts for a loaded save, or null when the save cannot be read or the game is not a main-series Gen 1-5 game.</summary>
    public static NextGoalFacts? From(SaveFile? sav)
    {
        if (sav is null || ReadBadgeBits(sav) is not { } bits)
        {
            return null;
        }

        var version = sav.Version;
        var key = version.ToString();
        var data = Embedded.Value.FirstOrDefault(g => g.Versions.Contains(key, StringComparer.Ordinal));
        if (data is null)
        {
            return BadgesOnly.TryGetValue(version, out var name)
                ? new NextGoalFacts(name, System.Numerics.BitOperations.PopCount((uint)bits), 8, false, [], null, [])
                : null;
        }

        var badges = data.Gyms.Select(g => new NextGoalBadge(g.Badge, g.Town, (bits & (1 << g.Bit)) != 0)).ToList();
        var known = KnownMoves(sav);
        var moves = new List<NextGoalMove>();
        foreach (var hm in data.Hms)
        {
            var gym = data.Gyms.First(g => g.Bit == hm.Badge);
            var by = known.Where(k => k.Moves.Contains(hm.Move)).Select(k => k.Species).Distinct().ToList();
            moves.Add(new NextGoalMove(MoveName(hm.Move), by, gym.Badge, (bits & (1 << hm.Badge)) != 0));
        }

        return new NextGoalFacts(
            data.Name, badges.Count(b => b.Owned), badges.Count, true, badges, badges.FirstOrDefault(b => !b.Owned), moves);
    }

    /// <summary>Task V136-7: the facts for a library game's newest save, or <see cref="NextGoalResult.Message"/> saying plainly why
    /// there are none (no save yet, 3DS, unreadable, a game or hack outside Gen 1-5). Never throws on a bad file.</summary>
    public static NextGoalResult ForGame(string title, GameSystem system, string romPath, Func<byte[], SaveFile?>? loadSave = null, bool isHack = false)
    {
        if (system is GameSystem.Nintendo3DS)
        {
            return new NextGoalResult(null, "Tallgrass cannot read 3DS saves yet, so there is no goal to show.");
        }

        // A ROM hack keeps its base game's save layout but changes towns, gyms and HM rules, so the gym list would be a guess.
        if (isHack)
        {
            return new NextGoalResult(null, $"{title} is a ROM hack, and Tallgrass does not know its gyms, so there is no goal to show.");
        }

        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (!File.Exists(savePath))
        {
            return new NextGoalResult(null, $"{title} has no save yet. Play it and save in the game first.");
        }

        try
        {
            var bytes = File.ReadAllBytes(savePath);
            var sav = loadSave is not null ? loadSave(bytes) : SaveUtil.TryGetSaveFile(bytes, out var found) ? found : null;
            if (sav is null)
            {
                return new NextGoalResult(null, "The save could not be read.");
            }

            return From(sav) is { } facts
                ? new NextGoalResult(facts, "")
                : new NextGoalResult(null, "Tallgrass can only work out a next goal for the main Pokémon games from Red and Blue to Black 2 and White 2. This game is outside that list.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new NextGoalResult(null, $"The save could not be opened ({ex.Message}).");
        }
    }

    // Same bit read the milestones use; it does not touch checksums, so only a save PKHeX itself cannot read gives null.
    // HeartGold/SoulSilver join Johto (bits 0-7) and Kanto (bits 8-15) inside BadgeBitsOf.
    private static int? ReadBadgeBits(SaveFile sav)
    {
        try
        {
            return MilestoneRules.BadgeBitsOf(sav);
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string MoveName(int id) => id switch
    {
        15 => "Cut", 19 => "Fly", 57 => "Surf", 70 => "Strength", 127 => "Waterfall", 148 => "Flash", 249 => "Rock Smash",
        250 => "Whirlpool", 291 => "Dive", _ => "Move " + id,
    };

    private static List<(string Species, HashSet<int> Moves)> KnownMoves(SaveFile sav)
    {
        var list = new List<(string, HashSet<int>)>();
        try
        {
            foreach (var pk in sav.PartyData)
            {
                if (pk.Species == 0 || pk.IsEgg)
                {
                    continue;
                }

                list.Add((SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English), [pk.Move1, pk.Move2, pk.Move3, pk.Move4]));
            }
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidOperationException)
        {
            list.Clear();   // a half-formed party proves nothing: no move is claimed
        }

        return list;
    }

    private static List<GameData> Load()
    {
        var asm = typeof(NextGoal).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith(".nextgoal.json", StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        using var doc = JsonDocument.Parse(reader.ReadToEnd());
        var games = new List<GameData>();
        foreach (var g in doc.RootElement.GetProperty("games").EnumerateArray())
        {
            games.Add(new GameData(
                g.GetProperty("id").GetString()!,
                g.GetProperty("name").GetString()!,
                g.GetProperty("versions").EnumerateArray().Select(v => v.GetString()!).ToList(),
                g.GetProperty("gyms").EnumerateArray().Select(x => new Gym(x.GetProperty("bit").GetInt32(), x.GetProperty("badge").GetString()!, x.GetProperty("town").GetString()!)).ToList(),
                g.GetProperty("hms").EnumerateArray().Select(x => new Hm(x.GetProperty("move").GetInt32(), x.GetProperty("badge").GetInt32())).ToList()));
        }

        return games;
    }
}
