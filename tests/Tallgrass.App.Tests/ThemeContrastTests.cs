using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-QA3 (check C4, token pass, of research_notes/ui-research/07-design-qa.md): every declared text/surface and UI-part pair
/// of Theme/Palette/Colours.axaml, Light, Dark and HighContrast, against WCAG 2.2 (body and hint text 4.5:1, UI parts and focus 3:1; Tallgrass is stricter than WCAG
/// for hint text and disabled labels). Writes test-results/contrast.txt; fails on a failing pair that QaBaselines/contrast.txt does not list
/// (theme|foreground|background|task that clears it; the baseline may only shrink). Disabled labels have no token yet: V115-10a adds them and their pair.</summary>
public sealed class ThemeContrastTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>(foreground token, background token, needed ratio). A background of Surface or Selected is laid over Back first;
    /// Selected and SelectedHover sit on Surface, and NavOn (the lit nav pill) on Surface3, the worst case (the pill measured #D5E1DA in Light).</summary>
    private static readonly (string Fg, string Bg, double Need)[] Pairs =
    [
        ("Text", "Back", 4.5), ("Text", "Surface", 4.5), ("Text", "Selected", 4.5),
        ("Muted", "Back", 4.5), ("Muted", "Surface", 4.5),
        ("Dim", "Back", 4.5), ("Dim", "Surface", 4.5),
        ("Warn", "Back", 4.5), ("Warn", "Surface", 4.5),
        ("OnAccent", "Accent", 4.5),
        // Editor audit 15 Oct (TGU-8): the accent is also text (nav:checked, dexchip:checked, .kicker, .hubcount, padkey.on), so 4.5, not 3.0.
        ("Accent", "Back", 4.5), ("Accent", "Surface", 4.5),
        ("ControlEdge", "Back", 3.0), ("ControlEdge", "Surface1", 3.0), ("ControlEdge", "Surface2", 3.0),
        ("Text", "Surface1", 4.5), ("Text", "Surface2", 4.5), ("Text", "Surface3", 4.5),
        ("Muted", "Surface1", 4.5), ("Muted", "Surface2", 4.5), ("Muted", "Surface3", 4.5),
        ("Dim", "Surface1", 4.5), ("Dim", "Surface2", 4.5), ("Dim", "Surface3", 4.5),
        ("Disabled", "Back", 3.0), ("Disabled", "Surface1", 3.0), ("Disabled", "Surface2", 3.0),
        ("Accent", "Surface2", 4.5), ("Warn", "Surface1", 4.5),
        // LF2-1: Surface3 is the raised/hovered object, so its accent edge and control edges must still read.
        ("Accent", "Surface3", 4.5), ("ControlEdge", "Surface3", 3.0),
        // TGU-8: accent ink on the chosen wash and on the lit nav pill (NavOn over Surface3), warn ink on raised cards, text on hovered choices.
        ("Accent", "Selected", 4.5), ("Accent", "NavOn", 4.5),
        ("Warn", "Surface2", 4.5), ("Warn", "Surface3", 4.5),
        ("Text", "SelectedHover", 4.5),
    ];

    /// <summary>V146-6a (editor audit CONTRAST-TG): every ink on every selection/nav wash laid over Back and Surface1-3
    /// ("Wash@Base"); the audit found 31 Dark/HC pairs under 4.5 (HC Text on SelectedHover over Surface3 was 3.96).</summary>
    private static readonly (string Fg, string Bg, double Need)[] OverlayPairs =
        [.. from wash in new[] { "Selected", "SelectedHover", "Chosen", "ChosenHover", "NavOn" }
            from b in new[] { "Back", "Surface1", "Surface2", "Surface3" }
            from fg in new[] { "Text", "Muted", "Dim", "Accent" }
            select (fg, wash + "@" + b, 4.5)];

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException("repo root (Tallgrass.sln) not found");
    }

    /// <summary>The Tg*Brush colours of one theme dictionary, keyed without the "Tg" prefix and "Brush" suffix.</summary>
    private static Dictionary<string, string> Tokens(XDocument doc, string theme)
    {
        var dict = doc.Descendants().Single(e => e.Name.LocalName == "ResourceDictionary" && ((string?)e.Attribute(X + "Key") ?? "").Contains(theme + "}", StringComparison.Ordinal) || (string?)e.Attribute(X + "Key") == theme);
        var primitives = dict.Elements().Where(c => c.Name.LocalName == "Color")
            .ToDictionary(c => (string)c.Attribute(X + "Key")!, c => c.Value.Trim(), StringComparer.Ordinal);
        return dict.Elements().Where(c => c.Name.LocalName == "SolidColorBrush")
            .ToDictionary(b => ((string)b.Attribute(X + "Key")!)[2..^5], b => Resolve((string)b.Attribute("Color")!, primitives), StringComparer.Ordinal);
    }

    /// <summary>A brush colour is a literal or "{DynamicResource TgColorX}" naming a primitive of the same look.</summary>
    private static string Resolve(string value, Dictionary<string, string> primitives) =>
        value.StartsWith("{DynamicResource ", StringComparison.Ordinal) ? primitives[value[17..^1].Trim()] : value;

    private static string Opaque(Dictionary<string, string> t, string name)
    {
        var back = t["Back"];
        if (name.Split('@') is [var wash, var under])
            return Contrast.Over(t[wash], under == "Back" ? back : Contrast.Over(t[under], back));
        return name switch
        {
            "Surface" => Contrast.Over(t["Surface"], back),
            "Selected" or "SelectedHover" => Contrast.Over(t[name], Contrast.Over(t["Surface"], back)),
            "NavOn" => Contrast.Over(t["NavOn"], Contrast.Over(t["Surface3"], back)),
            _ => Contrast.Over(t[name], back),
        };
    }

    [Fact]
    public void ThemePairsMeetWcagOrAreBaselinedToTheDesignSystemTask()
    {
        var root = RepoRoot();
        var doc = XDocument.Load(Path.Combine(root, "src", "Tallgrass.App", "Theme", "Palette", "Colours.axaml"));
        var baseline = File.ReadAllLines(Path.Combine(root, "tests", "Tallgrass.App.Tests", "QaBaselines", "contrast.txt"))
            .Where(l => l.Trim().Length > 0 && !l.StartsWith('#'))
            .Select(l => { var i = l.LastIndexOf('|'); return (Key: l[..i], Owner: l[(i + 1)..].Trim()); })
            .ToList();

        var report = new StringBuilder();
        var failing = new List<string>();
        foreach (var theme in new[] { "Light", "Dark", "HighContrast" })
        {
            var tokens = Tokens(doc, theme);
            foreach (var (fg, bg, need) in Pairs.Concat(OverlayPairs))
            {
                var bgHex = Opaque(tokens, bg);
                var fgHex = Contrast.Over(tokens[fg], bgHex);
                var ratio = Contrast.Ratio(fgHex, bgHex);
                var key = $"{theme}|{fg}|{bg}";
                var ok = ratio >= need;
                report.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{(ok ? "PASS" : "FAIL")} {key,-22} {ratio,6:0.00} needed {need:0.0}  {fgHex} on {bgHex}"));
                if (!ok) failing.Add(key);
            }
        }

        var fresh = failing.Except(baseline.Select(b => b.Key)).ToList();
        var cleared = baseline.Select(b => b.Key).Except(failing).ToList();
        report.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{failing.Count} failing, {baseline.Count} baselined, {fresh.Count} new, {cleared.Count} cleared (delete from QaBaselines/contrast.txt)"));
        foreach (var f in fresh) report.AppendLine("NEW " + f);
        foreach (var c in cleared) report.AppendLine("CLEARED " + c);
        foreach (var b in baseline) report.AppendLine("BASELINED " + b.Key + " -> " + b.Owner);
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "test-results")).FullName, "contrast.txt"), report.ToString());

        Assert.True(fresh.Count == 0, "Theme pairs below WCAG (see test-results/contrast.txt): " + string.Join(", ", fresh));
    }
}
