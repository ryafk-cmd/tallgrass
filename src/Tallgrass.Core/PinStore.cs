namespace Tallgrass.Core;

/// <summary>Task V119-2: the games Ryan pinned (the file's own key list, never inside a save).</summary>
public sealed class PinState
{
    public List<string> Pinned { get; set; } = [];

    /// <summary>Task V119-3: the shelves live in the same file (<see cref="ShelfStore"/>).</summary>
    public List<OwnShelf> Shelves { get; set; } = [];
}

/// <summary>Pinned games as Shelves.json in the library root, so <see cref="LibraryBackup"/> and a library move carry it. A
/// game is keyed like its milestones and settings: <see cref="MilestoneStore.KeyFor"/> of its library file.</summary>
public sealed class PinStore(string libraryRoot)
{
    public const string FileName = "Shelves.json";

    private readonly MilestoneStore keys = new(libraryRoot);

    public string FilePath { get; } = Path.Combine(libraryRoot, FileName);

    public string GameIdOf(LibraryEntry entry) => keys.KeyFor(Path.Combine(libraryRoot, entry.LibraryFileName));

    public IReadOnlyList<string> Read(Action<string>? onQuarantined = null) => ReadState(onQuarantined).Pinned;

    /// <summary>The whole file (pins and shelves), so a pin change never drops the shelves (V119-3) and the reverse.</summary>
    internal PinState ReadState(Action<string>? onQuarantined = null) =>
        (File.Exists(FilePath) ? ManifestRecovery.ReadOrQuarantine<PinState?>(FilePath, null, onQuarantined) : null) ?? new PinState();

    internal void WriteState(PinState state)
    {
        Directory.CreateDirectory(libraryRoot);
        VersionedJson.Write(FilePath, state);
    }

    public bool IsPinned(LibraryEntry entry) => IsPinned(Read(), entry);

    public bool IsPinned(IReadOnlyList<string> pinned, LibraryEntry entry) =>
        pinned.Contains(GameIdOf(entry), StringComparer.OrdinalIgnoreCase);

    /// <summary>Pins or unpins one game and returns whether it is pinned now.</summary>
    public bool Toggle(LibraryEntry entry)
    {
        var state = ReadState();
        var pinned = state.Pinned;
        var id = GameIdOf(entry);
        var at = pinned.FindIndex(p => string.Equals(p, id, StringComparison.OrdinalIgnoreCase));
        if (at >= 0)
        {
            pinned.RemoveAt(at);
        }
        else
        {
            pinned.Add(id);
        }

        WriteState(state);
        return at < 0;
    }

    /// <summary>The pinned games in the order they were pinned, skipping any no longer in the library.</summary>
    public IReadOnlyList<LibraryEntry> PinnedEntries(IReadOnlyList<LibraryEntry> entries)
    {
        var pinned = Read();
        var byId = entries.GroupBy(GameIdOf, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        return [.. pinned.Where(byId.ContainsKey).Select(id => byId[id])];
    }
}
