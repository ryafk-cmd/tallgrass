using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One Pokemon held in a save (party or box), as the Link Room's trade summary compares it.</summary>
public sealed record HeldMon(int Species, string Name, int Level, string Trainer, int TrainerId, string Nickname)
{
    /// <summary>"Kadabra Lv30".</summary>
    public string Text => $"{Name} Lv{Level}";
}

/// <summary>What a save held at one moment (null <see cref="Held"/> = the save is missing or does not read).</summary>
public sealed record LinkSnapshot(string RomPath, string Title, IReadOnlyList<HeldMon>? Held);

/// <summary>PKHeX's LegalityAnalysis of one Pokemon that arrived in a save (a flag and a one-line note, as in the Vault).</summary>
public sealed record MonLegality(string Text, bool Legal, string Note);

/// <summary>The trade summary for one game after a link session: what left its save, what arrived, and its backup. Task V16-4 adds
/// <paramref name="Evolutions"/> (a Pokemon that came from the other save as a different species: "Kadabra became Alakazam") and
/// <paramref name="Legality"/> (one entry per Pokemon that arrived). Task V16-7 adds <paramref name="Changed"/> (a Pokemon whose level
/// changed inside this one save: a level-up, not a trade) and <paramref name="Unmatched"/> (a Pokemon that left or arrived with no
/// counterpart in the other save: what a trade cut off half-way looks like).</summary>
public sealed record LinkTrade(string Title, IReadOnlyList<HeldMon> Sent, IReadOnlyList<HeldMon> Received, string? BackupFileName, bool Restored, bool Readable, string Note,
    IReadOnlyList<string>? Evolutions = null, IReadOnlyList<MonLegality>? Legality = null, IReadOnlyList<string>? Changed = null, IReadOnlyList<string>? Unmatched = null);

/// <summary>Task V16-5: what the two players mean to do over the cable. The link itself is the same; the mode picks the page's
/// refusals, hints and summary wording (a battle moves no Pokemon).</summary>
public enum LinkMode
{
    Trade,
    Battle,
}

/// <summary>Task V16-3: the Link Room's rules, kept in Core so they are testable. Which games can be picked, why a pair is refused
/// (shown inline before anything starts), and the summary of what moved, read from the saves before and after with PKHeX.</summary>
public static class LinkRoom
{
    /// <summary>A Game Boy, Game Boy Color or Game Boy Advance Pokemon game (generation 1 to 3): the games the Link Room joins.</summary>
    public static bool CanLink(LibraryEntry e) =>
        e.System is GameSystem.GameBoy or GameSystem.GameBoyColor or GameSystem.GameBoyAdvance && e.Generation is >= 1 and <= 3;

    /// <summary>Task V118-4: a Generation 4 or 5 DS game, which trades over melonDS local wireless (two windows). Only listed when the
    /// DS trade switch is on.</summary>
    public static bool CanLinkDs(LibraryEntry e) => e.System == GameSystem.NintendoDS && e.Generation is 4 or 5;

