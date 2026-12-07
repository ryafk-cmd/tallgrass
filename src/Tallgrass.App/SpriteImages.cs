using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V115-S1: Pokemon pictures from the player's own Gen 3 ROM as Avalonia images (decoded once per picture and kept for
/// the page's life). Null from <see cref="Make"/> means this library has no readable Gen 3 game, so the page keeps its text-only look.</summary>
internal sealed class SpriteImages(SpriteLibrary library)
{
    private readonly Dictionary<(SpriteKind, int), Bitmap?> _bitmaps = [];

    public bool Available => library.HasCandidates;

    public bool BallsAvailable => library.HasBallCandidates;

    /// <summary>V200-19 H1: the library has a DS game, so a Gen 4 species' front may be read from it.</summary>
    public bool DsAvailable => library.HasDsCandidates;

    public PixelImage? Make(SpriteKind kind, int species, double size, bool fit = false)
    {
        if (species > SpriteLibrary.LastGen3Species)
        {
            return null; // V200-19 H1: a Gen 4 front reads a whole DS ROM; only the async party path (FrontOr) asks for it
        }

        if (!_bitmaps.TryGetValue((kind, species), out var bitmap))
        {
            bitmap = Decode(library.Png(kind, species));
            _bitmaps[(kind, species)] = bitmap;
        }

        return bitmap is null ? null : new PixelImage(bitmap, size, fit: fit);
    }

    /// <summary>V150-4: the decoded picture itself (the team picture draws it on its own canvas), read off the UI thread when not cached.</summary>
    /// <summary>V200-19 H1: Gen 3 species only (the team picture lays out a 64 px front at 2x; a Gen 4 front may be 80 px).</summary>
    public async Task<Bitmap?> BitmapAsync(SpriteKind kind, int species) =>
        species > SpriteLibrary.LastGen3Species ? null :
        _bitmaps.TryGetValue((kind, species), out var known) ? known : await LoadAsync(kind, species);

    /// <summary>Task V115-S1 (shared in V143-6 by the Vault cards, Breeding ranks and Who can learn): a row's text with the species'
    /// 32 px box icon on its left; the text alone when there is no icon (no Gen 3 game in the library, an egg, or a species the ROM
    /// has no picture for). V144-1: an icon not decoded yet is read off the UI thread (a cold cache unzips and scans the ROM); its
    /// 32 px slot is kept meanwhile, so the rows do not jump, and folds away if the ROM has no picture. V146-1c: <paramref name="keepSlot"/>
    /// keeps that slot empty instead (a chip grid, so a Gen 4+ species' name lines up with the pictured ones beside it).</summary>
    public static Control WithIcon(SpriteImages? sprites, Control body, int species,
        Avalonia.Layout.VerticalAlignment align = Avalonia.Layout.VerticalAlignment.Center, bool keepSlot = false) =>
        WithPicture(sprites, body, SpriteKind.Icon, species, 32, align, keepSlot: keepSlot);

    /// <summary>V175-3V: a box slot's icon (Vault party and box, Box tidy) is drawn up to 64 epx at the largest whole multiple the
    /// slot has room for: 2 device pixels per game pixel at 100-125 %, 1x in a narrow grid. The game's 32 px icon frame holds only
    /// ~16-24 px of Pokemon, so at 1x a slot showed a speck.</summary>
    public const double SlotIconSize = 64;

    /// <summary>V200-14 look fix (look rule 11: at least 96 px on a party card): a 64 px front picture at 2x.</summary>
    public const double PartyFrontSize = 128;

    /// <summary>V200-18 A2 (look rule 11): the party card's front is never under 96 epx; rounding 128 down at 140 % gave 91.</summary>
    public const double PartyFrontMin = 96;

