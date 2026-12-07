using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Tallgrass.Core;

namespace Tallgrass.App.Theme;

/// <summary>Task V200-10: the designed Tallgrass cover, the fallback for a game with no art from the player (plans/V200-10.md). It fills
/// a 2:3 box: a frame in the game's type colour (<see cref="CoverDesign.TypeFor"/>), the generation badge and console top, the title
/// capture whole in a dark window (or a drawn Tallgrass blade crest when there is no usable capture), and the catalogue title lettered on the
/// app-drawn band below it. Text is never laid over the capture. It is art, so it keeps its own dark colours in every look.</summary>
internal sealed class DesignedCover : Grid
{
    private static readonly IBrush Ink = new ImmutableSolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xF8));
    private static readonly IBrush SoftInk = new ImmutableSolidColorBrush(Color.FromArgb(0xC8, 0xF4, 0xF6, 0xF8));
    private static readonly IBrush Well = new ImmutableSolidColorBrush(Color.FromRgb(0x05, 0x06, 0x08));
    private static readonly IBrush BadgePlate = new ImmutableSolidColorBrush(Color.FromArgb(0x8C, 0x00, 0x00, 0x00));
    private static readonly Color Ground = Color.FromRgb(0x07, 0x09, 0x0C);

    public DesignedCover(LibraryEntry entry, string consoleLabel, Bitmap? capture, Bitmap? backdrop, double visibleHeight)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Name = "DesignedCover";
        Type = CoverDesign.TypeFor(entry);
        HasCapture = capture is not null;
        var type = TypeLook.Colour(Type);
        RowDefinitions = new RowDefinitions("Auto,*,Auto");
        Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Mix(type, 0.42), 0), new GradientStop(Mix(type, 0.16), 0.7), new GradientStop(Mix(type, 0.10), 1) },
        };

        // top row: generation badge left, console right
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(12, 12, 12, 8) };
        var badgeText = CoverDesign.Badge(entry);
        if (badgeText.Length > 0)
        {
            top.Children.Add(Badge(badgeText, "CoverBadge", type));
        }

        var console = Badge(consoleLabel, "CoverConsole", null);
        Grid.SetColumn(console, 2);
        top.Children.Add(console);
        Children.Add(top);

        // the window: the capture whole (Uniform) on a blurred copy of itself, or the motif
        var window = new Grid { Margin = new Thickness(12, 0) };
        if (capture is not null)
        {
            var source = new RelativeRect(0, 0, 1, visibleHeight, RelativeUnit.Relative);
            var well = new Border { Background = Well, ClipToBounds = true, Name = "CoverWindow" };
            var layers = new Grid();
            if (backdrop is not null)
            {
                layers.Children.Add(new Border { Background = new ImageBrush(backdrop) { Stretch = Stretch.UniformToFill, SourceRect = source } });
                layers.Children.Add(new Border { Background = HubLook.PictureDimBrush });
            }

            layers.Children.Add(new Border { Background = new ImageBrush(capture) { Stretch = Stretch.Uniform, SourceRect = source }, Name = "CoverCapture" });
            well.Child = layers;
            well.Bind(Border.CornerRadiusProperty, well.GetResourceObservable("TgRadiusInput"));
            window.Children.Add(well);
        }
        else
        {
            window.Children.Add(Motif(type));
        }

        Grid.SetRow(window, 1);
        Children.Add(window);

        // the lettering band: series line over the catalogue title word, centred
        var (series, title) = CoverDesign.Lettering(entry);
        var band = new StackPanel { Margin = new Thickness(12, 8, 12, 12), HorizontalAlignment = HorizontalAlignment.Stretch };
        if (series.Length > 0)
        {
            var line = new TextBlock { Text = series, Foreground = SoftInk, HorizontalAlignment = HorizontalAlignment.Center, Name = "CoverSeries" };
            line.Classes.Add("coverseries");
            band.Children.Add(line);
        }

        var word = new TextBlock { Text = title, Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, Name = "CoverTitle" };
        word.Classes.Add("covertitle");
        if (!title.Contains(' '))
        {
            // one word ("HeartGold") never breaks mid-word: it stays on one line and shrinks to fit a narrow tile
            word.TextWrapping = TextWrapping.NoWrap;
            word.TextTrimming = TextTrimming.None;
            band.Children.Add(new Viewbox { Child = word, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center });
        }
        else
        {
            band.Children.Add(word);
        }
        Grid.SetRow(band, 2);
        Children.Add(band);

        // the frame, over everything, in the type colour
        var frame = new Border { BorderBrush = new ImmutableSolidColorBrush(type), BorderThickness = new Thickness(4), IsHitTestVisible = false, Name = "CoverFrame" };
        frame.Bind(Border.CornerRadiusProperty, frame.GetResourceObservable("TgRadiusSmall"));
        SetRowSpan(frame, 3);
        Children.Add(frame);
        AutomationProperties.SetName(this, (series.Length > 0 ? series + " " : "") + title);
    }

    /// <summary>The type whose colour frames this cover.</summary>
    public string Type { get; }

    /// <summary>True when the title capture is in the window; false when the motif is drawn.</summary>
    public bool HasCapture { get; }

    private static Color Mix(Color type, double share) => Color.FromRgb(
        (byte)Math.Round(Ground.R + (type.R - Ground.R) * share),
        (byte)Math.Round(Ground.G + (type.G - Ground.G) * share),
        (byte)Math.Round(Ground.B + (type.B - Ground.B) * share));

    private static Border Badge(string text, string name, Color? edge)
    {
        var label = new TextBlock { Text = text, Foreground = Ink };
        label.Classes.Add("coverbadge");
        var pill = new Border { Child = label, Background = BadgePlate, Padding = new Thickness(8, 4), Name = name, VerticalAlignment = VerticalAlignment.Center };
        if (edge is { } c)
        {
            pill.BorderBrush = new ImmutableSolidColorBrush(c);
            pill.BorderThickness = new Thickness(1);
        }

        pill.Bind(Border.CornerRadiusProperty, pill.GetResourceObservable("TgRadiusPill"));
        return pill;
    }

    /// <summary>An original Tallgrass blade crest drawn in the type colour (three tapered curved blades rising from a meadow arc), scaled to the window, for a game with no capture.</summary>
    private static Viewbox Motif(Color type)
    {
        var canvas = new Canvas { Width = 100, Height = 100 };
        var bright = new ImmutableSolidColorBrush(type);
        var mid = new ImmutableSolidColorBrush(Mix(type, 0.68));
        var deep = new ImmutableSolidColorBrush(Mix(type, 0.44));
        var ground = new ImmutableSolidColorBrush(Mix(type, 0.24));
        var vein = new ImmutableSolidColorBrush(Color.FromArgb(0x55, 0xF4, 0xF6, 0xF8));

        // Soft meadow base arc anchoring the blades
        var baseArc = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M 14,84 Q 50,70 86,84 Q 50,94 14,84 Z"),
            Fill = ground,
        };
        var baseRim = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M 18,82 Q 50,70 82,82"),
            Stroke = deep,
            StrokeThickness = 2.5,
            StrokeLineCap = PenLineCap.Round,
        };

        // Left sweeping blade
        var leftBlade = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M 42,80 C 34,58 26,42 16,28 C 28,36 40,52 48,79 Z"),
            Fill = mid,
        };

        // Right sweeping blade
        var rightBlade = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M 56,79 C 62,56 72,42 84,32 C 74,44 68,58 62,80 Z"),
            Fill = deep,
        };

        // Centre tall blade (primary silhouette) with subtle inner highlight vein
        var centreBlade = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M 45,80 C 44,54 48,30 54,10 C 57,30 60,54 57,80 Z"),
            Fill = bright,
        };
        var centreVein = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M 51,76 C 50,56 52,36 54,18"),
            Stroke = vein,
            StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round,
        };

        canvas.Children.Add(baseArc);
        canvas.Children.Add(leftBlade);
        canvas.Children.Add(rightBlade);
        canvas.Children.Add(centreBlade);
        canvas.Children.Add(centreVein);
        canvas.Children.Add(baseRim);
        return new Viewbox { Child = canvas, Stretch = Stretch.Uniform, Margin = new Thickness(16), Name = "CoverMotif" };
    }
}