    /// <summary>The games the pickers list, by title. DS games join the list only when <paramref name="includeDs"/> is set.</summary>
    public static IReadOnlyList<LibraryEntry> Candidates(IEnumerable<LibraryEntry> games, bool includeDs = false) =>
        [.. games.Where(g => CanLink(g) || (includeDs && CanLinkDs(g))).OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)];

    /// <summary>V17-8b (N4): the two indexes the pickers open on: the first pair that could start now, else the first pair whose cable
    /// route and saves are fine (a missing save is fixable), else 0 and 1. <paramref name="games"/> must hold at least two.</summary>
    public static (int First, int Second) DefaultPair(IReadOnlyList<LibraryEntry> games, string libraryRoot)
    {
        (int, int)? routable = null;
        for (var i = 0; i < games.Count; i++)
        {
            for (var j = i + 1; j < games.Count; j++)
            {
                var refusal = PairRefusal(games[i], games[j], libraryRoot, _ => false);
                if (refusal is null)
                {
                    return (i, j);
                }

                if (routable is null && LinkRoute.For(games[i].System, games[j].System).Refusal is null
                    && !string.Equals(games[i].LibraryFileName, games[j].LibraryFileName, StringComparison.OrdinalIgnoreCase)
                    && !SharesSave(Path.Combine(libraryRoot, games[i].LibraryFileName), Path.Combine(libraryRoot, games[j].LibraryFileName)))
                {
                    routable = (i, j);
                }
            }
        }

        return routable ?? (0, 1);
    }

    /// <summary>Task V116-1: where the remembered pair sits in <paramref name="games"/> (the Link Room's candidate list), or null when
    /// nothing is remembered or either game is gone from the library or no longer a candidate; the caller then falls back to
    /// <see cref="DefaultPair"/>.</summary>
    public static (int First, int Second)? RememberedPair(IReadOnlyList<LibraryEntry> games, LinkPairMemory? memory)
    {
        if (memory is null)
        {
            return null;
        }

        var first = IndexOf(games, memory.GameA);
        var second = IndexOf(games, memory.GameB);
        return first >= 0 && second >= 0 && first != second ? (first, second) : null;
    }

    private static int IndexOf(IReadOnlyList<LibraryEntry> games, string libraryFileName)
    {
        for (var i = 0; i < games.Count; i++)
        {
            if (string.Equals(games[i].LibraryFileName, libraryFileName, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The plain-English reason this pair cannot start, or null. Same rules LinkSession enforces, asked early so the page can
    /// say so before the Start button is used (a game open elsewhere is asked of <paramref name="isRunning"/>).</summary>
    public static string? PairRefusal(LibraryEntry a, LibraryEntry b, string libraryRoot, Func<string, bool>? isRunning = null, LinkMode mode = LinkMode.Trade)
    {
        if (string.Equals(a.LibraryFileName, b.LibraryFileName, StringComparison.OrdinalIgnoreCase))
        {
            return "Pick two different games: one save can't be on both ends of the cable.";
        }

        if (SharesSave(Path.Combine(libraryRoot, a.LibraryFileName), Path.Combine(libraryRoot, b.LibraryFileName)))
        {
            return "These two entries share one save file, so the cable would have one save on both ends. Pick two different games.";
        }

        if (LinkRoute.For(new LinkGame(a.LibraryFileName, a.System, a.Generation), new LinkGame(b.LibraryFileName, b.System, b.Generation)).Refusal is { } route)
        {
            return route;
        }

        if (mode == LinkMode.Battle && (a.System == GameSystem.NintendoDS || b.System == GameSystem.NintendoDS))
        {
            return DsBattleRefusal;
        }

        if (mode == LinkMode.Battle && a.Generation != b.Generation)
        {
            return "A Generation 1 game and a Generation 2 game can trade through the Time Capsule but can't battle each other. Pick two games of the same generation, or switch to Trade.";
        }

        foreach (var game in new[] { a, b })
        {
            var rom = Path.Combine(libraryRoot, game.LibraryFileName);
            if (!File.Exists(LibrarySavePaths.BatterySavePath(rom)))
            {
                return $"{game.Title} has no save yet. Play it once and save in the game, then come back.";
            }

            if ((isRunning ?? PlayerInstance.IsRunning)(rom))
            {
                return $"{game.Title} is open in a game window. Close it first, so its save isn't written from two places.";
            }
        }

        return null;
    }

    /// <summary>True when two ROM paths map to the same battery save (Red.gb and Red.zip both use Red.sav), so both link sides would write one
    /// file (V16-6 M1).</summary>
    public static bool SharesSave(string romA, string romB) =>
        string.Equals(Path.GetFullPath(LibrarySavePaths.BatterySavePath(romA)), Path.GetFullPath(LibrarySavePaths.BatterySavePath(romB)), StringComparison.OrdinalIgnoreCase);

    public const string DsBattleRefusal = "DS games trade here, they don't battle. Switch to Trade.";

    /// <summary>A note shown beside a pair that can link but with a limit, or null.</summary>
    public static string? PairNote(LibraryEntry a, LibraryEntry b, LinkMode mode = LinkMode.Trade) =>
        mode == LinkMode.Trade && a.System != GameSystem.GameBoyAdvance && a.Generation != b.Generation
            ? "A Generation 1 game and a Generation 2 game meet through the Time Capsule (Gold, Silver and Crystal side): only Pokémon, moves and items that exist in Generation 1 can go across."
            : null;

    /// <summary>What to do in the games once the link is running, for the mode and the pair's generation.</summary>
    public static string Hint(LinkMode mode, int generation) => (mode, generation) switch
    {
        (_, 4) => "Ready. Start the link: two windows open, one per game. In each, go up to the Pokémon Center's second floor, talk to the Union Room attendant, then talk to the other trainer and pick Trade. Experimental: checked with two Platinum saves only; the talk request can take several tries.",
        (_, 5) => "Ready. Start the link: two windows open, one per game. Use each game's own wireless menu to trade. Experimental: Gen 5 has not been tried in Tallgrass yet.",
        (LinkMode.Battle, 3) => "Ready. Start the link, then walk both characters to the Pokémon Center's cable counter and pick a battle; no Pokémon change hands. Only the left game's sound plays.",
        (LinkMode.Battle, _) => "Ready. Start the link, then talk to the Cable Club receptionist on both sides and pick the Colosseum; no Pokémon change hands.",
        (_, 3) => "Ready. Start the link, then trade in the games. Only the left game's sound plays.",
        _ => "Ready. Start the link, then trade in the games.",
    };

    /// <summary>Reads what a game's save holds (party and every box), or a snapshot with no list when it is missing or unreadable.</summary>
    public static LinkSnapshot Snapshot(string romPath, Func<byte[], SaveFile?>? loadSave = null) => Read(romPath, loadSave).Snapshot;

    /// <summary>The snapshot plus the Pokemon behind it (same order), for the legality check.</summary>
    private static (LinkSnapshot Snapshot, IReadOnlyList<PKM> Mons) Read(string romPath, Func<byte[], SaveFile?>? loadSave)
    {
        var title = Path.GetFileNameWithoutExtension(romPath);
        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        try
        {
            if (!File.Exists(savePath))
            {
                return (new LinkSnapshot(romPath, title, null), []);
            }

            var bytes = File.ReadAllBytes(savePath);
            var sav = loadSave is not null ? loadSave(bytes) : SaveUtil.TryGetSaveFile(bytes, out var found) ? found : null;
            if (sav is null)
            {
                return (new LinkSnapshot(romPath, title, null), []);
            }

            var held = new List<HeldMon>();
            var mons = new List<PKM>();
            for (var i = 0; i < sav.PartyCount; i++)
            {
                Add(held, mons, sav.GetPartySlotAtIndex(i));
            }

            for (var b = 0; b < sav.BoxCount; b++)
            {
                for (var s = 0; s < sav.BoxSlotCount; s++)
                {
                    Add(held, mons, sav.GetBoxSlotAtIndex(b, s));
                }
            }

            return (new LinkSnapshot(romPath, title, held), mons);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) // a corrupt save can make PKHeX throw almost anything (V16-6 M2)
        {
            return (new LinkSnapshot(romPath, title, null), []);
        }
    }

    private static void Add(List<HeldMon> held, List<PKM> mons, PKM pk)
    {
        if (pk.Species == 0 || pk.IsEgg)
        {
            return;
        }

        mons.Add(pk);
        held.Add(new HeldMon(
            pk.Species,
            SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English),
            pk.CurrentLevel,
            pk.OriginalTrainerName,
            pk.TID16,
            pk.IsNicknamed ? pk.Nickname : ""));
    }

    /// <summary>What left and what arrived between two snapshots of one save. A Pokemon is matched by trainer, ID, nickname, species
    /// and level, so moving one between party and box is not a trade; a Pokemon that evolved in the trade is a new arrival (it is the
    /// other game's save that shows the evolved species).</summary>
    public static (IReadOnlyList<HeldMon> Sent, IReadOnlyList<HeldMon> Received) Diff(IReadOnlyList<HeldMon> before, IReadOnlyList<HeldMon> after)
    {
        var remaining = new List<HeldMon>(after);
        var sent = new List<HeldMon>();
        foreach (var mon in before)
        {
            var i = remaining.FindIndex(m => m == mon);
            if (i >= 0)
            {
                remaining.RemoveAt(i);
            }
            else
            {
                sent.Add(mon);
            }
        }

        return (sent, remaining);
    }

    /// <summary>Compares each game's save now with its snapshot from before the session; backup names come from the session result.</summary>
    public static IReadOnlyList<LinkTrade> Summarise(LinkSessionResult result, IReadOnlyList<LinkSnapshot> before, Func<byte[], SaveFile?>? loadSave = null)
    {
        var trades = new List<LinkTrade>();
        var mons = new List<IReadOnlyList<PKM>>();
        foreach (var b in before)
        {
            var report = result.Saves.FirstOrDefault(s => string.Equals(s.RomPath, b.RomPath, StringComparison.OrdinalIgnoreCase));
            var (after, afterMons) = Read(b.RomPath, loadSave);
            mons.Add(afterMons);
            if (after.Held is null)
            {
                trades.Add(new LinkTrade(b.Title, [], [], report?.BackupFileName, report?.Restored ?? false, false,
                    "its save does not read now" + (report?.BackupFileName is { } name ? $"; the backup {name} is in its save history" : "")));
                continue;
            }

            var (sent, received) = b.Held is null ? ([], after.Held) : Diff(b.Held, after.Held);
            var legality = received.Select(r => LegalityOf(r, after.Held, afterMons)).ToList();
            trades.Add(new LinkTrade(b.Title, sent, received, report?.BackupFileName, report?.Restored ?? false, true, report?.Note ?? "", [], legality));
        }

        return WithEvolutions(trades);
    }

    /// <summary>A Pokemon that left one save and arrived in another with the same trainer, ID and level but a different species evolved
    /// in the trade (a trade evolution: Kadabra, Machoke, Graveler, Haunter, Onix or Seadra with its item, ...). Plain swaps match
    /// exactly first, so only the leftovers are paired.</summary>
    private static IReadOnlyList<LinkTrade> WithEvolutions(List<LinkTrade> trades)
    {
        var evolutions = trades.Select(_ => new List<string>()).ToList();
        var unmatchedSent = trades.Select(t => t.Sent.ToList()).ToList();
        var unmatchedReceived = trades.Select(t => t.Received.ToList()).ToList();
        for (var j = 0; j < trades.Count; j++)
        {
            // An exact copy of a sent Pokemon in another game's received list is a plain trade.
            foreach (var r in trades[j].Received)
            {
                for (var i = 0; i < trades.Count; i++)
                {
                    if (i != j && unmatchedSent[i].Remove(r))
                    {
                        unmatchedReceived[j].Remove(r);
                        break;
                    }
                }
            }
        }

        for (var j = 0; j < trades.Count; j++)
        {
            foreach (var r in unmatchedReceived[j].ToList())
            {
                for (var i = 0; i < trades.Count; i++)
                {
                    var from = i == j ? null : unmatchedSent[i].Find(s => s.Species != r.Species && s.Trainer == r.Trainer && s.TrainerId == r.TrainerId && s.Level == r.Level);
                    if (from is not null)
                    {
                        unmatchedSent[i].Remove(from);
                        unmatchedReceived[j].Remove(r);
                        evolutions[j].Add($"{from.Name} became {r.Name} in the trade");
                        break;
                    }
                }
            }
        }

        // What is still unmatched inside ONE save with the same species, owner and nickname but another level is a level-up, not a
        // trade (V16-6 L10); a real swap was matched across the two saves above.
        var changed = trades.Select(_ => new List<string>()).ToList();
        var levelUps = trades.Select(_ => new List<(HeldMon Old, HeldMon New)>()).ToList();
        for (var i = 0; i < trades.Count; i++)
        {
            foreach (var r in unmatchedReceived[i].ToList())
            {
                var was = unmatchedSent[i].Find(s => s.Species == r.Species && s.Trainer == r.Trainer && s.TrainerId == r.TrainerId && s.Nickname == r.Nickname && s.Level != r.Level);
                if (was is not null)
                {
                    unmatchedSent[i].Remove(was);
                    unmatchedReceived[i].Remove(r);
                    levelUps[i].Add((was, r));
                    changed[i].Add($"{was.Name} Lv{was.Level} is now Lv{r.Level}");
                }
            }
        }

        return [.. trades.Select((t, i) => t with
        {
            Sent = Without(t.Sent, levelUps[i].Select(p => p.Old)),
            Received = Without(t.Received, levelUps[i].Select(p => p.New)),
            Evolutions = evolutions[i],
            Legality = t.Legality?.Where(l => !levelUps[i].Any(p => p.New.Text == l.Text)).ToList(),
            Changed = changed[i],
            Unmatched = [.. unmatchedSent[i].Select(m => $"{m.Text} left {t.Title}'s save with no match in the other save"),
                .. unmatchedReceived[i].Select(m => $"{m.Text} is in {t.Title}'s save with no match in the other save")],
        })];
    }

    private static List<HeldMon> Without(IReadOnlyList<HeldMon> all, IEnumerable<HeldMon> remove)
    {
        var rest = all.ToList();
        foreach (var m in remove)
        {
            rest.Remove(m);
        }

        return rest;
    }

    private static MonLegality LegalityOf(HeldMon held, IReadOnlyList<HeldMon> all, IReadOnlyList<PKM> mons)
    {
        var i = all.ToList().FindIndex(m => m == held);
        if (i < 0 || i >= mons.Count)
        {
            return new MonLegality(held.Text, false, "legality could not be checked");
        }

        try
        {
            var la = new LegalityAnalysis(mons[i]);
            if (la.Valid)
            {
                return new MonLegality(held.Text, true, "legal");
            }

            var line = la.Report(false).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && !l.StartsWith("Legal", StringComparison.OrdinalIgnoreCase)) ?? "not legal";
            return new MonLegality(held.Text, false, line.Length > 120 ? line[..120] : line);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException or NullReferenceException)
        {
            return new MonLegality(held.Text, false, "legality could not be checked: " + ex.Message);
        }
    }

    /// <summary>The lines the page shows after a session: the outcome, then one line per game (what it sent and received, and its backup).</summary>
    public static IReadOnlyList<string> Lines(LinkSessionResult result, IReadOnlyList<LinkTrade> trades, LinkMode mode = LinkMode.Trade)
    {
        var lines = new List<string> { result.Message };
        foreach (var t in trades)
        {
            var moved = t.Sent.Count == 0 && t.Received.Count == 0
                ? mode == LinkMode.Battle ? "no Pokémon changed hands (a battle doesn't move any)" : "no Pokémon moved"
                : $"sent {List(t.Sent)}; received {List(t.Received)}";
            var backup = t.BackupFileName is { } name ? $" Backup: {name}{(t.Restored ? " (put back)" : "")}." : " No save existed before the session, so there is no backup.";
            var evolved = (t.Evolutions is { Count: > 0 } evo ? $" Evolved: {string.Join("; ", evo)}." : "")
                + (t.Changed is { Count: > 0 } chg ? $" The save's Pokémon list changed without a trade: {string.Join("; ", chg)} (a level-up)." : "");
            var legal = t.Legality is { Count: > 0 } leg
                ? " Legality: " + string.Join("; ", leg.Select(l => l.Legal ? $"{l.Text} legal" : $"{l.Text} NOT legal ({l.Note})")) + "."
                : "";
            lines.Add(t.Readable ? $"{t.Title}: {moved}.{backup}{evolved}{legal}" : $"{t.Title}: {t.Note}.{backup}");
        }

        // After a crash, a trade cut off half-way leaves one Pokemon in both saves or in neither: say so when the two sides' changes
        // do not mirror each other (V16-6 L4). Only judged when both saves read.
        if (result.Outcome == LinkOutcome.Crashed && trades.Count > 1 && trades.All(t => t.Readable) && trades.SelectMany(t => t.Unmatched ?? []).ToList() is { Count: > 0 } odd)
        {
            lines.Add($"The two saves' changes do not mirror each other, so a trade may have been cut off: {string.Join("; ", odd)}. Check both games' Pokémon lists; each save's backup from before the session is in its save history.");
        }

        return lines;
    }

    private static string List(IReadOnlyList<HeldMon> mons) => mons.Count == 0 ? "nothing" : string.Join(", ", mons.Select(m => m.Text));
}
