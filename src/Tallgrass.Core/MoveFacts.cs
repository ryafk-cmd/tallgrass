using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V155-3: what the Pokemon reference card shows beside a move. Type and PP come from PKHeX; V164-2: <see cref="Power"/> and
/// <see cref="Accuracy"/> come from <see cref="MoveStats"/> (the games' own move tables, Gens 1-7). <see cref="Power"/> is null for status,
/// variable-power and fixed-damage moves; <see cref="Accuracy"/> is "—" for a move that never misses and null only when there is no row.</summary>
public sealed record MoveFacts(string Type, int? Power, int Pp, string? Accuracy = null)
{
    /// <summary>"Water · Pow 95 · 15 PP", leaving out the parts that do not exist.</summary>
    public string Text => $"{Type} · {Detail}";

    /// <summary>"Pow 95 · 15 PP" without the type (V156-3: the type is a coloured chip beside it).</summary>
    public string Detail => Power is { } power ? $"Pow {power} · {Pp} PP" : $"{Pp} PP";

    /// <summary>V164-2: <see cref="Detail"/> with accuracy, "Pow 95 · Acc 100 · 15 PP" (the reference-move-accuracy toggle).</summary>
    public string DetailWithAccuracy
    {
        get
        {
            var accuracy = Accuracy is null ? string.Empty : $"Acc {Accuracy} · ";
            return Power is { } power ? $"Pow {power} · {accuracy}{Pp} PP" : $"{accuracy}{Pp} PP";
        }
    }

    /// <summary>The facts of a move in the game's generation (1 to 7), or null when PKHeX has no entry for it there (PP 0: the move does not exist in that generation).</summary>
    public static MoveFacts? For(int generation, int moveId)
    {
        if (moveId < 1 || ContextOf(generation) is not { } context)
        {
            return null;
        }

        var types = MoveInfo.GetTypeTable(context);
        var pp = MoveInfo.GetPPTable(context);
        if (moveId >= types.Length || moveId >= pp.Length || pp[moveId] == 0)
        {
            return null;
        }

        // PKHeX's type table says Ghost for Curse from Gen 2; the games use the typeless "???" type until Gen 5.
        var type = moveId == Curse && generation is >= 2 and <= 4 ? "???" : TypeName(types[moveId]);
        var stat = MoveStats.Get(generation, moveId);
        return new MoveFacts(type, stat?.Power, pp[moveId], stat is null ? null : AccuracyText(generation, moveId, stat));
    }

    private const int Curse = 174;

    // "95", "—" (never misses), or with the earlier games of the generation that differ: "60 (D/P 70)".
    private static string AccuracyText(int generation, int moveId, MoveStats.Stat stat)
    {
        var text = Percent(stat.Accuracy);
        foreach (var (game, other) in MoveStats.Splits(generation, moveId))
        {
            text += $" ({game} {Percent(other.Accuracy)})";
        }

        return text;
    }

    private static string Percent(int? accuracy) => accuracy is { } a ? a.ToString(System.Globalization.CultureInfo.InvariantCulture) : "—";

    private static string TypeName(byte type) => type < 18 ? ((MoveType)type).ToString() : "???";

    private static EntityContext? ContextOf(int generation) => generation switch
    {
        1 => EntityContext.Gen1,
        2 => EntityContext.Gen2,
        3 => EntityContext.Gen3,
        4 => EntityContext.Gen4,
        5 => EntityContext.Gen5,
        6 => EntityContext.Gen6,
        7 => EntityContext.Gen7,
        _ => null,
    };
}
