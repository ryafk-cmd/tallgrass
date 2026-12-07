using System.Globalization;
using System.Text;
using Tallgrass.Core;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace Tallgrass.App.Theme;

/// <summary>Task V146-2: the ribbon glyph of the Vault ribbon card. A rosette (pleated disc, light inner disc, two notched tails) tinted
/// per ribbon family, with a darker edge so it reads on Light and Dark cards, and a centre mark per family (league star, battle bolt,
/// memento heart, event diamond, contest dot) so families are not told apart by colour alone. Colours are data of the games' ribbons
/// (contest category colours as the games draw them), not of the theme, so they live here like <see cref="TypeLook"/>'s.</summary>
internal static class RibbonLook
{
    private static readonly Dictionary<RibbonKind, string> Hex = new()
    {
        [RibbonKind.Cool] = "#E8493F", [RibbonKind.Beauty] = "#4A86E8", [RibbonKind.Cute] = "#F07AB4", [RibbonKind.Smart] = "#3DB86A",
        [RibbonKind.Tough] = "#F2C83A", [RibbonKind.Contest] = "#F0903C", [RibbonKind.League] = "#E3B23C", [RibbonKind.Battle] = "#8AA4BF",
        [RibbonKind.Memento] = "#33BFA0", [RibbonKind.Event] = "#9A7BE6",
    };

    private const string Tails = "M8,12 L4.5,22.5 L7.5,21 L9.5,23.5 L12,15 Z M16,12 L19.5,22.5 L16.5,21 L14.5,23.5 L12,15 Z";

    private static readonly string Rosette = Star(20, 8.5, 7.4, 0);

    private static readonly string Inner = Star(24, 4.8, 4.8, 0);

    private static string? Mark(RibbonKind kind) => kind switch
    {
        RibbonKind.League => Star(5, 3.3, 1.4, -Math.PI / 2),
        RibbonKind.Battle => "M12.9,6.3 L9.6,10.3 L11.7,10.3 L11.1,12.8 L14.4,8.8 L12.3,8.8 Z",
        RibbonKind.Memento => "M12,12.3 C9.2,10.5 8.5,9.4 8.8,8.3 C9.1,7.2 10.9,6.8 12,8.2 C13.1,6.8 14.9,7.2 15.2,8.3 C15.5,9.4 14.8,10.5 12,12.3 Z",
        RibbonKind.Event => "M12,6.7 L14.8,9.5 L12,12.3 L9.2,9.5 Z",
        RibbonKind.Contest => Star(16, 1.7, 1.7, 0),
        _ => null,
    };

    public static Color Colour(RibbonKind kind) => Color.Parse(Hex[kind]);

    /// <summary>The glyph at <paramref name="size"/> epx (drawn on a 24 grid). Tag holds the kind (tests read it).</summary>
    public static Viewbox Glyph(RibbonKind kind, double size)
    {
        var c = Colour(kind);
        var edge = new SolidColorBrush(Shade(c, 0.62));
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(Shape(Tails, Shade(c, 0.8), edge));
        canvas.Children.Add(Shape(Rosette, c, edge));
        canvas.Children.Add(Shape(Inner, Mix(c, Colors.White, 0.5), null));
        if (Mark(kind) is { } mark)
        {
            canvas.Children.Add(Shape(mark, Shade(c, 0.62), null));
        }

        var box = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform, Child = canvas, IsHitTestVisible = false, Tag = kind };
        box.Classes.Add("ribbon-glyph");
        return box;
    }

    private static Path Shape(string data, Color fill, IBrush? edge) => new()
    {
        Data = Geometry.Parse(data),
        Fill = new SolidColorBrush(fill),
        Stroke = edge,
        StrokeThickness = edge is null ? 0 : 0.9,
        StrokeJoin = PenLineJoin.Round,
    };

    /// <summary>A closed polygon round the rosette centre (12, 9.5) alternating two radii: a pleated edge, a star or (equal radii) a disc.</summary>
    private static string Star(int points, double outer, double inner, double start)
    {
        var path = new StringBuilder();
        for (var i = 0; i < points * 2; i++)
        {
            var r = i % 2 == 0 ? outer : inner;
            var a = start + (i * Math.PI / points);
            path.Append(i == 0 ? "M" : " L").Append(string.Create(CultureInfo.InvariantCulture, $"{12 + (r * Math.Cos(a)):0.##},{9.5 + (r * Math.Sin(a)):0.##}"));
        }

        return path.Append(" Z").ToString();
    }

    private static Color Shade(Color c, double f) => Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));

    private static Color Mix(Color c, Color with, double t) =>
        Color.FromRgb((byte)(c.R + ((with.R - c.R) * t)), (byte)(c.G + ((with.G - c.G) * t)), (byte)(c.B + ((with.B - c.B) * t)));
}
