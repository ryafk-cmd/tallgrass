using System.Text;
using System.Text.Json;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Have: the bag or PC holds it. Missing: an item that stays in the bag once taken (an HM or key item) is not there.
/// NotInBag: a single-use TM is not there, which may only mean it was used.</summary>
public enum MissingItemStatus { Have, Missing, NotInBag }

/// <summary>One line of the checklist. <see cref="CanBeMissed"/> is null, or says where and why the item can be lost for good.</summary>
public sealed record MissingItem(string Name, string Kind, MissingItemStatus Status, string? CanBeMissed);

/// <summary>Task V140-4: the checklist for one save. <see cref="Items"/> are TMs, then HMs, then key items, in the game's table order.</summary>
public sealed record MissingItemList(string Game, IReadOnlyList<MissingItem> Items)
{
    public int Total => Items.Count;

    public int Have => Items.Count(i => i.Status == MissingItemStatus.Have);

    public int Missing => Items.Count(i => i.Status == MissingItemStatus.Missing);

    public int NotInBag => Items.Count(i => i.Status == MissingItemStatus.NotInBag);
}

/// <summary>What the game page shows: the list, or (when null) one plain sentence saying why there is none.</summary>
public sealed record MissingItemsResult(MissingItemList? List, string Message);

/// <summary>
/// Task V140-4: TMs, HMs and key items of the eleven Game Boy and Game Boy Advance main games of generations 1 to 3, from an authored
/// table (Data/missing-items.json, sources in plans/V140-4.md), compared read-only with the save's bag and PC items. Gen 1-3 TMs are
/// single-use, so a TM that is not in the bag is "NotInBag", never "Missing"; HMs and the key items listed are ones that stay in the bag once
/// taken. A game with no table, a ROM hack or a 3DS game gets nothing: show less rather than a wrong fact.
/// </summary>
public static class MissingItems
{
    private sealed record Entry(string Kind, string Name, int[] Ids, string? CanBeMissed);

    private sealed record GameTable(string Id, string Name, IReadOnlyList<string> Versions, IReadOnlyList<Entry> Entries);

    private static readonly Lazy<IReadOnlyList<GameTable>> Embedded = new(Load);

    /// <summary>The ids of the games that have a table, in file order (for tests and the plan).</summary>
    public static IReadOnlyList<string> GameIds => Embedded.Value.Select(g => g.Id).ToList();

    /// <summary>True when the game has a table.</summary>
    public static bool Covers(GameVersion version) => Find(version) is not null;

    /// <summary>True when a library game can get the checklist at all: an official game with a table (a ROM hack, a 3DS game or a game outside the table gets none).</summary>
    public static bool AppliesTo(LibraryEntry entry) =>
        !entry.IsHack && entry.System is not GameSystem.Nintendo3DS && DexPlanner.VersionOf(entry) is { } version && Covers(version);

    /// <summary>The raw table for a version: item ids with their kind, for tests that check the ids against the game's own item names.</summary>
    public static IReadOnlyList<(string Kind, string Name, int[] Ids)> Table(GameVersion version) =>
        Find(version)?.Entries.Select(e => (e.Kind, e.Name, e.Ids)).ToList() ?? [];

