using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V200-11 (plans/V200-11.md, look rules 1, 5, 7): the art layers of a hero (Home and Game page). The game's blurred copy
/// edge to edge under a dim, then the picture: the player's hero art full-bleed; a cover whole on the right; a capture whole on the
/// right at the largest whole-number scale, nearest-neighbour, so a 160x144 title screen stays crisp. Nothing known: the system art
/// card with the DS/3DS icon. The picture is found and decoded off the UI thread (<see cref="HeroArt"/>); a picture seen before shows
/// at once. High contrast shows no blur. The scrims are the hero's own layers above this one.</summary>
internal sealed class HeroArtView : Grid
{
    private readonly string _libraryRoot;
    private readonly LibraryEntry _entry;
    private readonly string? _accent;
    private readonly Border _host = new() { IsHitTestVisible = false };
    private readonly bool _bleed;
    private Control? _blurLayer;

    /// <param name="bleed">V200-19 LF A1 (look rules 1 and 4, the Home Continue tile): the capture or cover takes the hero's full height,
    /// flush right with no inset, drawn smooth (a whole-number scale cannot fill it), whole and letterboxed onto its blurred copy, which
    /// runs edge to edge. LF D1: the Game page hero bleeds too, and the art's left edge fades into the blur (TgHeroArtFeatherBrush).</param>
    public HeroArtView(string libraryRoot, LibraryEntry entry, string? accent, bool bleed = false)
    {
        _libraryRoot = libraryRoot;
        _entry = entry;
        _accent = accent;
        _bleed = bleed;
        Name = "HeroArtLayers";
        IsHitTestVisible = false;
        ClipToBounds = true;
        Children.Add(_host);
        ActualThemeVariantChanged += (_, _) => FitToTheme();
        if (HeroArt.Last(libraryRoot, entry) is { } seen)
        {
            Show(seen, fade: false);
        }

        Loading = LoadAsync();
    }

    /// <summary>The running load, for tests.</summary>
    internal Task Loading { get; }

    /// <summary>What is showing now (null until the first picture is known).</summary>
    internal HeroPicture? Shown { get; private set; }

    /// <summary>The box holding the picture (class "heroartbox"), once there is one; the Game page caps its width right of the title.</summary>
    internal Border? ArtBox { get; private set; }

    /// <summary>Raised on the UI thread each time a new picture box is shown.</summary>
    internal event Action<Border>? ArtShown;

    private async Task LoadAsync()
    {
        var art = await HeroArt.LoadAsync(_libraryRoot, _entry);
        if (Shown?.Key != art.Key)
        {
            Show(art, fade: Shown is not null);
        }
    }

    private void Show(HeroPicture art, bool fade)
    {
        Shown = art;
        ArtBox = null;
        var layers = new Grid { IsHitTestVisible = false };
        _blurLayer = null;
        if (art.Blur is not null && art.Kind != HeroArtKind.Hero)
        {
            var blur = new Grid { IsHitTestVisible = false };
            // V200-19 LF3 E4 (look rules 1 and 4): with the art full height on the right (bleed), its blurred copy spans the hero's full
            // height too (Fill, the whole picture, nothing cropped), so the art's own top and bottom bands run on to the left edge level
            // with the sharp picture's, and the seam at the feather meets the same colours.
            var fill = new Image { Source = art.Blur, Stretch = _bleed ? Stretch.Fill : Stretch.UniformToFill };
            fill.Classes.Add("heroblur");
            RenderOptions.SetBitmapInterpolationMode(fill, BitmapInterpolationMode.HighQuality);
            blur.Children.Add(fill); // V200-19 LF3 E4: no dim over it; the art's colours keep their brightness (scrims sit only under text)
            layers.Children.Add(blur);
            _blurLayer = blur;
        }

        if (art.Picture is { } picture)
        {
            var bleed = _bleed && art.Kind != HeroArtKind.Hero;
            var image = new CrispImage { Source = picture, PixelArt = art.PixelArt && !bleed, Pixels = art.Pixels };
            image.Classes.Add("heroart");
            var box = new Border { Child = image }; // V149-6: the game hero caps this box on a narrow window
            box.Classes.Add("heroartbox");
            if (art.Kind == HeroArtKind.Hero)
            {
                image.Classes.Add("full");
                box.Classes.Add("full");
            }

            if (bleed)
            {
                box.Classes.Add("bleed");
                RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
            }
            else if (art.PixelArt)
            {
                box.Classes.Add("pixel");
                RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
            }

            // V200-13 (look rule 1): a capture or cover sits in a slot that places it centred-right with even margins; hero art fills.
            layers.Children.Add(art.Kind == HeroArtKind.Hero ? box : new CaptureSlot { Child = box, Bleed = bleed });
            ArtBox = box;
        }
        else
        {
            layers.Children.Add(new SystemArtCard(_accent, art.Icon, iconAlignment: HorizontalAlignment.Right));
        }

        if (fade)
        {
            Crossfade.Swap(_host, layers, Crossfade.ArtToken);
        }
        else
        {
            _host.Child = layers;
        }

        FitToTheme();
        if (ArtBox is { } shownBox)
        {
            ArtShown?.Invoke(shownBox);
        }
    }

