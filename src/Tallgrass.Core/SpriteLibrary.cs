namespace Tallgrass.Core;

public enum SpriteKind
{
    Front,
    FrontShiny,
    Icon,
    Silhouette,
    IconSilhouette,

    /// <summary>V145-1: a Poke Ball's bag icon; the number passed is the PKHeX ball id, not a species.</summary>
    Ball,

    /// <summary>V146-2b: a ribbon's picture; the number passed is <see cref="Gen4RibbonIcons.Key"/>.</summary>
    Ribbon,
}

/// <summary>Task V115-S1: the pictures of the player's own Gen 3 games, as PNG bytes for the Vault and Collection. The first Gen 3
/// ROM in the library that <see cref="Gen3Sprites"/> can read is the source (official dumps before hacks); every picture is decoded
/// once and kept under <c>&lt;cache&gt;\&lt;rom sha&gt;\</c> in the app data folder, never in git or the installer. Gen 1/2 and
/// Gen 4/5 saves use the same pictures (they are looked up by National Dex number). With no readable Gen 3 ROM every call returns
/// null and the page keeps its text-only look.</summary>
public sealed class SpriteLibrary
{
    private readonly string _cacheRoot;
    private readonly List<(string Path, string Sha)> _candidates;
    private readonly object _gate = new();
    private readonly object _dsGate = new(); // guards _dsSources and _nextDs only
    private int _next;
    private Gen3Sprites? _sprites;
    private string? _dir;
    private int _nextItem;
    private Gen3Sprites? _items;
    private string? _itemsDir;
    private readonly List<(string Path, string Sha)> _dsCandidates;
    private readonly List<(NdsItemIcons Icons, string Dir)> _dsSources = [];
    private int _nextDs;
    private readonly List<(Gen4RibbonIcons Icons, string Dir)> _ribbonSources = []; // also under _dsGate
    private int _nextRibbon;
    private readonly List<(Func<int, bool, (byte[] Rgba, int Size)?> Front, string Dir)> _frontSources = []; // also under _dsGate
    private int _nextFront;

    /// <summary>V145-1b: <paramref name="dsRoms"/> are the library's Gen 4 and Gen 5 DS games, read for ball icons, ribbons and
    /// the fronts of species 387-649.</summary>
    public SpriteLibrary(string cacheRoot, IEnumerable<(string RomPath, string Sha256)> gen3Roms,
        IEnumerable<(string RomPath, string Sha256)>? dsRoms = null)
    {
        _cacheRoot = cacheRoot;
        _candidates = [.. gen3Roms];
        _dsCandidates = [.. dsRoms ?? []];
    }

    /// <summary>The library's Gen 3 games and Gen 4 then Gen 5 DS games (hacks last, so an official dump wins), for a <see cref="SpriteLibrary"/>
    /// over a library root.</summary>
    public static SpriteLibrary ForLibrary(string libraryRoot, IEnumerable<LibraryEntry> entries, string cacheRoot)
    {
        var list = entries.OrderBy(e => e.IsHack).ThenBy(e => e.Title, StringComparer.OrdinalIgnoreCase).ToList();
        IEnumerable<(string, string)> Of(GameSystem system, int generation) => list
            .Where(e => e.System == system && e.Generation == generation)
            .Select(e => (Path.Combine(libraryRoot, e.LibraryFileName), e.Sha256));
        // V146-1c: Gen 5 games after Gen 4, so balls 1-24 keep the Gen 4 art and only the Dream Ball comes from Gen 5
        return new(cacheRoot, Of(GameSystem.GameBoyAdvance, 3), Of(GameSystem.NintendoDS, 4).Concat(Of(GameSystem.NintendoDS, 5)));
    }

    public static string DefaultCacheRoot => AppDataRoot.ForThisRun("sprites", Environment.GetEnvironmentVariable("TALLGRASS_SPRITES"), local: true);

    /// <summary>False when no Gen 3 ROM was offered, so a page can skip its picture column.</summary>
    public bool HasCandidates => _candidates.Count > 0;

    /// <summary>V145-1b: false when no Gen 3 or Gen 4 DS game was offered, so ball headings skip their icon slot.</summary>
    public bool HasBallCandidates => _candidates.Count > 0 || _dsCandidates.Count > 0;

