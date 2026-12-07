using System.Text.RegularExpressions;

namespace Tallgrass.Core;

/// <summary>Task D1-11: display names for library entries whose title comes from a file name (ROM hacks, and any
/// Gen 1-3 dump not in <see cref="KnownDumps"/>). Official dumps get their clean name from the KnownDumps table.</summary>
public static partial class LibraryTitles
{
    // A version tag in its own brackets: "(2.9.0)", "(v1.3)", "(1.3.1)". Tags with spaces ("(release 2025-11-21)") stay as written.
    [GeneratedRegex(@"\s*\((v?\d[\w.\-]*)\)")]
    private static partial Regex VersionTag();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();

    // Patch files are often named like "Pokemon.Dreamstone.Mysteries" or "pkmn_rowe": underscores and dots between letters are word breaks.
    [GeneratedRegex(@"(?<=\p{L})\.(?=\p{L})")]
    private static partial Regex LetterDots();

    /// <summary>Title for a hack made from a patch file (task V12-1): patch files are often named like "Pokemon.Dreamstone.Mysteries" or
    /// "pkmn_rowe", so underscores and dots between letters become spaces first, then <see cref="ForHack"/> tidies the rest.</summary>
    public static string ForPatch(string patchFileStem) => ForHack(LetterDots().Replace(patchFileStem.Replace('_', ' '), " "));

    /// <summary>"Pokemon Ambrosia (2.9.0)" becomes "Pokémon Ambrosia 2.9.0": a leading "Pokemon" word gets its accent and a
    /// bracketed version tag loses its brackets. Anything else in the name is kept.</summary>
    public static string ForHack(string fileStem)
    {
        var name = fileStem.Trim();
        if (name.StartsWith("Pokemon", StringComparison.Ordinal)
            && (name.Length == 7 || !char.IsLetterOrDigit(name[7])))
        {
            name = "Pokémon" + name[7..];
        }

        name = VersionTag().Replace(name, m => " " + m.Groups[1].Value);
        name = Spaces().Replace(name, " ").Trim();
        return name.Length > 0 ? name : fileStem;
    }
}
