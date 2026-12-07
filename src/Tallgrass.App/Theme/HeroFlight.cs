using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Tallgrass.App.Theme;

/// <summary>V200-18 (look rule 13, plans/V200-18-plan.md B2): the tile-to-hero move. A picked Library or Home cover is snapshotted where it
/// sits (<see cref="Take"/>); once the Game page is built, a ghost of it flies from there into the hero's art box over the TgMotionHero
/// token (280 ms, decelerate) on the window's overlay layer, while the art box waits transparent; then the ghost goes and the box shows.
/// A cut (nothing drawn) when motion is off (Reduce motion, Windows animations off, tests), when there is no source tile on screen
/// (keyboard jump, a pad open, a refresh) or when the hero has no art box to land in (no picture known for the game).</summary>
internal static class HeroFlight
{
    internal const string Token = "TgMotionHero";

    /// <summary>The longest wait for the hero's art box after the page is built (its picture may still be decoding); after that a cut.</summary>
    private static readonly TimeSpan TargetWait = TimeSpan.FromSeconds(0.3);

    /// <summary>A snapshot of the source tile and where it sat on the overlay layer.</summary>
    internal sealed record Origin(OverlayLayer Layer, Rect From, Bitmap Picture, TaskCompletionSource Done);

    /// <summary>The longest the background cross-fade waits for a flight to land before it runs anyway.</summary>
    private static readonly TimeSpan BackdropWaitCap = TimeSpan.FromSeconds(0.7);

    /// <summary>V200-18 B6: runs <paramref name="swap"/> once the flight in progress has landed (at once when none is), so the background
    /// cross-fade follows the tile-to-hero move instead of redrawing the whole window under it (measured: half the late frames). Waits
    /// at most <see cref="BackdropWaitCap"/>; the caller drops a stale swap itself.</summary>
    internal static void AfterLanding(Action swap)
    {
        if (Completed.IsCompleted)
        {
            swap();
            return;
        }

        _ = Task.WhenAny(Completed, Task.Delay(BackdropWaitCap)).ContinueWith(
            _ => Dispatcher.UIThread.Post(swap, DispatcherPriority.Background), TaskScheduler.Default);
    }

    /// <summary>How many flights have started (tests; the move itself hides its in-between values).</summary>
    internal static int Started { get; private set; }

    /// <summary>True while a ghost is in the air (the frame check measures only these windows).</summary>
    internal static bool Flying { get; private set; }

    /// <summary>Completes when the newest flight has landed or was cut (test seam).</summary>
    internal static Task Completed { get; private set; } = Task.CompletedTask;

    /// <summary>The ghost in the air, null otherwise (tests).</summary>
    internal static Control? Ghost { get; private set; }

    /// <summary>Why the newest cut was a cut ("" when none was): the frame check prints it when no flight ran.</summary>
    internal static string LastCut { get; private set; } = "";

    /// <summary>Diagnosis only (frame check <c>--probe noghost</c>): the flight runs its timing with the ghost not drawn.</summary>
    internal static bool HideGhostForProbe { get; set; }

    /// <summary>Diagnosis only (frame check <c>--probe tinyghost</c>): the flight draws an 8 px ghost, so each frame presents but redraws
    /// almost nothing (tells a per-frame present cost from the cost of the area the ghost dirties).</summary>
    internal static bool TinyGhostForProbe { get; set; }

    /// <summary>Snapshots <paramref name="source"/> before the page changes; null (a cut) when motion is off or the tile is not on screen.</summary>
    internal static Origin? Take(Visual? source)
    {
        if (!PageFade.IsOn || source is not { IsEffectivelyVisible: true } || source.Bounds.Width < 1 || source.Bounds.Height < 1
            || OverlayLayer.GetOverlayLayer(source) is not { } layer || source.TranslatePoint(default, layer) is not { } at)
        {
            LastCut = !PageFade.IsOn ? "motion off" : source is null ? "no tile" : "tile not on screen";
            return null;
        }

        try
        {
            var scale = TopLevel.GetTopLevel(source)?.RenderScaling ?? 1;
            var size = source.Bounds.Size;
            var picture = new RenderTargetBitmap(new PixelSize(Math.Max(1, (int)Math.Ceiling(size.Width * scale)), Math.Max(1, (int)Math.Ceiling(size.Height * scale))),
                new Vector(96 * scale, 96 * scale));
            picture.Render(source);
            var done = new TaskCompletionSource();
            Completed = done.Task;
            return new Origin(layer, new Rect(at, size), Frozen(picture), done);
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or ArgumentException)
        {
            AppDiagnostics.Log.Info($"hero flight: no snapshot ({ex.Message}); cut");
            LastCut = "no snapshot";
            return null;
        }
    }