    /// <summary>V200-19 LF3 F1/F2: the widest a party front (<see cref="PartyFrontSize"/>, at least <see cref="PartyFrontMin"/>) can draw:
    /// a trimmed front up to 80 px (a Gen 4 DS frame) that 1x leaves under 96 is raised to 2x, 160 epx at 100 % (125 % to 200 % stay
    /// at or under 142). A fixed slot of this side keeps every row's text at one x and every row one height.</summary>
    public const double PartyFrontSlot = 160;

    /// <summary>V200-19 LF3 F1/F2: <see cref="FrontOr"/> at the party size in a fixed <see cref="PartyFrontSlot"/> square, centred and
    /// standing on the slot's foot (bottom-aligned), so pictures of different sizes leave the text beside or under them at one place.</summary>
    /// <param name="group">V200-19 LF5 H3c: siblings drawn at one whole multiple (a Vault party row); null scales each picture alone.</param>
    public static Control PartyFrontInSlot(SpriteImages? sprites, int species, bool shiny, Control fallback, out Control picture,
        PixelGroup? group = null)
    {
        picture = FrontOr(sprites, species, shiny, PartyFrontSize, fallback, group: group);
        picture.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        picture.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom;
        return new Panel { Width = PartyFrontSlot, Height = PartyFrontSlot, Name = "PartyFrontSlot", Children = { picture } };
    }

    /// <summary>V148-5: the species' box icon centred above its text (a compact Vault slot); the text alone when there is no icon.</summary>
    public static Control IconAbove(SpriteImages? sprites, Control body, int species) =>
        WithPicture(sprites, body, SpriteKind.Icon, species, SlotIconSize, Avalonia.Layout.VerticalAlignment.Center, above: true, room: true);

    /// <summary>V175-3V: the species' box icon beside its text at the slot size (a wide Vault slot).</summary>
    public static Control IconBeside(SpriteImages? sprites, Control body, int species) =>
        WithPicture(sprites, body, SpriteKind.Icon, species, SlotIconSize, Avalonia.Layout.VerticalAlignment.Center, room: true);

    /// <summary>V178-3: a Vault card's icon at the slot size, slot kept (one text edge for cards with and without an icon). At 32 the
    /// card's icon was a ~16 px speck in a ~140 px card. V182-4: Friendship and Ready to evolve rows (three lines tall) use it too,
    /// top-aligned (<paramref name="align"/>); at 32 their icons were the same speck beside the 40 px no-icon discs.</summary>
    public static Control IconCard(SpriteImages? sprites, Control body, int species,
        Avalonia.Layout.VerticalAlignment align = Avalonia.Layout.VerticalAlignment.Center) =>
        WithPicture(sprites, body, SpriteKind.Icon, species, SlotIconSize, align, keepSlot: true, room: true);

    /// <summary>Highest national dex species supported by DS front sprite extraction (Gen 4 + Gen 5, Bulbasaur through Genesect).</summary>
    internal const int LastDsSpriteSpecies = 649;

    /// <summary>V200-14 look fix (look rule 11): a party card's 64 px front picture at <paramref name="size"/> epx, rounded down to a whole
    /// number of device pixels per game pixel (2x at 100 % and 150 %, 2 device pixels at 125 %), or <paramref name="fallback"/> (the
    /// type emblem since V200-19) where the library has none: no Gen 3 game (1-386), no DS game (387-649), a Gen 6+ species, or a
    /// picture that will not decode. A picture not
    /// decoded yet is read off the UI thread into a slot of the full size, so the card does not jump when it lands.</summary>
    /// <param name="min">The least side in epx (V200-19 LF A2: the Home hero's party chip passes 0, a small chip, not a party card).</param>
    public static Control FrontOr(SpriteImages? sprites, int species, bool shiny, double size, Control fallback, double min = PartyFrontMin,
        PixelGroup? group = null)
    {
        // V200-19 H1 + Gen 5 sprites (look rule 11): 387-649 come from the library's Gen 4/5 DS games
        var source = species switch
        {
            >= 1 and <= SpriteLibrary.LastGen3Species => sprites?.Available == true,
            > SpriteLibrary.LastGen3Species and <= LastDsSpriteSpecies => sprites?.DsAvailable == true,
            _ => false,
        };
        if (sprites is null || !source)
        {
            return fallback;
        }

        var kind = shiny ? SpriteKind.FrontShiny : SpriteKind.Front;
        if (sprites._bitmaps.TryGetValue((kind, species), out var known))
        {
            return known is null ? fallback
                : new PixelImage(min > 0 ? sprites.Trimmed((kind, species), known) : known, size, fit: true, min: min, group: group);
        }

        var slot = new Decorator { Width = size, Height = size };
        sprites._fills.Add(sprites.FillFrontAsync(slot, kind, species, size, fallback, min, group));
        return slot;
    }

