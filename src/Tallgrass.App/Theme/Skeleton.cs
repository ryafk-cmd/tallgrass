using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Tallgrass.App.Theme;

/// <summary>Task V115-11b: a placeholder block for a load that takes 1 to 10 seconds. It rests at the Surface 2 fill and breathes its opacity over the
/// Pulse token while it is on screen; with Reduce Motion (or Windows animations off) it stays still, so it never moves for someone who asked it not to.</summary>
internal sealed class Skeleton : Border, IDisposable
{
    private CancellationTokenSource? _run;

    internal Skeleton(double width = double.NaN, double height = 16)
    {
        Width = width;
        Height = height;
        Classes.Add("skeleton");
        Opacity = 0.6;
    }

    /// <summary>A stack of skeleton lines of different widths, like a list that has not arrived yet.</summary>
    internal static StackPanel Lines(int count = 4)
    {
        var stack = new StackPanel { Spacing = 10, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        double[] widths = [320, 240, 280, 200, 260];
        for (var i = 0; i < count; i++)
        {
            stack.Children.Add(new Skeleton(widths[i % widths.Length]) { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left });
        }

        return stack;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        var pulse = this.TryFindResource("TgMotionPulse", ActualThemeVariant, out var token) && token is TimeSpan span ? span : TimeSpan.Zero;
        if (pulse == TimeSpan.Zero || !PageFade.IsOn)
        {
            return;
        }

        _run = new CancellationTokenSource();
        // One breath (down, up) is a finite animation; RunAsync refuses looping ones ("Looping animations must not use the Run
        // method", seen in the V115-8 real-window run), so the loop is ours and ends when the token is cancelled.
        var animation = new Animation
        {
            Duration = pulse * 2,
            Easing = new Avalonia.Animation.Easings.CubicEaseInOut(),
            Children =
            {
                new KeyFrame { Cue = new Cue(0d), Setters = { new Avalonia.Styling.Setter(OpacityProperty, 0.45) } },
                new KeyFrame { Cue = new Cue(0.5d), Setters = { new Avalonia.Styling.Setter(OpacityProperty, 0.9) } },
                new KeyFrame { Cue = new Cue(1d), Setters = { new Avalonia.Styling.Setter(OpacityProperty, 0.45) } },
            },
        };
        _ = BreatheAsync(animation, _run.Token);
    }

    private async Task BreatheAsync(Animation animation, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                await animation.RunAsync(this, token);
            }
        }
        catch (OperationCanceledException)
        {
            // Detached from the tree: the breathing just stops.
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Dispose();
        base.OnDetachedFromVisualTree(e);
    }

    public void Dispose()
    {
        _run?.Cancel();
        _run?.Dispose();
        _run = null;
    }
}
