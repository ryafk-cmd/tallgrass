namespace Tallgrass.Core;

/// <summary>One confirmed pairing: the catch on a route in run A and the catch on the same route in run B.</summary>
public sealed class SoulLinkPair
{
    public string RouteLabel { get; set; } = "";
    public int MonIdA { get; set; }
    public int MonIdB { get; set; }

    /// <summary>The route each catch first showed up on, kept so a pair whose run was ended and restarted (ids start at 1 again) stops matching
    /// instead of pointing at a different Pokemon. Empty (an older file) means not checked.</summary>
    public string RouteA { get; set; } = "";
    public string RouteB { get; set; } = "";

    /// <summary>The run stamp (<see cref="NuzlockeState.RunGuid"/>) when the pair was confirmed, so ending and restarting a run on the same route
    /// never falsely rematches old pairs. Empty (an older file) means not checked.</summary>
    public string RunGuidA { get; set; } = "";
    public string RunGuidB { get; set; } = "";
}

/// <summary>Task V113-6: the saved pairing of two Nuzlocke runs (<see cref="NuzlockeState.GameId"/> of each). RunA is the ordinally smaller id,
/// so the same two games always give the same file whichever order they were picked in.</summary>
public sealed class SoulLinkState
{
    public string RunA { get; set; } = "";
    public string RunB { get; set; } = "";
    public List<SoulLinkPair> Pairs { get; set; } = [];
}

/// <summary>A saved Nuzlocke run as the Soul Link page lists it.</summary>
public sealed record SoulLinkRun(string GameId, string Label, NuzlockeState State);

/// <summary>A catch the two runs share a route for but nobody has paired yet.</summary>
public sealed record SoulLinkSuggestion(string RouteLabel, NuzlockeMon MonA, NuzlockeMon MonB);

/// <summary>A linked pair where one side is gone: the other must be boxed for good.</summary>
public sealed record SoulLinkNotice(SoulLinkPair Pair, NuzlockeMon Fallen, NuzlockeMon Partner, bool FallenIsA, bool PartnerStillAlive)
{
    public string Text => PartnerStillAlive
        ? $"{Fallen.SpeciesName} fainted: box {Partner.SpeciesName} for good (linked on {Pair.RouteLabel})"
        : $"{Fallen.SpeciesName} and {Partner.SpeciesName} both gone (linked on {Pair.RouteLabel})";
}

/// <summary>Task V113-6: Soul Link as an observer of two Nuzlocke runs. Nothing here reads or edits a game or a save: it only looks at the
/// two runs' <see cref="NuzlockeState"/>s, which each run's tracker already keeps up to date, so the two runs can be played in separate
/// sessions. Pairing is never guessed: <see cref="Suggest"/> only offers, <see cref="Confirm"/> records. A mon caught straight to a box is
/// never seen by the tracker, so it can never be paired (known limit).</summary>
public static class SoulLink
{
    public const string StartRoute = "start";

    /// <summary>Whether the two runs can be linked at all: two different games, each with a run still going.</summary>
    public static string? Refusal(NuzlockeState? a, NuzlockeState? b) =>
        a is null || b is null ? "Both games need a Nuzlocke run going to be soul linked."
        : string.Equals(a.GameId, b.GameId, StringComparison.Ordinal) ? "Pick two different games."
        : !a.Active || !b.Active ? "Soul Link needs both Nuzlocke runs to be active."
        : null;

    /// <summary>A new empty pairing for two runs, in the stored order (RunA is the smaller id).</summary>
    public static SoulLinkState Create(string idOne, string idTwo) =>
        string.CompareOrdinal(idOne, idTwo) <= 0 ? new SoulLinkState { RunA = idOne, RunB = idTwo } : new SoulLinkState { RunA = idTwo, RunB = idOne };

    /// <summary>Catches that count for a pairing: not the starting party (several share the route), not a free duplicate or a rule-breaking extra.</summary>
    private static bool Pairable(NuzlockeMon m) => m.Route != StartRoute && !m.Free && !m.Extra;

    /// <summary>The catches of one run that could still be paired by hand (for the page's two pickers).</summary>
    public static IReadOnlyList<NuzlockeMon> Candidates(SoulLinkState state, NuzlockeState run, bool sideA) =>
        [.. run.Mons.Where(m => Pairable(m) && !Paired(state, sideA, m.Id))];

    /// <summary>The route as the run's game names it ("Route 101"); "Map 3.5" when the run is on a ROM hack or the game has no name table
    /// (v1.13 review S5: the page has no live map id, so it uses the one stored in the run's game id).</summary>
    public static string PlaceName(NuzlockeState? run, string route) =>
        NuzlockePanelModel.RouteName(route, run is { Hack: false } ? MapPrefix(run.GameId) : null);