    /// <summary>Flies the snapshot into <paramref name="view"/>'s art box (asked again until it has one or the wait ends). The box is
    /// hidden the moment it exists (V200-18 B3 capture: it showed for one frame before the ghost took off) and shown again on a cut.</summary>
    internal static void Fly(Origin origin, HeroArtView? view)
    {
        var done = origin.Done;
        Control? hidden = null;
        void Hide(Control box)
        {
            // A newer box (the art cross-fading to its loaded picture) replaces the hidden one; the old box stays hidden as it fades out.
            hidden = box;
            box.Opacity = 0;
        }

        if (view?.ArtBox is { } first)
        {
            Hide(first);
        }

        Action<Border> shown = Hide;
        if (view is not null)
        {
            view.ArtShown += shown;
        }

        var waited = TimeSpan.Zero;
        var step = TimeSpan.FromSeconds(1.0 / 60);
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = step };
        void Stop(bool showBox)
        {
            timer.Stop();
            if (view is not null)
            {
                view.ArtShown -= shown;
            }

            if (showBox && hidden is not null)
            {
                hidden.Opacity = 1;
            }
        }

        timer.Tick += (_, _) => CrashNet.Safe(() =>
        {
            waited += step;
            if (!ReferenceEquals(Completed, done.Task))
            {
                Stop(showBox: true); // a newer flight took over
                origin.Picture.Dispose();
                done.TrySetResult();
                return;
            }

            if (view?.ArtBox is { IsEffectivelyVisible: true } box && box.Bounds.Width >= 1 && box.Bounds.Height >= 1
                && box.TranslatePoint(default, origin.Layer) is { } at)
            {
                Stop(showBox: false);
                Launch(origin, box, new Rect(at, box.Bounds.Size), done);
            }
            else if (waited >= TargetWait)
            {
                LastCut = "no art box";
                Stop(showBox: true);
                origin.Picture.Dispose();
                done.TrySetResult();
            }
        });
        timer.Start();
    }

    private static void Launch(Origin origin, Control box, Rect to, TaskCompletionSource done)
    {
        var duration = origin.Layer.TryFindResource(Token, origin.Layer.ActualThemeVariant, out var token) && token is TimeSpan span ? span : TimeSpan.Zero;
        if (duration == TimeSpan.Zero || !PageFade.IsOn)
        {
            box.Opacity = 1;
            origin.Picture.Dispose();
            done.TrySetResult();
            return;
        }

        // V200-18 C1: the ghost sits at its landing place and size from the first frame, and one uniform scale (about the point the tile
        // and the landing rect share) carries it there, so a frame only redraws pixels: no layout pass, no resize, no clip change.
        // The cover keeps its shape (fit: its aspect, centred in the art box). C2: over the last third of the move the wide art (a
        // snapshot of the box as it will show) blends in over the cover, so the landing is not a one-frame jump.
        var ease = Decelerate(origin.Layer);
        var fit = FitInside(origin.From.Size, to);
        var card = new Image
        {
            Source = origin.Picture,
            Stretch = Avalonia.Media.Stretch.Fill,
            Width = fit.Width,
            Height = fit.Height,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Margin = new Thickness(fit.X - to.X, fit.Y - to.Y, 0, 0),
        };
        var ghost = new Panel { Width = to.Width, Height = to.Height, IsHitTestVisible = false, Children = { card } };
        var landed = Snapshot(box);
        Image? art = null;
        if (landed is not null)
        {
            var blend = duration / 3;
            art = new Image { Source = landed, Stretch = Avalonia.Media.Stretch.Fill, Opacity = 0 };
            art.Transitions = [new DoubleTransition { Property = Visual.OpacityProperty, Duration = blend, Delay = duration - blend }];
            ghost.Children.Add(art);
        }

        Canvas.SetLeft(ghost, to.X);
        Canvas.SetTop(ghost, to.Y);
        var (start, end, centre) = PathOf(origin.From, fit, to);
        ghost.RenderTransformOrigin = centre;
        ghost.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse(start);
        ghost.Transitions = [new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = duration, Easing = ease }];
        box.Opacity = 0;
        ghost.IsVisible = !HideGhostForProbe;
        if (TinyGhostForProbe)
        {
            ghost.Width = ghost.Height = card.Width = card.Height = 8;
            card.Margin = default;
        }
        origin.Layer.Children.Add(ghost);
        Ghost = ghost;
        Flying = true;
        Started++;
        Dispatcher.UIThread.Post(() =>
        {
            ghost.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse(end);
            if (art is not null)
            {
                art.Opacity = 1;
            }
        }, DispatcherPriority.Background);

        var land = new DispatcherTimer { Interval = duration + TimeSpan.FromSeconds(0.02) };
        land.Tick += (_, _) => CrashNet.Safe(() =>
        {
            land.Stop();
            try
            {
                origin.Layer.Children.Remove(ghost);
                if (ReferenceEquals(Ghost, ghost))
                {
                    Ghost = null;
                    Flying = false;
                }

                box.Opacity = 1;
                card.Source = null;
                origin.Picture.Dispose();
                if (art is not null)
                {
                    art.Source = null;
                }

                landed?.Dispose();
            }
            finally
            {
                done.TrySetResult();
            }
        });
        land.Start();
    }

    /// <summary>The ghost's start and end render transforms and their origin (relative to the ghost at <paramref name="to"/>): one uniform
    /// scale about the point P = (from - s * fit) / (1 - s), which maps <paramref name="fit"/> onto <paramref name="from"/>; a plain
    /// translate when the two are the same size.</summary>
    internal static (string Start, string End, RelativePoint Origin) PathOf(Rect from, Rect fit, Rect to)
    {
        var scale = from.Width / fit.Width;
        if (Math.Abs(1 - scale) < 0.01)
        {
            return (FormattableString.Invariant($"translate({from.X - fit.X}px,{from.Y - fit.Y}px)"), "translate(0px,0px)", RelativePoint.TopLeft);
        }

        var x = (from.X - (scale * fit.X)) / (1 - scale);
        var y = (from.Y - (scale * fit.Y)) / (1 - scale);
        return (FormattableString.Invariant($"scale({scale})"), "scale(1)", new RelativePoint(x - to.X, y - to.Y, RelativeUnit.Absolute));
    }

    /// <summary>C1: a drawn snapshot as a decoded bitmap (like every cover), which the GPU renderer uploads once; a render target bitmap is a
    /// CPU surface. Disposes <paramref name="drawn"/>.</summary>
    private static Bitmap Frozen(RenderTargetBitmap drawn)
    {
        using (drawn)
        {
            using var png = new MemoryStream();
            drawn.Save(png, new PngBitmapEncoderOptions());
            png.Position = 0;
            return new Bitmap(png);
        }
    }

    /// <summary>A rect of <paramref name="aspect"/>'s shape, as large as fits inside <paramref name="box"/>, centred in it.</summary>
    internal static Rect FitInside(Size aspect, Rect box)
    {
        var k = Math.Min(box.Width / aspect.Width, box.Height / aspect.Height);
        var size = new Size(aspect.Width * k, aspect.Height * k);
        return new Rect(box.X + ((box.Width - size.Width) / 2), box.Y + ((box.Height - size.Height) / 2), size.Width, size.Height);
    }

    /// <summary>The art box as it will show once it is opaque (it is hidden while the ghost flies); null when it cannot be drawn.</summary>
    private static Bitmap? Snapshot(Control box)
    {
        var scale = TopLevel.GetTopLevel(box)?.RenderScaling ?? 1;
        var size = box.Bounds.Size;
        var hidden = box.Opacity;
        try
        {
            var picture = new RenderTargetBitmap(new PixelSize(Math.Max(1, (int)Math.Ceiling(size.Width * scale)), Math.Max(1, (int)Math.Ceiling(size.Height * scale))),
                new Vector(96 * scale, 96 * scale));
            box.Opacity = 1;
            picture.Render(box);
            return Frozen(picture);
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or ArgumentException)
        {
            AppDiagnostics.Log.Info($"hero flight: no landing snapshot ({ex.Message}); the cover lands as it is");
            return null;
        }
        finally
        {
            box.Opacity = hidden;
        }
    }

    /// <summary>The TgEaseDecelerate token ("x1,y1,x2,y2" of a cubic Bezier) as an easing.</summary>
    internal static Easing Decelerate(Control host)
    {
        if (host.TryFindResource("TgEaseDecelerate", host.ActualThemeVariant, out var value) && value is string text
            && text.Split(',') is { Length: 4 } parts
            && parts.Select(p => double.TryParse(p, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : double.NaN).ToArray() is var n
            && n.All(double.IsFinite))
        {
            return new SplineEasing { X1 = n[0], Y1 = n[1], X2 = n[2], Y2 = n[3] };
        }

        return new CubicEaseOut();
    }
}
