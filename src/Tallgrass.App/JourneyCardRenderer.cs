using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V15-3: draws a <see cref="JourneyCardModel"/> to a PNG with Avalonia's own RenderTargetBitmap (no new package).
/// The boxes come from <see cref="JourneyCardLayout"/>; this class only fills them.</summary>
public static class JourneyCardRenderer
{
    private static readonly IBrush Background = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#1B2B1B"));
    private static readonly IBrush Panel = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#2E4A2E"));
    private static readonly IBrush PanelDim = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#243624"));
    private static readonly IBrush Text = Brushes.White;
    private static readonly IBrush Soft = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#B9CDB9"));
    private static readonly IBrush Gold = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#F2C94C"));

    /// <summary>Review L8: a thumbnail that is not a readable image (cut off, corrupt) becomes "No picture yet" instead of failing the card.
    /// Avalonia/Skia raise several exception types for a bad image, so any non-fatal one counts.</summary>
    private static Bitmap? Decode(byte[] png)
    {
        try
        {
            using var stream = new MemoryStream(png);
            return new Bitmap(stream);
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or StackOverflowException))
        {
            return null;
        }
    }

    /// <summary>Renders the card at 1200 x 690. <paramref name="picturePng"/> may be null (a plain panel is drawn).</summary>
    public static byte[] Render(JourneyCardModel model, byte[]? picturePng)
    {
        var canvas = new Canvas { Width = JourneyCardLayout.Width, Height = JourneyCardLayout.Height, Background = Background };

        Place(canvas, Label(model.Title, 40, FontWeight.Bold, Text), JourneyCardLayout.Title);
        Place(canvas, Label(model.Subtitle, 18, FontWeight.Normal, Soft), JourneyCardLayout.Subtitle);

        var pic = JourneyCardLayout.Picture;
        var frame = new Border { Background = Panel, Padding = new Thickness(8) };
        if (picturePng is { Length: > 0 } && Decode(picturePng) is { } picture)
        {
            var image = new Image { Source = picture, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
            frame.Child = image;
        }
        else
        {
            frame.Child = new TextBlock { Text = "No picture yet", Foreground = Soft, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        Place(canvas, frame, pic);

        for (var i = 0; i < model.Stats.Count && i < JourneyCardLayout.StatRows; i++)
        {
            var (label, value) = model.Stats[i];
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("200,*") };
            row.Children.Add(new TextBlock { Text = label, Foreground = Soft, FontSize = 20, VerticalAlignment = VerticalAlignment.Center });
            var v = new TextBlock { Text = value, Foreground = Text, FontSize = 26, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(v, 1);
            row.Children.Add(v);
            Place(canvas, row, JourneyCardLayout.Stat(i));
        }

        Place(canvas, Label("Party", 16, FontWeight.Bold, Soft), JourneyCardLayout.PartyLabel);
        for (var i = 0; i < JourneyCard.MaxParty; i++)
        {
            var mon = i < model.Party.Count ? model.Party[i] : null;
            var cell = new Border { Background = mon is null ? PanelDim : Panel, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6) };
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new TextBlock { Text = mon is null ? "-" : (mon.Shiny ? "★ " : "") + mon.Name, Foreground = mon?.Shiny == true ? Gold : Text, FontSize = 20, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            if (mon is not null)
            {
                stack.Children.Add(new TextBlock { Text = "Lv " + mon.Level, Foreground = Soft, FontSize = 16 });
            }

            cell.Child = stack;
            Place(canvas, cell, JourneyCardLayout.PartyCell(i));
        }

        Place(canvas, Label("Milestones", 16, FontWeight.Bold, Soft), JourneyCardLayout.MilestoneLabel);
        for (var i = 0; i < JourneyCard.MaxParty && i < model.Milestones.Count; i++)
        {
            var m = model.Milestones[i];
            var chip = new Border
            {
                Background = m.Unlocked ? Panel : PanelDim,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 4),
                Child = new TextBlock
                {
                    Text = (m.Unlocked ? "★ " : "☆ ") + m.Text,
                    Foreground = m.Unlocked ? Gold : Soft,
                    Opacity = m.Unlocked ? 1 : 0.6,
                    FontSize = 13,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            Place(canvas, chip, JourneyCardLayout.MilestoneChip(i));
        }

        Place(canvas, Label(model.Footer, 14, FontWeight.Normal, Soft), JourneyCardLayout.Footer);

        var size = new Size(JourneyCardLayout.Width, JourneyCardLayout.Height);
        canvas.Measure(size);
        canvas.Arrange(new Rect(size));
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)size.Width, (int)size.Height), new Vector(96, 96));
        bitmap.Render(canvas);
        using var output = new MemoryStream();
        bitmap.Save(output, new PngBitmapEncoderOptions());
        return output.ToArray();
    }

    private static TextBlock Label(string text, double size, FontWeight weight, IBrush brush) =>
        new() { Text = text, FontSize = size, FontWeight = weight, Foreground = brush, TextTrimming = TextTrimming.CharacterEllipsis };

    private static void Place(Canvas canvas, Control control, CardRect box)
    {
        control.Width = box.Width;
        control.Height = box.Height;
        Canvas.SetLeft(control, box.X);
        Canvas.SetTop(control, box.Y);
        canvas.Children.Add(control);
    }

    /// <summary>Writes the card for one library game to <paramref name="folder"/> (created when missing) and returns the file path.
    /// A card never overwrites an older one: a second card on the same day gets " (2)".</summary>
    public static string WriteCard(string libraryRoot, LibraryEntry entry, string folder, DateTimeOffset now, Action<string>? log = null)
    {
        var (model, picture) = JourneyCard.ForEntry(libraryRoot, entry, now, log);
        var png = Render(model, picture);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, model.FileName);
        for (var n = 2; File.Exists(path); n++)
        {
            path = Path.Combine(folder, Path.GetFileNameWithoutExtension(model.FileName) + $" ({n})" + Path.GetExtension(model.FileName));
        }

        File.WriteAllBytes(path, png);
        return path;
    }
}
