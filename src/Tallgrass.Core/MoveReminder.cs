using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>How a Pokemon could get a move it does not know (task V149-4).</summary>
public enum ReminderWay
{
    /// <summary>A level-up move at or below its level: a Move Reminder teaches it again (Gen 3 and later).</summary>
    Relearn,

    /// <summary>A level-up move above its level: it learns it by levelling up.</summary>
    LevelUp,

    /// <summary>A level-up move at or below its level in Gen 1 or 2, which have no Move Reminder: gone unless a TM teaches it.</summary>
    Missed,

    /// <summary>A TM or HM.</summary>
    Machine,

    /// <summary>A move tutor.</summary>
    Tutor,

    /// <summary>An egg move of its family: only an egg it fathers or lays can hatch with it.</summary>
    Egg,
}

/// <summary>One move the Pokemon could still learn. <see cref="Detail"/> says where: "Lv 42", "TM24", "Tutor", "Egg".</summary>
public sealed record ReminderMove(int MoveId, string Move, ReminderWay Way, string Detail);

/// <summary>Task V149-4: the moves one held Pokemon could learn or relearn and does not know, each listed once under the cheapest way
/// (relearn, level up, TM or HM, tutor, egg). <see cref="Game"/> is the game whose level-up and egg tables answered (its own game when
/// that is the format's generation, else the generation's stand-in game); TMs and tutors use <see cref="TeachableMoves.GameName"/>.
/// <see cref="EggFamily"/> names the species whose egg could hatch with the egg moves, or is empty when the game has no egg moves.</summary>
public sealed record MoveReminderCard(int Species, string PokemonName, int Generation, int Level, string Game, string MachineGame,
    IReadOnlyList<string> Known, IReadOnlyList<ReminderMove> Moves, string EggFamily)
{
    public IEnumerable<ReminderMove> Of(ReminderWay way) => Moves.Where(m => m.Way == way);

    /// <summary>"4 to relearn, 3 by level up, 12 by TM or HM, 5 by tutor" (empty groups left out), or "Nothing left to learn".</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            void Part(ReminderWay way, string words)
            {
                var n = Moves.Count(m => m.Way == way);
                if (n > 0)
                {
                    parts.Add($"{n} {words}");
                }
            }

            Part(ReminderWay.Relearn, "to relearn");
            Part(ReminderWay.LevelUp, "by level up");
            Part(ReminderWay.Missed, "missed");
            Part(ReminderWay.Machine, "by TM or HM");
            Part(ReminderWay.Tutor, "by tutor");
            Part(ReminderWay.Egg, "egg moves");
            return parts.Count == 0 ? "Nothing left to learn" : string.Join(", ", parts);
        }
    }
}

/// <summary>Task V149-4: the move reminder for a Vault Pokemon, read through PKHeX.Core's legality learn sources (level-up learnsets,
/// <c>GetAllMoves</c> for machines and tutors through <see cref="TeachableMoves"/>, <see cref="IEggSource"/> for egg moves). Gen 1-7 formats;
/// base-form machine and tutor tables; moves only an earlier evolution learns are not listed. Offline.</summary>
public static class MoveReminder
{
    /// <summary>The card for a held Pokemon, or null for a format outside Gen 1-7 or an empty slot.</summary>
    public static MoveReminderCard? For(PKM pk)
    {
        var generation = GenerationOf(pk.Context);
        var species = pk.Species;
        if (generation == 0 || species == 0 || species > PokemonReference.MaxSpecies(generation))
        {
            return null;
        }

        var names = GameInfo.GetStrings("en").movelist;
        var known = new HashSet<int> { pk.Move1, pk.Move2, pk.Move3, pk.Move4 };
        known.Remove(0);
        var level = Math.Max(1, (int)pk.CurrentLevel);
        var (game, source) = SourceOf(pk.Version, generation);
        var moves = new List<ReminderMove>();
        var listed = new HashSet<int>(known);

        // Level-up first: the first level a move is learned at decides relearn or level up (a move learned twice keeps its earliest level).
        var learnset = source.GetLearnset(species, pk.Form);
        var all = learnset.GetAllMoves().ToArray();
        var levels = learnset.GetAllLevels().ToArray();
        if (generation == 1)
        {
            // Gen 1 learnsets leave out the moves a Pokemon starts with: those are the species' base moves, all at level 1.
            var info = (source is LearnSource1YW ? PersonalTable.Y : PersonalTable.RB)[species];
            var start = new[] { info.Move1, info.Move2, info.Move3, info.Move4 }.Where(m => m != 0).Select(m => (ushort)m).ToArray();
            all = [.. start, .. all];
            levels = [.. start.Select(_ => (byte)1), .. levels];
        }

        var upcoming = new List<ReminderMove>();
        var missed = new List<ReminderMove>();
        for (var i = 0; i < all.Length && i < levels.Length; i++)
        {
            var move = all[i];
            if (!listed.Add(move))
            {
                continue;
            }

            var at = levels[i];
            if (at > level)
            {
                upcoming.Add(new ReminderMove(move, names[move], ReminderWay.LevelUp, $"Lv {at}"));
            }
            else if (generation <= 2)
            {
                missed.Add(new ReminderMove(move, names[move], ReminderWay.Missed, at <= 1 ? "Lv 1" : $"Lv {at}"));
                listed.Remove(move); // a TM that teaches it again lists it under machines instead
            }
            else
            {
                moves.Add(new ReminderMove(move, names[move], ReminderWay.Relearn, at <= 1 ? "Lv 1" : $"Lv {at}"));
            }
        }

        moves.AddRange(upcoming);
        if (TeachableMoves.For(generation, species) is { } teach)
        {
            foreach (var machine in teach.Machines)
            {
                if (listed.Add(machine.MoveId))
                {
                    moves.Add(new ReminderMove(machine.MoveId, machine.Move, ReminderWay.Machine, machine.Label));
                }
            }

            foreach (var tutor in teach.Tutors)
            {
                var id = TeachableMoves.FindMove(tutor);
                if (id != 0 && listed.Add(id))
                {
                    moves.Add(new ReminderMove(id, tutor, ReminderWay.Tutor, "Tutor"));
                }
            }
        }

        moves.AddRange(missed.Where(m => listed.Add(m.MoveId)));

        var eggFamily = "";
        if (source is IEggSource eggs)
        {
            var family = BreedingTracker.FamilyOf(species);
            if (family > PokemonReference.MaxSpecies(generation))
            {
                family = species; // a baby added in a later generation (Munchlax for a Gen 3 Snorlax) has no egg here yet
            }

            var eggMoves = eggs.GetEggMoves((ushort)family, 0);
            eggFamily = eggMoves.Length > 0 ? GameInfo.GetStrings("en").specieslist[family] : "";
            foreach (var move in eggMoves)
            {
                if (move != 0 && listed.Add(move))
                {
                    moves.Add(new ReminderMove(move, names[move], ReminderWay.Egg, "Egg"));
                }
            }
        }

        var name = GameInfo.GetStrings("en").specieslist[species];
        return new MoveReminderCard(species, name, generation, level, game, TeachableMoves.GameName(generation),
            [.. new[] { pk.Move1, pk.Move2, pk.Move3, pk.Move4 }.Where(m => m != 0).Select(m => names[m])], moves, eggFamily);
    }

