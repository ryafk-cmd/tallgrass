namespace Tallgrass.Core;

/// <summary>Task V1201-4: a coloured rectangle of a screen border, in window pixels. Colour is 0xRRGGBB.</summary>
public readonly record struct BorderRect(int X, int Y, int W, int H, uint Colour);

/// <summary>Task V1201-4: where the game picture sits in the window, in window pixels.</summary>
public readonly record struct PictureRect(int X, int Y, int W, int H);

/// <summary>Task V1201-4: our own screen borders for the empty space around the game picture. Drawn by code from filled rectangles,
/// no image files, nothing copied from a console, a game or a franchise.</summary>
public sealed record ScreenBorder(string Name);

/// <summary>Task V1201-4: the five borders, the choice names, and the pure layout the Player fills (like <see cref="DisplayFilter"/>:
/// the Player only draws rectangles; render only, never the core's frame, a save or a screenshot of the core).</summary>
public static class ScreenBorders
{
    /// <summary>Stored name for "no border" (also what a missing or unknown name means).</summary>
    public const string None = "None";

    public const string Frame = "Frame";
    public const string Meadow = "Meadow";
    public const string Dusk = "Dusk";
    public const string Checks = "Checks";

    /// <summary>A margin thinner than this shows nothing for the pattern borders (a cut-off pattern looks broken); Frame still draws.</summary>
    public const int MinBand = 16;

    /// <summary>The pattern cell is this many picture-scale units wide, so the border stays crisp at every window size.</summary>
    public const int CellUnits = 8;

    public static IReadOnlyList<ScreenBorder> All { get; } = [new(Frame), new(Meadow), new(Dusk), new(Checks)];

