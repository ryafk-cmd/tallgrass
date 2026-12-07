using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tallgrass.App.Theme;

namespace Tallgrass.App;

/// <summary>Task LF2-3, V200-11 (look rule 5): the window-wide layer behind every page. In Dark it shows the focused or opened game's
/// blurred art (<see cref="HeroArt"/>'s small blurred copy, stretched over the window) under an 88 % black scrim (TgAmbientScrimBrush; Big Picture),
/// or, on the window's pages (V200-19 LF3 E3), that copy's ground tint straight on TgBack; Light and High contrast
/// keep a plain ground, and the old accent and neutral washes are gone. Changes cross-fade over the art token (250 ms; a cut under Reduce
/// motion). With no picture or no game it is empty. Never takes input.</summary>
internal sealed class AmbientBackdrop : Border
{
    public AmbientBackdrop()
    {
        IsHitTestVisible = false;
        Focusable = false;
        ActualThemeVariantChanged += (_, _) => SyncVisible();
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SyncVisible();
    }

    private bool _underMica;

    /// <summary>True while the window shows Mica (the system backdrop replaces this layer). Set by the window instead of IsVisible:
    /// V146-6 found the Mica sync setting IsVisible back to true under High contrast, so the game's green wash covered the black page.</summary>
    public bool UnderMica
    {
        get => _underMica;
        set
        {
            _underMica = value;
            SyncVisible();
        }
    }

    // V200-11: only Dark shows the blurred art; Light and High contrast keep their plain ground.
    private void SyncVisible() => IsVisible = !_underMica && ActualThemeVariant != TgThemeVariants.HighContrast && ActualThemeVariant != Avalonia.Styling.ThemeVariant.Light;

    /// <summary>Test view: the key of what is showing (null when empty) and whether that includes a picture.</summary>
    internal string? ShownKey { get; private set; }

    internal bool ShowsPicture { get; private set; }

    /// <summary>Shows a game's blurred picture (shared, cached by <see cref="HeroArt"/>; never disposed here). Null blur: the plain ground.
    /// The same key again does nothing, so callers may call it on every focus change. <paramref name="tint"/> (V200-19 LF3 E3, the
    /// window's pages): <paramref name="blur"/> is the art's ground tint (<see cref="HeroPicture.Ground"/>), laid straight on the dark
    /// ground with no scrim, so the ground stays TgBack where the art is grey or white and takes the art's hue where it has colour.</summary>
    public void Show(string key, Bitmap? blur, bool tint = false)
    {
        if (key == ShownKey)
        {
            return;
        }

        var layers = new Grid { IsHitTestVisible = false };
        if (blur is not null)
        {
            var fill = new Image { Source = blur, Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapInterpolationMode(fill, BitmapInterpolationMode.HighQuality);
            layers.Children.Add(fill);
            if (!tint)
            {
                var scrim = new Border();
                scrim.Classes.Add("ambientscrim");
                layers.Children.Add(scrim);
            }
        }

        ShownKey = key;
        _stale = false;
        ShowsPicture = blur is not null;
        SwapAfterFlight(layers);
    }

    private Control? _nextLayers;

    /// <summary>V200-18: the cross-fade starts once a tile-to-hero flight has landed; a newer Show or Clear meanwhile wins.</summary>
    private void SwapAfterFlight(Control layers)
    {
        _nextLayers = layers;
        HeroFlight.AfterLanding(() =>
        {
            if (ReferenceEquals(_nextLayers, layers))
            {
                _nextLayers = null;
                Crossfade.Swap(this, layers, Crossfade.ArtToken);
            }
        });
    }

    /// <summary>Back to the plain window background (no game in view).</summary>
    public void Clear()
    {
        if (ShownKey is null && !_stale)
        {
            return;
        }

        ShownKey = null;
        ShowsPicture = false;
        _stale = false;
        SwapAfterFlight(new Panel());
    }

    /// <summary>The game's picture changed (a new resume frame or title capture): the next <see cref="Show"/> of any key rebuilds, and
    /// crossfades from what is showing now, which stays until then.</summary>
    public void Invalidate()
    {
        if (ShownKey is not null)
        {
            ShownKey = null;
            _stale = true;
        }
    }

    /// <summary>True between <see cref="Invalidate"/> and the next Show or Clear: old content still showing under no key.</summary>
    private bool _stale;
}
