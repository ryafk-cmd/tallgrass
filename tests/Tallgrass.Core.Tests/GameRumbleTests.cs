using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-23a: the rumble model 23b connects to the libretro callback and SDL.</summary>
public sealed class GameRumbleTests
{
    private TimeSpan now = TimeSpan.Zero;

    private GameRumble NewRumble() => new(() => now);

    [Fact]
    public void StrongLowWeakHigh()
    {
        var rumble = NewRumble();
        Assert.True(rumble.Set(0, GameRumble.EffectStrong, 40000));
        Assert.True(rumble.Set(0, GameRumble.EffectWeak, 1000));
        Assert.Equal(new RumbleOutput(40000, 1000, GameRumble.DurationMs), rumble.Take(0));

        // Held: re-sent once the refresh is due, not before.
        now += TimeSpan.FromMilliseconds(99);
        Assert.Null(rumble.Take(0));
        now += TimeSpan.FromMilliseconds(1);
        Assert.Equal(new RumbleOutput(40000, 1000, GameRumble.DurationMs), rumble.Take(0));
    }

    [Fact]
    public void OffZero()
    {
        var rumble = NewRumble();
        rumble.Set(1, GameRumble.EffectStrong, 65535);
        Assert.NotNull(rumble.Take(1));
        rumble.Enabled = false;
        Assert.Equal(new RumbleOutput(0, 0, 0), rumble.Take(1));
        now += TimeSpan.FromSeconds(1);
        Assert.Null(rumble.Take(1));

        // Off from the start: a game asking for rumble sends nothing at all.
        var quiet = NewRumble();
        quiet.Enabled = false;
        quiet.Set(0, GameRumble.EffectStrong, 65535);
        Assert.Null(quiet.Take(0));
    }

    [Fact]
    public void StopAllZeroes()
    {
        var rumble = NewRumble();
        rumble.Set(0, GameRumble.EffectStrong, 30000);
        rumble.Set(1, GameRumble.EffectWeak, 30000);
        Assert.NotNull(rumble.Take(0));
        Assert.NotNull(rumble.Take(1));
        rumble.StopAll();
        Assert.Equal(new RumbleOutput(0, 0, 0), rumble.Take(0));
        Assert.Equal(new RumbleOutput(0, 0, 0), rumble.Take(1));
        Assert.Null(rumble.Take(2)); // never rumbled
    }

    [Fact]
    public void UnchangedNull()
    {
        var rumble = NewRumble();
        Assert.Null(rumble.Take(0));
        rumble.Set(0, GameRumble.EffectWeak, 500);
        Assert.NotNull(rumble.Take(0));
        Assert.Null(rumble.Take(0));
        rumble.Set(0, GameRumble.EffectWeak, 500);
        Assert.Null(rumble.Take(0));
        rumble.Set(0, GameRumble.EffectWeak, 600);
        Assert.Equal(new RumbleOutput(0, 600, GameRumble.DurationMs), rumble.Take(0));
    }

    [Fact]
    public void BadPortRefused()
    {
        var rumble = NewRumble();
        Assert.False(rumble.Set(GameRumble.Ports, GameRumble.EffectStrong, 1));
        Assert.False(rumble.Set(0, 2, 1));
        Assert.Null(rumble.Take(GameRumble.Ports));
    }
}
