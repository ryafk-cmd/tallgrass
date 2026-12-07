using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One boss Pokemon with the player's best attacker and the party member it hits hardest, by type only.
/// <see cref="BestName"/> is null when the party is empty; the multipliers are the type chart's (0, 0.25, 0.5, 1, 2, 4).</summary>
public sealed record BossGoalFoe(string Name, int Level, string Types, string? BestName, double BestMultiplier, string? RiskName, double RiskMultiplier);

/// <summary>One possible team of the next boss (the rival has one per starter branch; <see cref="Variant"/> is null otherwise).</summary>
public sealed record BossGoalTeam(string? Variant, IReadOnlyList<BossGoalFoe> Foes);

/// <summary>The "Know your opponent" facts: the next boss in the game's usual order and every team they may field.</summary>
public sealed record BossGoalFacts(string Game, string Boss, string Kind, int LevelCap, IReadOnlyList<BossGoalTeam> Teams);

/// <summary>What the game page shows: the facts, or (when null) one plain sentence saying why there are none.</summary>
public sealed record BossGoalResult(BossGoalFacts? Facts, string Message);

/// <summary>
/// Task V140-3: the next boss (<see cref="NuzlockeBossData.NextBoss"/>, from the badges in the newest save) joined with that boss's
/// authored team (<see cref="BossTeamData"/>, V140-1/2) and the type matchup against the saved party. Seven games (Red, Blue, Yellow,
/// Gold, Silver, Crystal, Ruby, Sapphire, Emerald, FireRed, LeafGreen); a ROM hack, a 3DS game or any other game gets no card. Badges say
/// nothing about how far through the league a player is, so once the gyms are done the boss shown is the champion.
/// </summary>
public static class BossGoal
{
    private static readonly Dictionary<GameVersion, string> Ids = new()
    {
        [GameVersion.RD] = "pokered", [GameVersion.BU] = "pokered", [GameVersion.GN] = "pokered", [GameVersion.RB] = "pokered",
        [GameVersion.YW] = "pokeyellow",
        [GameVersion.GD] = "pokegold", [GameVersion.SI] = "pokegold", [GameVersion.GS] = "pokegold",
        [GameVersion.C] = "pokecrystal",
        [GameVersion.R] = "pokeruby", [GameVersion.S] = "pokeruby", [GameVersion.RS] = "pokeruby",
        [GameVersion.E] = "pokeemerald",
        [GameVersion.FR] = "pokefirered", [GameVersion.LG] = "pokefirered", [GameVersion.FRLG] = "pokefirered",
    };

    /// <summary>True when a library game gets the Game page block at all: an official game with a boss table.</summary>
    public static bool AppliesTo(LibraryEntry entry) =>
        !entry.IsHack && entry.System is not GameSystem.Nintendo3DS && DexPlanner.VersionOf(entry) is { } version && Ids.ContainsKey(version);

    /// <summary>The facts for a loaded save, or null when the save is null, unreadable, or from a game with no boss table.</summary>
    public static BossGoalFacts? From(SaveFile? sav)
    {
        if (sav is null || !Ids.TryGetValue(sav.Version, out var id)
            || NuzlockeBossData.For(id) is not { } list || BossTeamData.For(id) is not { } teams)
        {
            return null;
        }

        int? bits;
        List<LivePartyMon> party;
        try
        {
            bits = MilestoneRules.BadgeBitsOf(sav);
            party = [.. sav.PartyData
                .Where(p => p.Species > 0 && !p.IsEgg)
                .Select(p => new LivePartyMon(p.Species, SpeciesName.GetSpeciesName(p.Species, (int)LanguageID.English), p.CurrentLevel, 0, 0, [], []))];
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidOperationException)
        {
            return null;   // a half-formed save proves nothing
        }

        if (bits is not { } badgeBits || list.NextBoss(badgeBits) is not { } boss || teams.Preview(boss.Name) is not { } preview)
        {
            return null;
        }

        var built = preview.Teams.Select(team => new BossGoalTeam(team.Variant,
            [.. teams.Matchup(team, party).Select(Foe)])).ToList();
        return new BossGoalFacts(list.Name, boss.Name, boss.Kind, boss.Level, built);
    }

    private static BossGoalFoe Foe(BossMonMatchup m)
    {
        var types = m.Foe.Type1 == m.Foe.Type2
            ? BattleHelper.TypeNames[m.Foe.Type1]
            : BattleHelper.TypeNames[m.Foe.Type1] + " / " + BattleHelper.TypeNames[m.Foe.Type2];
        if (m.Party.Count == 0)
        {
            return new BossGoalFoe(m.Foe.Name, m.Foe.Level, types, null, 0, null, 0);
        }

        var best = m.Party.MaxBy(p => p.Offence)!;
        var risk = m.Party.MaxBy(p => p.Defence)!;
        return new BossGoalFoe(m.Foe.Name, m.Foe.Level, types, best.Name, best.Offence, risk.Defence > 1 ? risk.Name : null, risk.Defence);
    }

    /// <summary>The block for a library game's newest save, or <see cref="BossGoalResult.Message"/> saying plainly why there is none
    /// (no save yet, 3DS, a ROM hack, unreadable, a game with no boss table). Never throws on a bad file.</summary>
    public static BossGoalResult ForGame(string title, GameSystem system, string romPath, Func<byte[], SaveFile?>? loadSave = null, bool isHack = false)
    {
        if (system is GameSystem.Nintendo3DS)
        {
            return new BossGoalResult(null, "Tallgrass cannot read 3DS saves yet, so there is no opponent to show.");
        }

        // A ROM hack keeps its base game's save layout but changes its trainers, so the teams would be a guess.
        if (isHack)
        {
            return new BossGoalResult(null, $"{title} is a ROM hack, and Tallgrass does not know its trainers, so there is no opponent to show.");
        }

        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (!File.Exists(savePath))
        {
            return new BossGoalResult(null, $"{title} has no save yet. Play it and save in the game first.");
        }

        try
        {
            var bytes = File.ReadAllBytes(savePath);
            var sav = loadSave is not null ? loadSave(bytes) : SaveUtil.TryGetSaveFile(bytes, out var found) ? found : null;
            if (sav is null)
            {
                return new BossGoalResult(null, "The save could not be read.");
            }

            return From(sav) is { } facts
                ? new BossGoalResult(facts, "")
                : new BossGoalResult(null, "Tallgrass knows the gym leaders, Elite Four and champions of Red, Blue, Yellow, Gold, Silver, Crystal, Ruby, Sapphire, Emerald, FireRed and LeafGreen. This game is outside that list.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new BossGoalResult(null, $"The save could not be opened ({ex.Message}).");
        }
    }
}