    private async Task FillFrontAsync(Decorator slot, SpriteKind kind, int species, double size, Control fallback, double min, PixelGroup? group)
    {
        if (!_loading.TryGetValue((kind, species), out var load))
        {
            load = LoadAsync(kind, species);
            _loading[(kind, species)] = load;
        }

        var bitmap = await load; // resumes on the UI thread
        _loading.Remove((kind, species));
        slot.Width = slot.Height = double.NaN;
        slot.Child = bitmap is null ? fallback
            : new PixelImage(min > 0 ? Trimmed((kind, species), bitmap) : bitmap, size, fit: true, min: min, group: group);
    }

    private readonly Dictionary<(SpriteKind, int), Bitmap> _trimmed = [];

    /// <summary>V200-19 LF D5 (look rule 11): a front picture without its empty frame, so the whole-number scale is measured on the Pokémon
    /// itself: Turtwig fills ~32x42 of its 80 px DS frame, so a 2x frame showed a 64x84 Pokémon on a party card; trimmed, it is drawn 3x
    /// (96x126). Only where a least size is asked (party cards: Game page, Team); the Vault's slot-sized fronts and the Home chip keep the
    /// frame. Kept per picture; the shared decoded frame is untouched (the team picture lays out the full frame).</summary>
    private Bitmap Trimmed((SpriteKind, int) key, Bitmap bitmap)
    {
        if (!_trimmed.TryGetValue(key, out var trimmed))
        {
            trimmed = Trim(bitmap);
            _trimmed[key] = trimmed;
        }

        return trimmed;
    }