    public static string MonLabel(NuzlockeMon m, NuzlockeState? run = null) =>
        $"{m.SpeciesName} Lv{m.Level} ({PlaceName(run, m.Route)}){(m.Alive ? "" : ", fainted")}";

    private static bool Paired(SoulLinkState state, bool sideA, int monId) =>
        state.Pairs.Any(p => (sideA ? p.MonIdA : p.MonIdB) == monId);

    /// <summary>For two runs of the SAME game (same map keys): each route where both runs have exactly one unpaired catch. A route with
    /// two candidates on a side is left out (ambiguous, never guessed). Different games name routes differently, so they pair by hand with
    /// <see cref="Confirm"/>.</summary>
    public static IReadOnlyList<SoulLinkSuggestion> Suggest(SoulLinkState state, NuzlockeState runA, NuzlockeState runB)
    {
        var result = new List<SoulLinkSuggestion>();
        if (MapPrefix(runA.GameId).Length == 0 || MapPrefix(runA.GameId) != MapPrefix(runB.GameId))
        {
            return result; // map keys mean different places in different games: pair those by hand
        }

        foreach (var route in runA.Mons.Where(m => Pairable(m) && !Paired(state, true, m.Id)).Select(m => m.Route).Distinct())
        {
            var left = runA.Mons.Where(m => Pairable(m) && m.Route == route && !Paired(state, true, m.Id)).ToList();
            var right = runB.Mons.Where(m => Pairable(m) && m.Route == route && !Paired(state, false, m.Id)).ToList();
            if (left.Count == 1 && right.Count == 1)
            {
                result.Add(new SoulLinkSuggestion(PlaceName(runA, route), left[0], right[0]));
            }
        }

        return result;
    }

    /// <summary>Records a pairing the person confirmed. Returns a plain reason when it cannot (an unknown mon, a mon already paired, a free or
    /// starting mon), else null.</summary>
    public static string? Confirm(SoulLinkState state, NuzlockeState runA, NuzlockeState runB, int monIdA, int monIdB, string routeLabel)
    {
        var a = runA.Mons.FirstOrDefault(m => m.Id == monIdA);
        var b = runB.Mons.FirstOrDefault(m => m.Id == monIdB);
        if (a is null || b is null)
        {
            return "One of those Pokémon is not in its run.";
        }

        if (Paired(state, true, monIdA) || Paired(state, false, monIdB))
        {
            return "One of those Pokémon is already linked.";
        }

        if (!Pairable(a) || !Pairable(b))
        {
            return "Only a route catch can be linked, not a starter, a free duplicate or a second catch on a route.";
        }

        var label = string.IsNullOrWhiteSpace(routeLabel) ? PlaceName(runA, a.Route) : routeLabel.Trim();
        state.Pairs.Add(new SoulLinkPair
        {
            RouteLabel = label,
            MonIdA = monIdA,
            MonIdB = monIdB,
            RouteA = a.Route,
            RouteB = b.Route,
            RunGuidA = runA.RunGuid,
            RunGuidB = runB.RunGuid,
        });
        return null;
    }

    /// <summary>The two catches a pair points at, or null when either is gone or is no longer the catch that was linked (same id, other route or restarted run).</summary>
    private static (NuzlockeMon A, NuzlockeMon B)? Resolve(SoulLinkPair pair, NuzlockeState runA, NuzlockeState runB)
    {
        var a = runA.Mons.FirstOrDefault(m => m.Id == pair.MonIdA);
        var b = runB.Mons.FirstOrDefault(m => m.Id == pair.MonIdB);
        if (a is null || b is null
            || (pair.RouteA.Length > 0 && a.Route != pair.RouteA)
            || (pair.RouteB.Length > 0 && b.Route != pair.RouteB)
            || (pair.RunGuidA.Length > 0 && runA.RunGuid != pair.RunGuidA)
            || (pair.RunGuidB.Length > 0 && runB.RunGuid != pair.RunGuidB))
        {
            return null;
        }

        return (a, b);
    }

    /// <summary>The part of a run id before the first dash: the live map id, equal for two copies of the same game.</summary>
    private static string MapPrefix(string gameId)
    {
        var dash = gameId.IndexOf('-');
        return dash > 0 ? gameId[..dash] : "";
    }

    /// <summary>Removes a pairing made by mistake. False when there was none.</summary>
    public static bool Unlink(SoulLinkState state, int monIdA, int monIdB) =>
        state.Pairs.RemoveAll(p => p.MonIdA == monIdA && p.MonIdB == monIdB) > 0;

    /// <summary>Every linked pair where at least one side has fainted, with what to do about the partner. Pairs whose mon vanished from a run
    /// (an ended run restarted) are skipped.</summary>
    public static IReadOnlyList<SoulLinkNotice> Notices(SoulLinkState state, NuzlockeState runA, NuzlockeState runB)
    {
        var result = new List<SoulLinkNotice>();
        foreach (var pair in state.Pairs)
        {
            if (Resolve(pair, runA, runB) is not var (a, b) || (a.Alive && b.Alive))
            {
                continue;
            }

            var fallenIsA = !a.Alive;
            result.Add(fallenIsA
                ? new SoulLinkNotice(pair, a, b, true, b.Alive)
                : new SoulLinkNotice(pair, b, a, false, a.Alive));
        }

        return result;
    }

