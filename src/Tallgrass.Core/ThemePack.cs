using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tallgrass.Core;

/// <summary>Task V119-9: one theme pack found in the library's <c>themes</c> folder. <see cref="Error"/> is set for a pack that failed
/// validation (it stays listed with that one reason and is never applied); <see cref="Warning"/> is set for a pack that loads but has a
/// weak text/background pair. <see cref="Colours"/> holds only the colours the pack sets (key = a TgColor* name, value = #RRGGBB or #AARRGGBB),
/// plus the derived wash/hairline colours the loader fills in when the pack sets Accent or Text but not those.</summary>
public sealed record ThemePack(string Folder, string Name, bool Dark, string? Font, IReadOnlyDictionary<string, string> Colours, string? Error, string? Warning)
{
    public bool IsUsable => Error is null;
}

/// <summary>Task V119-9: theme packs are data only. A folder <c>themes/&lt;name&gt;/theme.json</c> in the library root holds a name, a base look
/// ("dark" or "light"), a font name and colours keyed by the TgColor* tokens of Theme/Palette/Colours.axaml. The loader reads text only: it never
/// runs anything, rejects unknown keys, bad colours and odd font names with a line-numbered reason, and caps the file size. A pack whose Text on Back
/// is under 4.5:1 loads with a warning, not an error. Off for Classic players; the chosen folder name lives in <see cref="AppPrefs.ThemePackFolder"/>.</summary>
public static partial class ThemePacks
{
    public const string FileName = "theme.json";
    public const long MaxBytes = 32 * 1024;

    /// <summary>The colour tokens a pack may set (the TgColor* primitives; the brushes are built from them).</summary>
    public static readonly IReadOnlyList<string> ColourKeys =
    [
        "TgColorBack", "TgColorSurface1", "TgColorSurface2", "TgColorSurface3", "TgColorText", "TgColorMuted", "TgColorDim", "TgColorDisabled",
        "TgColorAccent", "TgColorOnAccent", "TgColorWarn", "TgColorControlEdge", "TgColorHairline", "TgColorAccentWash", "TgColorAccentSelected",
        "TgColorAccentSelectedHover",
    ];

    private static readonly string[] TopKeys = ["name", "base", "font", "colors"];

    public static string Folder(string libraryRoot) => Path.Combine(libraryRoot, "themes");

