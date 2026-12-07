using System.Runtime.InteropServices;
using Tallgrass.Core;
using Tallgrass.Player.Libretro;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>
/// Task V200-27 B3: the environment melonDS DS gets. No core is loaded: OnEnvironment is called the way a core calls it, with
/// native structs laid out as libretro.h (x64) defines them.
/// </summary>
public sealed class LibretroEnvTests
{
    private const int DefinitionSize = 2104; // 6 pointers, values[128] of 2 pointers, default_value
    private const int DefaultOffset = 2096;

    private static LibretroCore NewDsCore(bool melonDsDs)
    {
        var core = new LibretroCore();
        RomFile.ApplyCoreOptions(core, GameSystem.NintendoDS, melonDsDs ? @"C:\x\cores\melondsds_libretro.dll" : @"C:\x\cores\melonds_libretro.dll");
        return core;
    }

    private static (bool Answered, IntPtr Value) AskPointer(LibretroCore core, uint cmd)
    {
        var slot = Marshal.AllocHGlobal(IntPtr.Size);
        try
        {
            Marshal.WriteIntPtr(slot, IntPtr.Zero);
            return (core.OnEnvironment(cmd, slot), Marshal.ReadIntPtr(slot));
        }
        finally
        {
            Marshal.FreeHGlobal(slot);
        }
    }

