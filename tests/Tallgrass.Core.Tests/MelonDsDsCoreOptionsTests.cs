using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>V200-27 B2: the melonDS DS option map (plans/V200-26.md section 3) plus network mode off (V200-27-b1.md).</summary>
public class MelonDsDsCoreOptionsTests
{
    private static readonly Dictionary<string, string> Expected = new()
    {
        ["melonds_touch_mode"] = "touch",
        ["melonds_console_mode"] = "ds",
        ["melonds_boot_mode"] = "direct",
        ["melonds_sysfile_mode"] = "builtin",
        ["melonds_firmware_language"] = "en",
        ["melonds_number_of_screen_layouts"] = "1",
        ["melonds_screen_layout1"] = "top-bottom",
        ["melonds_screen_gap"] = "0",
        ["melonds_render_mode"] = "software",
        ["melonds_show_cursor"] = "disabled",
        ["melonds_secondary_screen_scale"] = "100",
        ["melonds_mac_address_mode"] = "00:09:BF:11:22:33",
        ["melonds_firmware_birth_month"] = "1",
        ["melonds_firmware_birth_day"] = "1",
        ["melonds_firmware_username"] = "guess_username",
        ["melonds_start_time_mode"] = "sync",
        ["melonds_network_mode"] = "disabled",
        ["melonds_show_pointer_coordinates"] = "disabled",
        ["melonds_show_unsupported_features"] = "disabled",
        ["melonds_show_mic_state"] = "disabled",
        ["melonds_show_camera_state"] = "disabled",
        ["melonds_show_bios_warnings"] = "disabled",
        ["melonds_show_current_layout"] = "disabled",
        ["melonds_show_lid_state"] = "disabled",
        ["melonds_show_sensor_reading"] = "disabled",
        ["melonds_show_brightness_state"] = "disabled",
    };

    private static readonly string[] ClockParts = ["year", "month", "day", "hour", "minute", "second"];
    private static readonly string[] GoldenValues = ["2026", "1", "15", "12", "0", "0"];

    [Fact]
    public void SetsExactlyTheMappedKeys()
    {
        Assert.Equal(Expected.OrderBy(kv => kv.Key, StringComparer.Ordinal), MelonDsDsCoreOptions.Variables.OrderBy(kv => kv.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void NoOsdKeyLeftOn()
    {
        Assert.Equal(9, MelonDsDsCoreOptions.OsdKeys.Count);
        Assert.All(MelonDsDsCoreOptions.OsdKeys, key => Assert.Equal("disabled", MelonDsDsCoreOptions.Variables[key]));
        Assert.Equal(9, MelonDsDsCoreOptions.Variables.Keys.Count(k => k.StartsWith("melonds_show_", StringComparison.Ordinal) && k != "melonds_show_cursor"));
    }

    [Fact]
    public void NoGoldenClockKeysForPlayers()
    {
        Assert.Equal("sync", MelonDsDsCoreOptions.Variables["melonds_start_time_mode"]);
        Assert.DoesNotContain(MelonDsDsCoreOptions.Variables.Keys, k => k.StartsWith("melonds_start_time_absolute_", StringComparison.Ordinal));
        Assert.Equal("absolute", MelonDsDsCoreOptions.GoldenClock["melonds_start_time_mode"]);
        Assert.Equal(GoldenValues, ClockParts.Select(p => MelonDsDsCoreOptions.GoldenClock["melonds_start_time_absolute_" + p]).ToArray());
    }

    [Fact]
    public void OverridesTakeOnlyWellFormedMelonDsPairs()
    {
        var map = MelonDsDsCoreOptions.ParseOverrides(" melonds_jit_enable=disabled ; melonds_threaded_renderer = enabled;;bad;melonds_x=;other_key=1;=v");
        Assert.Equal(2, map.Count);
        Assert.Equal("disabled", map["melonds_jit_enable"]);
        Assert.Equal("enabled", map["melonds_threaded_renderer"]);
        Assert.Empty(MelonDsDsCoreOptions.ParseOverrides(null));
        Assert.Empty(MelonDsDsCoreOptions.ParseOverrides(""));
        Assert.Equal("TALLGRASS_DS_OPT", MelonDsDsCoreOptions.OverrideVariable);
    }

    [Fact]
    public void NoLegacyKeyLeaksIntoTheNewMap() =>
        Assert.Empty(MelonDsCoreOptions.Variables.Keys.Where(k => k != "melonds_touch_mode" && k != "melonds_console_mode" && k != "melonds_screen_gap")
            .Intersect(MelonDsDsCoreOptions.Variables.Keys));
}
