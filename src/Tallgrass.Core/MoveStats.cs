using System.Globalization;
using System.Text.Json;

namespace Tallgrass.Core;

/// <summary>Task V164-2: base power and accuracy of every move of Gens 1-7, as each generation's own games store them
/// (Data/move-stats.json, built from Ryan's dumps by tools/move-stats/build.js and checked against pokeemerald-expansion; plans/V164-1.md).
/// Values follow the display rules there: no power for status, variable-power and fixed-damage moves; no accuracy for moves that never miss.
/// A generation holds its last game's values; <see cref="Splits"/> names the earlier games that differ (Nature Power, Hypnosis).</summary>
public static class MoveStats
{
    /// <summary>Power and accuracy as shown; null power = none, null accuracy = never misses.</summary>
    public sealed record Stat(int? Power, int? Accuracy);

    /// <summary>The other games of a generation whose table differs from its last game: json key to (generation, short name).</summary>
    private static readonly Dictionary<string, (int Generation, string Name)> Games = new(StringComparer.Ordinal)
    {
        ["rb"] = (1, "R/B"), ["gs"] = (2, "G/S"), ["rs"] = (3, "R/S"), ["frlg"] = (3, "FR/LG"), ["dp"] = (4, "D/P"), ["pt"] = (4, "Pt"),
        ["bw"] = (5, "B/W"), ["xy"] = (6, "X/Y"), ["sm"] = (7, "S/M"),
    };

    private static readonly Lazy<(Dictionary<(int, int), Stat> Gens, Dictionary<(int, int), List<(string Game, Stat Stat)>> Splits)> Data = new(Load);

    /// <summary>The move's power and accuracy in the generation (1 to 7), or null when the table has no row for it.</summary>
    public static Stat? Get(int generation, int moveId) => Data.Value.Gens.GetValueOrDefault((generation, moveId));

    /// <summary>Earlier games of the generation that store other values for the move ("D/P" for Hypnosis in Gen 4), oldest first.</summary>
    public static IReadOnlyList<(string Game, Stat Stat)> Splits(int generation, int moveId) =>
        Data.Value.Splits.TryGetValue((generation, moveId), out var list) ? list : [];

    private static (Dictionary<(int, int), Stat>, Dictionary<(int, int), List<(string, Stat)>>) Load()
    {
        var asm = typeof(MoveStats).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith(".move-stats.json", StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var doc = JsonDocument.Parse(new StreamReader(stream).ReadToEnd());
        var gens = new Dictionary<(int, int), Stat>();
        foreach (var gen in doc.RootElement.GetProperty("gens").EnumerateObject())
        {
            var generation = int.Parse(gen.Name, CultureInfo.InvariantCulture);
            foreach (var (id, stat) in Rows(gen.Value.GetString()!))
            {
                gens[(generation, id)] = stat;
            }
        }

        var splits = new Dictionary<(int, int), List<(string, Stat)>>();
        foreach (var game in doc.RootElement.GetProperty("games").EnumerateObject())
        {
            var (generation, label) = Games[game.Name];
            foreach (var (id, stat) in Rows(game.Value.GetString()!))
            {
                if (!splits.TryGetValue((generation, id), out var list))
                {
                    splits[(generation, id)] = list = [];
                }

                list.Add((label, stat));
            }
        }

        return (gens, splits);
    }

    // "id:power/accuracy" pairs, "-" for none.
    private static IEnumerable<(int Id, Stat Stat)> Rows(string text)
    {
        foreach (var pair in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = pair.IndexOf(':', StringComparison.Ordinal);
            var values = pair[(colon + 1)..].Split('/');
            yield return (int.Parse(pair[..colon], CultureInfo.InvariantCulture), new Stat(Number(values[0]), Number(values[1])));
        }
    }

    private static int? Number(string value) => value == "-" ? null : int.Parse(value, CultureInfo.InvariantCulture);
}
