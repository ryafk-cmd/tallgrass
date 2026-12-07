using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One Pokemon as the compare sees it. <see cref="Key"/> tells the same Pokemon apart across two saves (trainer id,
/// OT, and the personality value, or the DVs before Gen 3; not the species, so an evolution is a change); species, level, name,
/// held item and moves are what may differ between copies.
/// <see cref="HeldItem"/> is null where the game has no held items (Gen 1).</summary>
public sealed record CompareMon(string Key, int Species, string Name, string Nickname, int Level, string? HeldItem, IReadOnlyList<string> Moves);

/// <summary>An item pouch entry: how many of one item the bag holds.</summary>
public sealed record CompareItem(string Name, int Count);

/// <summary>Task V121-5: what the compare needs from one save. Badge and held-item fields are null where the format does not store them.
/// Built by <see cref="SaveCompare.Snapshot"/> from a loaded PKHeX save; the diff itself is a pure function over two snapshots.</summary>
public sealed record SaveSnapshot(
    int Generation, string TrainerName, long Money, TimeSpan PlayTime, int? BadgeCount, int DexCaught, int DexSeen,
    IReadOnlyList<CompareMon> Pokemon, IReadOnlyList<CompareItem> Items);

/// <summary>One Pokemon whose data changed between the two saves, with a plain line for each change ("Lv 12 to 14").</summary>
public sealed record CompareChange(string Name, IReadOnlyList<string> Lines);

/// <summary>One item whose count changed (<see cref="From"/> 0 = new in the bag, <see cref="To"/> 0 = gone from it).</summary>
public sealed record CompareItemChange(string Name, int From, int To);

/// <summary>One number that moved between the saves; a null side means the format does not store it ("not stored in this game").</summary>
public sealed record CompareValue<T>(T? From, T? To) where T : struct
{
    public bool Stored => From is not null && To is not null;

    public bool Changed => Stored && !EqualityComparer<T>.Default.Equals(From!.Value, To!.Value);
}

/// <summary>Task V121-5: the result of comparing an older save with a newer one. "Gone" cannot say whether a Pokemon was released or
/// traded away: a save does not record that.</summary>
public sealed record SaveCompareDiff(
    IReadOnlyList<CompareMon> Added, IReadOnlyList<CompareMon> Gone, IReadOnlyList<CompareChange> Changed,
    IReadOnlyList<CompareItemChange> Items,
    CompareValue<TimeSpan> PlayTime, CompareValue<int> Badges, CompareValue<int> DexCaught, CompareValue<long> Money,
    string? TrainerFrom, string? TrainerTo)
{
    /// <summary>True when nothing differs: two copies of the same save.</summary>
    public bool IsEmpty => Added.Count == 0 && Gone.Count == 0 && Changed.Count == 0 && Items.Count == 0
        && !PlayTime.Changed && !Badges.Changed && !DexCaught.Changed && !Money.Changed && TrainerFrom == TrainerTo;
}

/// <summary>Task V121-5: save compare. Pick two copies of one game's save (from its save history) and see what moved between them.
/// Read-only: it works on bytes it was handed and never writes a save. Both saves must be the same kind of save; comparing different
/// games is out of scope (the page only lists the versions one game made).</summary>
public static class SaveCompare
{
    /// <summary>Reads a snapshot from raw save bytes (a clone is parsed so the caller's bytes are never touched). Null when PKHeX
    /// cannot read the file.</summary>
    public static SaveSnapshot? Snapshot(byte[] data, Func<byte[], SaveFile?>? loadSave = null)
    {
        try
        {
            var copy = (byte[])data.Clone();
            var sav = loadSave is not null ? loadSave(copy) : SaveUtil.TryGetSaveFile(copy, out var found) ? found : null;
            return sav is null ? null : Snapshot(sav);
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or NullReferenceException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Reads a snapshot from a save PKHeX already loaded; null for a save too damaged to read.</summary>
    public static SaveSnapshot? Snapshot(SaveFile sav)
    {
        var card = TrainerCardReader.Read(sav);
        if (card is null)
        {
            return null;
        }

        try
        {
            var strings = GameInfo.Strings;
            var mons = new List<CompareMon>();
            foreach (var pk in sav.PartyData.Concat(sav.BoxData))
            {
                if (pk.Species != 0)
                {
                    mons.Add(MonOf(pk, strings));
                }
            }

            return new SaveSnapshot(card.Generation, card.TrainerName, card.Money, card.PlayTime, card.BadgeCount, card.DexCaught, card.DexSeen,
                mons, ItemsOf(sav, strings.GetItemStrings(sav.Context, sav.Version)));
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or NullReferenceException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>What changed going from <paramref name="from"/> (older) to <paramref name="to"/> (newer). Pure; no I/O.</summary>
    public static SaveCompareDiff Diff(SaveSnapshot from, SaveSnapshot to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        var before = Group(from.Pokemon);
        var after = Group(to.Pokemon);
        var added = new List<CompareMon>();
        var gone = new List<CompareMon>();
        var changed = new List<CompareChange>();

        foreach (var (key, mons) in after)
        {
            var old = before.GetValueOrDefault(key) ?? [];
            for (var i = 0; i < mons.Count; i++)
            {
                if (i >= old.Count)
                {
                    added.Add(mons[i]);
                }
                else if (old[i].Species != mons[i].Species && mons[i].Level < old[i].Level)
                {
                    // Gen 1/2 identify a Pokemon by its DVs alone; a different species at a lower level is another Pokemon, not an evolution.
                    added.Add(mons[i]);
                    gone.Add(old[i]);
                }
                else if (Changes(old[i], mons[i]) is { Count: > 0 } lines)
                {
                    changed.Add(new CompareChange(mons[i].Nickname.Length > 0 ? mons[i].Nickname : mons[i].Name, lines));
                }
            }
        }

        foreach (var (key, mons) in before)
        {
            var now = after.GetValueOrDefault(key)?.Count ?? 0;
            gone.AddRange(mons.Skip(now));
        }

        return new SaveCompareDiff(
            Sorted(added), Sorted(gone), changed, ItemChanges(from.Items, to.Items),
            new CompareValue<TimeSpan>(from.PlayTime, to.PlayTime),
            new CompareValue<int>(from.BadgeCount, to.BadgeCount),
            new CompareValue<int>(from.DexCaught, to.DexCaught),
            new CompareValue<long>(from.Money, to.Money),
            from.TrainerName, to.TrainerName);
    }

    private static List<CompareMon> Sorted(List<CompareMon> mons) => [.. mons.OrderBy(m => m.Species).ThenBy(m => m.Level)];

    private static Dictionary<string, List<CompareMon>> Group(IReadOnlyList<CompareMon> mons) =>
        mons.GroupBy(m => m.Key).ToDictionary(g => g.Key, g => g.ToList());

    private static List<string> Changes(CompareMon a, CompareMon b)
    {
        var lines = new List<string>();
        if (a.Species != b.Species)
        {
            lines.Add($"Evolved {a.Name} to {b.Name}");
        }

        if (a.Level != b.Level)
        {
            lines.Add($"Lv {a.Level} to {b.Level}");
        }

        if (!string.Equals(a.Nickname, b.Nickname, StringComparison.Ordinal))
        {
            lines.Add($"Name {Quote(a.Nickname)} to {Quote(b.Nickname)}");
        }

        if (a.HeldItem is not null && b.HeldItem is not null && !string.Equals(a.HeldItem, b.HeldItem, StringComparison.Ordinal))
        {
            lines.Add($"Holding {Quote(a.HeldItem)} to {Quote(b.HeldItem)}");
        }

        foreach (var m in b.Moves.Except(a.Moves))
        {
            lines.Add("Learned " + m);
        }

        foreach (var m in a.Moves.Except(b.Moves))
        {
            lines.Add("Forgot " + m);
        }

        return lines;
    }

    private static string Quote(string s) => s.Length == 0 ? "none" : s;

    private static List<CompareItemChange> ItemChanges(IReadOnlyList<CompareItem> from, IReadOnlyList<CompareItem> to)
    {
        var a = Totals(from);
        var b = Totals(to);
        var names = a.Keys.Union(b.Keys, StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal);
        var list = new List<CompareItemChange>();
        foreach (var name in names)
        {
            a.TryGetValue(name, out var x);
            b.TryGetValue(name, out var y);
            if (x != y)
            {
                list.Add(new CompareItemChange(name, x, y));
            }
        }

        return list;
    }

    private static Dictionary<string, int> Totals(IReadOnlyList<CompareItem> items)
    {
        var totals = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            totals[item.Name] = totals.GetValueOrDefault(item.Name) + item.Count;
        }

        return totals;
    }

    private static CompareMon MonOf(PKM pk, GameStrings strings)
    {
        var name = pk.Species < strings.specieslist.Length ? strings.specieslist[pk.Species] : "#" + pk.Species;
        var identity = pk switch
        {
            PK1 p => "dv" + p.DV16,
            PK2 p => "dv" + p.DV16,
            _ => "pid" + pk.PID,
        };
        var key = $"{pk.TID16}/{pk.OriginalTrainerName}/{identity}";
        var nick = pk.IsNicknamed ? pk.Nickname : "";
        var heldNames = strings.GetItemStrings(pk.Context, GameVersion.Any);
        string? held = pk.Format < 2 ? null : pk.HeldItem is var h and > 0 && h < heldNames.Length ? heldNames[h] : "";
        var moves = new List<string>();
        foreach (var m in pk.Moves)
        {
            if (m != 0 && m < strings.movelist.Length)
            {
                moves.Add(strings.movelist[m]);
            }
        }

        return new CompareMon(key, pk.Species, name, nick, pk.CurrentLevel, held, moves);
    }

    /// <summary>Bag items named in the save's own generation list (Gen 1-3 number their items differently from the modern list).</summary>
    private static List<CompareItem> ItemsOf(SaveFile sav, string[] itemNames)
    {
        var items = new List<CompareItem>();
        foreach (var pouch in sav.Inventory.Pouches)
        {
            foreach (var slot in pouch.Items)
            {
                if (slot.Count > 0 && slot.Index > 0 && slot.Index < itemNames.Length)
                {
                    items.Add(new CompareItem(itemNames[slot.Index], slot.Count));
                }
            }
        }

        return items;
    }
}

/// <summary>One choice in the compare's From / To pickers: a kept copy of the save, or "Your save now" (<see cref="Version"/> null).</summary>
public sealed record CompareChoice(string Label, SaveVersion? Version, string Path);

/// <summary>Task V121-5: the files behind the compare page. Lists the copies one game's <see cref="SaveHistory"/> kept (newest first, at
/// most <see cref="SaveHistory.MaxVersions"/>) plus the live save, and reads a snapshot from any of them. Reads only.</summary>
public static class SaveCompareService
{
    public const string NowLabel = "Your save now";

    /// <summary>"Your save now" first (when the live save exists), then every kept copy, newest first, labelled by when it was kept.</summary>
    public static IReadOnlyList<CompareChoice> Versions(string historyFolder, string? liveSavePath)
    {
        var list = new List<CompareChoice>();
        if (liveSavePath is not null && File.Exists(liveSavePath))
        {
            list.Add(new CompareChoice(NowLabel, null, liveSavePath));
        }

        foreach (var v in new SaveHistory(historyFolder).ListVersions())
        {
            var path = Path.Combine(historyFolder, v.FileName);
            if (File.Exists(path))
            {
                list.Add(new CompareChoice(v.SavedAtUtc.ToLocalTime().ToString("d MMM yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture), v, path));
            }
        }

        return list;
    }

    /// <summary>The snapshot of one choice; null when the file is gone or PKHeX cannot read it.</summary>
    public static SaveSnapshot? Read(CompareChoice choice, Func<byte[], SaveFile?>? loadSave = null)
    {
        try
        {
            return File.Exists(choice.Path) ? SaveCompare.Snapshot(File.ReadAllBytes(choice.Path), loadSave) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
