namespace Tallgrass.Core;

/// <summary>Task V17-4a: the Hub look gives every game one accent colour (focus ring, Continue button, progress). One table here so
/// every page asks the same place; a game or hack not in the table gets <see cref="Default"/> (Emerald green).</summary>
public static class GameAccent
{
    public const string Default = "#3DDC97";

    private static readonly Dictionary<string, string> Table = new(StringComparer.Ordinal)
    {
        // The ten the design boards show (artifacts/v17-design-v2), then the same hue families for the rest.
        ["emerald"] = "#3DDC97",
        ["firered"] = "#FF6A4D",
        ["heartgold"] = "#F2C14E",
        ["platinum"] = "#A9B8FF",
        ["black 2"] = "#6CC7FF",
        ["x"] = "#4DA3FF",
        ["omega ruby"] = "#FF5C72",
        ["ultra sun"] = "#FFA53D",
        ["crystal"] = "#6FE3F0",
        ["red"] = "#FF6B5B",
        ["blue"] = "#6FA0FF",
        ["yellow"] = "#FFD84D",
        ["gold"] = "#E8B53C",
        ["silver"] = "#C3CDD8",
        ["ruby"] = "#FF5C72",
        ["sapphire"] = "#5C8CFF",
        ["leafgreen"] = "#7BE05A",
        ["diamond"] = "#8FB4FF",
        ["pearl"] = "#F4A8D4",
        ["soulsilver"] = "#C3CDD8",
        ["black"] = "#9AA7B4",
        ["white"] = "#E8EEF4",
        ["white 2"] = "#8FD0FF",
        ["y"] = "#FF6A8E",
        ["alpha sapphire"] = "#5C8CFF",
        ["sun"] = "#FFA53D",
        ["moon"] = "#A98CFF",
        ["ultra moon"] = "#8A7CFF",
    };

    /// <summary>Every accent the app can pick (the table's values plus <see cref="Default"/>), "#RRGGBB", each once.</summary>
    public static IReadOnlyList<string> All { get; } = [.. Table.Values.Append(Default).Distinct(StringComparer.Ordinal)];

    /// <summary>The label colour for text drawn on this game's accent (Continue button, chips): near-black or near-white, whichever contrasts more.</summary>
    public static string LabelFor(string? title) => Contrast.LabelOn(For(title));

    /// <summary>True when the table has this title's game (so <see cref="For"/> is its own colour, not the fallback).</summary>
    public static bool Known(string? title) => !string.IsNullOrWhiteSpace(title) && Table.ContainsKey(FamilyKey(title));

    /// <summary>The accent hex ("#RRGGBB") for a game title such as "Pokémon Crystal (Rev 1)"; <see cref="Default"/> when unknown.</summary>
    public static string For(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return Default;
        }

        return Table.TryGetValue(FamilyKey(title), out var hex) ? hex : Default;
    }

    /// <summary>The game's short family name ("crystal", "black 2") from a title such as "Pokémon Crystal Version (Rev 1)".</summary>
    public static string FamilyKey(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return "";
        }

        var key = HackCatalogue.GameFamily(title);
        if (key.StartsWith("pokemon ", StringComparison.Ordinal))
        {
            key = key["pokemon ".Length..];
        }

        if (key.EndsWith(" version", StringComparison.Ordinal))
        {
            key = key[..^" version".Length];
        }

        return key.Trim();
    }
}
