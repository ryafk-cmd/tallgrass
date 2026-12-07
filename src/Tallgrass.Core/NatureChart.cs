using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One nature of the chart: the stat it raises and lowers (both null when neutral) and the flavours it likes and dislikes.</summary>
public sealed record NatureRow(int Index, string Name, string? Raises, string? Lowers, string? Likes, string? Dislikes)
{
    public bool IsNeutral => Raises is null;
}

/// <summary>Task V154-2: the nature chart plus the natures suggested for a species. <see cref="Suggested"/> is empty for a species with no base stats.</summary>
public sealed record NatureCard(int Generation, IReadOnlyList<NatureRow> Suggested, IReadOnlyList<NatureRow> Chart);

/// <summary>Task V154-2 (plans/V154-2.md): the 25 natures from PKHeX's English list (index = 5 * raised + lowered over Atk, Def, Spe, SpA, SpD) and a
/// suggestion from the species' base stats. Generations 3 to 7 only; Generations 1 and 2 have no natures. Offline.</summary>
public static class NatureChart
{
    private static readonly string[] StatNames = ["Attack", "Defense", "Speed", "Sp. Atk", "Sp. Def"];
    private static readonly string[] Flavours = ["Spicy", "Sour", "Sweet", "Dry", "Bitter"];

    /// <summary>An attacking stat this far above the other makes a species physical or special; closer than this it is mixed.</summary>
    internal const int AttackerMargin = 10;

    /// <summary>A base Speed at or above this counts as fast.</summary>
    internal const int FastSpeed = 50;

    public static IReadOnlyList<NatureRow> All { get; } = Build();

    /// <summary>The card for a species number, or null for Generation 1 or 2 or when the generation does not have the species.</summary>
    public static NatureCard? Card(int generation, int species)
    {
        if (generation < 3 || PokemonReference.Card(generation, species, false) is not { } reference)
        {
            return null;
        }

        int Base(string label) => reference.Stats.First(s => s.Label == label).Value;
        var attack = Base("Attack");
        var spAttack = Base("Sp. Atk");
        var fast = Base("Speed") >= FastSpeed;
        string[] names = attack > spAttack + AttackerMargin
            ? ["Adamant", fast ? "Jolly" : "Brave"]
            : spAttack > attack + AttackerMargin
                ? ["Modest", fast ? "Timid" : "Quiet"]
                : ["Naive", "Hasty"];
        var suggested = names.Select(n => All.First(r => r.Name == n)).ToList();
        return new NatureCard(generation, suggested, All);
    }

    /// <summary>"Adamant (+Attack, -Sp. Atk)".</summary>
    public static string Describe(NatureRow row) => row.IsNeutral ? $"{row.Name} (neutral)" : $"{row.Name} (+{row.Raises}, -{row.Lowers})";

    private static List<NatureRow> Build()
    {
        var names = GameInfo.GetStrings("en").natures;
        var rows = new List<NatureRow>();
        for (var index = 0; index < 25; index++)
        {
            var raised = index / 5;
            var lowered = index % 5;
            rows.Add(raised == lowered
                ? new NatureRow(index, names[index], null, null, null, null)
                : new NatureRow(index, names[index], StatNames[raised], StatNames[lowered], Flavours[raised], Flavours[lowered]));
        }

        return rows;
    }
}
