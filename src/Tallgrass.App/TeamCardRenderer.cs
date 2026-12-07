using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V150-4: draws a <see cref="TeamPictureModel"/> as a 1600 x 900 PNG the player saves on this PC. Same approach as
/// <see cref="YearCardRenderer"/> (a Canvas rendered with RenderTargetBitmap); the picture is a file for sharing, so it keeps its own
/// fixed colours and does not follow the Dark or Light theme. Six tiles in a 3 x 2 grid: front sprite from the player's own Gen 3 ROM
/// (a disc with the initial when there is none), name, species and level, type chips and up to four moves.</summary>
public static class TeamCardRenderer
{
    public const int Width = 1600;
    public const int Height = 900;

    private const double Margin = 64;
    private const double MarginY = 48; // top and bottom: the same share of a 16:9 picture as 64 at the sides
    private const double Inner = Width - 2 * Margin;
    private const double Gap = 24;
    private const double TileTop = 200;
    private const double TileWidth = (Inner - 2 * Gap) / 3;
    private const double TileHeight = 280;
    private const double Sprite = 128; // a 64 px Gen 3 front sprite at 2x
    private const double TextWidth = TileWidth - 2 * 24 - Sprite - 16; // tile padding, picture, gap

    // immutable brushes: a static mutable brush belongs to the thread that first made it, and a render on another thread then throws
    // V150-5: a dark tile, not a white wash: white text on it is 7:1 and on a move pill 5:1 (was 3.2:1 on #33FFFFFF)
    private static readonly IBrush Panel = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#33000000"));
    private static readonly IBrush Edge = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#1FFFFFFF"));
    private static readonly IBrush MovePill = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#26FFFFFF"));
    private static readonly IBrush Text = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Colors.White);
    private static readonly IBrush Soft = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#C9E3D2"));
    private static readonly IBrush Gold = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#F2C94C"));
    private static readonly IBrush ChipText = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#111111")); // 4.5:1 on the darkest type colour (Dark)

    private static readonly IBrush Background = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = [new GradientStop(Color.Parse("#0F2A1C"), 0), new GradientStop(Color.Parse("#1B7A4A"), 1)],
    }.ToImmutable();

    /// <summary>Reads each member's front picture off the UI thread (a cold cache unzips and scans the ROM), then draws the card.</summary>
    internal static async Task<byte[]> RenderAsync(TeamPictureModel model, SpriteImages? sprites)
    {
        var pictures = new Dictionary<TeamPictureMember, Bitmap?>();
        if (sprites is { Available: true })
        {
            foreach (var mon in model.Members.Where(m => m.SpeciesId > 0))
            {
                pictures[mon] = await sprites.BitmapAsync(mon.Shiny ? SpriteKind.FrontShiny : SpriteKind.Front, mon.SpeciesId);
            }
        }

        return Render(model, mon => pictures.GetValueOrDefault(mon));
    }

    /// <summary>Renders the card; <paramref name="sprite"/> gives a member's picture, or null for the initial disc.</summary>
    public static byte[] Render(TeamPictureModel model, Func<TeamPictureMember, Bitmap?>? sprite = null)
    {
        var canvas = new Canvas { Width = Width, Height = Height, Background = Background };
        Place(canvas, Label(model.Title, 56, FontWeight.Bold, Text), Margin, MarginY, Inner, 72);
        Place(canvas, Label(model.Subtitle, 28, FontWeight.Normal, Soft), Margin, MarginY + 76, Inner, 40);

        // a short row sits centred, a team of four is two rows of two (not 3 + 1), and a team of three or fewer sits in the middle
        // of the tile area, so a small team is not lopsided
        var count = Math.Min(model.Members.Count, TeamPicture.Max);
        var perRow = count == 4 ? 2 : 3;
        var top = count <= 3 ? TileTop + (TileHeight + Gap) / 2 : TileTop;
        for (var i = 0; i < count; i++)
        {
            var row = i / perRow;
            var inRow = Math.Min(perRow, count - row * perRow);
            var left = Margin + (3 - inRow) * (TileWidth + Gap) / 2;
            var tile = Tile(model.Members[i], sprite?.Invoke(model.Members[i]));
            Place(canvas, tile, left + i % perRow * (TileWidth + Gap), top + row * (TileHeight + Gap), TileWidth, TileHeight);
        }

        Place(canvas, Label(model.Footer, 24, FontWeight.Normal, Soft), Margin, Height - MarginY - 36, Inner, 36);
        return Encode(canvas);
    }

    private static Border Tile(TeamPictureMember mon, Bitmap? picture)
    {
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        head.Children.Add(Picture(mon, picture));

        // top-aligned beside the sprite, so every tile's name sits on the same line whatever lines follow it (V150-5: centred, a
        // tile with no species line dropped its name 22 px below the others)
        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(16, 4, 0, 0) };
        var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        // a horizontal row gives its children endless width, so the name's own cap is what lets a long nickname end in "..."
        name.Children.Add(new TextBlock { Text = mon.Name, FontSize = 36, FontWeight = FontWeight.SemiBold, Foreground = Text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = TextWidth - (mon.Shiny ? 40 : 0) });
        if (mon.Shiny)
        {
            name.Children.Add(Label("★", 32, FontWeight.Bold, Gold));
        }

        text.Children.Add(name);
        text.Children.Add(Label(mon.NameIsSpecies ? (mon.Level > 0 ? $"Lv {mon.Level}" : "") : mon.SpeciesLine, 24, FontWeight.Normal, Soft));
        if (mon.Types.Count > 0)
        {
            var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
            foreach (var type in mon.Types)
            {
                chips.Children.Add(Chip(type));
            }

            text.Children.Add(chips);
        }

        Grid.SetColumn(text, 1);
        head.Children.Add(text);

        var body = new StackPanel { Spacing = 16 };
        body.Children.Add(head);
        body.Children.Add(Moves(mon.Moves));
        return new Border { Background = Panel, BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(24), Padding = new Thickness(24), Child = body, ClipToBounds = true };
    }

    /// <summary>The front sprite drawn with whole-pixel steps, or a disc with the species' initial when the library has no picture.</summary>
    private static Control Picture(TeamPictureMember mon, Bitmap? picture)
    {
        if (picture is not null)
        {
            var image = new Image { Source = picture, Width = Sprite, Height = Sprite, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
            return image;
        }

        var initial = mon.Species.Length > 0 ? mon.Species[..1].ToUpperInvariant() : "?";
        return new Border
        {
            Width = Sprite,
            Height = Sprite,
            CornerRadius = new CornerRadius(Sprite / 2),
            Background = MovePill, // a light disc on the dark tile
            Child = new TextBlock { Text = initial, FontSize = 56, FontWeight = FontWeight.Bold, Foreground = Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
    }

    private static Border Chip(string type) => new()
    {
        Background = TypeLook.Brush(type),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(12, 4),
        Child = new TextBlock { Text = (TypeLook.Marks ? TypeLook.Shape(type) + " " : "") + type, FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = ChipText },
    };

    /// <summary>Up to four moves as a 2 x 2 grid of pills; "No moves read" when the save could not be read again.</summary>
    private static Control Moves(IReadOnlyList<string> moves)
    {
        if (moves.Count == 0)
        {
            return Label("No moves read", 22, FontWeight.Normal, Soft);
        }

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*"), RowDefinitions = new RowDefinitions("Auto,8,Auto") };
        for (var i = 0; i < moves.Count && i < 4; i++)
        {
            var pill = new Border { Background = MovePill, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 6), Child = Label(moves[i], 22, FontWeight.Normal, Text) };
            Grid.SetColumn(pill, i % 2 * 2);
            Grid.SetRow(pill, i / 2 * 2);
            grid.Children.Add(pill);
        }

        return grid;
    }

    private static byte[] Encode(Canvas canvas)
    {
        var size = new Size(Width, Height);
        canvas.Measure(size);
        canvas.Arrange(new Rect(size));
        using var bitmap = new RenderTargetBitmap(new PixelSize(Width, Height), new Vector(96, 96));
        bitmap.Render(canvas);
        using var output = new MemoryStream();
        bitmap.Save(output, new PngBitmapEncoderOptions());
        return output.ToArray();
    }

    private static TextBlock Label(string text, double size, FontWeight weight, IBrush brush) =>
        new() { Text = text, FontSize = size, FontWeight = weight, Foreground = brush, TextTrimming = TextTrimming.CharacterEllipsis };

    private static void Place(Canvas canvas, Control control, double left, double top, double width, double height)
    {
        control.Width = width;
        control.Height = height;
        Canvas.SetLeft(control, left);
        Canvas.SetTop(control, top);
        canvas.Children.Add(control);
    }
}
