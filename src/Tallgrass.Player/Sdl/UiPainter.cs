namespace Tallgrass.Player.Sdl;

/// <summary>A straight-alpha colour for UiPainter.</summary>
internal readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    public Rgba WithAlpha(byte a) => this with { A = a };

    /// <summary>"#RRGGBB" (GameAccent.For) as a colour.</summary>
    public static Rgba FromHex(string hex)
    {
        var b = Convert.FromHexString(hex.TrimStart('#'));
        return new Rgba(b[0], b[1], b[2]);
    }
}

internal enum UiWeight
{
    Regular,
    Medium,
    SemiBold,
    Bold,
}

/// <summary>
/// Task V115-13f: the Player's one painter for designed overlays, in physical pixels at render scale 1. Text is Plus Jakarta Sans
/// through SDL3_ttf (fonts/ next to the exe), cached per (weight, size, string); when the DLL or a font is missing it falls back to
/// SDL's 8x8 debug font scaled by a whole number, so the menu never breaks. Rounded rectangles and pills are anti-aliased: a white
/// circle coverage mask per (radius, thickness) is tinted by colour/alpha mod and drawn as four corner quadrants plus
/// non-overlapping straight parts, all on whole pixels so nothing double-blends.
/// </summary>
internal sealed unsafe class UiPainter : IDisposable
{
    private const int MaxCachedTexts = 400;

    private readonly nint renderer;
    private readonly Dictionary<(UiWeight Weight, int Px), nint> fonts = [];
    private readonly Dictionary<(UiWeight Weight, int Px, string Text), nint> texts = [];
    private readonly Dictionary<(int Radius, int Thickness), nint> masks = [];
    private readonly string fontFolder;
    private nint engine;
    private bool ttfInit;