    /// <summary>The picture as PNG bytes (alpha, nearest-neighbour friendly), or null when there is none for this species.
    /// <see cref="SpriteKind.Silhouette"/> is the front picture in one dark colour.</summary>
    public byte[]? Png(SpriteKind kind, int nationalSpecies)
    {
        if (kind == SpriteKind.Ball)
        {
            return BallPng(nationalSpecies);
        }

        if (kind == SpriteKind.Ribbon)
        {
            return Gen4RibbonIcons.FromKey(nationalSpecies) is var (ribbon, value) ? RibbonPng(ribbon, value) : null;
        }

        if (nationalSpecies is > LastGen3Species and <= LastDsSpecies && kind is SpriteKind.Front or SpriteKind.FrontShiny)
        {
            return DsFront(nationalSpecies, kind == SpriteKind.FrontShiny);
        }

        if (nationalSpecies is < 1 or > LastGen3Species)
        {
            return null;
        }

        lock (_gate)
        {
            if (kind is SpriteKind.Silhouette or SpriteKind.IconSilhouette)
            {
                return Silhouette(nationalSpecies, kind == SpriteKind.IconSilhouette);
            }

            var name = $"{(kind == SpriteKind.Icon ? "icon" : kind == SpriteKind.FrontShiny ? "shiny" : "front")}-{nationalSpecies}.png";
            foreach (var (_, sha) in _candidates)
            {
                if (TryRead(Path.Combine(_cacheRoot, ShaKey(sha), name)) is { } hit)
                {
                    return hit; // already decoded: the ROM itself is not read
                }
            }

            if (!Source(out var sprites, out var dir))
            {
                return null;
            }

            var path = Path.Combine(dir!, name);

            var rgba = kind switch
            {
                SpriteKind.Icon => sprites!.Icon(nationalSpecies),
                SpriteKind.FrontShiny => sprites!.Front(nationalSpecies, shiny: true),
                _ => sprites!.Front(nationalSpecies),
            };
            if (rgba is null)
            {
                return null;
            }

            var size = kind == SpriteKind.Icon ? Gen3Sprites.IconSize : Gen3Sprites.FrontSize;
            var png = Gen3Sprites.ToPng(rgba, size, size);
            try
            {
                Directory.CreateDirectory(dir!);
                AtomicFile.WriteAllBytes(path, png);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // a cache that cannot be written still gives the picture this time
            }

            return png;
        }
    }

    /// <summary>Premier Ball: the last ball a Gen 3 game has an icon for.</summary>
    public const int LastGen3Ball = 12;

    /// <summary>Deoxys: the last species a Gen 3 ROM has pictures for; 387-493 fronts come from a Gen 4 DS game and 494-649 (or
    /// 387-649 when no Gen 4 game is present) from a Gen 5 DS game.</summary>
    public const int LastGen3Species = 386;

    /// <summary>Genesect: the last species a DS ROM (Gen 4/5) has fronts for.</summary>
    public const int LastDsSpecies = Gen5PokemonSprites.LastSpecies;

    /// <summary>V200-19 H1: false when no DS game was offered, so a Gen 4/5 species' card skips the picture wait.</summary>
    public bool HasDsCandidates => _dsCandidates.Count > 0;

