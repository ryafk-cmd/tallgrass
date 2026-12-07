using System.Text.RegularExpressions;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V146-6a (editor audit TGU-14, docs/design-system.md rule 7): UI text says "Pokémon" and "Pokédex" with the
/// accent. Scans one-line string literals that contain a space in src/Tallgrass.App and src/Tallgrass.Core, and the visible
/// axaml attributes. Exempt, as in tools/pokemon-spelling.js: game titles ("Pokemon Emerald", no-intro "Pokemon - "),
/// comments, regex/file/path lines, literals compared or matched as data, and interpolation holes. Source scan, no app.</summary>
public sealed class PokemonSpellingTests
{
    private const string Titles = "Red|Blue|Yellow|Green|Gold|Silver|Crystal|Ruby|Sapphire|Emerald|FireRed|LeafGreen|Fire Red|Leaf Green|" +
        "Diamond|Pearl|Platinum|HeartGold|SoulSilver|Heart Gold|Soul Silver|Black|White|X|Y|Omega|Alpha|Sun|Moon|Ultra|" +
        "Mystery|Stadium|Pinball|Trading|Colosseum|XD|Ranger|Snap|Puzzle|Dash|Conquest|Rumble|Version|Unbound|Radical|" +
        "Glazed|Gaia|Prism|Quetzal|Clover|Insurgence|Reborn|Uranium|Let's Go";

    private static readonly Regex Word = new(@"(?<![{.\w/\\])Poke(mon|dex)\b(?!\s*-\s)(?!\s+(?:" + Titles + @")\b)(?![.(\[_/\\]\w)");
    private static readonly Regex Literal = new(@"\$?@?""(?:[^""\\\n]|\\.)*""");
    private static readonly Regex CharLiteral = new(@"'(?:[^'\\]|\\.)'");
    private static readonly Regex Hole = new(@"\{[^{}]*\}");
    private static readonly Regex PathLike = new(@"[\\/]\w");
    private static readonly Regex Escape = new(@"\\[nrt""\\]");
    private static readonly Regex SkipLine = new(@"^\s*//|Regex|\bFile\.|Path\.|\.sav\b|\.json\b|Console\.|StartsWith|EndsWith|Contains\(|Equals|IndexOf|Replace\(|Split\(|[=!]= ""|appendChild");
    private static readonly Regex Attr = new(@"\b(?:Text|Content|Header|ToolTip\.Tip|Watermark|PlaceholderText|Title)=""([^""]*)""");

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException("repo root (Tallgrass.sln) not found");
    }

    /// <summary>The unaccented UI words on one line ("Pokemon"/"Pokedex"), empty when the line is fine.</summary>
    internal static List<string> LineHits(string line, bool axaml)
    {
        var hits = new List<string>();
        if (axaml)
        {
            foreach (Match a in Attr.Matches(line))
                hits.AddRange(Word.Matches(a.Groups[1].Value).Select(w => w.Value));
            return hits;
        }
        if (SkipLine.IsMatch(line)) return hits;
        var masked = CharLiteral.Replace(line, c => new string(' ', c.Length));
        foreach (Match m in Literal.Matches(masked))
        {
            var lit = line.Substring(m.Index, m.Length);
            if (!lit.Contains(' ', StringComparison.Ordinal) || PathLike.IsMatch(Escape.Replace(lit, ""))) continue;
            var text = lit.StartsWith('$') ? Hole.Replace(lit, " ") : lit;
            hits.AddRange(Word.Matches(text).Select(w => w.Value));
        }
        return hits;
    }

    [Theory]
    [InlineData("Text = \"No Pokemon yet\";", false, 1)]
    [InlineData("var s = $\"{n} Pokedex entries\";", false, 1)]
    [InlineData("<TextBlock Text=\"Send a Pokemon for a walk\"/>", true, 1)]
    [InlineData("Text = \"No Pokémon yet\";", false, 0)]
    [InlineData("Title = \"Pokemon Emerald Version\";", false, 0)]
    [InlineData("var n = \"Pokemon - Crystal Version (USA)\";", false, 0)]
    [InlineData("var s = $\"{Pokemon.Name} is here\";", false, 0)]
    [InlineData("if (name.StartsWith(\"Pokemon \", StringComparison.Ordinal))", false, 0)]
    [InlineData("// a Pokemon comment", false, 0)]
    [InlineData("var id = \"Pokemon\";", false, 0)]
    public void LineRulesCatchUiTextOnly(string line, bool axaml, int expected) =>
        Assert.Equal(expected, LineHits(line, axaml).Count);

    [Fact]
    public void UiTextSpellsPokemonWithTheAccent()
    {
        var root = RepoRoot();
        var bad = new List<string>();
        foreach (var project in new[] { "Tallgrass.App", "Tallgrass.Core" })
        {
            var dir = Path.Combine(root, "src", project);
            foreach (var file in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories))
            {
                var axaml = file.EndsWith(".axaml", StringComparison.Ordinal);
                if (!axaml && !file.EndsWith(".cs", StringComparison.Ordinal)) continue;
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) continue;
                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                    if (LineHits(lines[i], axaml).Count > 0)
                        bad.Add($"{Path.GetRelativePath(root, file)}:{i + 1}: {lines[i].Trim()}");
            }
        }
        Assert.True(bad.Count == 0, "Write \"Pokémon\"/\"Pokédex\" in UI text (docs/design-system.md rule 7; tools/pokemon-spelling.js --write fixes most):\n"
            + string.Join("\n", bad.Take(40)));
    }
}
