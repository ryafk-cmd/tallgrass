namespace Tallgrass.Core;

/// <summary>Task V116-2: the Player's Soul Link panel on/off setting, stepped from the pause menu and remembered in player-settings.json.
/// Off until the player turns it on.</summary>
public sealed class SoulLinkPanelSetting(bool on = false)
{
    public bool On { get; private set; } = on;

    public void Toggle() => On = !On;

    public string Label => On ? "On" : "Off";
}

/// <summary>The pairing of this game's Nuzlocke run with another run, as the Player found it on disk.</summary>
public sealed record SoulLinkView(SoulLinkState Link, NuzlockeState Other, bool ThisIsA);

/// <summary>Task V116-2: what the Soul Link panel says while a Nuzlocke run is playing. Pure text: it only looks at the two runs' states,
/// so it never touches a ROM or a save. Lines are at most <see cref="NuzlockePanelModel.Width"/> characters, coloured like the Nuzlocke column.</summary>
public static class SoulLinkPanelModel
{
    public const string Title = "SOUL LINK";

    /// <summary>The saved pairing that includes <paramref name="gameId"/> (the run id the Player uses), with the partner run, or null when
    /// there is none, the partner run is gone, or a file cannot be read right now. The newest pairing file wins when there are several.</summary>
    public static SoulLinkView? Find(string libraryRoot, string gameId)
    {
        var links = new SoulLinkStore(libraryRoot);
        if (!Directory.Exists(links.FolderPath))
        {
            return null;
        }

        var nuzlocke = new NuzlockeStore(libraryRoot);
        foreach (var file in new DirectoryInfo(links.FolderPath).EnumerateFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc))
        {
            try
            {
                var plus = Path.GetFileNameWithoutExtension(file.Name);
                if (plus.IndexOf('+') < 0)
                {
                    continue;
                }

                // plain reads: the panel only observes, so a damaged file is skipped and never moved aside (the Link Room does that)
                var state = VersionedJson.Read<SoulLinkState?>(file.FullName, null);
                if (state is null || (state.RunA != gameId && state.RunB != gameId))
                {
                    continue;
                }

                var thisIsA = state.RunA == gameId;
                var other = VersionedJson.Read<NuzlockeState?>(nuzlocke.PathFor(thisIsA ? state.RunB : state.RunA), null);
                if (other is not null)
                {
                    return new SoulLinkView(state, other, thisIsA);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // a pairing file that cannot be read right now (or comes from a newer Tallgrass: NewerSchemaException) is skipped
            }
        }

        return null;
    }

    /// <summary>The panel, top to bottom: title, the partner game, this route's pair and its partner's state, a "linked death" line for
    /// every partner to box, then how many pairs there are. <paramref name="currentMapKey"/> is the live map ("group:number"), or null
    /// while the game is not readable.</summary>
    public static IReadOnlyList<NuzlockePanelLine> Lines(SoulLinkView? view, NuzlockeState mine, string? currentMapKey, int maxLines)
    {
        List<NuzlockePanelLine> lines = [new(Title, NuzlockeLineKind.Header)];
        if (view is null)
        {
            lines.Add(new("Not linked yet", NuzlockeLineKind.Dim));
            lines.Add(new("Pair two runs in the", NuzlockeLineKind.Dim));
            lines.Add(new("Link Room > Soul Link", NuzlockeLineKind.Dim));
            return [.. lines.Take(Math.Max(1, maxLines))];
        }

        var (runA, runB) = view.ThisIsA ? (mine, view.Other) : (view.Other, mine);
        lines.Add(new(Clip($"with {SoulLink.RunLabel(view.Other.GameId)}"), NuzlockeLineKind.Dim));
        var here = HereLine(view, mine, currentMapKey);
        lines.Add(here);
        if (here.Kind == NuzlockeLineKind.Dead)
        {
            lines.Add(new("Partner FAINTED", NuzlockeLineKind.Dead));
        }

        foreach (var notice in SoulLink.PanelLines(view.Link, runA, runB, view.ThisIsA))
        {
            lines.AddRange(Wrap(notice).Select(part => new NuzlockePanelLine(part, NuzlockeLineKind.Warn)));
        }

        var broken = view.Link.Pairs.Count(p => !Resolves(p, runA, runB));
        lines.Add(new(Clip($"Pairs: {view.Link.Pairs.Count}{(broken > 0 ? $" ({broken} broken)" : "")}"), NuzlockeLineKind.Dim));
        return [.. lines.Take(Math.Max(1, maxLines))];
    }

    private static NuzlockePanelLine HereLine(SoulLinkView view, NuzlockeState mine, string? mapKey)
    {
        if (mapKey is null)
        {
            return new("Waiting for the game", NuzlockeLineKind.Dim);
        }

        var catches = mine.Mons.Where(m => m.Route == mapKey).Select(m => m.Id).ToList();
        foreach (var pair in view.Link.Pairs)
        {
            var mineId = view.ThisIsA ? pair.MonIdA : pair.MonIdB;
            if (!catches.Contains(mineId))
            {
                continue;
            }

            var mon = mine.Mons.First(m => m.Id == mineId);
            var partner = view.Other.Mons.FirstOrDefault(m => m.Id == (view.ThisIsA ? pair.MonIdB : pair.MonIdA));
            if (partner is null)
            {
                return new(Clip($"Here: {mon.SpeciesName} (partner gone)"), NuzlockeLineKind.Warn);
            }

            return partner.Alive
                ? new(Clip($"Here: {mon.SpeciesName} + {partner.SpeciesName}"), NuzlockeLineKind.Normal)
                : new(Clip($"Here: {mon.SpeciesName} + {partner.SpeciesName}"), NuzlockeLineKind.Dead);
        }

        return catches.Count > 0
            ? new("Catch here: not linked yet", NuzlockeLineKind.Warn)
            : new("No link on this route", NuzlockeLineKind.Dim);
    }

    private static bool Resolves(SoulLinkPair pair, NuzlockeState a, NuzlockeState b) =>
        a.Mons.Any(m => m.Id == pair.MonIdA && (pair.RouteA.Length == 0 || m.Route == pair.RouteA))
        && b.Mons.Any(m => m.Id == pair.MonIdB && (pair.RouteB.Length == 0 || m.Route == pair.RouteB));

    private static string Clip(string text) => text.Length <= NuzlockePanelModel.Width ? text : text[..NuzlockePanelModel.Width];

    /// <summary>Word-wraps a notice to the panel width so its ending ("for good") is never cut off.</summary>
    private static IEnumerable<string> Wrap(string text)
    {
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > NuzlockePanelModel.Width)
            {
                yield return line;
                line = "";
            }

            line = line.Length == 0 ? word : $"{line} {word}";
            while (line.Length > NuzlockePanelModel.Width)
            {
                yield return line[..NuzlockePanelModel.Width];
                line = line[NuzlockePanelModel.Width..];
            }
        }

        if (line.Length > 0)
        {
            yield return line;
        }
    }
}
