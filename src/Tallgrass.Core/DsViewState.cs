namespace Tallgrass.Core;

/// <summary>The DS / 3DS screen arrangements the player offers (task D1-3; 3DS since V13-3).</summary>
public enum DsLayoutChoice
{
    /// <summary>Top screen above the touch screen, like the console (the default).</summary>
    Stacked,

    /// <summary>The two screens next to each other; suits a wide monitor.</summary>
    SideBySide,

    /// <summary>One screen fills the window; swapping switches which one.</summary>
    SingleScreen,
}

/// <summary>
/// Which layout is showing and whether the screens are swapped (task D1-3), and where each screen lands in
/// the window. Pure model over DualScreenLayoutEngine so it is testable without SDL. Screen 1 is the top
/// screen, screen 2 the bottom (touch) screen; their sizes come from the <see cref="DualScreenGeometry"/> (DS: both
/// 256x192; 3DS: 400x240 over 320x240, task V13-3). Swapped means: Stacked and Side by side put the touch screen
/// first (top or left); Single screen shows the touch screen instead of the top one.
/// </summary>
public sealed class DsViewState
{
    private static readonly DsLayoutChoice[] Order = Enum.GetValues<DsLayoutChoice>();

    public DsViewState(DualScreenGeometry? geometry = null)
    {
        Geometry = geometry ?? DualScreenGeometry.Ds;
    }

    /// <summary>Where the screens sit in the core's frame. Changes with the 3DS 3D mode (task V13-6); the shown screen
    /// sizes stay the same, so the layout and window don't move.</summary>
    public DualScreenGeometry Geometry { get; set; }

    public DsLayoutChoice Layout { get; private set; } = DsLayoutChoice.Stacked;

    public bool Swapped { get; private set; }

    /// <summary>Steps to the next (1) or previous (-1) layout, wrapping.</summary>
    public void Cycle(int direction = 1)
    {
        var i = Array.IndexOf(Order, Layout);
        Layout = Order[(i + direction + Order.Length) % Order.Length];
    }

    public void Swap() => Swapped = !Swapped;

    /// <summary>Task V120-4: starts on this game's own layout (the pause menu still cycles from there).</summary>
    public void StartOn(DsLayoutChoice layout) => Layout = layout;

    /// <summary>Short text for the pause menu and the on-screen message.</summary>
    public string Label => Layout switch
    {
        DsLayoutChoice.Stacked => "Stacked",
        DsLayoutChoice.SideBySide => "Side by side",
        _ => Swapped ? "Single (touch screen)" : "Single (top screen)",
    };

    public string SwapLabel => Swapped ? "Swapped" : "Normal";

    /// <summary>The window size (in pixels) that shows this layout at exactly <paramref name="scale"/>x.</summary>
    public (int Width, int Height) WindowSize(int scale)
    {
        var (w1, h1) = Geometry.Size(1);
        var (w2, h2) = Geometry.Size(2);
        return Layout switch
        {
            DsLayoutChoice.Stacked => (Math.Max(w1, w2) * scale, (h1 + h2) * scale),
            DsLayoutChoice.SideBySide => ((w1 + w2) * scale, Math.Max(h1, h2) * scale),
            _ => Swapped ? (w2 * scale, h2 * scale) : (w1 * scale, h1 * scale),
        };
    }

    /// <summary>Where the top screen (Screen1) and touch screen (Screen2) land in a window of this size; a
    /// screen that isn't shown (Single screen) is null. No gap between the screens, so the default window
    /// (WindowSize at the start scale) fits them at a whole-number scale.</summary>
    public DualScreenPlacement Place(int windowWidth, int windowHeight)
    {
        var (w1, h1) = Geometry.Size(1);
        var (w2, h2) = Geometry.Size(2);
        if (Layout == DsLayoutChoice.SingleScreen)
        {
            return DualScreenLayoutEngine.Compute(w1, h1, w2, h2, windowWidth, windowHeight, DualScreenLayout.Swap, gap: 0, activeScreen: Swapped ? 2 : 1);
        }

        var engineLayout = Layout == DsLayoutChoice.Stacked ? DualScreenLayout.Vertical : DualScreenLayout.SideBySide;
        if (!Swapped)
        {
            return DualScreenLayoutEngine.Compute(w1, h1, w2, h2, windowWidth, windowHeight, engineLayout, gap: 0);
        }

        // Swapped: lay the touch screen out first, then hand each placement back to its own screen (the 3DS's
        // screens differ in width, so the slots can't simply be traded).
        var placed = DualScreenLayoutEngine.Compute(w2, h2, w1, h1, windowWidth, windowHeight, engineLayout, gap: 0);
        return new DualScreenPlacement(placed.Screen2, placed.Screen1);
    }
}
