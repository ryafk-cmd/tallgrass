using System.Text.Json.Serialization;

namespace Tallgrass.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WatchFormat
{
    Hex,
    Number,
    PlusMinus,
}

/// <summary>Task V136-2: one watched RAM value: a label, a system address, a width of 1, 2 or 4 bytes (little-endian) and how to show it.</summary>
public sealed class WatchEntry
{
    public Guid Id { get; set; }

    public string Label { get; set; } = "";

    public uint Address { get; set; }

    public int Size { get; set; } = 1;

    public WatchFormat Format { get; set; } = WatchFormat.Hex;
}

/// <summary>The JSON file of one game's watch list.</summary>
public sealed class MemoryWatchFile
{
    public List<WatchEntry> Entries { get; set; } = [];
}

/// <summary>Task V136-2: which addresses a watch may name for a system. Only the RAM the Player can actually read through
/// LibretroGameMemory (knowledge/libretro.md "Live RAM reads"): Game Boy and Color 0x0000-0xFFFF, GBA EWRAM and IWRAM, DS main RAM.
/// Null for 3DS and unknown systems (no memory is read for them).</summary>
public static class MemoryWatchSupport
{
    public const string UnsupportedReason = "This system's core does not share its memory with Tallgrass, so there is nothing to watch.";

    public static IReadOnlyList<(uint Start, uint Length)>? RangesFor(GameSystem system) => system switch
    {
        GameSystem.GameBoy or GameSystem.GameBoyColor => [(0x0000, 0x10000)],
        GameSystem.GameBoyAdvance => [(0x02000000, 0x40000), (0x03000000, 0x8000)],
        GameSystem.NintendoDS => [(0x02000000, 0x400000)],
        _ => null,
    };

    /// <summary>The one plain line the Add dialog shows for a bad row, or null when the row can be saved.</summary>
    public static string? Problem(GameSystem system, uint address, int size, string? label, int existingCount)
    {
        if (RangesFor(system) is not { } ranges)
        {
            return UnsupportedReason;
        }

        if (existingCount >= MemoryWatchStore.MaxEntries)
        {
            return $"A game can watch up to {MemoryWatchStore.MaxEntries} values. Remove one to add more.";
        }

        var trimmed = (label ?? "").Trim();
        if (trimmed.Length == 0)
        {
            return "Give the value a name.";
        }

        if (trimmed.Length > MemoryWatchStore.MaxLabelLength)
        {
            return $"Use {MemoryWatchStore.MaxLabelLength} characters or fewer.";
        }

        if (size is not (1 or 2 or 4))
        {
            return "A value is 1, 2 or 4 bytes wide.";
        }

        var end = (ulong)address + (uint)size;
        return ranges.Any(r => address >= r.Start && end <= (ulong)r.Start + r.Length)
            ? null
            : "That address is outside the memory this game exposes.";
    }

    /// <summary>Reads an address typed as hex: "C0A4", "0xC0A4" or "$C0A4" (spaces ignored). False for empty text, a non-hex character or more than 8 digits.</summary>
    public static bool TryParseAddress(string? text, out uint address)
    {
        address = 0;
        var t = (text ?? "").Trim().Replace(" ", "", StringComparison.Ordinal);
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            t = t[2..];
        }
        else if (t.StartsWith('$'))
        {
            t = t[1..];
        }

