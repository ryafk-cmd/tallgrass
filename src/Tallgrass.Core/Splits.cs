using System.Globalization;

namespace Tallgrass.Core;

/// <summary>Task V110-3: the speedrun splits' on/off setting, stepped from the pause menu and remembered in player-settings.json. Off until the player turns it on.</summary>
public sealed class SplitsSetting(bool on = false)
{
    public bool On { get; private set; } = on;

    public void Toggle() => On = !On;

    public string Label => On ? "On" : "Off";
}

/// <summary>One split of a game: a badge bit, the first Pokémon, or the Hall of Fame map (Final). Exactly one trigger is set.</summary>
public sealed record SplitDef(string Id, string Title, int BadgeBit = -1, string? MapId = null, bool Starter = false, bool Final = false);

/// <summary>The split list per live game id (the same ids as the live reader: pokered, pokeemerald, ...). Games without a live reader
/// (Platinum and the other DS games) and unknown ids have none.</summary>
public static class SpeedrunSplits
{
    private static readonly string[] KantoBadges = ["Boulder", "Cascade", "Thunder", "Rainbow", "Soul", "Marsh", "Volcano", "Earth"];
    private static readonly string[] JohtoBadges = ["Zephyr", "Hive", "Plain", "Fog", "Storm", "Mineral", "Glacier", "Rising"];
    private static readonly string[] HoennBadges = ["Stone", "Knuckle", "Dynamo", "Heat", "Balance", "Feather", "Mind", "Rain"];

    public static IReadOnlyList<SplitDef>? For(string? gameId) => gameId switch
    {
        "pokered" or "pokeyellow" => Build(KantoBadges, "0:118", johtoKantoExtra: false),
        "pokegold" or "pokecrystal" => Build(JohtoBadges, "16:8", johtoKantoExtra: true),
        "pokeruby" or "pokeemerald" => Build(HoennBadges, "16:11", johtoKantoExtra: false),
        "pokefirered" => Build(KantoBadges, "1:80", johtoKantoExtra: false),
        _ => null,
    };

    /// <summary>The Hall of Fame split of a game, or null.</summary>
    public static SplitDef? FinalOf(string? gameId) => For(gameId)?.FirstOrDefault(d => d.Final);

    private static List<SplitDef> Build(string[] badges, string hallOfFameMap, bool johtoKantoExtra)
    {
        var list = new List<SplitDef> { new("starter", "First Pokémon", Starter: true) };
        for (var i = 0; i < 8; i++)
        {
            list.Add(new SplitDef($"badge{i + 1}", badges[i] + " Badge", BadgeBit: i));
        }

        list.Add(new SplitDef("hall-of-fame", "Hall of Fame", MapId: hallOfFameMap, Final: true));
        if (johtoKantoExtra)
        {
            // Gen 2: the Kanto badges (bits 8-15) come after the Johto League.
            for (var i = 0; i < 8; i++)
            {
                list.Add(new SplitDef($"kanto{i + 1}", KantoBadges[i] + " Badge", BadgeBit: 8 + i));
            }
        }

        return list;
    }
}

/// <summary>The time of one split in one run. Seconds is null when the split was already true when the run began (carried).</summary>
public sealed class SplitTime
{
    public string Id { get; set; } = "";
    public double? Seconds { get; set; }
}

/// <summary>One run of a game: started when the live reader first saw it (or after a reset), complete once the Final split fired.</summary>
public sealed class SplitRunRecord
{
    public DateTimeOffset Started { get; set; }
    public bool Complete { get; set; }
    public double? TotalSeconds { get; set; }
    public List<SplitTime> Times { get; set; } = [];

    public bool HasTimed => Times.Any(t => t.Seconds is not null);

    public SplitTime? Find(string id) => Times.FirstOrDefault(t => t.Id == id);
}

/// <summary>All saved runs of one game (newest last, at most <see cref="SplitsGameState.MaxRuns"/>).</summary>
public sealed class SplitsGameState
{
    public const int MaxRuns = 30;

    public string GameId { get; set; } = "";
    public List<SplitRunRecord> Runs { get; set; } = [];
}

/// <summary>Reads and writes each game's split runs as JSON under the library's splits folder (never inside a save or game memory).</summary>
public sealed class SplitsStore(string libraryRoot)
{
    public const string FolderName = "splits";

    private readonly MilestoneStore keys = new(libraryRoot);

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    public string KeyFor(string romPath) => keys.KeyFor(romPath);