    /// <summary>V200-19 H1 / Wave 3 (look rule 11): a Gen 4/5 species' front (387-649) as PNG bytes, 64x64 when its drawing fits,
    /// else 80x80 or 96x96, from the DS game's cache, else from the first library DS game (loaded once each) that reads
    /// (<see cref="NdsPokemonSprites"/> for Gen 4, <see cref="Gen5PokemonSprites"/> for Gen 5). Null with no such game, so the card
    /// shows its fallback.</summary>
    private byte[]? DsFront(int species, bool shiny)
    {
        var name = $"{(shiny ? "ds-shiny" : "ds-front")}-{species}.png";
        lock (_dsGate)
        {
            foreach (var (_, sha) in _dsCandidates)
            {
                if (TryRead(Path.Combine(_cacheRoot, ShaKey(sha), name)) is { } hit)
                {
                    return hit;
                }
            }

            for (var i = 0; ; i++)
            {
                while (i >= _frontSources.Count && _nextFront < _dsCandidates.Count)
                {
                    var (path, sha) = _dsCandidates[_nextFront++];
                    try
                    {
                        if (RomInfo.ReadRom(path) is { } rom)
                        {
                            if (NdsPokemonSprites.Load(rom.Bytes) is { } gen4)
                            {
                                _frontSources.Add((gen4.Front, Path.Combine(_cacheRoot, ShaKey(sha))));
                            }
                            else if (Gen5PokemonSprites.Load(rom.Bytes) is { } gen5)
                            {
                                _frontSources.Add((gen5.Front, Path.Combine(_cacheRoot, ShaKey(sha))));
                            }
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                    {
                        // not there, locked or a broken zip: try the next game
                    }
                }

                if (i >= _frontSources.Count)
                {
                    return null;
                }

                var (front, dir) = _frontSources[i];
                if (front(species, shiny) is not var (rgba, size))
                {
                    continue;
                }

                var png = Gen3Sprites.ToPng(rgba, size, size);
                try
                {
                    Directory.CreateDirectory(dir);
                    AtomicFile.WriteAllBytes(Path.Combine(dir, name), png);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // a cache that cannot be written still gives the picture this time
                }

                return png;
            }
        }
    }

    /// <summary>V145-1: a Poke Ball's 24x24 bag icon as PNG bytes (PKHeX ball id 1-12, Master to Premier, which are also their Gen 3
    /// item ids), from the first library game with item icons (Emerald, FireRed, LeafGreen; Ruby and Sapphire have none). V145-1b: a
    /// Gen 4 DS game comes first, so every ball on a page has the same art: 1-16 from any of them, 17-24 (Apricorn balls) from
    /// HeartGold or SoulSilver. V146-1c: 25 (Dream Ball) from a Gen 5 game (Black, White, Black 2, White 2). Null for Beast and later
    /// balls or with no such game, so the page names the ball in text.</summary>
    public byte[]? BallPng(int ball)
    {
        if (NdsItemIcons.BallItem(ball) is not { } item)
        {
            return null;
        }

        var name = $"ball-{ball}.png";
        lock (_dsGate)
        {
            // V146-1: a cold DS read (a whole ROM) holds only the DS gate, so species pictures are not kept waiting behind it
            if (DsBall(item, name) is { } ds)
            {
                return ds;
            }
        }

        if (ball > LastGen3Ball)
        {
            return null;
        }

        lock (_gate)
        {
            foreach (var (_, sha) in _candidates)
            {
                if (TryRead(Path.Combine(_cacheRoot, ShaKey(sha), name)) is { } hit)
                {
                    return hit;
                }
            }

            if (!ItemSource(out var sprites, out var dir) || sprites!.ItemIcon(ball) is not { } rgba)
            {
                return null;
            }

            var png = Gen3Sprites.ToPng(rgba, Gen3Sprites.ItemIconSize, Gen3Sprites.ItemIconSize);
            try
            {
                Directory.CreateDirectory(dir!);
                AtomicFile.WriteAllBytes(Path.Combine(dir!, name), png);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // a cache that cannot be written still gives the picture this time
            }

            return png;
        }
    }

    /// <summary>V146-2b: a ribbon's 32x32 picture as PNG bytes from the first library game that has ribbon art (Platinum so far), or null
    /// so the card draws its own glyph. <paramref name="value"/> is the contest rank of a Hoenn contest counter.</summary>
    public byte[]? RibbonPng(string ribbon, int value = 1)
    {
        if (Gen4RibbonIcons.Key(ribbon, value) == 0)
        {
            return null;
        }

        var name = $"ribbon-{ribbon}-{value}.png";
        lock (_dsGate)
        {
            foreach (var (_, sha) in _dsCandidates)
            {
                if (TryRead(Path.Combine(_cacheRoot, ShaKey(sha), name)) is { } hit)
                {
                    return hit;
                }
            }

            for (var i = 0; ; i++)
            {
                while (i >= _ribbonSources.Count && _nextRibbon < _dsCandidates.Count)
                {
                    var (path, sha) = _dsCandidates[_nextRibbon++];
                    try
                    {
                        if (RomInfo.ReadRom(path) is { } rom && Gen4RibbonIcons.Load(rom.Bytes) is { } found)
                        {
                            _ribbonSources.Add((found, Path.Combine(_cacheRoot, ShaKey(sha))));
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                    {
                        // not there, locked or a broken zip: try the next game
                    }
                }

                if (i >= _ribbonSources.Count)
                {
                    return null;
                }

                var (icons, dir) = _ribbonSources[i];
                if (icons.Icon(ribbon, value) is not { } rgba)
                {
                    continue;
                }

                var png = Gen3Sprites.ToPng(rgba, Gen4RibbonIcons.Size, Gen4RibbonIcons.Size);
                try
                {
                    Directory.CreateDirectory(dir);
                    AtomicFile.WriteAllBytes(Path.Combine(dir, name), png);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // a cache that cannot be written still gives the picture this time
                }

                return png;
            }
        }
    }

    /// <summary>V145-1b: the ball from a DS game's cache, else from the first DS game (loaded once each) that has an icon for it.</summary>
    private byte[]? DsBall(int item, string name)
    {
        foreach (var (_, sha) in _dsCandidates)
        {
            if (TryRead(Path.Combine(_cacheRoot, ShaKey(sha), name)) is { } hit)
            {
                return hit;
            }
        }

        for (var i = 0; ; i++)
        {
            while (i >= _dsSources.Count && _nextDs < _dsCandidates.Count)
            {
                var (path, sha) = _dsCandidates[_nextDs++];
                try
                {
                    if (RomInfo.ReadRom(path) is { } rom && NdsItemIcons.Load(rom.Bytes) is { } found)
                    {
                        _dsSources.Add((found, Path.Combine(_cacheRoot, ShaKey(sha))));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    // not there, locked or a broken zip: try the next game
                }
            }

            if (i >= _dsSources.Count)
            {
                return null;
            }

            var (icons, dir) = _dsSources[i];
            if (icons.Icon(item) is not { } rgba)
            {
                continue; // Diamond, Pearl and Platinum have no Apricorn balls
            }

            var png = Gen3Sprites.ToPng(rgba, NdsItemIcons.IconSize, NdsItemIcons.IconSize);
            try
            {
                Directory.CreateDirectory(dir);
                AtomicFile.WriteAllBytes(Path.Combine(dir, name), png);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // a cache that cannot be written still gives the picture this time
            }

            return png;
        }
    }

    /// <summary>The picture source when it has item icons, else the next library game that has them (a Ruby-only library has none).</summary>
    private bool ItemSource(out Gen3Sprites? sprites, out string? dir)
    {
        if (Source(out sprites, out dir) && sprites!.HasItemIcons)
        {
            return true;
        }

        while (_items is null && _nextItem < _candidates.Count)
        {
            var (path, sha) = _candidates[_nextItem++];
            if (Path.Combine(_cacheRoot, ShaKey(sha)) == _dir)
            {
                continue; // the picture source, already known to have none
            }

            try
            {
                if (RomInfo.ReadRom(path) is { } rom && Gen3Sprites.Load(rom.Bytes) is { HasItemIcons: true } found)
                {
                    _items = found;
                    _itemsDir = Path.Combine(_cacheRoot, ShaKey(sha));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                // not there, locked or a broken zip: try the next game
            }
        }

        sprites = _items;
        dir = _itemsDir;
        return _items is not null;
    }

    private byte[]? Silhouette(int species, bool icon)
    {
        if (!Source(out var sprites, out _) || (icon ? sprites!.Icon(species) : sprites!.Front(species)) is not { } rgba)
        {
            return null;
        }

        var size = icon ? Gen3Sprites.IconSize : Gen3Sprites.FrontSize;
        return Gen3Sprites.ToPng(Gen3Sprites.Silhouette(rgba, 0x8A, 0x93, 0xA6), size, size);
    }

    /// <summary>Loads the first readable Gen 3 ROM once; a ROM that cannot be read or scanned is skipped for good.</summary>
    private bool Source(out Gen3Sprites? sprites, out string? dir)
    {
        while (_sprites is null && _next < _candidates.Count)
        {
            var (path, sha) = _candidates[_next++];
            try
            {
                // V143-6: zipped Gen 3 games are common in the library; ReadRom unzips them
                if (RomInfo.ReadRom(path) is { } rom && Gen3Sprites.Load(rom.Bytes) is { } found)
                {
                    _sprites = found;
                    _dir = Path.Combine(_cacheRoot, ShaKey(sha));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                // not there, locked or a broken zip: try the next game
            }
        }

        sprites = _sprites;
        dir = _dir;
        return _sprites is not null;
    }

    private static string ShaKey(string sha) => sha.Length >= 16 ? sha[..16] : sha;

    private static byte[]? TryRead(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
