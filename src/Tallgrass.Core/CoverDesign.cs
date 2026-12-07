namespace Tallgrass.Core;

/// <summary>Task V200-10: the words and the type of the designed Tallgrass cover, the fallback drawn when the player has supplied no art:
/// the frame takes the colour of the game's type (its box legend's type, so Red is Fire and Emerald is Dragon), a generation badge and
/// the catalogue title as lettering ("POKÉMON" over "Emerald"). Data only; the App draws it (DesignedCover).</summary>
public static class CoverDesign
{
    private static readonly Dictionary<string, string> TypeOf = new(StringComparer.OrdinalIgnoreCase)
    {
        ["red"] = "Fire", ["blue"] = "Water", ["green"] = "Grass", ["yellow"] = "Electric",
        ["gold"] = "Fire", ["silver"] = "Psychic", ["crystal"] = "Water",
        ["ruby"] = "Ground", ["sapphire"] = "Water", ["emerald"] = "Dragon", ["firered"] = "Fire", ["leafgreen"] = "Grass",
        ["diamond"] = "Steel", ["pearl"] = "Water", ["platinum"] = "Ghost", ["heartgold"] = "Fire", ["soulsilver"] = "Psychic",
        ["black"] = "Dragon", ["white"] = "Dragon", ["black 2"] = "Ice", ["white 2"] = "Ice",
        ["x"] = "Fairy", ["y"] = "Dark", ["omega ruby"] = "Ground", ["alpha sapphire"] = "Water",
        ["sun"] = "Psychic", ["moon"] = "Ghost", ["ultra sun"] = "Psychic", ["ultra moon"] = "Ghost",
    };

    /// <summary>The type whose colour frames the cover; "Normal" for a game not in the table (a hack keeps its base game's when named so).</summary>
    public static string TypeFor(LibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var word = TvShelf.ShortName(entry.Title);
        return TypeOf.TryGetValue(word, out var type) ? type : "Normal";
    }

    /// <summary>The badge in the cover's top-left corner: "GEN 3"; empty when the generation is unknown.</summary>
    public static string Badge(LibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Generation is >= 1 and <= 9 ? "GEN " + entry.Generation : "";
    }

    /// <summary>The cover lettering: a small series line and the big title word. A catalogue Pokémon title gives ("POKÉMON", "Emerald");
    /// a ROM hack gives ("ROM HACK", its name); any other title gives ("", the title).</summary>
    public static (string Series, string Title) Lettering(LibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var word = TvShelf.ShortName(entry.Title);
        var pokemon = entry.Title.StartsWith("Pokémon", StringComparison.OrdinalIgnoreCase) || entry.Title.StartsWith("Pokemon", StringComparison.OrdinalIgnoreCase);
        if (entry.IsHack)
        {
            return ("ROM HACK", word);
        }

        return pokemon && !string.Equals(word, entry.Title.Trim(), StringComparison.Ordinal) ? ("POKÉMON", word) : ("", word);
    }
}
