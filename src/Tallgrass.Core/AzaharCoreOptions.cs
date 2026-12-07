namespace Tallgrass.Core;

/// <summary>The libretro core options Tallgrass sets before loading the Azahar 3DS core (task V13-3), read from the
/// pinned source (azahar-emu/azahar 2126.1.2, src/citra_libretro/core_settings.cpp). The player arranges the two
/// screens itself (DsViewState over <see cref="DualScreenGeometry.ThreeDs"/>), so the core's own frame must stay the
/// fixed default shape; the rest keeps touch absolute and the right stick a plain C-stick.</summary>
public static class AzaharCoreOptions
{
    public const string Render3dKey = "citra_render_3d";
    public const string Factor3dKey = "citra_factor_3d";

    /// <summary>The emulated 3D slider while a 3D mode is on (percent). At 0 a game draws the same picture for both
    /// eyes, so a 3D mode would show no depth.</summary>
    public const string OnDepth = "100";

    public const string ResolutionKey = "citra_resolution_factor";

    /// <summary>The biggest 3D resolution a game can be set to (task V125-7); 1 is the usual.</summary>
    public const int MaxResolutionFactor = 3;

    public static int ClampFactor(int factor) => Math.Clamp(factor, 1, MaxResolutionFactor);

    /// <summary>Task V183-5: accurate shader multiplication (core default enabled; off is faster, with small drawing errors in some games).</summary>
    public const string AccurateMulKey = "citra_shaders_accurate_mul";

    /// <summary>Task V183-5: the 3D resolution and frame skip a 3DS quality preset starts every game on.</summary>
    public static PerformanceSettings PresetPerformance(ThreeDsQuality quality) => quality switch
    {
        ThreeDsQuality.Performance => new PerformanceSettings(1, FrameSkip: true),
        ThreeDsQuality.Quality => new PerformanceSettings(2, FrameSkip: false),
        _ => new PerformanceSettings(),
    };

    /// <summary>Task V183-5: the core options a preset sets on top of <see cref="Variables"/>. Balanced sets none, so it runs exactly
    /// as every 3DS game did before the preset existed.</summary>
    public static IReadOnlyDictionary<string, string> Preset(ThreeDsQuality quality) => quality switch
    {
        ThreeDsQuality.Performance => new Dictionary<string, string> { [AccurateMulKey] = "disabled" },
        ThreeDsQuality.Quality => new Dictionary<string, string> { [AccurateMulKey] = "enabled" },
        _ => new Dictionary<string, string>(),
    };

    public static readonly IReadOnlyDictionary<string, string> Variables = new Dictionary<string, string>
    {
        // One 400x480 frame, top over bottom, 1x: ThreeDsScreens cuts the screens out of exactly this shape.
        ["citra_layout_option"] = "default",
        ["citra_swap_screen"] = "Top",
        [ResolutionKey] = "1",
        [Render3dKey] = "off",
        [Factor3dKey] = "0",

        // Default "c_stick_and_touchscreen" makes the right stick also steer a cursor that the core draws INTO the
        // frame; our touch is the mouse on the bottom screen, so the right stick is only the C-stick.
        ["citra_analog_function"] = "c_stick",

        // Touch = RETRO_DEVICE_POINTER (absolute, what LibretroCore answers); the mouse device is never answered.
        ["citra_enable_mouse_touchscreen"] = "disabled",
        ["citra_enable_touch_touchscreen"] = "enabled",
        ["citra_enable_touch_pointer_timeout"] = "enabled",

        // Compiled shaders are kept under the system dir's Azahar/shaders and loaded at the next boot, so a scene
        // only stutters the first time it is ever drawn (the core's default; set so a new default can't turn it off).
        ["citra_use_disk_shader_cache"] = "enabled",
        ["citra_use_hw_shader"] = "enabled",
    };

    /// <summary>Task V13-6: the two option values for a 3D mode. Side by side is Azahar's half-width mode, which keeps the
    /// 400x480 frame (libretro_window.cpp sizes the frame from the layout alone); "side-by-side-full" would halve the
    /// layout and is not used.</summary>
    public static IReadOnlyDictionary<string, string> Stereo(StereoMode mode) => new Dictionary<string, string>
    {
        [Render3dKey] = mode switch
        {
            StereoMode.Anaglyph => "anaglyph",
            StereoMode.SideBySide => "side-by-side",
            _ => "off",
        },
        [Factor3dKey] = mode == StereoMode.Off ? "0" : OnDepth,
    };
}
