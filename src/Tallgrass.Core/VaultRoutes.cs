using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One row of the Vault's move table: from one generation to another, the official path that does it (or none) and its
/// rule in plain English. A refused row's <see cref="Rule"/> is the reason shown to the user.</summary>
public sealed record VaultRoute(int From, int To, bool Allowed, string Name, string Rule);

/// <summary>The outcome of fitting a Vault Pokemon to a save: the converted Pokemon, or a plain-English refusal naming the rule.
/// <see cref="Notes"/> are what the move changed (a held item left behind) for the result message.</summary>
public sealed record VaultConversion(PKM? Pokemon, string Route, string? Refusal, IReadOnlyList<string> Notes)
{
    public bool Ok => Pokemon is not null && Refusal is null;
}

/// <summary>Task V15-5: the Vault's forward paths between generations, following the real games' own transfer rules:
/// Time Capsule (Gen 1 and Gen 2, both ways), Pal Park (Gen 3 to Gen 4) and Poke Transfer (Gen 4 to Gen 5); Gen 3 to Gen 5 is
/// Pal Park then Poke Transfer, each step's rules checked. Every other pair is refused with the reason the games give. The
/// conversion itself is PKHeX's own per-step converter (PK1.ConvertToPK2, PK3.ConvertToPK4 ...).</summary>
public static class VaultRoutes
{
    public const int MaxGeneration = 5;

    /// <summary>Gen 3 hidden machine moves: Pal Park refuses a Pokemon that knows any of them.</summary>
    private const int FirstGen3Mail = 121; // Orange Mail .. Retro Mail
    private const int LastGen3Mail = 132;

    private static readonly HashSet<ushort> HmGen3 = [15, 19, 57, 70, 148, 249, 127, 291];

    /// <summary>Gen 4 hidden machine moves as Poke Transfer checks them (Serebii's Poke Transfer page: Cut, Fly, Surf, Strength,
    /// Defog, Whirlpool, Waterfall, Rock Climb).</summary>
    private static readonly HashSet<ushort> HmGen4 = [15, 19, 57, 70, 432, 250, 127, 431];

    private const int LastGen1Species = 151;
    private const int LastGen1Move = 165;
    private const int Pichu = 172;

    /// <summary>Every from/to pair of Gen 1-5 (from != to), in order.</summary>
    public static IReadOnlyList<VaultRoute> Table { get; } = BuildTable();

    public static VaultRoute? Find(int from, int to) => Table.FirstOrDefault(r => r.From == from && r.To == to);

    /// <summary>Fits <paramref name="pk"/> to <paramref name="target"/>: the same Pokemon when the save holds its type already,
    /// else the converted one along the official path, or a refusal. Never changes <paramref name="pk"/>.</summary>
    public static VaultConversion Convert(PKM pk, SaveFile target)
    {
        if (target.PKMType == pk.GetType())
        {
            return target.IsCompatiblePKM(pk)
                ? new VaultConversion(pk, "same generation", null, [])
                : Refuse("same generation", Incompatible(pk, target));
        }

        int from = pk.Format, to = target.Generation;
        if (from is < 1 or > MaxGeneration || to is < 1 or > MaxGeneration)
        {
            return Refuse("none", $"Tallgrass moves Pokémon between Gen 1 to Gen {MaxGeneration} games for now (this is Gen {from} to Gen {to}); "
                + "the 3DS paths (Poke Transporter, Pokémon Bank) are not in Tallgrass yet.");
        }

        if (Find(from, to) is not { } route || !route.Allowed)
        {
            return Refuse(Find(from, to)?.Name ?? "none", Find(from, to)?.Rule ?? $"There is no way to move a Pokémon from Gen {from} to Gen {to}.");
        }

        var notes = new List<string>();
        var current = pk.Clone();
        while (current.Format != to)
        {
            var step = current.Format == 2 && to == 1 ? 1 : current.Format + 1;
            if (StepRefusal(current, step) is { } why)
            {
                return Refuse(route.Name, why);
            }

            current = Step(current, step, notes);
        }

        if (current.GetType() != target.PKMType)
        {
            return Refuse(route.Name, $"A Gen {to} Pokémon does not fit this save's Pokémon format ({target.PKMType.Name}).");
        }

        if (current.Species > target.MaxSpeciesID || current.Moves.Any(m => m > target.MaxMoveID))
        {
            return Refuse(route.Name, $"{Name(current)} or one of its moves does not exist in this game.");
        }

        return target.IsCompatiblePKM(current)
            ? new VaultConversion(current, route.Name, null, notes)
            : Refuse(route.Name, Incompatible(current, target));
    }

    /// <summary>The refusal reason for moving <paramref name="pk"/> into <paramref name="target"/>, or null when the move is allowed
    /// (for a view that shows the reason before any write).</summary>
    public static string? Check(PKM pk, SaveFile target) => Convert(pk, target).Refusal;

    /// <summary>One line per table row (the --vault-routes verb).</summary>
    public static string Line(VaultRoute r) => $"Gen {r.From} -> Gen {r.To} | {(r.Allowed ? "allowed" : "refused")} | {r.Name} | {r.Rule}";

