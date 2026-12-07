using System.Globalization;

namespace Tallgrass.Core;

/// <summary>Task V115-QA3 (check C4 of research_notes/ui-research/07-design-qa.md): WCAG 2.2 contrast maths on "#RRGGBB" / "#AARRGGBB" colours,
/// shared by the theme contrast test and the per-game accent label picker.</summary>
public static class Contrast
{
    /// <summary>Near-black label colour of the Dark theme (TgOnAccentBrush there).</summary>
    public const string DarkLabel = "#07090C";

    /// <summary>Near-white label colour.</summary>
    public const string LightLabel = "#F8FAFB";

    /// <summary>Parses "#RRGGBB" or "#AARRGGBB" into straight (non-premultiplied) channels; alpha is 255 for the short form.</summary>
    public static (byte A, byte R, byte G, byte B) Parse(string hex)
    {
        var s = hex.TrimStart('#');
        if (s.Length is not (6 or 8) || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
        {
            throw new FormatException($"not a colour: {hex}");
        }

        return s.Length == 6
            ? ((byte)255, (byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : ((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    /// <summary>The colour <paramref name="top"/> shows as when laid over the opaque <paramref name="under"/>; "#RRGGBB".</summary>
    public static string Over(string top, string under)
    {
        var (a, r, g, b) = Parse(top);
        var (_, ur, ug, ub) = Parse(under);
        static int Mix(int t, int u, int a) => (int)Math.Round((t * a + u * (255 - a)) / 255.0);
        return $"#{Mix(r, ur, a):X2}{Mix(g, ug, a):X2}{Mix(b, ub, a):X2}";
    }

    /// <summary>WCAG relative luminance of an opaque colour (alpha is ignored; call <see cref="Over"/> first).</summary>
    public static double Luminance(string hex)
    {
        var (_, r, g, b) = Parse(hex);
        static double Lin(byte c)
        {
            var s = c / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Lin(r)) + (0.7152 * Lin(g)) + (0.0722 * Lin(b));
    }

    /// <summary>WCAG contrast ratio, 1 to 21, of two opaque colours.</summary>
    public static double Ratio(string a, string b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>The label colour (<see cref="DarkLabel"/> or <see cref="LightLabel"/>) with the higher contrast on <paramref name="background"/> (D-41: white on
    /// Platinum lavender failed); the same colour whatever the game, chosen by contrast and never by taste.</summary>
    public static string LabelOn(string background) =>
        Ratio(DarkLabel, background) >= Ratio(LightLabel, background) ? DarkLabel : LightLabel;

    /// <summary>LF2-5: <paramref name="colour"/> darkened toward black in 4 % steps until it reaches <paramref name="min"/>:1 on the opaque
    /// <paramref name="background"/> (pale type colours as text on a light card); unchanged when it already does. "#RRGGBB".</summary>
    public static string Readable(string colour, string background, double min = 4.5)
    {
        var (_, r, g, b) = Parse(colour);
        var hex = $"#{r:X2}{g:X2}{b:X2}";
        for (var step = 1; step <= 25 && Ratio(hex, background) < min; step++)
        {
            var keep = 1 - (step * 0.04);
            hex = $"#{(int)Math.Round(r * keep):X2}{(int)Math.Round(g * keep):X2}{(int)Math.Round(b * keep):X2}";
        }

        return hex;
    }

    /// <summary>V142-6: the mirror of <see cref="Readable"/> for a Dark card: <paramref name="colour"/> lightened toward white in 4 % steps until
    /// it reaches <paramref name="min"/>:1 on the opaque <paramref name="background"/> (the Dark type colour was 3.0:1); unchanged when it already does.</summary>
    public static string ReadableOnDark(string colour, string background, double min = 4.5)
    {
        var (_, r, g, b) = Parse(colour);
        var hex = $"#{r:X2}{g:X2}{b:X2}";
        for (var step = 1; step <= 25 && Ratio(hex, background) < min; step++)
        {
            var mix = step * 0.04;
            hex = $"#{(int)Math.Round(r + ((255 - r) * mix)):X2}{(int)Math.Round(g + ((255 - g) * mix)):X2}{(int)Math.Round(b + ((255 - b) * mix)):X2}";
        }

        return hex;
    }
}