    /// <summary>Every pack folder, usable or not, in name order. A missing themes folder is an empty list.</summary>
    public static IReadOnlyList<ThemePack> Load(string libraryRoot)
    {
        var root = Folder(libraryRoot);
        if (!Directory.Exists(root))
        {
            return [];
        }

        var packs = new List<ThemePack>();
        try
        {
            foreach (var dir in Directory.GetDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                packs.Add(LoadOne(dir));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return packs;
        }

        return packs;
    }

    /// <summary>The usable pack with this folder name, or null (nothing chosen, the folder is gone, or it no longer validates).</summary>
    public static ThemePack? Find(string libraryRoot, string folderName)
    {
        if (string.IsNullOrWhiteSpace(folderName))
        {
            return null;
        }

        return Load(libraryRoot).FirstOrDefault(p => p.IsUsable && string.Equals(p.Folder, folderName, StringComparison.OrdinalIgnoreCase));
    }

    public static ThemePack LoadOne(string dir)
    {
        var folder = Path.GetFileName(dir.TrimEnd('/', '\\'));
        var file = Path.Combine(dir, FileName);
        ThemePack Bad(string why) => new(folder, folder, true, null, new Dictionary<string, string>(), why, null);
        try
        {
            if (!File.Exists(file))
            {
                return Bad($"No {FileName} in this folder.");
            }

            if (new FileInfo(file).Length > MaxBytes)
            {
                return Bad($"{FileName} is bigger than {MaxBytes / 1024} KB; a theme is only a few lines of colours.");
            }

            return Parse(folder, File.ReadAllText(file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Bad($"Could not read {FileName}: {ex.Message}");
        }
    }

    public static ThemePack Parse(string folder, string text)
    {
        ThemePack Bad(string why) => new(folder, folder, true, null, new Dictionary<string, string>(), why, null);
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false, MaxDepth = 4 });
        }
        catch (JsonException ex)
        {
            return Bad($"Not valid JSON (line {(ex.LineNumber ?? 0) + 1}): {FirstLine(ex.Message)}");
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Bad("Line 1: the file must be one { } object.");
            }

            var name = folder;
            var dark = true;
            string? font = null;
            var colours = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var top in doc.RootElement.EnumerateObject())
            {
                if (!TopKeys.Contains(top.Name, StringComparer.Ordinal))
                {
                    return Bad($"Line {LineOf(text, top.Name)}: \"{top.Name}\" is not a theme setting (use name, base, font, colors).");
                }

                switch (top.Name)
                {
                    case "name":
                        if (top.Value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(top.Value.GetString()) || top.Value.GetString()!.Length > 40)
                        {
                            return Bad($"Line {LineOf(text, "name")}: name must be text of 1 to 40 characters.");
                        }

                        name = top.Value.GetString()!.Trim();
                        break;
                    case "base":
                        var b = top.Value.ValueKind == JsonValueKind.String ? top.Value.GetString() : null;
                        if (!string.Equals(b, "dark", StringComparison.OrdinalIgnoreCase) && !string.Equals(b, "light", StringComparison.OrdinalIgnoreCase))
                        {
                            return Bad($"Line {LineOf(text, "base")}: base must be \"dark\" or \"light\".");
                        }

                        dark = string.Equals(b, "dark", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "font":
                        var f = top.Value.ValueKind == JsonValueKind.String ? top.Value.GetString()?.Trim() : null;
                        if (f is null || !FontName().IsMatch(f))
                        {
                            return Bad($"Line {LineOf(text, "font")}: font must be an installed font's name (letters, digits, spaces and dashes, up to 48).");
                        }

                        font = f;
                        break;
                    case "colors":
                        if (top.Value.ValueKind != JsonValueKind.Object)
                        {
                            return Bad($"Line {LineOf(text, "colors")}: colors must be an object like {{ \"TgColorAccent\": \"#3DDC97\" }}.");
                        }

                        foreach (var c in top.Value.EnumerateObject())
                        {
                            if (!ColourKeys.Contains(c.Name, StringComparer.Ordinal))
                            {
                                return Bad($"Line {LineOf(text, c.Name)}: \"{c.Name}\" is not a colour Tallgrass knows.");
                            }

                            var v = c.Value.ValueKind == JsonValueKind.String ? c.Value.GetString() : null;
                            if (v is null || !HexColour().IsMatch(v))
                            {
                                return Bad($"Line {LineOf(text, c.Name)}: \"{c.Name}\" must be a colour like #1E7F52 (or #AARRGGBB).");
                            }

                            colours[c.Name] = v.ToUpperInvariant();
                        }

                        break;
                }
            }

            if (colours.Count == 0 && font is null)
            {
                return Bad("This pack sets no colours and no font, so it would change nothing.");
            }

            FillDerived(colours, dark);
            return new ThemePack(folder, name, dark, font, colours, null, ContrastWarning(colours, dark));
        }
    }

    /// <summary>Wash, hairline and selected colours follow the Accent and Text the pack sets, unless the pack sets them itself.</summary>
    private static void FillDerived(Dictionary<string, string> colours, bool dark)
    {
        if (colours.TryGetValue("TgColorAccent", out var accent))
        {
            var rgb = accent.Length == 9 ? accent[3..] : accent[1..];
            colours.TryAdd("TgColorAccentWash", "#" + (dark ? "1F" : "14") + rgb);
            colours.TryAdd("TgColorOnAccent", Contrast.LabelOn(accent.Length == 9 ? "#" + accent[3..] : accent));
            colours.TryAdd("TgColorAccentSelected", "#4D" + rgb);
            colours.TryAdd("TgColorAccentSelectedHover", "#66" + rgb);
        }

        if (colours.TryGetValue("TgColorText", out var text))
        {
            var rgb = text.Length == 9 ? text[3..] : text[1..];
            colours.TryAdd("TgColorHairline", "#1F" + rgb);
        }
    }

    private static string? ContrastWarning(Dictionary<string, string> colours, bool dark)
    {
        var back = Opaque(colours.GetValueOrDefault("TgColorBack") ?? (dark ? "#07090C" : "#E9EEEA"));
        var text = Opaque(colours.GetValueOrDefault("TgColorText") ?? (dark ? "#F3F6F8" : "#1D2A22"));
        var ratio = Contrast.Ratio(text, back);
        return ratio < 4.5 ? string.Create(CultureInfo.InvariantCulture, $"Text on background is {ratio:0.0}:1, under the 4.5:1 that is easy to read.") : null;
    }

    private static string Opaque(string hex) => Contrast.Parse(hex).A == 255 ? hex : Contrast.Over(hex, "#000000");

    private static string FirstLine(string message) => message.Split('\n')[0].Trim();

    /// <summary>1-based line of the first quoted <paramref name="key"/> in the text (1 when it cannot be found).</summary>
    private static int LineOf(string text, string key)
    {
        var at = text.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
        return at < 0 ? 1 : 1 + text.AsSpan(0, at).Count('\n');
    }

    [GeneratedRegex(@"^#(?:[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$")]
    private static partial Regex HexColour();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 \-]{0,47}$")]
    private static partial Regex FontName();
}
