using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V135-3: one place an item sits: a stack in a bag pocket, a stack in the PC item box, or one held by a Pokemon.
/// <see cref="Where"/> is "bag", "pc" or "held"; <see cref="Holder"/> is the species name for held items, otherwise null.</summary>
public sealed record ItemFinderEntry(string GameKey, string SaveFile, int Generation, string Where, string Pocket, string Item, int Count, string? Holder);

/// <summary>Whether a game's PC item box can be read (plans/V135-2.md): Gen 1-3 yes; Gen 4-5 PKHeX does not expose it; Gen 6-7 have none.</summary>
public enum ItemFinderPc
{
    Read,
    NotReadable,
    NoBox,
}

/// <summary>What the finder could read from one game's save, so the page can say what it could not.</summary>
public sealed record ItemFinderCoverage(string Game, int Generation, bool BagRead, ItemFinderPc Pc, bool HeldRead);

/// <summary>One save's rows plus its coverage. <see cref="Coverage"/> is null when the save could not be read at all.</summary>
public sealed record ItemFinderSave(string GameKey, string SaveFile, IReadOnlyList<ItemFinderEntry> Entries, ItemFinderCoverage? Coverage);

/// <summary>One search hit: an item name, how many exist in all, and where each stack is.</summary>
public sealed record ItemFinderHit(string Item, int Total, IReadOnlyList<ItemFinderEntry> Places);

/// <summary>Task V135-3: a game's save as the finder sees it: where to read it and when it last changed. <see cref="ReadBytes"/> returns
/// null when the file is gone; <see cref="StampPath"/> is the file whose time and length say "this save changed".</summary>
public sealed record ItemFinderSource(string GameKey, string SaveFile, string StampPath, Func<byte[]?> ReadBytes);

/// <summary>Task V135-3: item finder. Reads every bag, PC and held item out of the saves already in the library and answers "where is my
/// Rare Candy?". Read-only: it parses a copy of each save's bytes and never writes anything. See plans/V135-2.md for what PKHeX exposes.</summary>
public static class ItemFinder
{
    /// <summary>The finder's rows for one save PKHeX already loaded.</summary>
    public static ItemFinderSave Read(SaveFile sav, string gameKey, string saveFile)
    {
        var strings = GameInfo.Strings;
        var generation = sav.Generation;
        var names = strings.GetItemStrings(sav.Context, sav.Version);
        var rows = new List<ItemFinderEntry>();
        foreach (var pouch in sav.Inventory.Pouches)
        {
            var where = pouch.Type == InventoryType.PCItems ? "pc" : "bag";
            foreach (var slot in pouch.Items)
            {
                if (slot.Count > 0 && slot.Index > 0 && slot.Index < names.Length)
                {
                    rows.Add(new ItemFinderEntry(gameKey, saveFile, generation, where, PocketName(pouch.Type), names[slot.Index], slot.Count, null));
                }
            }
        }

        foreach (var pk in sav.PartyData.Concat(sav.BoxData))
        {
            if (pk.Species == 0 || pk.Format < 2 || pk.HeldItem <= 0)
            {
                continue;
            }

            var held = strings.GetItemStrings(pk.Context, GameVersion.Any);
            if (pk.HeldItem < held.Length)
            {
                var species = pk.Species < strings.specieslist.Length ? strings.specieslist[pk.Species] : "#" + pk.Species;
                rows.Add(new ItemFinderEntry(gameKey, saveFile, generation, "held", "Held", held[pk.HeldItem], 1, species));
            }
        }

        var pc = generation <= 3 ? ItemFinderPc.Read : generation <= 5 ? ItemFinderPc.NotReadable : ItemFinderPc.NoBox;
        return new ItemFinderSave(gameKey, saveFile, rows, new ItemFinderCoverage(gameKey, generation, true, pc, generation >= 2));
    }

