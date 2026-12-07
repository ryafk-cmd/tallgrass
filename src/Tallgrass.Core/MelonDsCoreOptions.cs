namespace Tallgrass.Core;

/// <summary>The libretro core options (RETRO_ENVIRONMENT_GET_VARIABLE) Tallgrass sets before loading the
/// melonDS core (task 2.5), and why. Read live from the real libretro/melonDS source
/// (github.com/libretro/melonDS, src/libretro/libretro.cpp and libretro_core_options.h — GBATEK-style
/// primary sources like a melonDS wiki were not consulted; this is the core's own code) rather than a
/// wiki or forum post, since a wrong value here would silently break DS boot or touch input on a real
/// Windows run (since D1-2 the real Platinum dump and this machine verify them: test-results/d1-2).
/// <para>Every value below except melonds_touch_mode already matches the core's own registered default
/// (libretro_core_options.h): they're set explicitly anyway as a deliberate, documented policy — insurance
/// against melonDS changing a default in a future version, not a workaround for a wrong one today.</para>
/// </summary>
public static class MelonDsCoreOptions
{
    /// <summary>Applied via LibretroCore.Variables before Load()/LoadGame(). Keys/values are case-sensitive
    /// C string comparisons inside the core (strcmp) — exact casing matters.</summary>
    public static readonly IReadOnlyDictionary<string, string> Variables = new Dictionary<string, string>
    {
        // The one override this task is really about: default is "Mouse" (RETRO_DEVICE_MOUSE relative
        // deltas, a mouse-look style the core accumulates into a touch position over time), not "Touch"
        // (RETRO_DEVICE_POINTER absolute coordinates — libretro.h: "[-0x7fff, 0x7fff] ... top-left pixel of
        // the game image"). Tallgrass's stylus model (StylusMapping, task 2.4) is absolute-position, so this
        // must be "Touch" or every click would be silently misinterpreted as a relative mouse-look motion.
        ["melonds_touch_mode"] = "Touch",

        // Never DSi mode: every Gen 4-5 test target (Diamond-White 2) is a plain NDS cartridge, and DSi
        // mode brings its own separate BIOS/NAND requirements Tallgrass never wants to touch.
        ["melonds_console_mode"] = "DS",

        // The core's own option description says it plainly: "if it should boot to the DS menu instead
        // (BIOS and firmware files required)". Tallgrass never ships or downloads real BIOS/firmware
        // (CLAUDE.md hard limit) — direct boot is the only path that works with melonDS's built-in FreeBIOS
        // replacement, which is what the brief's "FreeBIOS default" means.
        ["melonds_boot_directly"] = "enabled",

        // "disabled" (the default) already means "don't read language/username from a real firmware.bin" —
        // set explicitly since a real firmware file will never exist for Tallgrass to read from anyway.
        ["melonds_use_fw_settings"] = "disabled",

        // Matches the brief's English-only target market (same boundary Catalogue.cs draws for the Gen 5
        // per-language carts, task 2.2) — used only because use_fw_settings is disabled above.
        ["melonds_language"] = "English",

        // Task D1-3: the core always hands over both screens stacked in one 256x384 frame with no gap;
        // Tallgrass arranges them itself (DsScreens, DsViewState), so layout changes are instant and never
        // reload the core. DsScreens.FramePointer's touch math depends on exactly this shape.
        ["melonds_screen_layout"] = "Top/Bottom",
        ["melonds_screen_gap"] = "0",
    };
}