    /// <summary>The border called <paramref name="name"/>, or null for None, null or a name this version does not know.</summary>
    public static ScreenBorder? Find(string? name) =>
        string.IsNullOrEmpty(name) ? null : All.FirstOrDefault(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase));

    public static string Label(string? name) => Find(name)?.Name ?? "None";

    // Colours are data (game art, not app chrome).
    private const uint FrameEdge = 0x1E2430;
    private const uint FrameLine = 0x5C6C80;
    private const uint MeadowField = 0x16301F;
    private const uint MeadowTuft = 0x4C8C45;
    private const uint ChecksA = 0x2B313B;
    private const uint ChecksB = 0x3A424F;
    private const uint DuskStar = 0xE8E4C8;
    private static readonly uint[] DuskBands = [0x1B1F4B, 0x2A2560, 0x3A2A6A, 0x4B2D6B, 0x5C2F66];

    /// <summary>The rectangles that make up <paramref name="border"/> around <paramref name="picture"/> in a window of
    /// <paramref name="windowW"/> x <paramref name="windowH"/>. Never intersects the picture, always inside the window, the same twice,
    /// empty for None (null) and when the picture fills the window. <paramref name="unit"/> is the picture's integer scale. Patterns are
    /// anchored to the window's centre.</summary>
    public static IReadOnlyList<BorderRect> Rects(ScreenBorder? border, int windowW, int windowH, PictureRect picture, int unit)
    {
        var rects = new List<BorderRect>();
        if (border is null || windowW <= 0 || windowH <= 0 || unit < 1)
        {
            return rects;
        }

        var pic = Intersect(picture, new PictureRect(0, 0, windowW, windowH));
        if (pic.W <= 0 || pic.H <= 0)
        {
            return rects;
        }

        var minBand = border.Name == Frame ? 1 : MinBand;
        var bands = Bands(windowW, windowH, pic, minBand);
        if (bands.Count == 0)
        {
            return rects;
        }

        switch (border.Name)
        {
            case Frame:
                AddFrame(rects, bands, pic, unit);
                break;
            case Meadow:
                AddMeadow(rects, bands, windowW, windowH, unit);
                break;
            case Dusk:
                AddDusk(rects, bands, windowW, windowH, unit);
                break;
            case Checks:
                AddChecks(rects, bands, windowW, windowH, unit);
                break;
        }

        return rects;
    }

    /// <summary>The four margin strips (top, bottom, left, right) that do not touch the picture, left out when thinner than
    /// <paramref name="minThickness"/>.</summary>
    private static List<PictureRect> Bands(int windowW, int windowH, PictureRect pic, int minThickness)
    {
        var bands = new List<PictureRect>(4);
        Add(bands, new PictureRect(0, 0, windowW, pic.Y), pic.Y, minThickness);
        Add(bands, new PictureRect(0, pic.Y + pic.H, windowW, windowH - (pic.Y + pic.H)), windowH - (pic.Y + pic.H), minThickness);
        Add(bands, new PictureRect(0, pic.Y, pic.X, pic.H), pic.X, minThickness);
        Add(bands, new PictureRect(pic.X + pic.W, pic.Y, windowW - (pic.X + pic.W), pic.H), windowW - (pic.X + pic.W), minThickness);
        return bands;
    }

    private static void Add(List<PictureRect> list, PictureRect r, int thickness, int minThickness)
    {
        if (r.W > 0 && r.H > 0 && thickness >= minThickness)
        {
            list.Add(r);
        }
    }

    private static PictureRect Intersect(PictureRect a, PictureRect b)
    {
        var x0 = Math.Max(a.X, b.X);
        var y0 = Math.Max(a.Y, b.Y);
        var x1 = Math.Min(a.X + a.W, b.X + b.W);
        var y1 = Math.Min(a.Y + a.H, b.Y + b.H);
        return x1 > x0 && y1 > y0 ? new PictureRect(x0, y0, x1 - x0, y1 - y0) : new PictureRect(0, 0, 0, 0);
    }

    /// <summary>Adds the part of the rectangle that lies inside a strip (a rectangle can cross more than one).</summary>
    private static void AddClipped(List<BorderRect> rects, IReadOnlyList<PictureRect> bands, int x, int y, int w, int h, uint colour)
    {
        var r = new PictureRect(x, y, w, h);
        foreach (var band in bands)
        {
            var i = Intersect(r, band);
            if (i.W > 0 && i.H > 0)
            {
                rects.Add(new BorderRect(i.X, i.Y, i.W, i.H, colour));
            }
        }
    }

    /// <summary>Adds the rectangle only when it lies wholly inside one strip (for small marks that must not be cut in half).</summary>
    private static void AddWhole(List<BorderRect> rects, IReadOnlyList<PictureRect> bands, int x, int y, int w, int h, uint colour)
    {
        foreach (var band in bands)
        {
            if (x >= band.X && y >= band.Y && x + w <= band.X + band.W && y + h <= band.Y + band.H)
            {
                rects.Add(new BorderRect(x, y, w, h, colour));
                return;
            }
        }
    }

    private static void AddRing(List<BorderRect> rects, IReadOnlyList<PictureRect> bands, PictureRect pic, int gap, int thick, uint colour)
    {
        var x = pic.X - gap - thick;
        var y = pic.Y - gap - thick;
        var w = pic.W + (2 * (gap + thick));
        var h = pic.H + (2 * (gap + thick));
        AddClipped(rects, bands, x, y, w, thick, colour);
        AddClipped(rects, bands, x, y + h - thick, w, thick, colour);
        AddClipped(rects, bands, x, y + thick, thick, h - (2 * thick), colour);
        AddClipped(rects, bands, x + w - thick, y + thick, thick, h - (2 * thick), colour);
    }

    private static void AddFrame(List<BorderRect> rects, IReadOnlyList<PictureRect> bands, PictureRect pic, int unit)
    {
        AddRing(rects, bands, pic, 0, unit, FrameEdge);
        AddRing(rects, bands, pic, CellUnits * unit, 2 * unit, FrameLine);
    }

    /// <summary>The first and last cell indices that cover [0, extent) for a grid anchored at <paramref name="centre"/>.</summary>
    private static (int First, int Last) Span(int centre, int extent, int cell) =>
        (FloorDiv(-centre, cell), FloorDiv(extent - 1 - centre, cell));

    private static int FloorDiv(int a, int b) => (int)Math.Floor(a / (double)b);

    /// <summary>A small stable hash of a cell, so the pattern is the same every frame and for every window.</summary>
    private static uint Hash(int i, int j)
    {
        unchecked
        {
            var h = (uint)i * 73856093u ^ (uint)j * 19349663u;
            h ^= h >> 13;
            h *= 0x5BD1E995u;
            h ^= h >> 15;
            return h;
        }
    }

    private static void AddChecks(List<BorderRect> rects, IReadOnlyList<PictureRect> bands, int windowW, int windowH, int unit)
    {
        var cell = CellUnits * unit;
        var cx = windowW / 2;
        var cy = windowH / 2;
        foreach (var band in bands)
        {
            rects.Add(new BorderRect(band.X, band.Y, band.W, band.H, ChecksA));
        }

        var (i0, i1) = Span(cx, windowW, cell);
        var (j0, j1) = Span(cy, windowH, cell);
        for (var j = j0; j <= j1; j++)
        {
            for (var i = i0; i <= i1; i++)
            {
                if (((i + j) & 1) != 0)
                {
                    AddClipped(rects, bands, cx + (i * cell), cy + (j * cell), cell, cell, ChecksB);
                }
            }
        }
    }

    private static void AddMeadow(List<BorderRect> rects, IReadOnlyList<PictureRect> bands, int windowW, int windowH, int unit)
    {
        var cell = CellUnits * unit;
        var cx = windowW / 2;
        var cy = windowH / 2;
        foreach (var band in bands)
        {
            rects.Add(new BorderRect(band.X, band.Y, band.W, band.H, MeadowField));
        }

        var (i0, i1) = Span(cx, windowW, cell);
        var (j0, j1) = Span(cy, windowH, cell);
        for (var j = j0; j <= j1; j++)
        {
            for (var i = i0; i <= i1; i++)
            {
                var h = Hash(i, j);
                if ((h & 3) == 0)
                {
                    continue; // a quarter of the cells stay bare
                }

                // A tuft: a 3-unit stem row with a 1-unit tip above its middle, placed inside the cell.
                var ox = (int)(h >> 4) % (cell - (3 * unit));
                var oy = (int)(h >> 12) % (cell - (2 * unit));
                var x = cx + (i * cell) + ox;
                var y = cy + (j * cell) + oy;
                AddWhole(rects, bands, x, y + unit, 3 * unit, unit, MeadowTuft);
                AddWhole(rects, bands, x + unit, y, unit, unit, MeadowTuft);
            }
        }
    }

    private static void AddDusk(List<BorderRect> rects, IReadOnlyList<PictureRect> bands, int windowW, int windowH, int unit)
    {
        var steps = DuskBands.Length;
        for (var k = 0; k < steps; k++)
        {
            var y0 = windowH * k / steps;
            var y1 = windowH * (k + 1) / steps;
            AddClipped(rects, bands, 0, y0, windowW, y1 - y0, DuskBands[k]);
        }

        var cell = CellUnits * unit;
        var cx = windowW / 2;
        var cy = windowH / 2;
        var (i0, i1) = Span(cx, windowW, cell);
        var (j0, j1) = Span(cy, windowH, cell);
        for (var j = j0; j <= j1; j++)
        {
            for (var i = i0; i <= i1; i++)
            {
                var h = Hash(i, j);
                if ((h % 5) != 0)
                {
                    continue; // a star in about one cell in five
                }

                var ox = (int)(h >> 5) % (cell - unit);
                var oy = (int)(h >> 14) % (cell - unit);
                AddWhole(rects, bands, cx + (i * cell) + ox, cy + (j * cell) + oy, unit, unit, DuskStar);
            }
        }
    }
}
