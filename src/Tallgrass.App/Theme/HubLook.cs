using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Tallgrass.Core;

namespace Tallgrass.App.Theme;

/// <summary>Task V17-4b: the Hub look gives the game in focus its own accent colour. The accent lives in app resources, which win over the
/// theme dictionaries, so every page picks it up through TgAccentBrush; Light keeps its darker accent (4.5:1 or more on every Light surface) and never takes one.</summary>
internal static class HubLook
{
    private const byte SelectedAlpha = 0x40;
    private const byte SelectedHoverAlpha = 0x59;

    /// <summary>Makes <paramref name="hex"/> ("#RRGGBB") the accent while the Dark look is on; with null, or in Light, restores the theme's own.
    /// Returns true when a game accent is now in force.</summary>
    public static bool ApplyAccent(Application app, string? hex)
    {
        var dark = app.ActualThemeVariant == ThemeVariant.Dark;
        if (hex is null || !dark || ThemePackLook.Active is not null || !Color.TryParse(hex, out var color))
        {
            app.Resources.Remove("TgAccentBrush");
            app.Resources.Remove("TgSelectedBrush");
            app.Resources.Remove("TgSelectedHoverBrush");
            app.Resources.Remove("TgOnAccentBrush");
            ThemePackLook.RestoreAccent(app);
            return false;
        }

        app.Resources["TgAccentBrush"] = new SolidColorBrush(color);
        app.Resources["TgSelectedBrush"] = new SolidColorBrush(Color.FromArgb(SelectedAlpha, color.R, color.G, color.B));
        app.Resources["TgSelectedHoverBrush"] = new SolidColorBrush(Color.FromArgb(SelectedHoverAlpha, color.R, color.G, color.B));
        app.Resources["TgOnAccentBrush"] = new SolidColorBrush(Color.Parse(Contrast.LabelOn(hex)));
        return true;
    }

    /// <summary>A soft wash of a game's own accent ("#RRGGBB", else the neutral edge grey) for a card with no picture; pages may not name colours.</summary>
    public static IBrush WashBrush(string? hex) =>
        hex is not null && Color.TryParse(hex, out var color)
            ? new SolidColorBrush(Color.FromArgb(0x59, color.R, color.G, color.B))
            : new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80));

    /// <summary>V115-7: the diagonal wash of a game's accent over the no-picture art tile (strong top left, faint bottom right).</summary>
    public static IBrush ArtWashBrush(string? hex)
    {
        var color = AccentOrGrey(hex);
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Color.FromArgb(0xB0, color.R, color.G, color.B), 0),
                new GradientStop(Color.FromArgb(0x30, color.R, color.G, color.B), 1),
            ],
        };
    }

    /// <summary>LF2-3: the ambient backdrop's wash, the game's accent at 18 % in the top left fading to 8 % at the bottom right, light
    /// enough that text on any page keeps its contrast in both themes.</summary>
    public static IBrush AmbientWashBrush(string? hex)
    {
        var color = AccentOrGrey(hex);
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Color.FromArgb(0x2E, color.R, color.G, color.B), 0),
                new GradientStop(Color.FromArgb(0x14, color.R, color.G, color.B), 1),
            ],
        };
    }

    /// <summary>V115-7: the large faint initial (style class "coverinitial") for a no-picture art tile, in the game's accent.</summary>
    public static TextBlock InitialText(string letter, string? hex)
    {
        var block = new TextBlock { Text = letter, Foreground = InitialBrush(hex) };
        block.Classes.Add("coverinitial");
        return block;
    }

    /// <summary>The initial's own ink: the game's accent at 33 % (High contrast swaps it for a readable solid, V125-3).</summary>
    public static IBrush InitialBrush(string? hex)
    {
        var color = AccentOrGrey(hex);
        return new SolidColorBrush(Color.FromArgb(0x55, color.R, color.G, color.B));
    }

    /// <summary>V125-3: sets the initial's ink. With <paramref name="surface"/> and <paramref name="text"/> (High contrast, flat tile) it is the accent
    /// darkened or lightened until it reaches 4.5:1 on the surface, else the theme's text colour; without them, the faint accent.</summary>
    public static void SetInitialInk(TextBlock initial, string? hex, Color? surface, Color? text)
    {
        if (surface is not { } under || text is not { } fallback)
        {
            initial.Foreground = InitialBrush(hex);
            return;
        }

        var accent = AccentOrGrey(hex);
        var tile = $"#{under.R:X2}{under.G:X2}{under.B:X2}";
        var ink = Contrast.Readable($"#{accent.R:X2}{accent.G:X2}{accent.B:X2}", tile);
        initial.Foreground = Contrast.Ratio(ink, tile) >= 4.5 ? new SolidColorBrush(Color.Parse(ink)) : new SolidColorBrush(fallback);
    }

    /// <summary>V115-7: the 60 % black layer between a cover tile's blurred backdrop and its picture.</summary>
    public static IBrush PictureDimBrush { get; } = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromArgb(0x99, 0, 0, 0));

    /// <summary>V115-7: the backdrop when a picture cannot be scaled.</summary>
    public static IBrush PictureFallbackBrush { get; } = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromRgb(0x10, 0x10, 0x10));

    private static Color AccentOrGrey(string? hex) => hex is not null && Color.TryParse(hex, out var color) ? color : Color.FromRgb(0x80, 0x80, 0x80);

    /// <summary>The accent now in force as "#RRGGBB" (test-only view), or null when the theme's own is showing.</summary>
    public static string? CurrentAccent(Application app) =>
        app.Resources.TryGetResource("TgAccentBrush", null, out var value) && value is SolidColorBrush b
            ? $"#{b.Color.R:X2}{b.Color.G:X2}{b.Color.B:X2}"
            : null;
}