    /// <summary>The card for a Vault entry, or null when its file cannot be read or is outside Gen 1-7.</summary>
    public static MoveReminderCard? ForVault(string libraryRoot, VaultEntry entry)
    {
        try
        {
            var data = File.ReadAllBytes(new VaultStore(libraryRoot).PathFor(entry));
            var pk = EntityFormat.GetFromBytes(data, EntityFileExtension.GetContextFromExtension(entry.Format, EntityContext.None));
            return pk is null ? null : For(pk);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static int GenerationOf(EntityContext context) => context switch
    {
        EntityContext.Gen1 => 1,
        EntityContext.Gen2 => 2,
        EntityContext.Gen3 => 3,
        EntityContext.Gen4 => 4,
        EntityContext.Gen5 => 5,
        EntityContext.Gen6 => 6,
        EntityContext.Gen7 => 7,
        _ => 0,
    };

    /// <summary>The Pokemon's own game when it belongs to the format's generation, else the stand-in game PokemonReference uses.</summary>
    private static (string Game, ILearnSource Source) SourceOf(GameVersion version, int generation)
    {
        (int Gen, string Game, ILearnSource Source)? own = version switch
        {
            GameVersion.RD or GameVersion.GN or GameVersion.BU => (1, "Red/Blue", LearnSource1RB.Instance),
            GameVersion.YW => (1, "Yellow", LearnSource1YW.Instance),
            GameVersion.GD or GameVersion.SI => (2, "Gold/Silver", LearnSource2GS.Instance),
            GameVersion.C => (2, "Crystal", LearnSource2C.Instance),
            GameVersion.R or GameVersion.S => (3, "Ruby/Sapphire", LearnSource3RS.Instance),
            GameVersion.E => (3, "Emerald", LearnSource3E.Instance),
            GameVersion.FR => (3, "FireRed", LearnSource3FR.Instance),
            GameVersion.LG => (3, "LeafGreen", LearnSource3LG.Instance),
            GameVersion.D or GameVersion.P => (4, "Diamond/Pearl", LearnSource4DP.Instance),
            GameVersion.Pt => (4, "Platinum", LearnSource4Pt.Instance),
            GameVersion.HG or GameVersion.SS => (4, "HeartGold/SoulSilver", LearnSource4HGSS.Instance),
            GameVersion.B or GameVersion.W => (5, "Black/White", LearnSource5BW.Instance),
            GameVersion.B2 or GameVersion.W2 => (5, "Black 2/White 2", LearnSource5B2W2.Instance),
            GameVersion.X or GameVersion.Y => (6, "X/Y", LearnSource6XY.Instance),
            GameVersion.OR or GameVersion.AS => (6, "Omega Ruby/Alpha Sapphire", LearnSource6AO.Instance),
            GameVersion.SN or GameVersion.MN => (7, "Sun/Moon", LearnSource7SM.Instance),
            GameVersion.US or GameVersion.UM => (7, "Ultra Sun/Ultra Moon", LearnSource7USUM.Instance),
            _ => null,
        };
        if (own is { } o && o.Gen == generation)
        {
            return (o.Game, o.Source);
        }

        return generation switch
        {
            1 => ("Red/Blue", LearnSource1RB.Instance),
            2 => ("Crystal", LearnSource2C.Instance),
            3 => ("Emerald", LearnSource3E.Instance),
            4 => ("HeartGold/SoulSilver", LearnSource4HGSS.Instance),
            5 => ("Black 2/White 2", LearnSource5B2W2.Instance),
            6 => ("Omega Ruby/Alpha Sapphire", LearnSource6AO.Instance),
            _ => ("Ultra Sun/Ultra Moon", LearnSource7USUM.Instance),
        };
    }
}
