using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-QA2 (check C3 of research_notes/ui-research/07-design-qa.md): no new raw colours, font sizes, corner radii,
/// off-grid spacings or inline durations in src/Tallgrass.App outside Theme/. Source scan, no app needed. Today's hits live in
/// QaBaselines/token.txt (file|rule|snippet|task that clears it); the test fails on a hit that is not baselined, and the
/// baseline may only shrink (a baselined hit that is gone is reported in test-results/token-lint.txt: delete its line).</summary>
public sealed class TokenLintTests
{
    private sealed record Rule(string Name, Regex Pattern, Func<Match, string, bool>? Offends = null);

    private static readonly Rule[] Rules =
    [
        new("raw-hex-colour", new Regex(@"#[0-9A-Fa-f]{6,8}\b"), (_, file) => !file.EndsWith("App.axaml", StringComparison.Ordinal)),
        new("raw-colour-call", new Regex(@"\b(Color|Brush)\.(FromRgb|FromArgb|Parse)\(")),
        new("raw-font-size", new Regex(@"\bFontSize\s*=\s*""?\d[\d.]*""?")),
        new("raw-corner-radius", new Regex(@"\bCornerRadius\s*=\s*""?\d[\d.,]*""?|new\s+CornerRadius\(\s*\d[\d.,\s]*\)")),
        new("off-grid-thickness", new Regex(@"new\s+Thickness\(([^)]*)\)|\b(?:Margin|Padding)\s*=\s*""([\d.,\s-]+)"""), OffGrid),
        new("off-grid-spacing", new Regex(@"\b(?:Row|Column)?Spacing\s*=\s*""?(\d[\d.]*)""?"), OffGrid),
        new("inline-duration", new Regex(@"TimeSpan\.FromMilliseconds\(\s*\d[\d.]*")),
        new("blur-effect", new Regex(@"\bBlurEffect\b")),
    ];

    private static readonly string[] ExpectedRules =
        ["blur-effect", "inline-duration", "off-grid-spacing", "off-grid-thickness", "raw-colour-call", "raw-corner-radius", "raw-font-size", "raw-hex-colour"];

    /// <summary>True when any numeric argument is not a multiple of 4 (the 4 px spacing grid, design-v2).</summary>
    private static bool OffGrid(Match m, string file)
    {
        var args = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
        foreach (var part in args.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            if (double.TryParse(part, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
                && Math.Abs(v % 4) > 1e-9) return true;
        }
        return false;
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException("repo root (Tallgrass.sln) not found");
    }

    /// <summary>Every hit as "file|rule|snippet", in file order; the same snippet twice in a file is listed twice.</summary>
    internal static List<string> Scan(string appDir)
    {
        var hits = new List<string>();
        var files = Directory.EnumerateFiles(appDir, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".axaml", StringComparison.Ordinal))
            .Select(f => (Full: f, Rel: Path.GetRelativePath(appDir, f).Replace('\\', '/')))
            .Where(f => !f.Rel.StartsWith("Theme/", StringComparison.Ordinal) && !f.Rel.StartsWith("obj/", StringComparison.Ordinal)
                && !f.Rel.StartsWith("bin/", StringComparison.Ordinal) && f.Rel != "JourneyCardRenderer.cs" && f.Rel != "YearCardRenderer.cs" && f.Rel != "TeamCardRenderer.cs")
            .OrderBy(f => f.Rel, StringComparer.Ordinal);
        foreach (var (full, rel) in files)
        {
            foreach (var line in File.ReadLines(full))
            {
                var t = line.TrimStart();
                if (t.StartsWith("//", StringComparison.Ordinal) || t.StartsWith("<!--", StringComparison.Ordinal)) continue;
                foreach (var rule in Rules)
                    foreach (Match m in rule.Pattern.Matches(line))
                        if (rule.Offends?.Invoke(m, rel) ?? true)
                            hits.Add($"{rel}|{rule.Name}|{Regex.Replace(m.Value, @"\s+", " ")}");
            }
        }
        return hits;
    }

    private static List<(string Key, string Owner)> ReadBaseline(string path) =>
        File.ReadAllLines(path)
            .Where(l => l.Trim().Length > 0 && !l.StartsWith('#'))
            .Select(l => { var i = l.LastIndexOf('|'); return (l[..i], l[(i + 1)..].Trim()); })
            .ToList();

    [Fact]
    public void NoRawColoursSizesSpacingsOrDurationsOutsideTheTheme()
    {
        var root = RepoRoot();
        var hits = Scan(Path.Combine(root, "src", "Tallgrass.App"));
        var baseline = ReadBaseline(Path.Combine(root, "tests", "Tallgrass.App.Tests", "QaBaselines", "token.txt"));

        var allowed = baseline.GroupBy(b => b.Key).ToDictionary(g => g.Key, g => g.Count());
        var found = hits.GroupBy(h => h).ToDictionary(g => g.Key, g => g.Count());
        var fresh = found.Where(f => f.Value > allowed.GetValueOrDefault(f.Key)).Select(f => f.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var gone = allowed.Where(a => a.Value > found.GetValueOrDefault(a.Key)).Select(a => a.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();

        var report = new StringBuilder();
        report.AppendLine("Token lint (C3, V115-QA2): " + hits.Count + " hits, " + baseline.Count + " baselined, " + fresh.Count + " new, " + gone.Count + " cleared");
        foreach (var rule in Rules)
            report.AppendLine("  " + rule.Name + ": " + hits.Count(h => h.Split('|')[1] == rule.Name));
        report.AppendLine("NEW (fix with a theme token, or the clearing task of the baseline owner):");
        foreach (var f in fresh) report.AppendLine("  " + f);
        report.AppendLine("CLEARED (delete these lines from QaBaselines/token.txt; the baseline may only shrink):");
        foreach (var g in gone) report.AppendLine("  " + g);
        report.AppendLine("BASELINED (owner = task that clears it):");
        foreach (var b in baseline) report.AppendLine("  " + b.Key + " -> " + b.Owner);
        var dir = Directory.CreateDirectory(Path.Combine(root, "test-results")).FullName;
        File.WriteAllText(Path.Combine(dir, "token-lint.txt"), report.ToString());

        Assert.True(fresh.Count == 0, "New raw design values outside Theme/ (see test-results/token-lint.txt):\n" + string.Join("\n", fresh));
    }

    [Fact]
    public void LintCatchesEachRuleOnASyntheticFile()
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "tg-token-lint-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "Sample.cs"), string.Join("\n",
                "var a = Color.Parse(\"#12AB34\");",
                "var b = new TextBlock { FontSize = 13 };",
                "var c = new Border { CornerRadius = new CornerRadius(6), Margin = new Thickness(5, 8) };",
                "var d = TimeSpan.FromMilliseconds(200);",
                "var ok = new Thickness(8, 12, 0, 4); // clean",
                "var e = new BlurEffect();",
                "var f = new StackPanel { Spacing = 6 };",
                "var okSpacing = new Grid { RowSpacing = 8 }; // clean"));
            var rules = Scan(dir).Select(h => h.Split('|')[1]).Distinct().Order().ToList();
            Assert.Equal(ExpectedRules, rules);
            Assert.DoesNotContain(Scan(dir), h => h.Contains("Thickness(8, 12, 0, 4)"));
            Assert.DoesNotContain(Scan(dir), h => h.Contains("RowSpacing = 8"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
