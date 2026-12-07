using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Tallgrass.App.Theme;

/// <summary>Task V115-10b: the one keyboard focus ring, drawn inside a FocusAdornerTemplate. Avalonia does not clamp a huge corner radius (a
/// Border or Rectangle with radius 999 draws crossing arcs), so a pill ring takes half of its shorter side as the radius here.</summary>
public sealed class FocusRing : Control
{
    public static readonly StyledProperty<IBrush?> StrokeProperty = AvaloniaProperty.Register<FocusRing, IBrush?>(nameof(Stroke));
    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<FocusRing, double>(nameof(Thickness), 2);
    /// <summary>Corner radius in px; a negative value (default) draws a pill.</summary>
    public static readonly StyledProperty<double> RadiusProperty = AvaloniaProperty.Register<FocusRing, double>(nameof(Radius), -1);
    /// <summary>LF2-1: take the radius from the adorned control's own top-left corner plus the ring's offset (its negative margin), so a 10 px
    /// button gets a 14 px ring 4 px out and a pill stays a pill. Overrides Radius; falls back to it when the control has no corner radius.</summary>
    public static readonly StyledProperty<bool> FollowControlProperty = AvaloniaProperty.Register<FocusRing, bool>(nameof(FollowControl));

    static FocusRing()
    {
        AffectsRender<FocusRing>(StrokeProperty, ThicknessProperty, RadiusProperty, FollowControlProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<FocusRing>(false);
        // Adorners are clipped to the adorned control by default; the ring sits outside it.
        AdornerLayer.IsClipEnabledProperty.OverrideDefaultValue<FocusRing>(false);
    }

    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public double Thickness { get => GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
    public double Radius { get => GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }
    public bool FollowControl { get => GetValue(FollowControlProperty); set => SetValue(FollowControlProperty, value); }

    /// <summary>The radius actually drawn: Radius, or with FollowControl the adorned control's corner plus the ring offset.</summary>
    public double EffectiveRadius
    {
        get
        {
            if (FollowControl && AdornerLayer.GetAdornedElement(this) is TemplatedControl adorned && adorned.CornerRadius.TopLeft > 0)
                return adorned.CornerRadius.TopLeft + Math.Max(0, -Margin.Left);
            return Radius;
        }
    }

    public override void Render(DrawingContext context)
    {
        if (Stroke is null || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var half = Thickness / 2;
        var rect = new Rect(half, half, Bounds.Width - Thickness, Bounds.Height - Thickness);
        var limit = Math.Min(rect.Width, rect.Height) / 2;
        var radius = EffectiveRadius;
        var r = radius < 0 ? limit : Math.Min(radius, limit);
        context.DrawRectangle(null, new Pen(Stroke, Thickness), rect, r, r);
    }
}
