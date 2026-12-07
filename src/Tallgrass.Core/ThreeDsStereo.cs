namespace Tallgrass.Core;

/// <summary>The 3DS stereoscopic 3D output the player offers (task V13-6). Off is the default and the plain 2D picture.</summary>
public enum StereoMode
{
    /// <summary>One 2D picture (the console with its 3D slider down).</summary>
    Off,

    /// <summary>Both eyes merged into one red/cyan picture, for red/cyan glasses. The frame keeps its shape.</summary>
    Anaglyph,

    /// <summary>Left eye in the left half of the top screen, right eye in the right half (half side-by-side, the
    /// format 3D TVs and VR viewers split). The touch screen is shown from one eye's copy.</summary>
    SideBySide,
}

/// <summary>
/// The player's 3D setting (task V13-6): which <see cref="StereoMode"/> is on, stepped from the pause menu. Azahar
/// re-reads citra_render_3d / citra_factor_3d while a game runs (retro_run: GET_VARIABLE_UPDATE -> ParseCoreOptions),
/// so a change applies without reloading the game.
/// </summary>
public sealed class StereoSetting(StereoMode mode = StereoMode.Off)
{
    private static readonly StereoMode[] Order = Enum.GetValues<StereoMode>();

    public StereoMode Mode { get; private set; } = mode;

    public void Cycle(int direction = 1)
    {
        var i = Array.IndexOf(Order, Mode);
        Mode = Order[(i + direction + Order.Length) % Order.Length];
    }

    public string Label => LabelOf(Mode);

    public static string LabelOf(StereoMode mode) => mode switch
    {
        StereoMode.Anaglyph => "Anaglyph (red/cyan)",
        StereoMode.SideBySide => "Side by side",
        _ => "Off",
    };

    /// <summary>The name stored in player-settings.json; <see cref="Parse"/> reads it back (unknown text = Off).</summary>
    public static string Name(StereoMode mode) => mode.ToString();

    public static StereoMode Parse(string? name) =>
        Enum.TryParse<StereoMode>(name, ignoreCase: true, out var mode) && Enum.IsDefined(mode) ? mode : StereoMode.Off;
}