    /// <summary>GET_VARIABLE for one key: the answered value, or null when declined.</summary>
    private static string? GetVariable(LibretroCore core, string key)
    {
        var variable = Marshal.AllocHGlobal(2 * IntPtr.Size);
        var keyPtr = Marshal.StringToCoTaskMemUTF8(key);
        try
        {
            Marshal.WriteIntPtr(variable, 0, keyPtr);
            Marshal.WriteIntPtr(variable, IntPtr.Size, IntPtr.Zero);
            return core.OnEnvironment(15, variable) ? Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(variable, IntPtr.Size)) : null;
        }
        finally
        {
            Marshal.FreeCoTaskMem(keyPtr);
            Marshal.FreeHGlobal(variable);
        }
    }

    /// <summary>Registers (key, default) pairs through SET_CORE_OPTIONS_V2 (or _V2_INTL), as melonDS DS does at load.</summary>
    private static bool RegisterDefaults(LibretroCore core, bool intl, params (string Key, string Default)[] options)
    {
        var strings = new List<IntPtr>();
        var definitions = Marshal.AllocHGlobal(DefinitionSize * (options.Length + 1));
        var v2 = Marshal.AllocHGlobal(2 * IntPtr.Size);
        var wrapper = Marshal.AllocHGlobal(2 * IntPtr.Size);
        try
        {
            for (var i = 0; i < DefinitionSize * (options.Length + 1); i++)
            {
                Marshal.WriteByte(definitions, i, 0);
            }

            for (var i = 0; i < options.Length; i++)
            {
                var key = Marshal.StringToCoTaskMemUTF8(options[i].Key);
                var value = Marshal.StringToCoTaskMemUTF8(options[i].Default);
                var desc = Marshal.StringToCoTaskMemUTF8("a description");
                strings.AddRange([key, value, desc]);
                Marshal.WriteIntPtr(definitions, (i * DefinitionSize) + 0, key);
                Marshal.WriteIntPtr(definitions, (i * DefinitionSize) + 8, desc);
                Marshal.WriteIntPtr(definitions, (i * DefinitionSize) + 48, value); // values[0].value
                Marshal.WriteIntPtr(definitions, (i * DefinitionSize) + DefaultOffset, value);
            }

            Marshal.WriteIntPtr(v2, 0, IntPtr.Zero);
            Marshal.WriteIntPtr(v2, IntPtr.Size, definitions);
            Marshal.WriteIntPtr(wrapper, 0, v2);
            Marshal.WriteIntPtr(wrapper, IntPtr.Size, IntPtr.Zero);
            return intl ? core.OnEnvironment(LibretroCore.EnvSetCoreOptionsV2Intl, wrapper) : core.OnEnvironment(LibretroCore.EnvSetCoreOptionsV2, v2);
        }
        finally
        {
            strings.ForEach(Marshal.FreeCoTaskMem);
            Marshal.FreeHGlobal(wrapper);
            Marshal.FreeHGlobal(v2);
            Marshal.FreeHGlobal(definitions);
        }
    }

    [Fact]
    public void FirmwareUsernameIsTallgrass()
    {
        using var core = NewDsCore(melonDsDs: true);
        var (answered, value) = AskPointer(core, LibretroCore.EnvGetUsername);
        Assert.True(answered);
        var name = Marshal.PtrToStringUTF8(value);
        Assert.Equal("Tallgrass", name);
        if (Environment.UserName != "Tallgrass")
        {
            Assert.NotEqual(Environment.UserName, name);
        }

        // Asked again: the same answer (the core may ask each load).
        Assert.Equal("Tallgrass", Marshal.PtrToStringUTF8(AskPointer(core, LibretroCore.EnvGetUsername).Value));
    }

    [Fact]
    public void OptionsVersionIsTwo()
    {
        using var core = NewDsCore(melonDsDs: true);
        var slot = Marshal.AllocHGlobal(4);
        try
        {
            Marshal.WriteInt32(slot, 0);
            Assert.True(core.OnEnvironment(LibretroCore.EnvGetCoreOptionsVersion, slot));
            Assert.Equal(2, Marshal.ReadInt32(slot));
        }
        finally
        {
            Marshal.FreeHGlobal(slot);
        }
    }

    [Fact]
    public void LegacyAndOtherCoresSeeTodaysEnvironment()
    {
        using var legacy = NewDsCore(melonDsDs: false);
        using var mgba = new LibretroCore();
        RomFile.ApplyCoreOptions(mgba, GameSystem.GameBoyAdvance, @"C:\x\cores\melondsds_libretro.dll");
        foreach (var core in new[] { legacy, mgba })
        {
            Assert.False(core.MelonDsDs);
            Assert.False(AskPointer(core, LibretroCore.EnvGetUsername).Answered);
            Assert.False(AskPointer(core, LibretroCore.EnvGetCoreOptionsVersion).Answered);
            Assert.False(RegisterDefaults(core, intl: false, ("melonds_x", "a")));
            Assert.Null(GetVariable(core, "melonds_x"));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void V2DefaultsAnswerUnsetKeys(bool intl)
    {
        using var core = NewDsCore(melonDsDs: true);
        Assert.True(RegisterDefaults(core, intl, ("melonds_jit_enable", "enabled"), ("melonds_dsi_sdcard", "disabled")));
        Assert.Equal("enabled", core.OptionDefaults["melonds_jit_enable"]);
        Assert.Equal("enabled", GetVariable(core, "melonds_jit_enable"));
        Assert.Equal("disabled", GetVariable(core, "melonds_dsi_sdcard"));
        Assert.Null(GetVariable(core, "melonds_never_registered"));
    }

    [Fact]
    public void SetVariablesStillWins()
    {
        using var core = NewDsCore(melonDsDs: true);
        Assert.True(RegisterDefaults(core, intl: false, ("melonds_touch_mode", "auto"), ("melonds_network_mode", "indirect"), ("melonds_render_mode", "opengl")));
        Assert.Equal("touch", GetVariable(core, "melonds_touch_mode"));
        Assert.Equal("disabled", GetVariable(core, "melonds_network_mode"));
        Assert.Equal("software", GetVariable(core, "melonds_render_mode"));

        core.SetVariable("melonds_touch_mode", "pointer");
        Assert.Equal("pointer", GetVariable(core, "melonds_touch_mode"));
    }

    [Fact]
    public void PlainDsRunHasNetworkDisabled()
    {
        using var core = NewDsCore(melonDsDs: true);
        Assert.True(core.MelonDsDs);
        Assert.Equal("disabled", core.Variables["melonds_network_mode"]);
        Assert.Equal("guess_username", core.Variables["melonds_firmware_username"]);
        Assert.DoesNotContain("melonds_use_fw_settings", core.Variables.Keys); // no legacy key on the new core

        using var legacy = NewDsCore(melonDsDs: false);
        Assert.DoesNotContain("melonds_network_mode", legacy.Variables.Keys);
        Assert.Equal("Touch", legacy.Variables["melonds_touch_mode"]);
    }
}
