using System.Text.RegularExpressions;

namespace Tallgrass.Core;

/// <summary>Task V12-4: the facets a ROM hack can be filtered by. What a hack is like comes from the catalogue's tags
/// (hacks.json); a hack the catalogue says nothing about on a facet has the value <see cref="HackFacets.Unknown"/>, shown
/// as "unknown" rather than guessed.</summary>
public enum HackFacetKey
{
    BaseGame,
    Difficulty,
    Region,
    GenPokemon,
    QualityOfLife,
    Completeness,
    Translation,
}

/// <summary>One value of one facet, e.g. (Completeness, "Complete"). Value equality, so it lives in sets.</summary>
public sealed record HackFacetValue(HackFacetKey Key, string Value)
{
    public bool IsUnknown => Value == HackFacets.Unknown;

    /// <summary>Chip text: "Base: Pokémon Crystal", "Difficulty: unknown".</summary>
    public string Label => HackFacets.Title(Key) + ": " + Value;
}

public static partial class HackFacets
{
    public const string Unknown = "unknown";

    public static string Title(HackFacetKey key) => key switch
    {
        HackFacetKey.BaseGame => "Base",
        HackFacetKey.Difficulty => "Difficulty",
        HackFacetKey.Region => "Region",
        HackFacetKey.GenPokemon => "Pokémon",
        HackFacetKey.QualityOfLife => "QoL",
        HackFacetKey.Completeness => "State",
        HackFacetKey.Translation => "Translation",
        _ => key.ToString(),
    };

    /// <summary>The facet values of one library entry: an empty list for an official game; for a hack, one or more values for
    /// every facet (<see cref="Unknown"/> when nothing is known).</summary>
    public static IReadOnlyList<HackFacetValue> For(LibraryEntry entry, IReadOnlyList<LibraryEntry> manifest, HackCatalogue catalogue)
    {
        var info = HackTileInfo.For(entry, manifest, catalogue);
        if (info is null)
        {
            return [];
        }

        var tags = (catalogue.FindById(entry.HackId)?.TagList ?? []).Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0).ToList();
        var values = new List<HackFacetValue> { new(HackFacetKey.BaseGame, info.BasedOn ?? Unknown) };
        values.AddRange(FromTags(tags));
        return values;
    }

    private static IEnumerable<HackFacetValue> FromTags(List<string> tags)
    {
        yield return One(HackFacetKey.Difficulty, tags, ("Difficulty modes", t => t.Contains("difficult", StringComparison.Ordinal) || t.Contains("kaizo", StringComparison.Ordinal)));
        yield return One(HackFacetKey.Region, tags,
            ("New region", t => t.Contains("new region", StringComparison.Ordinal)),
            ("Remake", t => t.Contains("remake", StringComparison.Ordinal)));

        var gens = tags.Select(t => GenTag().Match(t)).Where(m => m.Success).Select(m => "Gen " + m.Groups[1].Value + " Pokémon").Distinct().Order().ToList();
        foreach (var g in gens.Count == 0 ? [Unknown] : gens)
        {
            yield return new HackFacetValue(HackFacetKey.GenPokemon, g);
        }

        yield return One(HackFacetKey.QualityOfLife, tags, ("Quality of life", t => t == "qol" || t.Contains("quality of life", StringComparison.Ordinal)));
        yield return One(HackFacetKey.Completeness, tags,
            ("Complete", t => t.Contains("complete", StringComparison.Ordinal) && !t.Contains("incomplete", StringComparison.Ordinal)),
            ("Beta", t => t.Contains("beta", StringComparison.Ordinal) || t.Contains("demo", StringComparison.Ordinal) || t.Contains("wip", StringComparison.Ordinal)
                || t.Contains("incomplete", StringComparison.Ordinal)));
        yield return One(HackFacetKey.Translation, tags, ("Fan translation", t => t.Contains("translation", StringComparison.Ordinal)));
    }

    private static HackFacetValue One(HackFacetKey key, List<string> tags, params (string Value, Func<string, bool> Test)[] rules)
    {
        foreach (var (value, test) in rules)
        {
            if (tags.Any(test))
            {
                return new HackFacetValue(key, value);
            }
        }

        return new HackFacetValue(key, Unknown);
    }

    /// <summary>The chips a library with these hacks offers, in facet order: every value present, "unknown" last. A facet where
    /// no hack has a known value is left out (a row of "unknown" would filter nothing useful); the base game is offered once
    /// two or more bases exist.</summary>
    public static IReadOnlyList<HackFacetValue> Offered(IEnumerable<IReadOnlyList<HackFacetValue>> perHack)
    {
        var all = perHack.SelectMany(v => v).Distinct().ToList();
        var offered = new List<HackFacetValue>();
        foreach (var key in Enum.GetValues<HackFacetKey>())
        {
            var values = all.Where(v => v.Key == key).OrderBy(v => v.IsUnknown).ThenBy(v => v.Value, StringComparer.Ordinal).ToList();
            var known = values.Count(v => !v.IsUnknown);
            if (key == HackFacetKey.BaseGame ? values.Count > 1 : known > 0)
            {
                offered.AddRange(values);
            }
        }

        return offered;
    }

    [GeneratedRegex(@"gen(?:eration)?\s*(\d)")]
    private static partial Regex GenTag();
}
