namespace Tallgrass.Core;

/// <summary>The tabs of the Player's HUD rail (task LF3-6): the party, the run helpers (Nuzlocke, battle, route, training) and the Soul Link partner.</summary>
public enum HudTab { Party, Run, SoulLink, Watch }

/// <summary>
/// Task LF3-6: the one collapsible rail on the right of the Player window that replaces the two side columns. Pure
/// maths, so the "game keeps at least 70% of the window width" rule is a Core test. The rail is one column of
/// <see cref="BaseWidth"/> logical pixels (29 characters of the 8x8 font) times a text scale that shrinks until the
/// rail is no wider than <see cref="MaxShare"/> of the window; when even scale 1 does not fit, the rail hides itself.
/// </summary>
public static class HudRail
{
    public const int BaseWidth = 232;

    /// <summary>The most of the window width the rail may take.</summary>
    public const double MaxShare = 0.30;

    /// <summary>Text scale the window height alone would give (the 8x8 font doubled as the window grows).</summary>
    public static int HeightScale(int windowHeight) => Math.Clamp(windowHeight / 360, 1, 4);

    /// <summary>The scale to draw the rail at in a window this size, or 0 when the window is too narrow to give the rail 30% at scale 1.</summary>
    public static int Scale(int windowWidth, int windowHeight)
    {
        for (var s = HeightScale(windowHeight); s >= 1; s--)
        {
            if (BaseWidth * s <= MaxShare * windowWidth)
            {
                return s;
            }
        }

        return 0;
    }

    /// <summary>The rail's width in window pixels: 0 while collapsed or when there is no room.</summary>
    public static int Width(int windowWidth, int windowHeight, bool expanded) => expanded ? BaseWidth * Scale(windowWidth, windowHeight) : 0;

    /// <summary>The share of the window width left for the game, 0 to 1.</summary>
    public static double GameShare(int windowWidth, int windowHeight, bool expanded) =>
        windowWidth <= 0 ? 0 : (windowWidth - Width(windowWidth, windowHeight, expanded)) / (double)windowWidth;

    /// <summary>The window width that holds a game area this wide plus the rail, with the game area at least 70% of it
    /// (a game that is narrow at its first scale gets a window a little wider than game + rail).</summary>
    public static int WindowWidthFor(int gameWidth, int windowHeight, bool expanded)
    {
        if (!expanded)
        {
            return gameWidth;
        }

        for (var s = HeightScale(windowHeight); s >= 1; s--)
        {
            if (BaseWidth * s * 7 <= 3 * gameWidth)
            {
                return gameWidth + (BaseWidth * s);
            }
        }

        return Math.Max(gameWidth + BaseWidth, (int)Math.Ceiling(BaseWidth / MaxShare));
    }

    /// <summary>The tabs on offer, in order. Party is always there; Run needs a helper or the run clock, Soul Link needs the Soul Link panel.</summary>
    public static IReadOnlyList<HudTab> Tabs(bool run, bool soulLink, bool watch = false)
    {
        var tabs = new List<HudTab> { HudTab.Party };
        if (run)
        {
            tabs.Add(HudTab.Run);
        }

        if (soulLink)
        {
            tabs.Add(HudTab.SoulLink);
        }

        if (watch)
        {
            tabs.Add(HudTab.Watch);
        }

        return tabs;
    }

    /// <summary>The tab to show: the wanted one when it is on offer, otherwise Party.</summary>
    public static HudTab Resolve(HudTab wanted, IReadOnlyList<HudTab> tabs) => tabs.Contains(wanted) ? wanted : HudTab.Party;

    /// <summary>The next (step 1) or previous (step -1) tab, wrapping round.</summary>
    public static HudTab Step(HudTab current, IReadOnlyList<HudTab> tabs, int step)
    {
        var at = Math.Max(0, tabs.ToList().IndexOf(current));
        return tabs[(((at + step) % tabs.Count) + tabs.Count) % tabs.Count];
    }

    /// <summary>Task V200-23b: the toast when the rail is shown or hidden; hidden names the player's key to bring it back.</summary>
    public static string Toast(bool expanded, string keyName) => expanded ? "HUD rail: shown" : $"HUD rail: hidden ({keyName})";

    /// <summary>V200-34 review: the left edge (in overlay units, 8 per character at <paramref name="scale"/>) of a toast centred on the
    /// game picture, which is the window less the side column on its right; with no column it is the window's centre.</summary>
    public static float ToastLeft(int windowWidth, int panelPixels, int scale, int chars) =>
        (((windowWidth - panelPixels) / (float)scale) - (chars * 8)) / 2;

    /// <summary>The tab's label on the rail's tab strip.</summary>
    public static string Label(HudTab tab) => tab switch
    {
        HudTab.Run => "RUN",
        HudTab.SoulLink => "LINK",
        HudTab.Watch => "WATCH",
        _ => "PARTY",
    };
}
