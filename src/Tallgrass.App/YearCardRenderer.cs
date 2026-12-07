using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V119-8: draws a <see cref="YearInReviewModel"/> as the 1080 x 1920 PNG people share. Same approach as
/// <see cref="JourneyCardRenderer"/> (a Canvas rendered with RenderTargetBitmap, no new package). The picture is a file for sharing, so it keeps
/// its own fixed colours and does not follow the Dark or Light theme. Blocks the <see cref="YearCardOptions"/> switch off are not drawn.</summary>
public static class YearCardRenderer
{
    public const int Width = 1080;
    public const int Height = 1920;

    private const double Margin = 72;
    private const double Inner = Width - 2 * Margin;

    private static readonly IBrush Panel = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#33FFFFFF"));
    private static readonly IBrush Track = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#40FFFFFF"));
    private static readonly IBrush Text = Brushes.White;
    private static readonly IBrush Soft = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#C9E3D2"));
    private static readonly IBrush Accent = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#3DDC97"));
    private static readonly IBrush Gold = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#F2C94C"));

    private static readonly IBrush Background = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = [new GradientStop(Color.Parse("#0F2A1C"), 0), new GradientStop(Color.Parse("#1B7A4A"), 1)],
    }.ToImmutable();

    /// <summary>Renders the card. An empty model draws only the title and the empty text (the page does not offer to save that).</summary>
    public static byte[] Render(YearInReviewModel model, YearCardOptions options)
    {
        var canvas = new Canvas { Width = Width, Height = Height, Background = Background };
        var y = 120.0;
        y = Add(canvas, Label(model.Title.ToUpperInvariant(), 36, FontWeight.SemiBold, Soft), y, 48);
        y = Add(canvas, Label(model.Range, 32, FontWeight.Normal, Soft), y + 8, 44) + 64;

        if (model.IsEmpty)
        {
            Add(canvas, Wrapped(YearInReview.EmptyText, 52, FontWeight.SemiBold, Text), y, 240);
            return Encode(canvas);
        }

        if (options.Totals)
        {
            var total = YearInReview.Hours(model.TotalPlayed);
            y = Add(canvas, Label(total, TotalFontSize(total), FontWeight.Bold, Text), y, 216);
            var across = model.Games.Count + model.OtherGames;
            var line = across == 0 ? "" : $"across {across} {(across == 1 ? "game" : "games")}, {model.PlayDays} {(model.PlayDays == 1 ? "day" : "days")} played";
            if (line.Length > 0)
            {
                y = Add(canvas, Wrapped(line, 40, FontWeight.Normal, Soft), y + 8, 56) + 40;
            }
        }

        if (options.BusiestDay && model.BusiestDay is { } day)
        {
            y = Add(canvas, Wrapped($"Busiest day: {YearInReview.DayText(day)}, {YearInReview.Hours(model.BusiestPlayed)}", 40, FontWeight.Normal, Soft), y, 56) + 48;
        }

        if (options.Games && model.Games.Count > 0)
        {
            y = AddGames(canvas, model, y) + 56;
        }

        if (options.Milestones && model.HasMilestones)
        {
            AddTiles(canvas, model, y);
        }

        Place(canvas, Label("Made with Tallgrass", 30, FontWeight.Normal, Soft), Margin, Height - 120, Inner, 40);
        return Encode(canvas);
    }

    private static double AddGames(Canvas canvas, YearInReviewModel model, double top)
    {
        var rows = new StackPanel { Spacing = 28 };
        rows.Children.Add(Label("Most played", 32, FontWeight.Normal, Soft));
        var most = model.Games.Max(g => g.Played.TotalSeconds);
        foreach (var game in model.Games)
        {
            var row = new StackPanel { Spacing = 10 };
            var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            head.Children.Add(Label(game.Title, 44, FontWeight.SemiBold, Text));
            var hours = Label(YearInReview.Hours(game.Played), 40, FontWeight.Normal, Soft);
            hours.Margin = new Thickness(24, 0, 0, 0);
            Grid.SetColumn(hours, 1);
            head.Children.Add(hours);
            row.Children.Add(head);
            var share = most <= 0 ? 0 : Math.Max(0.03, game.Played.TotalSeconds / most);
            var bar = new Border { Height = 16, CornerRadius = new CornerRadius(8), Background = Track, ClipToBounds = true };
            bar.Child = new Border { Width = (Inner - 80) * share, Height = 16, Background = Accent, HorizontalAlignment = HorizontalAlignment.Left };
            row.Children.Add(bar);
            rows.Children.Add(row);
        }

        if (model.OtherGames > 0)
        {
            rows.Children.Add(Label($"and {model.OtherGames} more", 32, FontWeight.Normal, Soft));
        }

        var panel = new Border { Background = Panel, CornerRadius = new CornerRadius(32), Padding = new Thickness(40, 36), Child = rows, Width = Inner };
        canvas.Children.Add(panel);
        Canvas.SetLeft(panel, Margin);
        Canvas.SetTop(panel, top);
        panel.Measure(new Size(Inner, double.PositiveInfinity));
        return top + panel.DesiredSize.Height;
    }

    private static void AddTiles(Canvas canvas, YearInReviewModel model, double top)
    {
        (int Value, string Label)[] tiles =
        [
            (model.Shinies, model.Shinies == 1 ? "shiny" : "shinies"),
            (model.NuzlockesFinished, model.NuzlockesFinished == 1 ? "Nuzlocke won" : "Nuzlockes won"),
            (model.BadgeMilestones, model.BadgeMilestones == 1 ? "badge milestone" : "badge milestones"),
            (model.HallOfFame, "Hall of Fame"),
        ];
        const double gap = 24;
        var width = (Inner - 3 * gap) / 4;
        for (var i = 0; i < tiles.Length; i++)
        {
            var stack = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            stack.Children.Add(new TextBlock { Text = tiles[i].Value.ToString(System.Globalization.CultureInfo.InvariantCulture), FontSize = 72, FontWeight = FontWeight.Bold, Foreground = tiles[i].Value > 0 && i == 0 ? Gold : Text, HorizontalAlignment = HorizontalAlignment.Center });
            stack.Children.Add(new TextBlock { Text = tiles[i].Label, FontSize = 26, Foreground = Soft, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center });
            var tile = new Border { Background = Panel, CornerRadius = new CornerRadius(24), Padding = new Thickness(8, 24), Child = stack };
            Place(canvas, tile, Margin + i * (width + gap), top, width, 220);
        }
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

    /// <summary>The big total is 176 pt, shrunk so a long reading such as "1234h 05m" still fits the card width instead of being cut off.</summary>
    internal static double TotalFontSize(string text) => Math.Clamp(Inner / (Math.Max(1, text.Length) * 0.62), 72, 176);

    private static TextBlock Label(string text, double size, FontWeight weight, IBrush brush) =>
        new() { Text = text, FontSize = size, FontWeight = weight, Foreground = brush, TextTrimming = TextTrimming.CharacterEllipsis };

    private static TextBlock Wrapped(string text, double size, FontWeight weight, IBrush brush) =>
        new() { Text = text, FontSize = size, FontWeight = weight, Foreground = brush, TextWrapping = TextWrapping.Wrap };

    private static double Add(Canvas canvas, Control control, double top, double height)
    {
        Place(canvas, control, Margin, top, Inner, height);
        return top + height;
    }

    private static void Place(Canvas canvas, Control control, double left, double top, double width, double height)
    {
        control.Width = width;
        control.Height = height;
        Canvas.SetLeft(control, left);
        Canvas.SetTop(control, top);
        canvas.Children.Add(control);
    }

    /// <summary>Saves <paramref name="png"/> as <paramref name="fileName"/> in <paramref name="folder"/> (created when missing). Never overwrites:
    /// a second card on the same day gets " (2)". Returns the path.</summary>
    public static string WriteCard(byte[] png, string folder, string fileName)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, fileName);
        for (var n = 2; File.Exists(path); n++)
        {
            path = Path.Combine(folder, Path.GetFileNameWithoutExtension(fileName) + $" ({n})" + Path.GetExtension(fileName));
        }

        File.WriteAllBytes(path, png);
        return path;
    }
}