    /// <summary>The smallest box around the picture's non-transparent pixels; the bitmap itself when it has no empty border, is not 32-bit,
    /// or cannot be read back.</summary>
    internal static Bitmap Trim(Bitmap bitmap)
    {
        var size = bitmap.PixelSize;
        if (bitmap.Format is not { BitsPerPixel: 32 } format || size.Width <= 0 || size.Height <= 0)
        {
            return bitmap;
        }

        var stride = size.Width * 4;
        var pixels = new byte[stride * size.Height];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            var data = handle.AddrOfPinnedObject();
            bitmap.CopyPixels(new PixelRect(size), data, pixels.Length, stride);
            int left = size.Width, top = size.Height, right = -1, bottom = -1;
            for (var y = 0; y < size.Height; y++)
            {
                for (var x = 0; x < size.Width; x++)
                {
                    if (pixels[(y * stride) + (x * 4) + 3] != 0)
                    {
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                        top = Math.Min(top, y);
                        bottom = Math.Max(bottom, y);
                    }
                }
            }

            if (right < 0 || (left == 0 && top == 0 && right == size.Width - 1 && bottom == size.Height - 1))
            {
                return bitmap;
            }

            return new Bitmap(format, bitmap.AlphaFormat ?? Avalonia.Platform.AlphaFormat.Premul, data + (top * stride) + (left * 4),
                new PixelSize(right - left + 1, bottom - top + 1), bitmap.Dpi, stride);
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or NotImplementedException)
        {
            return bitmap; // a platform that cannot read pixels back (headless drawing) keeps the whole frame
        }
        finally
        {
            handle.Free();
        }
    }

    /// <summary>V145-1: a Poke Ball's 24 px bag icon from the player's own Emerald, FireRed or LeafGreen on the left of its text; the
    /// text alone for a later ball or with no such game. V145-1b: Gen 4 DS games come first and add Dusk to Cherish and the Apricorn
    /// balls. V146-1: <paramref name="iconSlot"/> centres the ball in a species icon's 32 px slot, so a heading's text lines up with
    /// the species rows under it.</summary>
    public static Control WithBall(SpriteImages? sprites, Control body, int ball, bool iconSlot = false) => NdsItemIcons.BallItem(ball) is null ? body :
        WithPicture(sprites, body, SpriteKind.Ball, ball, Gen3Sprites.ItemIconSize, Avalonia.Layout.VerticalAlignment.Center, iconSlot ? 32 : 0);

    private static Control WithPicture(SpriteImages? sprites, Control body, SpriteKind kind, int id, double size,
        Avalonia.Layout.VerticalAlignment align, double minSlot = 0, bool keepSlot = false, bool above = false, bool room = false)
    {
        if (sprites is null || !(kind == SpriteKind.Ball ? sprites.BallsAvailable : sprites.Available) || (id <= 0 && !keepSlot))
        {
            return body;
        }

        // V149-6: a list that keeps slots reserves the whole size, since PixelImage rounds to whole device pixels (a 32 px icon is
        // 25.6 epx wide at 125 %) and the empty disc is the full size, so text edges would differ by ~6 px.
        var slot = new Decorator { VerticalAlignment = align, Margin = new Thickness(0, 0, 8, 0), MinWidth = keepSlot ? Math.Max(minSlot, size) : minSlot };
        if (id <= 0)
        {
            // V147-4: a row with no species (an egg move no father learns) keeps the slot, so its text lines up with the pictured rows.
            // V147-8: the slot shows a quiet disc with a search glyph instead of a hole in the left edge.
            slot.Child = EmptySlot(size, "MagnifyingGlass");
        }
        else if (sprites._bitmaps.TryGetValue((kind, id), out var known))
        {
            if (known is null && !keepSlot)
            {
                return body;
            }

            if (known is null)
            {
                slot.Child = EmptySlot(size, "Image");
            }
            else
            {
                slot.Child = new PixelImage(known, size, room: room);
            }
        }
        else
        {
            slot.Width = slot.Height = size;
            sprites._fills.Add(sprites.FillAsync(slot, kind, id, size, keepSlot, room));
        }

        if (above)
        {
            slot.Margin = default;
            slot.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
            var stack = new StackPanel { Spacing = 4, VerticalAlignment = align };
            stack.Children.Add(slot);
            stack.Children.Add(body);
            return stack;
        }

        body.VerticalAlignment = align;
        Grid.SetColumn(body, 1);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        row.Children.Add(slot);
        row.Children.Add(body);
        return row;
    }

    /// <summary>V146-2b: a ribbon's picture from the player's own Platinum at <paramref name="size"/> epx, in the place of the drawn
    /// <paramref name="glyph"/>, which stays when the library has no Platinum or it has no picture for this ribbon (and while the picture
    /// is read, off the UI thread). <paramref name="value"/> is the contest rank of a Hoenn contest counter.</summary>
    public static Control WithRibbon(SpriteImages? sprites, Control glyph, string ribbon, int value, double size)
    {
        var key = Gen4RibbonIcons.Key(ribbon, value);
        if (sprites is null || key == 0 || !sprites.BallsAvailable)
        {
            return glyph;
        }

        var slot = new Decorator { Width = size, Height = size, Child = glyph, VerticalAlignment = glyph.VerticalAlignment };
        if (!sprites._bitmaps.TryGetValue((SpriteKind.Ribbon, key), out var known))
        {
            sprites._fills.Add(sprites.FillRibbonAsync(slot, key, size));
        }
        else if (known is not null)
        {
            slot.Child = new PixelImage(known, size, smooth: true);
        }

        return slot;
    }

    private async Task FillRibbonAsync(Decorator slot, int key, double size)
    {
        if (!_loading.TryGetValue((SpriteKind.Ribbon, key), out var load))
        {
            load = LoadAsync(SpriteKind.Ribbon, key);
            _loading[(SpriteKind.Ribbon, key)] = load;
        }

        var bitmap = await load;
        _loading.Remove((SpriteKind.Ribbon, key));
        if (bitmap is not null)
        {
            slot.Child = new PixelImage(bitmap, size, smooth: true);
        }
    }

    /// <summary>Test seam: completes once every icon asked for so far is in its slot.</summary>
    internal async Task Idle()
    {
        // a page may re-render while it waits (posted TextChanged), asking for more slots
        for (_fills.RemoveAll(t => t.IsCompleted); _fills.Count > 0; _fills.RemoveAll(t => t.IsCompleted))
        {
            await Task.WhenAll([.. _fills]);
        }
    }

    private readonly Dictionary<(SpriteKind, int), Task<Bitmap?>> _loading = [];
    private readonly List<Task> _fills = [];

    /// <summary>V147-8: the stand-in for a picture the library lacks (or a row with no species): a <paramref name="size"/> epx
    /// Border.iconslot disc holding a muted half-size glyph, so a list's left edge has no holes.</summary>
    private static Border EmptySlot(double size, string glyph)
    {
        var disc = new Border { Width = size, Height = size, Child = Ui.Icon(glyph, size / 2) };
        disc.Classes.Add("iconslot");
        return disc;
    }

    private async Task FillAsync(Decorator slot, SpriteKind kind, int id, double size, bool keepSlot, bool room = false)
    {
        if (!_loading.TryGetValue((kind, id), out var load))
        {
            load = LoadAsync(kind, id);
            _loading[(kind, id)] = load;
        }

        var bitmap = await load; // resumes on the UI thread
        _loading.Remove((kind, id));
        if (bitmap is null)
        {
            slot.IsVisible = keepSlot; // an empty slot keeps its size
            if (keepSlot)
            {
                slot.Width = slot.Height = double.NaN;
                slot.Child = EmptySlot(size, "Image");
            }
        }
        else
        {
            slot.Width = slot.Height = double.NaN;
            slot.Child = new PixelImage(bitmap, size, room: room);
        }
    }

    private async Task<Bitmap?> LoadAsync(SpriteKind kind, int id)
    {
        byte[]? png;
        try
        {
            png = await Task.Run(() => library.Png(kind, id));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException)
        {
            png = null; // an unreadable ROM: the row keeps its text-only look
        }

        var bitmap = Decode(png);
        _bitmaps[(kind, id)] = bitmap;
        return bitmap;
    }

    private static Bitmap? Decode(byte[]? png)
    {
        if (png is null)
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(png);
            return new Bitmap(stream);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException)
        {
            return null;
        }
    }
}

