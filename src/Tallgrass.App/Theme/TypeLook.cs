using Tallgrass.Core;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Tallgrass.App.Theme;

/// <summary>Task V17-4c3: the Pokémon type colours of the Hub board (HubGame) and the small pieces drawn with them: the type chip, the
/// ring of a party button and the HP bar colours. Colours are data of the game's types, not of the theme, so they live here with the
/// other hard-coded look and pages only ask for the pieces.</summary>
internal static class TypeLook
{
    private static readonly Dictionary<string, string> Hex = new()
    {
        ["Normal"] = "#C2C0A0", ["Fighting"] = "#EE6A52", ["Flying"] = "#8FA8F0", ["Poison"] = "#B77BD6", ["Ground"] = "#D2B060",
        ["Rock"] = "#B8A468", ["Bug"] = "#A6C23C", ["Ghost"] = "#9C86D0", ["Steel"] = "#9DB4C4", ["Fire"] = "#F0803C", ["Water"] = "#5A9BF2",
        ["Grass"] = "#4FBF6A", ["Electric"] = "#F2C83A", ["Psychic"] = "#F2587A", ["Ice"] = "#7FD8E8", ["Dragon"] = "#8C72F7",
        ["Dark"] = "#8B7B72", ["Fairy"] = "#F0A0C8",
    };

    /// <summary>Task V125-2: the colour-blind-safe marks switch (Settings > Display). On, every type also shows a shape and an
    /// unmistakable two-letter code, so no type is told apart by colour alone. Set by the main window; pages read it as they are built.</summary>
    public static bool Marks { get; set; }

    private static readonly Dictionary<string, (string Shape, string Code)> Mark = new()
    {
        ["Normal"] = ("○", "No"), ["Fighting"] = ("■", "Fg"), ["Flying"] = ("▷", "Fl"), ["Poison"] = ("▼", "Po"), ["Ground"] = ("□", "Gd"),
        ["Rock"] = ("◆", "Rk"), ["Bug"] = ("◇", "Bu"), ["Ghost"] = ("▽", "Gh"), ["Steel"] = ("▲", "St"), ["Fire"] = ("★", "Fi"),
        ["Water"] = ("●", "Wa"), ["Grass"] = ("△", "Gr"), ["Electric"] = ("☆", "El"), ["Psychic"] = ("♥", "Ps"), ["Ice"] = ("◁", "Ic"),
        ["Dragon"] = ("◀", "Dr"), ["Dark"] = ("▶", "Da"), ["Fairy"] = ("♡", "Fa"),
    };

    /// <summary>The shape that goes with a type when <see cref="Marks"/> is on; every type has its own.</summary>
    public static string Shape(string type) => Mark.GetValueOrDefault(type, Mark["Normal"]).Shape;

    /// <summary>The two-letter code of a type (unique, unlike its initial: Fire, Fighting, Flying and Fairy all start with F).</summary>
    public static string Code(string type) => Mark.GetValueOrDefault(type, Mark["Normal"]).Code;

    /// <summary>What a ring or disc writes in the middle: the type's initial, or its code when <see cref="Marks"/> is on.</summary>
    private static string Letters(string type) => Marks ? Code(type) : type[..1];

    /// <summary>The word that goes beside an HP number when <see cref="Marks"/> is on, so the bar's green, amber and red also read as words.</summary>
    public static string HpWord(string band) => band switch { "green" => "OK", "amber" => "Low", _ => "Critical" };

    public static Color Colour(string type) => Color.Parse(Hex.GetValueOrDefault(type, Hex["Normal"]));

    public static IBrush Brush(string type) => new SolidColorBrush(Colour(type));

    private const byte ChipTint = 0x26;

    /// <summary>LF2-5: the darkest Light surface a chip or ring sits on (TgColorSurface3, a hovered card), the worst case for contrast.</summary>
    private const string LightCard = "#E3E9E5";

    /// <summary>V142-6: the lightest Dark surface a chip or ring sits on (TgColorSurface3 in Dark, a hovered card), the worst case for contrast.</summary>
    private const string DarkCard = "#202936";