        return t.Length is >= 1 and <= 8
            && uint.TryParse(t, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out address);
    }

    /// <summary>An address as the card and the panel show it: 4 hex digits up to 0xFFFF, otherwise 8.</summary>
    public static string FormatAddress(uint address) =>
        "0x" + address.ToString(address <= 0xFFFF ? "X4" : "X8", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Task V136-3: what the WATCH tab says when there are no rows to draw. Null when it has rows to show.</summary>
public static class MemoryWatchPanel
{
    public const string EmptyTitle = "Nothing watched yet";
    public const string EmptyHint = "Add addresses on this game's page in Tallgrass.";
    public const string WaitingTitle = "Waiting for game data";
    public const string WaitingHint = "The game's memory is not readable yet.";

    /// <summary>The (title, hint) to show instead of rows: an empty list, or a list where no row can be read (core not ready, or a state load).</summary>
    public static (string Title, string Hint)? Message(IReadOnlyList<WatchEntry> entries, IReadOnlyList<WatchReading>? readings)
    {
        if (entries.Count == 0)
        {
            return (EmptyTitle, EmptyHint);
        }

        return readings is null || readings.All(r => r.Value is null) ? (WaitingTitle, WaitingHint) : null;
    }
}

/// <summary>Task V136-2: a game's watch list, one JSON file per game under the library's memory-watch folder (same key and safe name as
/// <see cref="GameNotesStore"/>, so a hack and its base game never share a file). An Advanced feature: nothing calls this for a Classic
/// player. Corrupt files are moved aside and read as empty; saves go through <see cref="VersionedJson"/>.</summary>
public sealed class MemoryWatchStore(string libraryRoot)
{
    public const string FolderName = "memory-watch";
    public const int MaxEntries = 8;
    public const int MaxLabelLength = 40;

    private readonly MilestoneStore keys = new(libraryRoot);

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    public string PathFor(string romPath) => Path.Combine(FolderPath, GameSettingsStore.SafeFileName(keys.KeyFor(romPath)));

    /// <summary>The list in the order it was added. Empty for a game with no file or a corrupt one (which is moved aside, <paramref name="onQuarantined"/> says where).</summary>
    public IReadOnlyList<WatchEntry> Read(string romPath, Action<string>? onQuarantined = null) =>
        [.. ReadFile(romPath, onQuarantined).Entries];

    /// <summary>Adds a row. Throws ArgumentException with the plain line from <see cref="MemoryWatchSupport.Problem"/> for a bad row.</summary>
    public WatchEntry Add(string romPath, GameSystem system, string label, uint address, int size, WatchFormat format, Action<string>? onQuarantined = null)
    {
        var file = ReadFile(romPath, onQuarantined);
        if (MemoryWatchSupport.Problem(system, address, size, label, file.Entries.Count) is { } problem)
        {
            throw new ArgumentException(problem);
        }

        var entry = new WatchEntry { Id = Guid.NewGuid(), Label = label.Trim(), Address = address, Size = size, Format = format };
        file.Entries.Add(entry);
        Save(romPath, file);
        return entry;
    }

    /// <summary>Renames a row (the label is the only thing that can change; to watch another address, remove and add). False when it no longer exists.</summary>
    public bool Rename(string romPath, Guid id, string label, Action<string>? onQuarantined = null)
    {
        var file = ReadFile(romPath, onQuarantined);
        if (file.Entries.FirstOrDefault(e => e.Id == id) is not { } entry)
        {
            return false;
        }

        var trimmed = (label ?? "").Trim();
        if (trimmed.Length is 0 or > MaxLabelLength)
        {
            throw new ArgumentException(trimmed.Length == 0 ? "Give the value a name." : $"Use {MaxLabelLength} characters or fewer.");
        }

        entry.Label = trimmed;
        Save(romPath, file);
        return true;
    }

    public bool Remove(string romPath, Guid id, Action<string>? onQuarantined = null)
    {
        var file = ReadFile(romPath, onQuarantined);
        if (file.Entries.RemoveAll(e => e.Id == id) == 0)
        {
            return false;
        }

        Save(romPath, file);
        return true;
    }

    private MemoryWatchFile ReadFile(string romPath, Action<string>? onQuarantined)
    {
        var path = PathFor(romPath);
        return (File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<MemoryWatchFile?>(path, null, onQuarantined) : null) ?? new MemoryWatchFile();
    }

    private void Save(string romPath, MemoryWatchFile file)
    {
        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(PathFor(romPath), file);
    }
}

/// <summary>One row of the live watch list: the current value (null when the address could not be read) as text, and whether it changed lately.</summary>
public sealed record WatchReading(WatchEntry Entry, long? Value, string Text, bool Changed, double Strength);

/// <summary>Task V136-2: the live side of the watch list. Read-only by construction: it is handed an <see cref="IReadOnlyGameMemory"/> and
/// never anything that can write. The first read of a row is a baseline, never a change; a row that stops being readable and comes back
/// starts over with a new baseline (a core reload must not flash every row). After a change a row stays flagged for
/// <see cref="DecayReads"/> further reads, its <see cref="WatchReading.Strength"/> falling from 1 to 0 in equal steps.</summary>
public sealed class MemoryWatcher(IReadOnlyList<WatchEntry> entries)
{
    public const int DecayReads = 6;

    private readonly long?[] last = new long?[entries.Count];
    private readonly int[] ticksLeft = new int[entries.Count];

    public IReadOnlyList<WatchReading> Update(IReadOnlyGameMemory memory)
    {
        ArgumentNullException.ThrowIfNull(memory);
        var readings = new WatchReading[entries.Count];
        Span<byte> buffer = stackalloc byte[4];
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var size = entry.Size is 1 or 2 or 4 ? entry.Size : 1;
            long? value = null;
            if (memory.TryRead(entry.Address, buffer[..size]))
            {
                uint raw = 0;
                for (var b = size - 1; b >= 0; b--)
                {
                    raw = (raw << 8) | buffer[b];
                }

                value = entry.Format == WatchFormat.PlusMinus ? SignExtend(raw, size) : raw;
            }

            if (value is null)
            {
                last[i] = null;
                ticksLeft[i] = 0;
            }
            else if (last[i] is { } before && before != value)
            {
                ticksLeft[i] = DecayReads;
            }
            else if (ticksLeft[i] > 0)
            {
                ticksLeft[i]--;
            }

            last[i] = value;
            readings[i] = new WatchReading(entry, value, Format(entry, value), ticksLeft[i] > 0, ticksLeft[i] / (double)DecayReads);
        }

        return readings;
    }

    public static string Format(WatchEntry entry, long? value)
    {
        if (value is not { } v)
        {
            return "--";
        }

        return entry.Format == WatchFormat.Hex
            ? "0x" + ((uint)v).ToString("X" + (entry.Size * 2), System.Globalization.CultureInfo.InvariantCulture)
            : v.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static long SignExtend(uint raw, int size) => size switch
    {
        1 => (sbyte)raw,
        2 => (short)raw,
        _ => (int)raw,
    };
}
