using Tallgrass.Core;
using Tallgrass.Player.Libretro;
using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

public sealed class PlayerInputTests
{
    private static Sdl3.Event KeyEvent(int scancode, bool down, byte repeat = 0) => new()
    {
        Type = down ? Sdl3.EventKeyDown : Sdl3.EventKeyUp,
        KeyScancode = scancode,
        KeyRepeat = repeat,
    };

    [Fact]
    public void BitmaskTracksPressesRisingEdgesAndSentFrames()
    {
        using var input = new PlayerInput(system: GameSystem.GameBoyAdvance);

        Assert.True(input.Handle(KeyEvent(Sdl3.ScancodeX, down: true)));
        var mask1 = input.StepInput();
        var mask2 = input.StepInput();

        Assert.Equal(PlayerInput.Bit(JoypadButton.A), mask1);
        Assert.Equal(PlayerInput.Bit(JoypadButton.A), mask2);
        Assert.Equal(1, input.KeyboardPresses[JoypadButton.A]); // single rising edge
        Assert.Equal(2, input.SentFrames[JoypadButton.A]);

        input.Handle(KeyEvent(Sdl3.ScancodeX, down: false));
        Assert.Equal(0u, input.StepInput());
    }

    [Fact]
    public void MaskHeldUntilReleasedBlocksHeldKeyUntilReleasedOnce()
    {
        using var input = new PlayerInput(system: GameSystem.GameBoyAdvance);

        input.Handle(KeyEvent(Sdl3.ScancodeReturn, down: true));
        input.MaskHeldUntilReleased();

        // Still held from menu -> masked out
        Assert.Equal(0u, input.StepInput());
        Assert.False(input.KeyboardPresses.ContainsKey(JoypadButton.Start));

        // Release unmasks it
        input.Handle(KeyEvent(Sdl3.ScancodeReturn, down: false));
        Assert.Equal(0u, input.StepInput());

        // Next fresh press goes through
        input.Handle(KeyEvent(Sdl3.ScancodeReturn, down: true));
        Assert.Equal(PlayerInput.Bit(JoypadButton.Start), input.StepInput());
        Assert.Equal(1, input.KeyboardPresses[JoypadButton.Start]);
    }

    [Fact]
    public void ReleaseKeyClearsDownStateImmediately()
    {
        using var input = new PlayerInput(system: GameSystem.GameBoyAdvance);
        input.Handle(KeyEvent(Sdl3.ScancodeReturn, down: true));
        input.ReleaseKey(Sdl3.ScancodeReturn);
        Assert.Equal(0u, input.StepInput());
    }

    [Fact]
    public void TurboAppliesOnlyWhenTurboAllowed()
    {
        using var input = new PlayerInput(system: GameSystem.GameBoyAdvance)
        {
            Turbo = new TurboInput(TurboChoice.A, holdToRun: false),
            TurboAllowed = true,
        };

        input.Handle(KeyEvent(Sdl3.ScancodeX, down: true));
        var seenOn = false;
        var seenOff = false;
        for (var i = 0; i < 12; i++)
        {
            var m = input.StepInput();
            if ((m & PlayerInput.Bit(JoypadButton.A)) != 0)
            {
                seenOn = true;
            }
            else
            {
                seenOff = true;
            }
        }

        Assert.True(seenOn && seenOff, "auto-fire should pulse A on and off when TurboAllowed is true");

        // When TurboAllowed is false (Nuzlocke / challenge), held A stays solidly pressed every frame.
        input.TurboAllowed = false;
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(PlayerInput.Bit(JoypadButton.A), input.StepInput());
        }
    }

    [Fact]
    public void CachingSaveRamCoreReusesSnapshotWhenUnchangedAndAllocatesOnlyWhenDirty()
    {
        byte[] backing = [1, 2, 3, 4];
        var core = new CachingSaveRamCore(
            getSize: () => backing.Length,
            tryCopy: (Span<byte> dest, out int len) =>
            {
                backing.CopyTo(dest);
                len = backing.Length;
                return true;
            },
            setSaveRam: data => backing = [.. data]);

        var first = core.GetSaveRam();
        var second = core.GetSaveRam();
        Assert.Same(first, second); // zero allocation when SRAM unchanged

        backing[2] = 99;
        var third = core.GetSaveRam();
        Assert.NotSame(first, third);
        Assert.Equal(new byte[] { 1, 2, 99, 4 }, third);

        // SetSaveRam invalidates cache
        core.SetSaveRam([5, 6, 7, 8]);
        var fourth = core.GetSaveRam();
        Assert.NotSame(third, fourth);
        Assert.Equal(new byte[] { 5, 6, 7, 8 }, fourth);
    }
}