    /// <summary>A pill with the type's name in its colour on a faint tint of it. In Light the name is darkened to 4.5:1 on the tinted
    /// card (Electric, Ice, Flying and Normal were near 1.5:1); inside a Dark scope, such as the hero, it keeps the type's own colour.</summary>
    public static Border Chip(string type, double width = double.NaN)
    {
        var colour = Colour(type);
        var label = new TextBlock
        {
            Text = Marks ? Shape(type) + " " + type : type, Foreground = new SolidColorBrush(colour), FontSize = 12, FontWeight = FontWeight.Bold,
            HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Left : HorizontalAlignment.Center,
        };
        var chip = new Border
        {
            Width = width,
            Background = new SolidColorBrush(Color.FromArgb(ChipTint, colour.R, colour.G, colour.B)),
            CornerRadius = new Avalonia.CornerRadius(11),
            Padding = new Avalonia.Thickness(9, 2),
            Child = label,
        };
        var tinted = Contrast.Over($"#{ChipTint:X2}{colour.R:X2}{colour.G:X2}{colour.B:X2}", LightCard);
        var tintedDark = Contrast.Over($"#{ChipTint:X2}{colour.R:X2}{colour.G:X2}{colour.B:X2}", DarkCard);
        OnTheme(chip, light => label.Foreground = light ? Text(colour, tinted) : TextOnDark(colour, tintedDark));
        return chip;
    }

    /// <summary>The 44 px ring of a party button: the first type's colour round the type's initial (darkened to 4.5:1 in Light, as the chip).</summary>
    public static Border Ring(string type)
    {
        var colour = Colour(type);
        var letter = new TextBlock
        {
            Text = Letters(type), Foreground = Brush(type), FontWeight = FontWeight.ExtraBold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var ring = new Border
        {
            Width = 44, Height = 44, CornerRadius = new Avalonia.CornerRadius(22), BorderThickness = new Avalonia.Thickness(2), BorderBrush = Brush(type),
            Child = letter,
        };
        OnTheme(ring, light =>
        {
            var brush = light ? Text(colour, LightCard) : TextOnDark(colour, DarkCard);
            letter.Foreground = brush;
            ring.BorderBrush = brush;
        });
        return ring;
    }

    /// <summary>V200-19 H2 (look rule 11, no letter discs): a party card's stand-in where no front picture exists (or no game in the
    /// library to read one from). A <paramref name="size"/> epx square, the same as a picture's slot so the card keeps its row's height,
    /// holding a half-size original geometric type crest (rounded hexagonal shield carrying the type's <see cref="Mark"/> geometry, tinted
    /// fill, 4.5:1 stroke/ink — zero Poké Ball silhouettes and no letters).</summary>
    public static Grid Emblem(string type, double size)
    {
        var colour = Colour(type);
        var badge = size / 2;
        var tint = new SolidColorBrush(Color.FromArgb(ChipTint, colour.R, colour.G, colour.B));
        var (markData, filled) = EmblemMarkGeometry(type);

        var canvas = new Canvas { Width = 100, Height = 100 };
        var frame = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M 50,6 L 86,25 Q 92,28 92,35 L 92,65 Q 92,72 86,75 L 50,94 L 14,75 Q 8,72 8,65 L 8,35 Q 8,28 14,25 Z"),
            Fill = tint,
            StrokeThickness = 5,
            StrokeJoin = PenLineJoin.Round,
        };
        var mark = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(markData),
            StrokeThickness = filled ? 0 : 5,
            StrokeJoin = PenLineJoin.Round,
            StrokeLineCap = PenLineCap.Round,
        };
        canvas.Children.Add(frame);
        canvas.Children.Add(mark);