    private UiPainter(nint renderer, string fontFolder)
    {
        this.renderer = renderer;
        this.fontFolder = fontFolder;
        try
        {
            if (File.Exists(FontPath(UiWeight.Regular)) && SdlTtf.TTF_Init())
            {
                ttfInit = true;
                engine = SdlTtf.TTF_CreateRendererTextEngine(renderer);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            engine = 0;
        }
    }

    /// <summary>True when text is real TTF text (false = the debug-font fallback).</summary>
    public bool HasTtf => engine != 0;

    public static UiPainter Create(nint renderer) => new(renderer, Path.Combine(AppContext.BaseDirectory, "fonts"));

    /// <summary>Size of one line of text in pixels (height = the font's line height).</summary>
    public (int W, int H) Measure(string text, int px, UiWeight weight = UiWeight.Regular)
    {
        if (text.Length == 0)
        {
            return (0, LineHeight(px, weight));
        }

        if (TextFor(text, px, weight) is var t && t != 0 && SdlTtf.TTF_GetTextSize(t, out var w, out var h))
        {
            return (w, h);
        }

        var s = DebugScale(px);
        return (text.Length * 8 * s, 8 * s);
    }

    public int LineHeight(int px, UiWeight weight = UiWeight.Regular)
    {
        var font = FontFor(px, weight);
        return font != 0 ? SdlTtf.TTF_GetFontHeight(font) : 8 * DebugScale(px);
    }

    /// <summary>Draws one line with its line box's top-left at (x, y).</summary>
    public void Text(string text, float x, float y, int px, Rgba colour, UiWeight weight = UiWeight.Regular)
    {
        if (text.Length == 0)
        {
            return;
        }

        var t = TextFor(text, px, weight);
        if (t != 0)
        {
            SdlTtf.TTF_SetTextColor(t, colour.R, colour.G, colour.B, colour.A);
            SdlTtf.TTF_DrawRendererText(t, MathF.Round(x), MathF.Round(y));
            return;
        }

        var s = DebugScale(px);
        Sdl3.SDL_SetRenderDrawBlendMode(renderer, Sdl3.BlendModeBlend);
        Sdl3.SDL_SetRenderDrawColor(renderer, colour.R, colour.G, colour.B, colour.A);
        Sdl3.SDL_SetRenderScale(renderer, s, s);
        Sdl3.SDL_RenderDebugText(renderer, MathF.Round(x) / s, MathF.Round(y) / s, text);
        Sdl3.SDL_SetRenderScale(renderer, 1, 1);
    }

    /// <summary>Text vertically centred on a box of height h starting at y.</summary>
    public void TextMiddle(string text, float x, float y, float h, int px, Rgba colour, UiWeight weight = UiWeight.Regular) =>
        Text(text, x, y + ((h - Measure(text, px, weight).H) / 2), px, colour, weight);

    /// <summary>The longest prefix of text (with "..." when cut) that fits maxW pixels.</summary>
    public string Fit(string text, int maxW, int px, UiWeight weight = UiWeight.Regular)
    {
        if (Measure(text, px, weight).W <= maxW)
        {
            return text;
        }

        for (var n = text.Length - 1; n > 0; n--)
        {
            var cut = text[..n].TrimEnd() + "...";
            if (Measure(cut, px, weight).W <= maxW)
            {
                return cut;
            }
        }

        return string.Empty;
    }

    public void Fill(float x, float y, float w, float h, Rgba colour)
    {
        if (w <= 0 || h <= 0)
        {
            return;
        }

        Sdl3.SDL_SetRenderDrawBlendMode(renderer, Sdl3.BlendModeBlend);
        Sdl3.SDL_SetRenderDrawColor(renderer, colour.R, colour.G, colour.B, colour.A);
        var rect = new Sdl3.FRect { X = MathF.Round(x), Y = MathF.Round(y), W = MathF.Round(w), H = MathF.Round(h) };
        Sdl3.SDL_RenderFillRect(renderer, &rect);
    }

    /// <summary>A filled rounded rectangle (radius >= h/2 makes a pill).</summary>
    public void FillRounded(float x, float y, float w, float h, float radius, Rgba colour)
    {
        var (ix, iy, iw, ih, r) = Snap(x, y, w, h, radius);
        if (iw <= 0 || ih <= 0)
        {
            return;
        }

        if (r == 0)
        {
            Fill(ix, iy, iw, ih, colour);
            return;
        }

        Corners(Mask(r, 0), ix, iy, iw, ih, r, colour);
        Fill(ix + r, iy, iw - (2 * r), ih, colour);
        Fill(ix, iy + r, r, ih - (2 * r), colour);
        Fill(ix + iw - r, iy + r, r, ih - (2 * r), colour);
    }

    /// <summary>A rounded outline of the given thickness, inside the box.</summary>
    public void StrokeRounded(float x, float y, float w, float h, float radius, int thickness, Rgba colour, bool dashed = false)
    {
        var (ix, iy, iw, ih, r) = Snap(x, y, w, h, radius);
        thickness = Math.Max(1, thickness);
        if (iw <= 0 || ih <= 0)
        {
            return;
        }

        r = Math.Max(r, thickness);
        Corners(Mask(r, thickness), ix, iy, iw, ih, r, colour);
        if (!dashed)
        {
            Fill(ix + r, iy, iw - (2 * r), thickness, colour);
            Fill(ix + r, iy + ih - thickness, iw - (2 * r), thickness, colour);
            Fill(ix, iy + r, thickness, ih - (2 * r), colour);
            Fill(ix + iw - thickness, iy + r, thickness, ih - (2 * r), colour);
            return;
        }

        var dash = Math.Max(4, thickness * 4);
        for (var p = ix + r + (dash / 2); p < ix + iw - r - (dash / 2); p += dash * 2)
        {
            var len = Math.Min(dash, ix + iw - r - p);
            Fill(p, iy, len, thickness, colour);
            Fill(p, iy + ih - thickness, len, thickness, colour);
        }

        for (var p = iy + r + (dash / 2); p < iy + ih - r - (dash / 2); p += dash * 2)
        {
            var len = Math.Min(dash, iy + ih - r - p);
            Fill(ix, p, thickness, len, colour);
            Fill(ix + iw - thickness, p, thickness, len, colour);
        }
    }

    public void Dispose()
    {
        foreach (var t in texts.Values)
        {
            SdlTtf.TTF_DestroyText(t);
        }

        texts.Clear();
        foreach (var f in fonts.Values.Where(f => f != 0))
        {
            SdlTtf.TTF_CloseFont(f);
        }

        fonts.Clear();
        foreach (var m in masks.Values.Where(m => m != 0))
        {
            Sdl3.SDL_DestroyTexture(m);
        }

        masks.Clear();
        if (engine != 0)
        {
            SdlTtf.TTF_DestroyRendererTextEngine(engine);
            engine = 0;
        }

        if (ttfInit)
        {
            SdlTtf.TTF_Quit();
            ttfInit = false;
        }
    }

    private static int DebugScale(int px) => Math.Max(1, (int)MathF.Round(px / 10f));

    private static (int X, int Y, int W, int H, int R) Snap(float x, float y, float w, float h, float radius)
    {
        var ix = (int)MathF.Round(x);
        var iy = (int)MathF.Round(y);
        var iw = (int)MathF.Round(x + w) - ix;
        var ih = (int)MathF.Round(y + h) - iy;
        var r = Math.Clamp((int)MathF.Round(radius), 0, Math.Min(iw, ih) / 2);
        return (ix, iy, iw, ih, r);
    }

    private string FontPath(UiWeight weight) => Path.Combine(fontFolder, $"PlusJakartaSans-{weight}.ttf");

    private nint FontFor(int px, UiWeight weight)
    {
        if (engine == 0)
        {
            return 0;
        }

        if (!fonts.TryGetValue((weight, px), out var font))
        {
            var path = FontPath(weight);
            font = File.Exists(path) ? SdlTtf.TTF_OpenFont(path, px) : 0;
            fonts[(weight, px)] = font;
        }

        return font;
    }

    private nint TextFor(string text, int px, UiWeight weight)
    {
        var font = FontFor(px, weight);
        if (font == 0)
        {
            return 0;
        }

        if (texts.TryGetValue((weight, px, text), out var t))
        {
            return t;
        }

        if (texts.Count >= MaxCachedTexts)
        {
            foreach (var old in texts.Values)
            {
                SdlTtf.TTF_DestroyText(old);
            }

            texts.Clear();
        }

        t = SdlTtf.TTF_CreateText(engine, font, text, 0);
        if (t != 0)
        {
            texts[(weight, px, text)] = t;
        }

        return t;
    }

    /// <summary>A white 2r x 2r texture whose alpha is the coverage of a disc of radius r (or a ring of the given thickness),
    /// 4x4 supersampled.</summary>
    private nint Mask(int r, int thickness)
    {
        if (masks.TryGetValue((r, thickness), out var tex))
        {
            return tex;
        }

        var size = 2 * r;
        var pixels = new uint[size * size];
        var inner = thickness > 0 ? r - thickness : -1f;
        for (var py = 0; py < size; py++)
        {
            for (var px = 0; px < size; px++)
            {
                var hits = 0;
                for (var sy = 0; sy < 4; sy++)
                {
                    for (var sx = 0; sx < 4; sx++)
                    {
                        var dx = px + ((sx + 0.5f) / 4) - r;
                        var dy = py + ((sy + 0.5f) / 4) - r;
                        var d = MathF.Sqrt((dx * dx) + (dy * dy));
                        if (d <= r && d >= inner)
                        {
                            hits++;
                        }
                    }
                }

                var alpha = (uint)Math.Min(255, hits * 255 / 16);
                pixels[(py * size) + px] = (alpha << 24) | 0x00FFFFFFu;
            }
        }

        tex = Sdl3.SDL_CreateTexture(renderer, Sdl3.PixelFormatArgb8888, Sdl3.TextureAccessStreaming, size, size);
        if (tex != 0)
        {
            fixed (uint* p = pixels)
            {
                Sdl3.SDL_UpdateTexture(tex, 0, p, size * 4);
            }

            Sdl3.SDL_SetTextureBlendMode(tex, Sdl3.BlendModeBlend);
            Sdl3.SDL_SetTextureScaleMode(tex, Sdl3.ScaleModeNearest);
        }

        masks[(r, thickness)] = tex;
        return tex;
    }

    private void Corners(nint mask, int x, int y, int w, int h, int r, Rgba colour)
    {
        if (mask == 0)
        {
            return;
        }

        Sdl3.SDL_SetTextureColorMod(mask, colour.R, colour.G, colour.B);
        Sdl3.SDL_SetTextureAlphaMod(mask, colour.A);
        Quadrant(mask, 0, 0, x, y, r);
        Quadrant(mask, r, 0, x + w - r, y, r);
        Quadrant(mask, 0, r, x, y + h - r, r);
        Quadrant(mask, r, r, x + w - r, y + h - r, r);
    }

    private void Quadrant(nint mask, int sx, int sy, int dx, int dy, int r)
    {
        var src = new Sdl3.FRect { X = sx, Y = sy, W = r, H = r };
        var dst = new Sdl3.FRect { X = dx, Y = dy, W = r, H = r };
        Sdl3.SDL_RenderTexture(renderer, mask, &src, &dst);
    }
}
