using System.Runtime.InteropServices;
using Tallgrass.Core;
using Tallgrass.Player.Libretro;
using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>
/// Task V200-23b S4: libretro env 23 (GET_RUMBLE_INTERFACE). No core is loaded: the LibretroCore constructor only makes its
/// callback delegates, and OnEnvironment is what a core calls. The written pointer is called back the way a core would.
/// </summary>
public sealed unsafe class LibretroRumbleTests
{
    private static TimeSpan now = TimeSpan.Zero;

    /// <summary>Calls the pointer as a C core does (cdecl, bool as one byte), not through the managed delegate.</summary>
    private static bool CallNative(IntPtr fn, uint port, int effect, ushort strength) =>
        ((delegate* unmanaged[Cdecl]<uint, int, ushort, byte>)fn)(port, effect, strength) != 0;

    private static (bool Answered, IntPtr Fn) AskForRumble(LibretroCore core)
    {
        var slot = Marshal.AllocHGlobal(IntPtr.Size);
        try
        {
            Marshal.WriteIntPtr(slot, IntPtr.Zero);
            var answered = core.OnEnvironment(LibretroCore.EnvGetRumbleInterface, slot);
            return (answered, Marshal.ReadIntPtr(slot));
        }
        finally
        {
            Marshal.FreeHGlobal(slot);
        }
    }

    [Fact]
    public void RumbleDeclinedWithoutSink()
    {
        using var core = new LibretroCore();
        var (answered, fn) = AskForRumble(core);
        Assert.False(answered);
        Assert.Equal(IntPtr.Zero, fn);
        Assert.Contains("env 23: declined", core.Diagnostics);
    }

    [Fact]
    public void RumbleCallbackSurvivesGc()
    {
        var rumble = new GameRumble(() => now);
        using var core = new LibretroCore { Rumble = rumble };
        var (answered, fn) = AskForRumble(core);
        Assert.True(answered);
        Assert.NotEqual(IntPtr.Zero, fn);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.True(CallNative(fn, 0, GameRumble.EffectStrong, 40000));
        Assert.True(CallNative(fn, 0, GameRumble.EffectWeak, 1000));
        Assert.Equal(new RumbleOutput(40000, 1000, GameRumble.DurationMs), rumble.Take(0));
        GC.KeepAlive(core);
    }

    [Fact]
    public void RumbleBadPortRefused()
    {
        var rumble = new GameRumble(() => now);
        using var core = new LibretroCore { Rumble = rumble };
        var fn = AskForRumble(core).Fn;
        Assert.False(CallNative(fn, GameRumble.Ports, GameRumble.EffectStrong, 40000));
        Assert.False(CallNative(fn, 0, 2, 40000));
        Assert.Null(rumble.Take(0)); // nothing was set, so nothing to send
    }

    [Fact]
    public void DisposeSendsZero()
    {
        // No pad open: nothing is sent and nothing reaches SDL (SDL3.dll is not loaded in the test run, so a call would throw).
        var input = new PlayerInput();
        Assert.Equal(0, input.Rumble(new RumbleOutput(40000, 0, GameRumble.DurationMs)));
        Assert.Empty(input.RumbleRefused);
        input.Dispose();
    }
}