    public string PathFor(string gameId)
    {
        var safe = new string([.. gameId.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        return Path.Combine(FolderPath, (safe.Length == 0 ? "game" : safe) + ".json");
    }

    /// <summary>The saved runs of the game (a damaged file is moved aside and reads as none).</summary>
    public SplitsGameState Read(string gameId, Action<string>? onQuarantined = null)
    {
        var path = PathFor(gameId);
        var state = File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<SplitsGameState?>(path, null, onQuarantined) : null;
        return state ?? new SplitsGameState { GameId = gameId };
    }

    public void Save(SplitsGameState state)
    {
        if (state.Runs.Count > SplitsGameState.MaxRuns)
        {
            state.Runs.RemoveRange(0, state.Runs.Count - SplitsGameState.MaxRuns);
        }

        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(PathFor(state.GameId), state);
    }
}

/// <summary>
/// Watches the live reader and times the splits of the current run on the emulated clock. The first observation starts a run at that
/// moment; splits already true then are carried (no time). A party that goes from some Pokémon to none on two reads in a row (soft reset
/// or a new game) ends the run and starts another. Each split fires once per run, in any order; the Final split completes the run and
/// freezes its total. A split that fires within <see cref="LoadWindowSeconds"/> of the run start is a save loading (the game's memory
/// reads empty until CONTINUE finishes), so it counts as carried, never as a time.
/// </summary>
public sealed class SplitRunTracker(IReadOnlyList<SplitDef> defs)
{
    public const double LoadWindowSeconds = 20;
    public const double LoadSettleSeconds = 3;

    private double runStartSeconds;
    private int emptyReads;
    private double loadUntilSeconds = double.MinValue;
    private bool sawParty;

    public SplitRunRecord? Current { get; private set; }

    /// <summary>The run clock at the given emulated time (frozen once the run is complete).</summary>
    public double ElapsedAt(double nowSeconds) => Current is null ? 0 : Current.TotalSeconds ?? Math.Max(0, nowSeconds - runStartSeconds);

    /// <summary>Feed one live read; true when something changed that is worth saving (a split fired or a new run began).</summary>
    public bool Observe(double nowSeconds, LiveSnapshot snapshot)
        => Observe(nowSeconds, snapshot.Party.Count, snapshot.BadgeBits, $"{snapshot.MapGroup}:{snapshot.MapNumber}");

    public bool Observe(double nowSeconds, int partyCount, int badgeBits, string mapId)
    {
        var changed = false;
        if (Current is not null && sawParty && partyCount == 0 && ++emptyReads >= 2)
        {
            Current = null;
            sawParty = false;
            emptyReads = 0;
            loadUntilSeconds = double.MinValue;
            changed = true;
        }

        if (partyCount > 0)
        {
            emptyReads = 0;
            sawParty = true;
        }
        else if (Current is not null && !sawParty)
        {
            emptyReads = 0;
        }

        if (Current is null)
        {
            Current = new SplitRunRecord { Started = DateTimeOffset.Now };
            runStartSeconds = nowSeconds;
            changed = true;
        }

        if (Current.Complete)
        {
            return changed;
        }

        // A save load (CONTINUE, a soft reset into a save) turns several splits true in one read, or hands over a party of more than
        // one with the starter; a real play never does either (V110-3 real check: CONTINUE on Red timed two carried badges at 30.9 s).
        var fresh = defs.Where(d => Current.Find(d.Id) is null && IsTrue(d, partyCount, badgeBits, mapId)).ToList();
        // The load fills badges and party over a few reads (real check: badge at 31.1 s, party 0.1 s later), so a non-starter split
        // with an empty party also means a load, and a load opens a short window in which every fire counts as carried.
        var loaded = fresh.Count > 0 && (fresh.Count >= 2 || nowSeconds <= loadUntilSeconds || partyCount > 1 && fresh[0].Starter || partyCount == 0 && !fresh[0].Starter);
        if (loaded)
        {
            loadUntilSeconds = nowSeconds + LoadSettleSeconds;
            if (!Current.HasTimed)
            {
                runStartSeconds = nowSeconds;
            }
        }

        var sinceStart = nowSeconds - runStartSeconds;
        foreach (var def in fresh)
        {
            var carried = loaded || sinceStart <= LoadWindowSeconds;
            Current.Times.Add(new SplitTime { Id = def.Id, Seconds = carried ? null : sinceStart });
            changed = true;
            if (def.Final && !carried)
            {
                Current.Complete = true;
                Current.TotalSeconds = sinceStart;
                break;
            }
        }

        return changed;
    }

    /// <summary>Put the current run into the saved state once it has a timed split (and keep it there, same object, on later calls).</summary>
    public void ApplyTo(SplitsGameState state)
    {
        if (Current is { HasTimed: true } run && !state.Runs.Contains(run))
        {
            state.Runs.Add(run);
        }

        if (state.Runs.Count > SplitsGameState.MaxRuns)
        {
            state.Runs.RemoveRange(0, state.Runs.Count - SplitsGameState.MaxRuns);
        }
    }

    private static bool IsTrue(SplitDef def, int partyCount, int badgeBits, string mapId)
        => def.Starter ? partyCount > 0
            : def.BadgeBit >= 0 ? (badgeBits >> def.BadgeBit & 1) == 1
            : def.MapId is not null && def.MapId == mapId;
}

/// <summary>Task V110-4: the earlier run the current run races: the fastest complete run, else the newest run with a timed split. Never the current run itself.</summary>
public sealed class SplitGhost(SplitRunRecord run, string label)
{
    public SplitRunRecord Run { get; } = run;

    /// <summary>"best" or "last".</summary>
    public string Label { get; } = label;

    /// <summary>The ghost's time at a split, or null when it did not time that one (carried or never reached).</summary>
    public double? TimeOf(string splitId) => Run.Find(splitId)?.Seconds;

    public static SplitGhost? Pick(SplitsGameState? state, SplitRunRecord? current)
    {
        if (state is null)
        {
            return null;
        }

        var others = state.Runs.Where(r => !ReferenceEquals(r, current) && r.HasTimed).ToList();
        var best = others.Where(r => r is { Complete: true, TotalSeconds: not null }).OrderBy(r => r.TotalSeconds).FirstOrDefault();
        if (best is not null)
        {
            return new SplitGhost(best, "best");
        }

        return others.Count == 0 ? null : new SplitGhost(others[^1], "last");
    }
}

public enum SplitLineKind { Done, Carried, Next, Todo }

public sealed record SplitLine(string Text, SplitLineKind Kind);

/// <summary>The text the splits overlay draws.</summary>
public static class SplitsPanelModel
{
    public const int Rows = 6;

    /// <summary>"12:34.5", or "1:02:03" from one hour on.</summary>
    public static string Format(double seconds)
    {
        var s = Math.Max(0, seconds);
        var total = (long)s;
        var h = total / 3600;
        var m = total % 3600 / 60;
        var sec = total % 60;
        if (h > 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{h}:{m:00}:{sec:00}");
        }

        var tenth = (int)((s - total) * 10);
        return string.Create(CultureInfo.InvariantCulture, $"{m}:{sec:00}.{tenth}");
    }

    public static string Header(double elapsedSeconds, bool complete) => (complete ? "Done " : "Splits ") + Format(elapsedSeconds);

    /// <summary>Task V110-4: the header with the ghost's name when a run is being raced ("Splits 1:05.0 vs best").</summary>
    public static string Header(double elapsedSeconds, bool complete, SplitGhost? ghost)
        => Header(elapsedSeconds, complete) + (ghost is null ? "" : " vs " + ghost.Label);

    /// <summary>"+0:05.3" when behind the ghost, "-0:12.0" when ahead, "+0:00.0" on a tie.</summary>
    public static string FormatDelta(double deltaSeconds)
    {
        var rounded = Math.Round(deltaSeconds, 1);
        // Format truncates to a tenth, so nudge the rounded value past float error (5.3 is 5.2999...).
        return (rounded < 0 ? "-" : "+") + Format(Math.Abs(rounded) + 0.01);
    }

    /// <summary>Up to <see cref="Rows"/> rows around the first split not done yet.</summary>
    public static IReadOnlyList<SplitLine> Lines(IReadOnlyList<SplitDef> defs, SplitRunRecord? run) => Lines(defs, run, null);

    /// <summary>The rows with the ghost race: a finished split shows how far ahead (-) or behind (+) the ghost it was, the next split shows the ghost's time in brackets.</summary>
    public static IReadOnlyList<SplitLine> Lines(IReadOnlyList<SplitDef> defs, SplitRunRecord? run, SplitGhost? ghost)
    {
        var first = defs.Count;
        for (var i = 0; i < defs.Count; i++)
        {
            if (run?.Find(defs[i].Id) is null)
            {
                first = i;
                break;
            }
        }

        var start = Math.Clamp(first - 2, 0, Math.Max(0, defs.Count - Rows));
        var end = Math.Min(defs.Count, start + Rows);
        var lines = new List<SplitLine>();
        for (var i = start; i < end; i++)
        {
            var time = run?.Find(defs[i].Id);
            var ghostTime = ghost?.TimeOf(defs[i].Id);
            lines.Add(time switch
            {
                { Seconds: { } t } => new SplitLine($"{defs[i].Title} {Format(t)}" + (ghostTime is { } g ? " " + FormatDelta(t - g) : ""), SplitLineKind.Done),
                not null => new SplitLine($"{defs[i].Title} had", SplitLineKind.Carried),
                _ => new SplitLine(defs[i].Title + (i == first && ghostTime is { } g ? $" ({Format(g)})" : ""), i == first ? SplitLineKind.Next : SplitLineKind.Todo),
            });
        }

        return lines;
    }
}