    /// <summary>The run file ids are "&lt;live map id&gt;-&lt;rom name&gt;" (PlaySession): the part after the first dash is the game's name, shown with spaces.</summary>
    public static string RunLabel(string gameId)
    {
        var dash = gameId.IndexOf('-');
        var name = dash >= 0 && dash < gameId.Length - 1 ? gameId[(dash + 1)..] : gameId;
        return name.Replace('_', ' ').Trim();
    }

    /// <summary>Every Nuzlocke run saved in the library, by label (an unreadable file is skipped), for the page's two pickers.</summary>
    public static IReadOnlyList<SoulLinkRun> Runs(string libraryRoot)
    {
        var store = new NuzlockeStore(libraryRoot);
        if (!Directory.Exists(store.FolderPath))
        {
            return [];
        }

        var runs = new List<SoulLinkRun>();
        foreach (var file in Directory.EnumerateFiles(store.FolderPath, "*.json").Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (store.Read(Path.GetFileNameWithoutExtension(file)) is { } state && state.GameId.Length > 0)
                {
                    runs.Add(new SoulLinkRun(state.GameId, RunLabel(state.GameId), state));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // a run file that cannot be read right now is left out of the pickers
            }
        }

        return runs;
    }

    /// <summary>One line per confirmed pair for the page: the two catches and whether both still live.</summary>
    public static IReadOnlyList<string> PairLines(SoulLinkState state, NuzlockeState runA, NuzlockeState runB) =>
    [
        .. state.Pairs.Select(p =>
        {
            if (Resolve(p, runA, runB) is not var (a, b))
            {
                return $"{p.RouteLabel}: one of the two is no longer in its run";
            }

            var status = a.Alive && b.Alive ? "both alive" : !a.Alive && !b.Alive ? "both gone" : $"box {(a.Alive ? a : b).SpeciesName} for good";
            return $"{p.RouteLabel}: {a.SpeciesName} + {b.SpeciesName} ({status})";
        }),
    ];

    /// <summary>The line the Player's Nuzlocke panel shows for the run on one side: the partners it must box for good.</summary>
    public static IReadOnlyList<string> PanelLines(SoulLinkState state, NuzlockeState runA, NuzlockeState runB, bool forSideA) =>
        [.. Notices(state, runA, runB).Where(n => n.PartnerStillAlive && n.FallenIsA != forSideA)
            .Select(n => $"Linked death: box {n.Partner.SpeciesName} for good")];
}

/// <summary>One pairing file per two games under the library's soullink folder, beside the nuzlocke folder, so backups and save sync carry it.</summary>
public sealed class SoulLinkStore(string libraryRoot)
{
    public const string FolderName = "soullink";

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    private static string Safe(string id) => new([.. id.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);

    public string PathFor(string idOne, string idTwo)
    {
        var state = SoulLink.Create(idOne, idTwo);
        return Path.Combine(FolderPath, $"{Safe(state.RunA)}+{Safe(state.RunB)}.json");
    }

    /// <summary>The saved pairing for the two games, or a new empty one (a damaged file is moved aside and reads as empty).</summary>
    public SoulLinkState Read(string idOne, string idTwo, Action<string>? onQuarantined = null)
    {
        var path = PathFor(idOne, idTwo);
        var read = File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<SoulLinkState?>(path, null, onQuarantined) : null;
        return read ?? SoulLink.Create(idOne, idTwo);
    }

    public void Save(SoulLinkState state)
    {
        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(PathFor(state.RunA, state.RunB), state);
    }

    /// <summary>Ends the pairing for the two games (the runs themselves are untouched).</summary>
    public void End(string idOne, string idTwo)
    {
        var path = PathFor(idOne, idTwo);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>Removes every Soul Link pairing file involving <paramref name="gameId"/> (called when a Nuzlocke run ends).</summary>
    public void EndAllFor(string gameId)
    {
        if (!Directory.Exists(FolderPath))
        {
            return;
        }

        var safe = Safe(gameId);
        foreach (var file in Directory.EnumerateFiles(FolderPath, "*.json"))
        {
            var stem = Path.GetFileNameWithoutExtension(file);
            var plus = stem.IndexOf('+');
            if (plus > 0 && (string.Equals(stem[..plus], safe, StringComparison.OrdinalIgnoreCase)
                || string.Equals(stem[(plus + 1)..], safe, StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // best effort when a file is locked; RunGuid mismatch still prevents false rematching
                }
            }
        }
    }
}
