using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Tallgrass.Core;

namespace Tallgrass.App.Theme;

/// <summary>Task V119-9: applies a theme pack (<see cref="ThemePacks"/>). Application resources win over the theme dictionaries, so a pack sets
/// the TgColor* colours and the Tg*Brush brushes built from them in the application's theme dictionary for its own base look (Dark or Light),
/// plus the TgFont family, and forces that look; removing them gives the built-in look back. Filing them under the base look (not loose) keeps
/// the always-dark scenes (the Home hero, the TV screen) on the built-in dark values when a Light pack is chosen. Pages need to know nothing. A pack only ever supplies colours and a font name: no code runs.</summary>
internal static class ThemePackLook
{
    /// <summary>The pack in force, or null for the built-in look.</summary>
    public static ThemePack? Active { get; private set; }

    private static readonly string[] BrushKeys =
    [
        "TgBackBrush", "TgSurfaceBrush", "TgSurface1Brush", "TgSurface2Brush", "TgSurface3Brush", "TgZoneBrush", "TgObjectBrush", "TgRaisedBrush",
        "TgTextBrush", "TgMutedBrush", "TgDimBrush", "TgDisabledBrush", "TgNavOnBrush", "TgAccentBrush", "TgOnAccentBrush", "TgEdgeBrush",
        "TgControlEdgeBrush", "TgWarnBrush", "TgSelectedBrush", "TgSelectedHoverBrush",
    ];

    /// <summary>The colour token each brush is built from, in the pack's base look (Palette/Colours.axaml; Dark's Surface is a glass colour packs cannot set).</summary>
    private static string ColourOf(string brush, bool dark) => brush switch
    {
        "TgBackBrush" => "TgColorBack",
        "TgSurfaceBrush" or "TgSurface1Brush" or "TgZoneBrush" => "TgColorSurface1",
        "TgSurface2Brush" => "TgColorSurface2",
        "TgObjectBrush" => dark ? "TgColorSurface2" : "TgColorSurface1",
        "TgSurface3Brush" or "TgRaisedBrush" => "TgColorSurface3",
        "TgTextBrush" => "TgColorText",
        "TgMutedBrush" => "TgColorMuted",
        "TgDimBrush" => "TgColorDim",
        "TgDisabledBrush" => "TgColorDisabled",
        "TgNavOnBrush" => "TgColorAccentWash",
        "TgAccentBrush" => "TgColorAccent",
        "TgOnAccentBrush" => "TgColorOnAccent",
        "TgEdgeBrush" => "TgColorHairline",
        "TgControlEdgeBrush" => "TgColorControlEdge",
        "TgWarnBrush" => "TgColorWarn",
        "TgSelectedBrush" => "TgColorAccentSelected",
        _ => "TgColorAccentSelectedHover",
    };

    /// <summary>Puts <paramref name="pack"/> in force (null, or a pack with an error, restores the built-in look) and sets the base look.</summary>
    public static void Apply(Application app, ThemePack? pack)
    {
        Clear(app);
        if (pack is { IsUsable: true })
        {
            Active = pack;
            var themed = new ResourceDictionary();
            app.Resources.ThemeDictionaries[pack.Dark ? ThemeVariant.Dark : ThemeVariant.Light] = themed;
            foreach (var (key, hex) in pack.Colours)
            {
                if (Color.TryParse(hex, out var color))
                {
                    themed[key] = color;
                }
            }

            ApplyBrushes(app);
            if (pack.Font is not null)
            {
                app.Resources["TgFont"] = new FontFamily($"{pack.Font}, Segoe UI Variable, Segoe UI");
            }

            app.RequestedThemeVariant = pack.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
        }
    }

    /// <summary>Puts the pack's own accent brushes back after <see cref="HubLook"/> cleared a game accent.</summary>
    public static void RestoreAccent(Application app)
    {
        if (Active is not null)
        {
            ApplyBrushes(app);
        }
    }

    private static void ApplyBrushes(Application app)
    {
        var pack = Active!;
        var themed = (ResourceDictionary)app.Resources.ThemeDictionaries[pack.Dark ? ThemeVariant.Dark : ThemeVariant.Light];
        foreach (var brush in BrushKeys)
        {
            if (pack.Colours.TryGetValue(ColourOf(brush, pack.Dark), out var hex) && Color.TryParse(hex, out var color))
            {
                themed[brush] = new SolidColorBrush(color);
            }
        }
    }

    private static void Clear(Application app)
    {
        Active = null;
        app.Resources.ThemeDictionaries.Remove(ThemeVariant.Dark);
        app.Resources.ThemeDictionaries.Remove(ThemeVariant.Light);
        app.Resources.Remove("TgFont");
    }

    /// <summary>Whether the pack's font is installed on this PC (a pack naming another font falls back to the default one).</summary>
    public static bool FontInstalled(string font) =>
        FontManager.Current.SystemFonts.Any(f => string.Equals(f.Name, font, StringComparison.OrdinalIgnoreCase));

    /// <summary>A row of colour dots for a tile: the pack's Back, Surface, Accent and Text (the built-in values stand in for ones the pack leaves out).</summary>
    public static Control Swatches(ThemePack pack)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        foreach (var (key, fallback) in new[]
                 {
                     ("TgColorBack", pack.Dark ? "#07090C" : "#E9EEEA"), ("TgColorSurface2", pack.Dark ? "#171E27" : "#EEF2EF"),
                     ("TgColorAccent", pack.Dark ? "#3DDC97" : "#1A6E47"), ("TgColorText", pack.Dark ? "#F3F6F8" : "#1D2A22"),
                 })
        {
            var color = Color.TryParse(pack.Colours.GetValueOrDefault(key) ?? fallback, out var parsed) ? parsed : default;
            row.Children.Add(new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(color),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x59, 0x80, 0x80, 0x80)),
            });
        }

        return row;
    }
}
