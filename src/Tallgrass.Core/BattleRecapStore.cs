using System.Globalization;

namespace Tallgrass.Core;

/// <summary>One saved battle line (task V136-5). Fainted is party members down at the end (PartySize minus Standing), for the faint note.</summary>
public sealed class BattleRecapEntry
{
    public string At { get; set; } = "";
    public string Text { get; set; } = "";
    public int Fainted { get; set; }
    public string Outcome { get; set; } = "";
}

/// <summary>A game's saved battle lines. Title is copied in at play time so the Journal still names a game whose ROM has left the library.</summary>
public sealed class BattleRecapGameState
{
    public string GameId { get; set; } = "";
    public string Title { get; set; } = "";
    public List<BattleRecapEntry> Entries { get; set; } = [];
}

/// <summary>Task V136-5: each game's battle lines as JSON under the library's battle-recaps folder (never inside a save), newest last,
/// at most <see cref="MaxEntries"/> per game. The folder is listed in <see cref="LibraryBackup.TallgrassDataFolders"/>.</summary>
public sealed class BattleRecapStore(string libraryRoot)
{
    public const string FolderName = "battle-recaps";

    public const int MaxEntries = 100;

    private readonly MilestoneStore keys = new(libraryRoot);

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    public string KeyFor(string romPath) => keys.KeyFor(romPath);

    public string PathFor(string gameId)
    {
        var safe = new string([.. gameId.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        return Path.Combine(FolderPath, (safe.Length == 0 ? "game" : safe) + ".json");
    }

    public BattleRecapGameState Read(string gameId, Action<string>? onQuarantined = null)
    {
        var path = PathFor(gameId);
        var state = File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<BattleRecapGameState?>(path, null, onQuarantined) : null;
        return state ?? new BattleRecapGameState { GameId = gameId };
    }

    /// <summary>Every game that has a file (a missing or unreadable file is skipped, never fatal).</summary>
    public IReadOnlyList<BattleRecapGameState> ReadAll(Action<string>? onQuarantined = null)
    {
        if (!Directory.Exists(FolderPath))
        {
            return [];
        }

        var all = new List<BattleRecapGameState>();
        foreach (var file in Directory.EnumerateFiles(FolderPath, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (ManifestRecovery.ReadOrQuarantine<BattleRecapGameState?>(file, null, onQuarantined) is { } state)
                {
                    all.Add(state);
                }
            }
            catch (IOException)
            {
            }
        }

        return all;
    }

    /// <summary>Appends the recap's line and keeps the newest <see cref="MaxEntries"/>. Returns false (and logs) when the write fails:
    /// a locked file or full disk never stops the game.</summary>
    public bool Add(string romPath, string title, BattleRecap recap, DateTimeOffset now, Action<string>? log = null)
    {
        try
        {
            var state = Read(KeyFor(romPath), log);
            state.Title = title;
            state.Entries.Add(new BattleRecapEntry
            {
                At = now.ToString("o", CultureInfo.InvariantCulture),
                Text = recap.Summary(),
                Fainted = Math.Max(0, recap.PartySize - recap.Standing),
                Outcome = recap.Outcome.ToString(),
            });
            if (state.Entries.Count > MaxEntries)
            {
                state.Entries.RemoveRange(0, state.Entries.Count - MaxEntries);
            }

            Directory.CreateDirectory(FolderPath);
            VersionedJson.Write(PathFor(state.GameId), state);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            log?.Invoke("battle recap not saved: " + e.Message);
            return false;
        }
    }
}
