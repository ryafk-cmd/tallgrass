using Tallgrass.Core;

namespace Tallgrass.Player.Sdl;

/// <summary>Task V200-25b: the handheld look's textures (plans/V200-25.md section 7.4). Sharp fill, and Fill with the LCD or CRT
/// filter, draw the game nearest into a render target at whole scale k (the filter drawn inside it, at k), which is then smoothed
/// to the picture's rectangle. The target is remade only when k or the game size changes (during a window drag only after 200 ms
/// with no size event; the old one is drawn meanwhile) and destroyed on a change, a failure, an SDL render reset and at quit.
/// Any failure turns the look off for the rest of the run: back to the window, one "display: look off" line, Whole pixels and
/// today's filter, and that frame redrawn, so the window is never black.</summary>
internal sealed unsafe partial class PlaySession
{
    private const double LookDragSettleMs = 200;

    private nint lookTarget;
    private (int W, int H, int K) lookTargetShape;
    private nint lcdMask;                // S4: the LCD mask tiled over a whole game picture (ABGR8888, MOD blend)
    private (int W, int H, int K) lcdMaskShape;
    private string? pendingLookOff;      // a mask failure while drawing: the look goes off once the frame's draw is done
    private int lookTexturesLive;      // look textures made and not yet destroyed; logged at quit (must be 0)
    private bool lookFailed;           // the look is off for the rest of the run (Whole pixels, today's filter)
    private bool lookFailForced;       // --look-fail has failed its one texture
    private double lastSizeEventMs = double.NegativeInfinity;
    private int gameTextureMode = -1;  // the game texture's SDL scale mode, -1 = not set yet

    /// <summary>Today's scale mode for the game texture: the "screens" choice (Sharp pixels = nearest, Smooth = linear).</summary>
    private int SmoothingScaleMode => displaySmoothing == ScreenSmoothing.Smooth ? Sdl3.ScaleModeLinear : Sdl3.ScaleModeNearest;

    private void SetGameTextureMode(int mode)
    {
        if (gameTextureMode != mode)
        {
            Sdl3.SDL_SetTextureScaleMode(texture, mode);
            gameTextureMode = mode;
        }
    }

    /// <summary>The game texture nearest into the k-scaled target (the filter inside it), then the target smoothed to
    /// <paramref name="dst"/>. False = the look failed and is now off (the render target is the window again).</summary>
    private bool DrawThroughTarget(int w, int h, int k, Sdl3.FRect* dst)
    {
        if (!EnsureLookTarget(w, h, k))
        {
            return false;
        }

        if (!Sdl3.SDL_SetRenderTarget(renderer, lookTarget))
        {
            LookOff("set render target: " + Sdl3.GetError());
            return false;
        }

        var unit = lookTargetShape.K;
        var full = new Sdl3.FRect { X = 0, Y = 0, W = w * unit, H = h * unit };
        SetGameTextureMode(Sdl3.ScaleModeNearest);
        var drawn = Sdl3.SDL_RenderTexture(renderer, texture, null, &full);
        var drawError = drawn ? "" : Sdl3.GetError();
        if (drawn)
        {
            DrawDisplayFilter(w, h, unit, 0, 0);
        }

        if (!Sdl3.SDL_SetRenderTarget(renderer, 0))
        {
            LookOff("back to the window: " + Sdl3.GetError());
            return false;
        }

        if (!drawn)
        {
            LookOff("draw into the target: " + drawError);
            return false;
        }

        if (!Sdl3.SDL_RenderTexture(renderer, lookTarget, null, dst))
        {
            LookOff("draw the target: " + Sdl3.GetError());
            return false;
        }

        return true;
    }

    private bool EnsureLookTarget(int w, int h, int k)
    {
        if (lookTarget != 0 && lookTargetShape == (w, h, k))
        {
            return true;
        }

        if (lookTarget != 0 && lookTargetShape.W == w && lookTargetShape.H == h && clock.Elapsed.TotalMilliseconds - lastSizeEventMs < LookDragSettleMs)
        {
            return true; // mid-drag: keep drawing the old target until the size settles
        }

        DestroyLookTarget();
        var made = CreateLookTexture(Sdl3.PixelFormatArgb8888, Sdl3.TextureAccessTarget, w * k, h * k, out var error);
        if (made == 0)
        {
            LookOff($"target {w * k}x{h * k}: {error}");
            return false;
        }

        lookTarget = made;
        lookTargetShape = (w, h, k);
        Sdl3.SDL_SetTextureScaleMode(made, Sdl3.ScaleModeLinear);
        Sdl3.SDL_SetTextureBlendMode(made, Sdl3.BlendModeNone);
        return true;
    }

