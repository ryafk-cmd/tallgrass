using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tallgrass.App.Theme;

namespace Tallgrass.App;

/// <summary>Task LF2-3 (boards HubGame / HubTV): the art for a game with no real picture, drawn by Tallgrass instead of a stretched banner
/// icon. The surface under the game's accent wash (V200-11: the diagonal hatch motif is gone), an optional console chip in the bottom-left corner,
/// and the DS or 3DS icon in the middle (or right of a hero's title column) at the largest whole-number scale (in device pixels) that keeps it within half the card's smaller
/// side, drawn nearest-neighbour so it stays crisp. Fills whatever box it is given; the caller owns (and disposes) the icon bitmap.</summary>
internal sealed class SystemArtCard : Grid
{
    /// <summary>The icon's largest side as a share of the card's smaller side.</summary>
    private const double IconShare = 0.5;

    /// <summary>V168-3: a library cover is small (124 px tall at 1100 wide), so half its side left a 3DS icon at x1 (39% of the tile),
    /// reading as missing art; a cover lets the icon take up to this share (x2, 96 px).</summary>
    internal const double CoverIconShare = 0.8;

    private readonly Image? _icon;
    private readonly int _iconPixels;
    private readonly double _iconShare;
    private readonly Border _wash = new();

    /// <summary>The icon's gap from the card's right edge when it sits to the right (a hero, whose title column fills the left).</summary>
    private const double RightInset = 64;

    public SystemArtCard(string? accent, Bitmap? icon, string? caption = null, HorizontalAlignment iconAlignment = HorizontalAlignment.Center, double iconShare = IconShare)
    {
        _iconShare = iconShare;
        ClipToBounds = true;
        ActualThemeVariantChanged += (_, _) => FitToTheme();
        var surface = new Border();
        surface.Classes.Add("coverart");
        Children.Add(surface);
        Children.Add(_wash);
        _wash.Background = HubLook.ArtWashBrush(accent);
        if (icon is not null)
        {
            _iconPixels = Math.Max(icon.PixelSize.Width, icon.PixelSize.Height);
            _icon = new Image
            {
                Name = "SystemArtIcon",
                Source = icon,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = iconAlignment,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = iconAlignment == HorizontalAlignment.Right ? new Thickness(0, 0, RightInset, 0) : default,
                IsHitTestVisible = false,
                Width = _iconPixels,
                Height = _iconPixels,
            };
            RenderOptions.SetBitmapInterpolationMode(_icon, BitmapInterpolationMode.None);
            Children.Add(_icon);
        }

        if (!string.IsNullOrEmpty(caption))
        {
            var chip = new Border
            {
                Child = Ui.Tiny(caption),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(16),
            };
            chip.Classes.Add("chip");
            chip.Classes.Add("coverchip");
            Children.Add(chip);
        }
    }

    /// <summary>Test view: how many device pixels each icon pixel takes (0 when the card has no icon or has not been laid out).</summary>
    internal int IconScale { get; private set; }

    /// <summary>Drops the icon so the owner can dispose its bitmap while the card is still in the tree.</summary>
    public void ReleaseIcon()
    {
        if (_icon is not null)
        {
            _icon.Source = null;
        }
    }

    /// <summary>V146-9: true while the accent wash shows; High contrast draws the flat surface only (as the cover art tile, V125-3).</summary>
    internal bool WashShown => _wash.IsVisible;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FitToTheme();
    }

    private void FitToTheme() => _wash.IsVisible = ActualThemeVariant != TgThemeVariants.HighContrast;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_icon is null || _iconPixels <= 0)
        {
            return;
        }

        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        var room = Math.Min(e.NewSize.Width, e.NewSize.Height) * _iconShare * scale;
        IconScale = Math.Max(1, (int)Math.Floor(room / _iconPixels));
        _icon.Width = _icon.Height = _iconPixels * IconScale / scale;
    }
}