    /// <summary>Test view: true while the blurred copy shows (never in High contrast).</summary>
    internal bool BlurShown => _blurLayer is { IsVisible: true };

    private void FitToTheme()
    {
        if (_blurLayer is not null)
        {
            _blurLayer.IsVisible = ActualThemeVariant != TgThemeVariants.HighContrast;
        }
    }
}

/// <summary>V200-13 (look rule 1, plans/V200-12.md step 1.9): holds a hero's capture or cover box and places it centred-right with even
/// margins (top = bottom = right), at the largest whole-number scale (pixel art) that fits <see cref="WidthShare"/> of the hero's width
/// and its height less 2 x <see cref="Inset"/>. V200-11 left the capture floating top-right, touching the hero's top edge on Emerald.</summary>
internal sealed class CaptureSlot : Decorator
{
    /// <summary>The least margin above, below and right of the art (TgSpace24).</summary>
    internal const double Inset = 24;

    /// <summary>The most of the hero's width the art takes.</summary>
    internal const double WidthShare = 0.55;

    private double _maxArtWidth = double.PositiveInfinity;

    /// <summary>The Game page narrows this so the art clears its title column (V149-6: never text over title art).</summary>
    internal double MaxArtWidth
    {
        get => _maxArtWidth;
        set
        {
            if (_maxArtWidth != value)
            {
                _maxArtWidth = value;
                InvalidateMeasure();
                InvalidateArrange();
            }
        }
    }

    /// <summary>V200-19 LF A1: no inset: the art takes the hero's full height (or <see cref="WidthShare"/> of its width) flush right,
    /// centred top to bottom when the width cap leaves a band.</summary>
    internal bool Bleed { get; init; }

    /// <summary>Where <paramref name="image"/> goes in a hero of <paramref name="hero"/> size, its width held to <paramref name="maxArtWidth"/>.</summary>
    internal static Rect Place(CrispImage image, Size hero, double maxArtWidth, double scaling, bool bleed = false)
    {
        var inset = bleed ? 0 : Inset;
        var room = new Size(Math.Max(0, Math.Min(hero.Width * WidthShare, maxArtWidth)), Math.Max(0, hero.Height - (2 * inset)));
        var art = image.SizeFor(room, scaling);
        var margin = (hero.Height - art.Height) / 2;
        return new Rect(hero.Width - (bleed ? 0 : margin) - art.Width, margin, art.Width, art.Height);
    }

    private Rect? PlaceChild(Size hero) =>
        Child is Border { Child: CrispImage image } ? Place(image, hero, _maxArtWidth, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0, Bleed) : null;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Child is null)
        {
            return default;
        }

        var hero = new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : 0, double.IsFinite(availableSize.Height) ? availableSize.Height : 0);
        Child.Measure(PlaceChild(hero)?.Size ?? hero);
        return hero;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Child?.Arrange(PlaceChild(finalSize) ?? new Rect(finalSize));
        return finalSize;
    }
}

/// <summary>An image that, for pixel art, takes the largest whole-number multiple of its pixels (in device pixels) that fits, so the
/// nearest-neighbour picture keeps every pixel square; anything else is drawn as a normal Image.</summary>
internal sealed class CrispImage : Image
{
    // Styled as an Image (the theme's Image.heroart rules apply).
    protected override Type StyleKeyOverride => typeof(Image);

    public bool PixelArt { get; init; }

    public PixelSize Pixels { get; init; }

    /// <summary>The device pixels per picture pixel at the last layout (0 when not pixel art or not laid out).</summary>
    internal int Scale { get; private set; }

    protected override Size MeasureOverride(Size availableSize) => Fit(availableSize) ?? base.MeasureOverride(availableSize);

    protected override Size ArrangeOverride(Size finalSize) => Fit(finalSize) ?? base.ArrangeOverride(finalSize);

    /// <summary>The size this image takes in <paramref name="room"/> (pixel art: a whole-number scale; else Uniform).</summary>
    internal Size SizeFor(Size room, double scaling)
    {
        if (Fit(room, scaling) is { } crisp)
        {
            return crisp;
        }

        var source = Source?.Size ?? default;
        if (source.Width <= 0 || source.Height <= 0)
        {
            return default;
        }

        var scale = Math.Min(room.Width / source.Width, room.Height / source.Height);
        return double.IsFinite(scale) ? new Size(source.Width * scale, source.Height * scale) : source;
    }

    private Size? Fit(Size room) => Fit(room, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0);

    private Size? Fit(Size room, double scaling)
    {
        if (!PixelArt || Pixels.Width <= 0 || Pixels.Height <= 0)
        {
            return null;
        }

        var fit = Math.Min(room.Width * scaling / Pixels.Width, room.Height * scaling / Pixels.Height);
        if (double.IsInfinity(fit) || double.IsNaN(fit))
        {
            fit = 2;
        }

        // V200-14 step 2.3: never below one pixel per pixel. A smooth shrink blurred the art (a DS capture on the Game page at 1100 px
        // wide); a room narrower than 1x still gets 1x, and the Game page's cap then wraps the title beside it.
        var scale = Math.Max(1, (int)Math.Floor(fit + 1e-6));
        Scale = scale;
        return new Size(Pixels.Width * scale / scaling, Pixels.Height * scale / scaling);
    }
}
