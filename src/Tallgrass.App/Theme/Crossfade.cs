using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Tallgrass.App.Theme;

/// <summary>Task V115-11b: swaps what a host shows by fading the new picture in over the old one for the Backdrop token (150 ms since V200-18), then dropping
/// the old one. The art is already a downscaled still, so nothing is blurred live (a moving blur costs half the frame rate). With motion off
/// (Reduce Motion, Windows animations off, or a test) the swap is instant.</summary>
internal static class Crossfade
{
    private sealed class Layers;

    /// <summary>How many fades have started (the fade hides the real opacity, so tests count starts).</summary>
    internal static int Started { get; private set; }

    /// <summary>V200-11 (look rule 13): the art cross-fade token, 250 ms (hero art and the page background follow focus with it).</summary>
    internal const string ArtToken = "TgMotionArtFade";

    internal static void Swap(Border host, Control next, string tokenKey = "TgMotionBackdrop")
    {
        var duration = host.TryFindResource(tokenKey, host.ActualThemeVariant, out var token) && token is TimeSpan span ? span : TimeSpan.Zero;
        var current = host.Child is Grid { Tag: Layers } stack ? stack.Children[^1] : host.Child;
        if (current is null || duration == TimeSpan.Zero || !PageFade.IsOn)
        {
            host.Child = null;
            host.Child = next;
            return;
        }

        if (host.Child is Grid { Tag: Layers } pending)
        {
            pending.Children.Clear();
        }

        host.Child = null;
        var layers = new Grid { Tag = new Layers() };
        next.Opacity = 0;
        next.Transitions = [new DoubleTransition { Property = Avalonia.Visual.OpacityProperty, Duration = duration }];
        layers.Children.Add(current);
        layers.Children.Add(next);
        host.Child = layers;
        Started++;
        Dispatcher.UIThread.Post(() => next.Opacity = 1, DispatcherPriority.Background);

        var done = new DispatcherTimer { Interval = duration + TimeSpan.FromMilliseconds(60) };
        done.Tick += (_, _) => CrashNet.Safe(() =>
        {
            done.Stop();
            if (!ReferenceEquals(host.Child, layers))
            {
                return; // a newer swap took over
            }

            layers.Children.Clear();
            next.Transitions = null;
            host.Child = next;
        });
        done.Start();
    }
}