        var view = new Viewbox
        {
            Width = badge,
            Height = badge,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = canvas,
        };
        var emblem = new Grid { Width = size, Height = size, Name = "TypeEmblem" };
        emblem.Children.Add(view);
        OnTheme(emblem, light =>
        {
            var brush = light ? Text(colour, LightCard) : TextOnDark(colour, DarkCard);
            frame.Stroke = brush;
            if (filled)
            {
                mark.Fill = brush;
            }
            else
            {
                mark.Stroke = brush;
            }
        });
        return emblem;
    }

    /// <summary>Vector geometry inside a 100x100 emblem canvas mirroring each type's <see cref="Mark"/> shape (no letters, no Poké Ball).</summary>
    private static (string Data, bool Filled) EmblemMarkGeometry(string type) => type switch
    {
        "Fighting" => ("M 34,34 L 66,34 L 66,66 L 34,66 Z", true),                                        // ■
        "Flying" => ("M 36,30 L 70,50 L 36,70 Z", false),                                                  // ▷
        "Poison" => ("M 30,34 L 70,34 L 50,70 Z", true),                                                   // ▼
        "Ground" => ("M 34,34 L 66,34 L 66,66 L 34,66 Z", false),                                          // □
        "Rock" => ("M 50,28 L 72,50 L 50,72 L 28,50 Z", true),                                             // ◆
        "Bug" => ("M 50,28 L 72,50 L 50,72 L 28,50 Z", false),                                             // ◇
        "Ghost" => ("M 30,34 L 70,34 L 50,70 Z", false),                                                   // ▽
        "Steel" => ("M 50,30 L 70,66 L 30,66 Z", true),                                                    // ▲
        "Fire" => ("M 50,26 L 56,42 L 73,42 L 59,52 L 64,69 L 50,59 L 36,69 L 41,52 L 27,42 L 44,42 Z", true),  // ★
        "Water" => ("M 50,28 C 60,42 66,50 66,58 A 16,16 0 0 1 34,58 C 34,50 40,42 50,28 Z", true),        // droplet / ●
        "Grass" => ("M 50,30 L 70,66 L 30,66 Z", false),                                                   // △
        "Electric" => ("M 50,26 L 56,42 L 73,42 L 59,52 L 64,69 L 50,59 L 36,69 L 41,52 L 27,42 L 44,42 Z", false), // ☆
        "Psychic" => ("M 50,70 C 32,58 28,46 34,37 C 39,30 47,33 50,40 C 53,33 61,30 66,37 C 72,46 68,58 50,70 Z", true), // ♥
        "Ice" => ("M 64,30 L 30,50 L 64,70 Z", false),                                                     // ◁
        "Dragon" => ("M 64,30 L 30,50 L 64,70 Z", true),                                                   // ◀
        "Dark" => ("M 36,30 L 70,50 L 36,70 Z", true),                                                     // ▶
        "Fairy" => ("M 50,70 C 32,58 28,46 34,37 C 39,30 47,33 50,40 C 53,33 61,30 66,37 C 72,46 68,58 50,70 Z", false), // ♡
        _ => ("M 50,32 L 63,37 L 68,50 L 63,63 L 50,68 L 37,63 L 32,50 L 37,37 Z", false),                 // ○ (octagon ring)
    };

    /// <summary>The type colour as text on <paramref name="background"/>, darkened until it reads at 4.5:1.</summary>
    private static SolidColorBrush Text(Color colour, string background) =>
        new(Color.Parse(Contrast.Readable($"#{colour.R:X2}{colour.G:X2}{colour.B:X2}", background)));

    /// <summary>V142-6: the type colour as text on a Dark <paramref name="background"/>, lightened until it reads at 4.5:1 (Dark type was 3.0:1).</summary>
    private static SolidColorBrush TextOnDark(Color colour, string background) =>
        new(Color.Parse(Contrast.ReadableOnDark($"#{colour.R:X2}{colour.G:X2}{colour.B:X2}", background)));

    /// <summary>Runs <paramref name="apply"/> with "is Light" whenever the element's own theme is known or changes, so a chip in a Dark scope
    /// (the hero) and a chip on a Light page each get their own colour, and a theme switch recolours both.</summary>
    private static void OnTheme(Control element, Action<bool> apply)
    {
        void Update() => apply(element.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light);
        element.ActualThemeVariantChanged += (_, _) => Update();
        element.AttachedToVisualTree += (_, _) => Update();
    }

    /// <summary>Task V17-4e2: the round disc of a Collection cell. Held = tinted fill with the type's initial in its colour; caught but gone =
    /// outline only; missing = a faint grey disc with a question mark. A second type shows as a small dot on the rim.</summary>
    public static Border Disc(IReadOnlyList<string> types, DexState state, double size)
    {
        var first = Colour(types[0]);
        var held = state == DexState.Owned;
        var brush = state == DexState.Missing ? new SolidColorBrush(Color.FromArgb(0x59, 255, 255, 255)) : new SolidColorBrush(first);
        var label = new TextBlock
        {
            Text = state == DexState.Missing ? "?" : Letters(types[0]), Foreground = brush, FontWeight = FontWeight.ExtraBold, FontSize = size * (Marks ? 0.34 : 0.42),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var disc = new Border
        {
            Width = size, Height = size, CornerRadius = new Avalonia.CornerRadius(size / 2), BorderThickness = new Avalonia.Thickness(2), BorderBrush = brush,
            Background = held ? new SolidColorBrush(Color.FromArgb(0x33, first.R, first.G, first.B)) : Brushes.Transparent,
            Child = label,
        };
        if (state == DexState.Missing)
        {
            // V123-5a: a missing species is a tinted placeholder in its first type's colour (not an identical grey ring), so a page of unknowns
            // still reads as a page of different species; the "?" is the type colour darkened to 4.5:1 on a Light card (was invisible white, LF2-10).
            disc.Background = new SolidColorBrush(Color.FromArgb(0x1F, first.R, first.G, first.B));
            OnTheme(disc, light =>
            {
                var ink = light ? Text(first, LightCard) : TextOnDark(first, DarkCard);
                label.Foreground = ink;
                disc.BorderBrush = new SolidColorBrush(Color.FromArgb(0x8C, first.R, first.G, first.B));
            });
        }

        else
        {
            // V125-2: the letters of a held or caught cell are the type colour darkened to 4.5:1 on a Light card (yellow and ice were near 1.5:1).
            OnTheme(disc, light =>
            {
                var ink = light ? Text(first, LightCard) : TextOnDark(first, DarkCard);
                label.Foreground = ink;
                disc.BorderBrush = ink;
            });
        }

        if (types.Count < 2)
        {
            return disc;
        }

        var dot = new Border
        {
            Width = size * 0.28, Height = size * 0.28, CornerRadius = new Avalonia.CornerRadius(size * 0.14), Background = Brush(types[1]),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Opacity = held ? 1 : 0.6,
        };
        return new Border { Width = size, Height = size, Child = new Grid { Children = { disc, dot } } };
    }

    /// <summary>Task V115-S1: a Collection picture's strength by state: held in full colour, caught but gone dimmed, missing a quiet silhouette.</summary>
    public static void FadeForState(Control picture, DexState state) =>
        picture.Opacity = state switch { DexState.Missing => 0.4, DexState.CaughtGone => 0.6, _ => 1 };

    /// <summary>The gold star that marks a shiny.</summary>
    public static TextBlock Star(string text = "★") => new() { Text = text, Foreground = Avalonia.Media.Brush.Parse("#F2C83A"), FontWeight = FontWeight.Bold };

    /// <summary>The fill of an HP bar for <c>PartyMember.HpBand</c>: green, amber or red.</summary>
    public static IBrush HpFill(string band) => Avalonia.Media.Brush.Parse(band switch { "green" => "#3DDC97", "amber" => "#F2C83A", _ => "#FF6A5C" });

    /// <summary>The empty part of an HP bar: faint white in Dark, faint ink in Light (white on a light card was invisible, LF2-5).</summary>
    public static Border HpTrack()
    {
        var track = new Border { CornerRadius = new Avalonia.CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)) };
        OnTheme(track, light => track.Background = new SolidColorBrush(light ? Color.FromArgb(0x24, 0x1D, 0x2A, 0x22) : Color.FromArgb(0x24, 255, 255, 255)));
        return track;
    }
}