/// <summary>A pixel-art picture drawn with nearest-neighbour filtering at a whole number of device pixels per source pixel (so a
/// 125% or 150% display still gives crisp edges): the size asked for is rounded to the nearest whole multiple once the window's
/// scale is known.</summary>
internal sealed class PixelImage : Image
{
    private readonly int _pixels;
    private readonly double _want;

    private readonly bool _smooth;

    private readonly bool _fit;

    private readonly bool _room;

    private readonly double _min;

    /// <param name="smooth">V146-2b: art drawn smaller than it is (a 32 px ribbon in a 24 or 20 epx slot) is scaled with the
    /// high-quality filter instead of whole-number steps.</param>
    /// <param name="fit">V172-3: round the whole multiple down, so the picture never outgrows its fixed slot (the Collection card).</param>
    /// <param name="room">V175-3V: the largest whole multiple, up to <paramref name="want"/>, that fits the width the layout offers (a
    /// box slot's icon is 2x in a Vault slot and falls back to 1x in Box tidy's narrow side-by-side grids).</param>
    /// <param name="min">V200-18 A2: the least side in epx (a party card's 96, look rule 11); the multiple is raised to reach it.</param>
    /// <param name="group">V200-19 LF5 H3c: the siblings this picture shares one whole multiple with (see <see cref="PixelGroup"/>).</param>
    public PixelImage(Bitmap bitmap, double want, bool smooth = false, bool fit = false, bool room = false, double min = 0, PixelGroup? group = null)
    {
        _group = group;
        _min = min;
        _smooth = smooth;
        _fit = fit;
        _room = room;
        Source = bitmap;
        _pixels = Math.Max(bitmap.PixelSize.Width, bitmap.PixelSize.Height); // LF D5: a trimmed front is not square; its long side counts
        _want = want;
        Stretch = Stretch.Uniform;
        if (room)
        {
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        }
        else
        {
            Width = Height = want;
        }

        RenderOptions.SetBitmapInterpolationMode(this, smooth ? BitmapInterpolationMode.HighQuality : BitmapInterpolationMode.None);
        IsHitTestVisible = false;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!_room)
        {
            return base.MeasureOverride(availableSize);
        }

        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        var side = PixelScale.Side(_pixels, PixelScale.Multiple(_pixels, _want, scale, roundDown: true, roomEpx: availableSize.Width), scale);
        return new Size(side, side);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_smooth || _room)
        {
            return;
        }

        if (_group is not null)
        {
            _group.Join(this); // rescales every member, this one too
            return;
        }

        Rescale();
    }

    private readonly PixelGroup? _group;

    /// <summary>The picture's long side in game pixels.</summary>
    internal int LongSide => _pixels;

    /// <summary>The least multiple that draws this picture at <see cref="_min"/> epx or more (1 when there is no least size).</summary>
    internal int LeastMultiple(double scale) => PixelScale.Multiple(_pixels, 0, scale, roundDown: true, _min);

    internal void Rescale()
    {
        // V200-18 A2: one rule for every pixel picture (Core PixelScale): whole device pixels per game pixel, at least _min epx
        // V200-19 LF3 F1: each side at that one multiple, so a trimmed (not square) front fills its box and stands on the box's foot.
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        var multiple = _group?.Multiple(scale) ?? PixelScale.Multiple(_pixels, _want, scale, _fit, _min);
        multiple = Math.Max(multiple, LeastMultiple(scale)); // look rule 11 stays: never under the least size
        Width = PixelScale.Side(Source is Bitmap b ? b.PixelSize.Width : _pixels, multiple, scale);
        Height = PixelScale.Side(Source is Bitmap c ? c.PixelSize.Height : _pixels, multiple, scale);
    }
}

/// <summary>V200-19 LF5 H3c: sibling pictures (a Vault party row) drawn at ONE whole multiple of device pixels per game pixel: the largest
/// at which every member fits <paramref name="boxEpx"/> (the party's fixed picture slot), so Turtwig and Starly are not 3x beside 4x.
/// Pictures decoded later join and every member is rescaled. A member whose least size (look rule 11) needs more keeps that.</summary>
internal sealed class PixelGroup(double boxEpx)
{
    private readonly List<PixelImage> _members = [];

    internal IReadOnlyList<PixelImage> Members => _members;

    internal void Join(PixelImage image)
    {
        if (!_members.Contains(image))
        {
            _members.Add(image);
        }

        foreach (var member in _members)
        {
            member.Rescale();
        }
    }

    internal int Multiple(double scale) =>
        _members.Count == 0 ? 1 : _members.Min(m => PixelScale.Multiple(m.LongSide, boxEpx, scale, roundDown: true));
}
