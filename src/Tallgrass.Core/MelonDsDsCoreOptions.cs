namespace Tallgrass.Core;

/// <summary>Task V200-27 (B2): the core options Tallgrass sets for melonDS DS (melondsds_libretro.dll, v1.4.0), the option map of
/// plans/V200-26.md section 3 from the legacy keys in <see cref="MelonDsCoreOptions"/>. Keys and values are the core's own
/// strings (melonds-ds src/libretro/config/constants.hpp at f394adba); the core compares them exactly.</summary>
public static class MelonDsDsCoreOptions
{
    /// <summary>The nine on-screen-display keys (constants.hpp:82-90): every one off, so the core never draws over the game.</summary>
    public static readonly IReadOnlyList<string> OsdKeys =
    [
        "melonds_show_pointer_coordinates",
        "melonds_show_unsupported_features",
        "melonds_show_mic_state",
        "melonds_show_camera_state",
        "melonds_show_bios_warnings",
        "melonds_show_current_layout",
        "melonds_show_lid_state",
        "melonds_show_sensor_reading",
        "melonds_show_brightness_state",
    ];

    /// <summary>Every DS run on the new core, players and tests alike.</summary>
    public static readonly IReadOnlyDictionary<string, string> Variables = Build();

    /// <summary>Golden boot only (B7): a fixed start time so a golden hash never follows the PC clock. Never in <see cref="Variables"/>.</summary>
    public static readonly IReadOnlyDictionary<string, string> GoldenClock = new Dictionary<string, string>
    {
        ["melonds_start_time_mode"] = "absolute",
        ["melonds_start_time_absolute_year"] = "2026",
        ["melonds_start_time_absolute_month"] = "1",
        ["melonds_start_time_absolute_day"] = "15",
        ["melonds_start_time_absolute_hour"] = "12",
        ["melonds_start_time_absolute_minute"] = "0",
        ["melonds_start_time_absolute_second"] = "0",
    };

    /// <summary>V200-27c: a measuring aid. "key=value;key=value" set here changes melonDS DS options for one run (the startup
    /// memory table varies one option at a time). Only melonds_* keys count; anything else is ignored. Unset = no change.</summary>
    public const string OverrideVariable = "TALLGRASS_DS_OPT";

    /// <summary>The melonds_* pairs in <paramref name="text"/> (see <see cref="OverrideVariable"/>); malformed parts are skipped.</summary>
    public static IReadOnlyDictionary<string, string> ParseOverrides(string? text)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=', StringComparison.Ordinal);
            var key = eq > 0 ? part[..eq].Trim() : "";
            var value = eq > 0 ? part[(eq + 1)..].Trim() : "";
            if (key.StartsWith("melonds_", StringComparison.Ordinal) && value.Length > 0)
            {
                map[key] = value;
            }
        }

        return map;
    }

    private static Dictionary<string, string> Build()
    {
        var options = new Dictionary<string, string>
        {
            // Legacy "Touch": absolute pointer positions (StylusMapping). The default "auto" also reads the joystick.
            ["melonds_touch_mode"] = "touch",
            ["melonds_console_mode"] = "ds", // the default is now auto; never DSi
            ["melonds_boot_mode"] = "direct", // the built-in BIOS boots direct anyway
            ["melonds_sysfile_mode"] = "builtin", // never a real BIOS or firmware file
            ["melonds_firmware_language"] = "en",

            // One 256x384 frame, top over bottom, no gap: Tallgrass arranges the screens itself (DsScreens, DsViewState), so the
            // core's layout hotkey must have nothing to cycle to.
            ["melonds_number_of_screen_layouts"] = "1",
            ["melonds_screen_layout1"] = "top-bottom",
            ["melonds_screen_gap"] = "0",
            ["melonds_secondary_screen_scale"] = "100",
            ["melonds_render_mode"] = "software",
            ["melonds_show_cursor"] = "disabled", // drawn into the frame by default

            ["melonds_mac_address_mode"] = "00:09:BF:11:22:33",
            ["melonds_firmware_birth_month"] = "1",
            ["melonds_firmware_birth_day"] = "1",

            // The core asks the frontend (GET_USERNAME), which always answers "Tallgrass" (B3): never the Windows login name.
            ["melonds_firmware_username"] = "guess_username",
            ["melonds_start_time_mode"] = "sync", // decision 2: follows the PC clock, as today

            // The dll is built with networking on (V200-27-B1); Tallgrass is offline, so no socket outside a link session.
            ["melonds_network_mode"] = "disabled",
        };

        foreach (var key in OsdKeys)
        {
            options[key] = "disabled";
        }

        return options;
    }
}