    /// <summary>One look texture (counted in <see cref="lookTexturesLive"/>); 0 and the SDL error when it could not be made.
    /// With --look-fail the first one made counts as 0, so the real fallback runs.</summary>
    private nint CreateLookTexture(uint format, int access, int w, int h, out string error)
    {
        var made = Sdl3.SDL_CreateTexture(renderer, format, access, w, h);
        error = made == 0 ? Sdl3.GetError() : "";
        if (made != 0 && options.LookFail && !lookFailForced)
        {
            lookFailForced = true;
            Sdl3.SDL_DestroyTexture(made);
            made = 0;
            error = "forced by --look-fail";
        }

        if (made != 0)
        {
            lookTexturesLive++;
        }

        return made;
    }

    /// <summary>S4 (D4, D8): the LCD filter from 3x up as one texture, LcdMask.Cell(unit) tiled over the whole game picture (made
    /// once per game size and unit), multiplied (MOD) over the picture at (x, y). False = not drawn, so the caller draws the old
    /// rectangles; a failure also turns the look off once the frame is drawn (<see cref="pendingLookOff"/>).</summary>
    private bool DrawLcdMask(int w, int h, int unit, int x, int y)
    {
        if (lookFailed || pendingLookOff is not null || LcdMask.PassFor(displayFilter, unit, w, h) != LcdPass.Mask)
        {
            return false;
        }

        if (lcdMask == 0 || lcdMaskShape != (w, h, unit))
        {
            DestroyLcdMask();
            var made = CreateLookTexture(Sdl3.PixelFormatAbgr8888, Sdl3.TextureAccessStatic, w * unit, h * unit, out var error);
            if (made == 0)
            {
                pendingLookOff = $"LCD mask {w * unit}x{h * unit}: {error}";
                return false;
            }

            lcdMask = made;
            lcdMaskShape = (w, h, unit);
            var tile = LcdMask.Tile(unit, w, h);
            bool ready;
            fixed (byte* pixels = tile)
            {
                ready = Sdl3.SDL_UpdateTexture(made, 0, pixels, w * unit * 4) && Sdl3.SDL_SetTextureBlendMode(made, Sdl3.BlendModeMod) &&
                    Sdl3.SDL_SetTextureScaleMode(made, Sdl3.ScaleModeNearest);
            }

            if (!ready)
            {
                pendingLookOff = "LCD mask set-up: " + Sdl3.GetError();
                return false;
            }
        }

        var dst = new Sdl3.FRect { X = x, Y = y, W = w * unit, H = h * unit };
        if (!Sdl3.SDL_RenderTexture(renderer, lcdMask, null, &dst))
        {
            pendingLookOff = "LCD mask draw: " + Sdl3.GetError();
            return false;
        }

        return true;
    }

    private void DestroyLcdMask()
    {
        if (lcdMask != 0)
        {
            Sdl3.SDL_DestroyTexture(lcdMask);
            lcdMask = 0;
            lookTexturesLive--;
        }

        lcdMaskShape = default;
    }

    /// <summary>Turns the look off for the rest of the run (Whole pixels and today's filter), after one line naming why.</summary>
    private void LookOff(string reason)
    {
        if (!Sdl3.SDL_SetRenderTarget(renderer, 0))
        {
            report.Add($"display: could not draw to the window again ({Sdl3.GetError()}); look textures destroyed");
        }

        DestroyLookTextures();
        lookFailed = true;
        report.Add($"display: look off ({reason}); whole pixels");
    }

    private void DestroyLookTarget()
    {
        if (lookTarget != 0)
        {
            Sdl3.SDL_DestroyTexture(lookTarget);
            lookTarget = 0;
            lookTexturesLive--;
        }

        lookTargetShape = default;
    }

    /// <summary>Destroys every look texture (the next frame remakes what it needs).</summary>
    private void DestroyLookTextures()
    {
        DestroyLookTarget();
        DestroyLcdMask();
    }

    /// <summary>SDL window and render events the look needs: a size change (the drag settle time) and a render reset (targets
    /// lost: remade on the next frame).</summary>
    private void NoteLookEvent(uint type)
    {
        if (type == Sdl3.EventWindowPixelSizeChanged)
        {
            lastSizeEventMs = clock.Elapsed.TotalMilliseconds;
        }
        else if (type is Sdl3.EventRenderTargetsReset or Sdl3.EventRenderDeviceReset)
        {
            DestroyLookTextures();
            gameTextureMode = -1;
        }
    }
}