    /// <summary>The finder's rows from raw save bytes (a copy is parsed). Coverage is null when PKHeX cannot read the file.</summary>
    public static ItemFinderSave Read(byte[] data, string gameKey, string saveFile, Func<byte[], SaveFile?>? loadSave = null)
    {
        try
        {
            var copy = (byte[])data.Clone();
            var sav = loadSave is not null ? loadSave(copy) : SaveUtil.TryGetSaveFile(copy, out var found) ? found : null;
            if (sav is not null)
            {
                return Read(sav, gameKey, saveFile);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or NullReferenceException or InvalidOperationException
            or InvalidCastException or KeyNotFoundException)
        {
            // fall through: an unreadable save is reported, not thrown
        }

        return new ItemFinderSave(gameKey, saveFile, [], null);
    }

    /// <summary>Every library game that has a save on disk: the battery .sav, or a 3DS game's save pack.</summary>
    public static IReadOnlyList<ItemFinderSource> Sources(string libraryRoot, IEnumerable<LibraryEntry> games)
    {
        var list = new List<ItemFinderSource>();
        foreach (var game in games)
        {
            var rom = Path.Combine(libraryRoot, game.LibraryFileName);
            if (game.System == GameSystem.Nintendo3DS)
            {
                var pack = ThreeDsSaveSync.PackPath(rom);
                list.Add(new ItemFinderSource(game.Title, Path.GetFileName(pack), pack, () => Safe(() => ThreeDsSaveSync.ReadMainSave(pack))));
            }
            else
            {
                var sav = LibrarySavePaths.BatterySavePath(rom);
                list.Add(new ItemFinderSource(game.Title, Path.GetFileName(sav), sav, () => Safe(() => File.Exists(sav) ? File.ReadAllBytes(sav) : null)));
            }
        }

        return list;
    }

    private static byte[]? Safe(Func<byte[]?> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    private static string PocketName(InventoryType type) => type switch
    {
        InventoryType.Items => "Items",
        InventoryType.KeyItems => "Key items",
        InventoryType.TMHMs => "TMs and HMs",
        InventoryType.PCItems => "PC items",
        InventoryType.Medicine => "Medicine",
        InventoryType.Berries => "Berries",
        InventoryType.Balls => "Poke Balls",
        InventoryType.BattleItems => "Battle items",
        InventoryType.MailItems => "Mail",
        InventoryType.ZCrystals => "Z-Crystals",
        InventoryType.FreeSpace => "Free space",
        InventoryType.Treasure => "Treasure",
        InventoryType.Ingredients => "Ingredients",
        _ => type.ToString(),
    };

    /// <summary>Items matching <paramref name="query"/> (case-insensitive contains, whitespace trimmed) across <paramref name="rows"/>.
    /// Exact names first, then names that start with the query, then the rest, each alphabetical. Stacks of one item in the same game,
    /// save, pocket and holder are summed. An empty query finds nothing.</summary>
    public static IReadOnlyList<ItemFinderHit> Search(IEnumerable<ItemFinderEntry> rows, string query)
    {
        var q = (query ?? "").Trim();
        if (q.Length == 0)
        {
            return [];
        }

        var hits = new List<ItemFinderHit>();
        foreach (var group in rows.Where(r => r.Item.Contains(q, StringComparison.OrdinalIgnoreCase)).GroupBy(r => r.Item, StringComparer.OrdinalIgnoreCase))
        {
            var places = group
                .GroupBy(r => (r.GameKey, r.SaveFile, r.Where, r.Pocket, r.Holder))
                .Select(g => g.First() with { Count = g.Sum(r => r.Count) })
                .OrderBy(r => r.GameKey, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.SaveFile, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Where == "bag" ? 0 : r.Where == "pc" ? 1 : 2)
                .ThenBy(r => r.Pocket, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Holder, StringComparer.OrdinalIgnoreCase)
                .ToList();
            hits.Add(new ItemFinderHit(group.Key, places.Sum(p => p.Count), places));
        }

        return [.. hits
            .OrderBy(h => h.Item.Equals(q, StringComparison.OrdinalIgnoreCase) ? 0 : h.Item.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 1 : 2)
            .ThenBy(h => h.Item, StringComparer.OrdinalIgnoreCase)];
    }
}

/// <summary>Task V135-3: the finder's index over the library's saves. Each save is parsed once and kept under its file's last-write time and
/// length, so a refresh re-reads only a save that changed (or appeared) and drops a save that went. Not thread-safe: one refresh at a time.</summary>
public sealed class ItemFinderIndex
{
    private readonly Dictionary<string, (long Ticks, long Length, ItemFinderSave Save)> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<byte[], SaveFile?>? _loadSave;

    public ItemFinderIndex(Func<byte[], SaveFile?>? loadSave = null) => _loadSave = loadSave;

    /// <summary>One entry per source, in the order given; a game with no save file on disk is left out.</summary>
    public IReadOnlyList<ItemFinderSave> Saves { get; private set; } = [];

    /// <summary>How many saves the last <see cref="Refresh"/> parsed again (the rest came from the cache). Tests read it.</summary>
    public int LastParsed { get; private set; }

    /// <summary>Every row of every save.</summary>
    public IEnumerable<ItemFinderEntry> Entries => Saves.SelectMany(s => s.Entries);

    public IReadOnlyList<ItemFinderHit> Search(string query) => ItemFinder.Search(Entries, query);

    /// <summary>The coverage of every save that could be read, one per game, so the page can say what it cannot see.</summary>
    public IReadOnlyList<ItemFinderCoverage> Coverage => [.. Saves.Where(s => s.Coverage is not null).Select(s => s.Coverage!)];

    /// <summary>Titles of games whose save file exists but could not be read.</summary>
    public IReadOnlyList<string> Unreadable => [.. Saves.Where(s => s.Coverage is null).Select(s => s.GameKey)];

    public void Refresh(IEnumerable<ItemFinderSource> sources)
    {
        lock (_cache)
        {
            RefreshLocked(sources);
        }
    }

    private void RefreshLocked(IEnumerable<ItemFinderSource> sources)
    {
        var saves = new List<ItemFinderSave>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parsed = 0;
        foreach (var source in sources)
        {
            FileInfo info;
            try
            {
                info = new FileInfo(source.StampPath);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            if (!info.Exists)
            {
                continue;
            }

            var key = source.StampPath;
            seen.Add(key);
            var ticks = info.LastWriteTimeUtc.Ticks;
            if (_cache.TryGetValue(key, out var hit) && hit.Ticks == ticks && hit.Length == info.Length && hit.Save.GameKey == source.GameKey)
            {
                saves.Add(hit.Save);
                continue;
            }

            var data = source.ReadBytes();
            var save = data is null ? new ItemFinderSave(source.GameKey, source.SaveFile, [], null) : ItemFinder.Read(data, source.GameKey, source.SaveFile, _loadSave);
            parsed++;
            _cache[key] = (ticks, info.Length, save);
            saves.Add(save);
        }

        foreach (var gone in _cache.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _cache.Remove(gone);
        }

        Saves = saves;
        LastParsed = parsed;
    }
}