    /// <summary>The checklist for a loaded save, or null when the save is null, unreadable or from a game with no table.</summary>
    public static MissingItemList? From(SaveFile? sav)
    {
        if (sav is null || Find(sav.Version) is not { } game)
        {
            return null;
        }

        HashSet<int> held;
        try
        {
            held = [];
            foreach (var pouch in sav.Inventory.Pouches)
            {
                foreach (var slot in pouch.Items)
                {
                    if (slot.Count > 0 && slot.Index > 0)
                    {
                        held.Add(slot.Index);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidOperationException or NullReferenceException)
        {
            return null;   // a half-formed save proves nothing: no tick is claimed
        }

        var items = game.Entries.Select(e =>
        {
            var have = e.Ids.Any(held.Contains);
            var status = have ? MissingItemStatus.Have : e.Kind == "TM" ? MissingItemStatus.NotInBag : MissingItemStatus.Missing;
            return new MissingItem(e.Name, e.Kind, status, e.CanBeMissed);
        }).ToList();
        return new MissingItemList(game.Name, items);
    }

    /// <summary>The checklist for a library game's newest save, or <see cref="MissingItemsResult.Message"/> saying plainly why there
    /// is none (no save yet, 3DS, a ROM hack, unreadable, a game outside the table). Never throws on a bad file.</summary>
    public static MissingItemsResult ForGame(string title, GameSystem system, string romPath, Func<byte[], SaveFile?>? loadSave = null, bool isHack = false)
    {
        if (system is GameSystem.Nintendo3DS)
        {
            return new MissingItemsResult(null, "Tallgrass cannot read 3DS saves yet, so there is no checklist to show.");
        }

        // A ROM hack keeps its base game's save layout but changes where items are, so the list would be a guess.
        if (isHack)
        {
            return new MissingItemsResult(null, $"{title} is a ROM hack, and Tallgrass does not know where its items are, so there is no checklist to show.");
        }

        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (!File.Exists(savePath))
        {
            return new MissingItemsResult(null, $"{title} has no save yet. Play it and save in the game first.");
        }

        try
        {
            var bytes = File.ReadAllBytes(savePath);
            var sav = loadSave is not null ? loadSave(bytes) : SaveUtil.TryGetSaveFile(bytes, out var found) ? found : null;
            if (sav is null)
            {
                return new MissingItemsResult(null, "The save could not be read.");
            }

            return From(sav) is { } list
                ? new MissingItemsResult(list, "")
                : new MissingItemsResult(null, "Tallgrass has a checklist for Red, Blue, Yellow, Gold, Silver, Crystal, Ruby, Sapphire, Emerald, FireRed and LeafGreen only.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new MissingItemsResult(null, $"The save could not be opened ({ex.Message}).");
        }
    }

    private static GameTable? Find(GameVersion version)
    {
        var key = version.ToString();
        return Embedded.Value.FirstOrDefault(g => g.Versions.Contains(key, StringComparer.Ordinal));
    }

    private static List<GameTable> Load()
    {
        var asm = typeof(MissingItems).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith(".missing-items.json", StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        using var doc = JsonDocument.Parse(reader.ReadToEnd());
        return doc.RootElement.GetProperty("games").EnumerateArray().Select(g =>
        {
            var versions = g.GetProperty("versions").EnumerateArray().Select(v => v.GetString()!).ToList();
            var names = ItemNames(versions[0]);
            var entries = new List<Entry>();
            foreach (var (kind, prop) in new[] { ("TM", "tms"), ("HM", "hms") })
            {
                foreach (var e in g.GetProperty(prop).EnumerateArray())
                {
                    entries.Add(new Entry(
                        kind,
                        $"{kind}{e.GetProperty("n").GetInt32():00} {e.GetProperty("move").GetString()}",
                        [e.GetProperty("id").GetInt32()],
                        e.TryGetProperty("missable", out var m) ? m.GetString() : null));
                }
            }

            foreach (var k in g.GetProperty("keys").EnumerateArray())
            {
                var ids = k.GetProperty("ids").EnumerateArray().Select(i => i.GetInt32()).ToArray();
                var parts = ids.Select(i => names[i].TrimEnd('*')).ToList();
                entries.Add(new Entry("Key item", parts.Count == 1 ? parts[0] : string.Join(" or ", parts), ids, null));
            }

            return new GameTable(g.GetProperty("id").GetString()!, g.GetProperty("name").GetString()!, versions, entries);
        }).ToList();
    }

    /// <summary>The game's own item names (Gen 1-3 number items differently from the modern list).</summary>
    private static string[] ItemNames(string version)
    {
        var v = Enum.Parse<GameVersion>(version);
        var context = v switch
        {
            GameVersion.RD or GameVersion.BU or GameVersion.GN or GameVersion.RB or GameVersion.YW => EntityContext.Gen1,
            GameVersion.GD or GameVersion.SI or GameVersion.GS or GameVersion.C => EntityContext.Gen2,
            _ => EntityContext.Gen3,
        };
        return GameInfo.Strings.GetItemStrings(context, v);
    }
}