    private static string? StepRefusal(PKM pk, int step)
    {
        var name = Name(pk);
        if (pk.IsEgg)
        {
            return step switch
            {
                1 => "The Time Capsule cannot send Eggs to a Gen 1 game.",
                4 => "Pal Park cannot take Eggs: hatch it first.",
                _ => "Poke Transfer cannot send Eggs: hatch it first.",
            };
        }

        switch (step)
        {
            case 1:
                if (pk.Species > LastGen1Species)
                {
                    return $"{name} did not exist in Gen 1: the Time Capsule only lets the first 151 Pokémon into a Gen 1 game.";
                }

                if (pk.Moves.FirstOrDefault(m => m > LastGen1Move) is var gen2Move and > 0)
                {
                    return $"{name} knows {MoveName(gen2Move)}, a move from Gen 2: the Time Capsule refuses Pokémon with moves Gen 1 does not have. "
                        + "Make it forget the move in a Gen 2 game first.";
                }

                return null;
            case 4:
                if (pk.HeldItem is >= FirstGen3Mail and <= LastGen3Mail)
                {
                    return $"{name} is holding Mail: the Mail is lost when a Pokémon moves to a DS game, so Pal Park refuses it. Take the Mail off first.";
                }

                return pk.Moves.FirstOrDefault(HmGen3.Contains) is var hm3 and > 0
                    ? $"{name} knows {MoveName(hm3)}, a hidden machine move: Pal Park refuses Pokémon that know HM moves. Make it forget the move first (Move Deleter)."
                    : null;
            case 5:
                if (pk.Species == Pichu && pk.Form == 1)
                {
                    return "Poke Transfer refuses the Spiky-eared Pichu.";
                }

                return pk.Moves.FirstOrDefault(HmGen4.Contains) is var hm4 and > 0
                    ? $"{name} knows {MoveName(hm4)}, a hidden machine move: Poke Transfer refuses Pokémon that know HM moves. Make it forget the move first (Move Deleter)."
                    : null;
            default:
                return null;
        }
    }

    private static PKM Step(PKM pk, int step, List<string> notes)
    {
        switch (pk, step)
        {
            case (PK1 pk1, 2):
                return pk1.ConvertToPK2();
            case (PK2 pk2, 1):
                if (pk2.HeldItem != 0)
                {
                    notes.Add("Gen 1 has no held items: its item is kept only as Gen 1 catch-rate data");
                }

                return pk2.ConvertToPK1();
            case (PK3 pk3, 4):
                return pk3.ConvertToPK4();
            case (PK4 pk4, 5):
                var pk5 = pk4.ConvertToPK5();
                if (pk5.HeldItem != 0)
                {
                    notes.Add("its held item stayed behind (Poke Transfer sends Pokémon without items)");
                    pk5.HeldItem = 0;
                }

                return pk5;
            default:
                throw new InvalidOperationException($"No converter from {pk.GetType().Name} to Gen {step}.");
        }
    }

    private static List<VaultRoute> BuildTable()
    {
        const string capsule = "Time Capsule";
        var rows = new List<VaultRoute>();
        for (var from = 1; from <= MaxGeneration; from++)
        {
            for (var to = 1; to <= MaxGeneration; to++)
            {
                if (from == to)
                {
                    continue;
                }

                rows.Add((from, to) switch
                {
                    (1, 2) => new VaultRoute(1, 2, true, capsule, "Every Gen 1 Pokémon can go to Gen 2 as it is."),
                    (2, 1) => new VaultRoute(2, 1, true, capsule, "Only the first 151 Pokémon, knowing only Gen 1 moves, and no Eggs; a held item is kept only as Gen 1 catch-rate data."),
                    (3, 4) => new VaultRoute(3, 4, true, "Pal Park", "No Eggs and no Pokémon that know an HM move (Cut, Fly, Surf, Strength, Flash, Rock Smash, Waterfall, Dive) and none holding Mail; other held items go along."),
                    (4, 5) => new VaultRoute(4, 5, true, "Poke Transfer", "No Eggs, no Pokémon that know an HM move (Cut, Fly, Surf, Strength, Defog, Whirlpool, Waterfall, Rock Climb), no Spiky-eared Pichu; held items stay behind."),
                    (3, 5) => new VaultRoute(3, 5, true, "Pal Park, then Poke Transfer", "Both rule sets: no Eggs, no HM moves of Gen 3 or Gen 4; held items stay behind."),
                    ( <= 2, _) => new VaultRoute(from, to, false, "none",
                        $"Game Boy games have no link to Game Boy Advance or DS games, so a Gen {from} Pokémon cannot go to Gen {to} (only the 3DS Virtual Console releases send them on, to Gen 7)."),
                    (_, <= 2) => new VaultRoute(from, to, false, "none",
                        $"{(from == 3 ? "Game Boy Advance" : "DS")} games cannot link to Game Boy games, so a Gen {from} Pokémon cannot go back to Gen {to}."),
                    (4, 3) => new VaultRoute(4, 3, false, "none", "Pal Park is one-way: a Pokémon that moved to a DS game cannot go back to a Game Boy Advance game."),
                    (5, 3) => new VaultRoute(5, 3, false, "none", "Pal Park and Poke Transfer are one-way: a Gen 5 Pokémon cannot go back to a Game Boy Advance game."),
                    _ => new VaultRoute(from, to, false, "none", "Poke Transfer is one-way: a Pokémon in a Gen 5 game cannot go back to a Gen 4 game."),
                });
            }
        }

        return rows;
    }

    private static string Incompatible(PKM pk, SaveFile target) =>
        pk is GBPKM gb && target is SAV1 or SAV2 && gb.Japanese != (target is SAV1 s1 ? s1.Japanese : ((SAV2)target).Japanese)
            ? "Japanese and international Game Boy games cannot trade with each other."
            : $"{Name(pk)} does not fit this save (PKHeX refuses it for {target.Version}).";

    private static VaultConversion Refuse(string route, string why) => new(null, route, why, []);

    private static string Name(PKM pk) => SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English);

    private static string MoveName(ushort move) => GameInfo.GetStrings("en").movelist is { } list && move < list.Length ? list[move] : $"move {move}";
}
