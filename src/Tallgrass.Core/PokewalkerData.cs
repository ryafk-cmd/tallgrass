using System.Text.Json.Nodes;

namespace Tallgrass.Core;

/// <summary>One step tier of a chance table: from <see cref="Steps"/> steps on, the chance is <see cref="Pct"/> percent.</summary>
public sealed record WalkerChance(int Steps, double Pct);

/// <summary>A course Pokemon. <see cref="Chances"/> is its own table (group A, and group B where it does not depend on A);
/// <see cref="ChancesByA"/> holds one table per group A Pokemon (group B members whose odds depend on which A went along).
/// Group C has neither: it takes whatever A and B leave.</summary>
public sealed record WalkerPokemon(int Dex, string Name, int Level, int Steps, IReadOnlyList<WalkerChance> Chances, IReadOnlyList<IReadOnlyList<WalkerChance>> ChancesByA);

/// <summary>An item a course can give: percent per step tier (<see cref="WalkerCourse.ItemTierSteps"/>).</summary>
public sealed record WalkerItem(string Name, IReadOnlyList<double> Pct);

/// <summary>One of the 27 Pokewalker courses, in <c>PokewalkerCourse4</c> order (<see cref="Id"/>).</summary>
public sealed record WalkerCourse(int Id, string Name, string Location, IReadOnlyList<string> Types, string Unlock, int UnlockWatts,
    IReadOnlyList<IReadOnlyList<WalkerPokemon>> Groups, IReadOnlyList<int> ItemTierSteps, IReadOnlyList<WalkerItem> Items);

/// <summary>Task V18-3: the Pokewalker course tables (Data/pokewalker-courses.json, built by tools/win/gen-walker-data.ps1 from the
/// public Serebii tables) and the roll maths on them. Pure data and arithmetic, no save access.</summary>
public static class PokewalkerData
{
    public const string ResourceName = "pokewalker-courses.json";

    private static IReadOnlyList<WalkerCourse>? courses;

    /// <summary>The courses from the embedded file (empty when the resource is missing).</summary>
    public static IReadOnlyList<WalkerCourse> Courses => courses ??= LoadEmbedded();

    private static IReadOnlyList<WalkerCourse> LoadEmbedded()
    {
        var asm = typeof(PokewalkerData).Assembly;
        var resource = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(ResourceName, StringComparison.Ordinal));
        if (resource is null)
        {
            return [];
        }

        using var stream = asm.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
        return Parse(reader.ReadToEnd());
    }

    public static IReadOnlyList<WalkerCourse> Parse(string json)
    {
        var root = JsonNode.Parse(json)!;
        return [.. root["courses"]!.AsArray().Select(c => ParseCourse(c!))];
    }

    private static WalkerCourse ParseCourse(JsonNode c) => new(
        (int)c["id"]!, (string)c["name"]!, (string?)c["location"] ?? "", [.. c["types"]!.AsArray().Select(t => (string)t!)],
        (string?)c["unlock"] ?? "", (int?)c["unlockWatts"] ?? 0,
        [.. c["groups"]!.AsArray().Select(g => (IReadOnlyList<WalkerPokemon>)[.. g!.AsArray().Select(p => ParsePokemon(p!))])],
        [.. c["itemTierSteps"]!.AsArray().Select(t => (int)t!)],
        [.. c["items"]!.AsArray().Select(i => new WalkerItem((string)i!["name"]!, [.. i["pct"]!.AsArray().Select(p => (double)p!)]))]);

    private static WalkerPokemon ParsePokemon(JsonNode p) => new(
        (int)p["dex"]!, (string)p["name"]!, (int)p["level"]!, (int?)p["steps"] ?? 0,
        p["chances"] is JsonArray own ? ParseTable(own) : [],
        p["chancesByA"] is JsonArray byA ? [.. byA.Select(e => ParseTable(e!["chances"]!.AsArray()))] : []);

    private static IReadOnlyList<WalkerChance> ParseTable(JsonArray a) => [.. a.Select(x => new WalkerChance((int)x!["steps"]!, (double)x["pct"]!))];

    /// <summary>The percent of the table at <paramref name="steps"/>: the entry of the highest tier at or below it (0 below the first).</summary>
    public static double ChanceAt(IReadOnlyList<WalkerChance> table, int steps)
    {
        var pct = 0.0;
        foreach (var t in table)
        {
            if (t.Steps <= steps)
            {
                pct = t.Pct;
            }
        }

        return pct;
    }

    /// <summary>One radar search: which of the stroll's three Pokemon (group index 0-2) turns up at <paramref name="steps"/> steps.
    /// <paramref name="picked"/> holds the member index chosen at departure from each group. A and B use their tables
    /// (B's by A when it has per-A tables), C takes the remainder; a member that needs more steps than walked is skipped.
    /// <paramref name="roll"/> is a random number in [0, 100).</summary>
    public static int RollEncounter(WalkerCourse course, int[] picked, int steps, double roll)
    {
        var a = course.Groups[0][picked[0]];
        var b = course.Groups[1][picked[1]];
        var pA = steps >= a.Steps ? ChanceAt(a.Chances, steps) : 0;
        var pB = steps >= b.Steps ? ChanceAt(b.ChancesByA.Count > picked[0] ? b.ChancesByA[picked[0]] : b.Chances, steps) : 0;
        if (roll < pA)
        {
            return 0;
        }

        return roll < pA + pB ? 1 : 2;
    }

    /// <summary>One dowsing roll: the index into <see cref="WalkerCourse.Items"/> at <paramref name="steps"/> steps, or -1 when
    /// nothing is found (the column does not reach 100%). <paramref name="roll"/> is in [0, 100).</summary>
    public static int RollItem(WalkerCourse course, int steps, double roll)
    {
        var tier = 0;
        for (var i = 0; i < course.ItemTierSteps.Count; i++)
        {
            if (course.ItemTierSteps[i] <= steps)
            {
                tier = i;
            }
        }

        var acc = 0.0;
        for (var i = 0; i < course.Items.Count; i++)
        {
            acc += course.Items[i].Pct[tier];
            if (roll < acc)
            {
                return i;
            }
        }

        return -1;
    }
}
