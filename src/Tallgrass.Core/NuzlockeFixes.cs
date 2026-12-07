namespace Tallgrass.Core;

public enum NuzlockeFixKind
{
    AddCatch,
    MarkDead,
    MarkRouteUsed,
    MarkRouteFailed,
}

/// <summary>V200-32: one hand fix in a run's journal (<see cref="NuzlockeState.Fixes"/>), with what undo needs to put the run back exactly.</summary>
public sealed class NuzlockeFix
{
    public NuzlockeFixKind Kind { get; set; }

    /// <summary>The mon added (AddCatch) or buried (MarkDead).</summary>
    public int MonId { get; set; }

    public string MapKey { get; set; } = "";

    /// <summary>The mon's name, for the undo line.</summary>
    public string SpeciesName { get; set; } = "";

    /// <summary>The fix added the route (AddCatch on an unused route, or MarkRoute on a new one); undo removes it.</summary>
    public bool RouteAdded { get; set; }

    /// <summary>MarkRoute on a route marked before: its Failed value until this fix.</summary>
    public bool WasFailed { get; set; }

    public int WasNextId { get; set; }

    public string? WasDiedOn { get; set; }

    public int WasDiedAtLevel { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? WasKiller { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? WasCause { get; set; }
}

/// <summary>
/// V200-32: fixing a run by hand when the live read missed something (a catch sent to a box, a faint, a lost encounter). Each fix
/// is one <see cref="NuzlockeFix"/> on the run's journal and <see cref="Undo"/> reverses the last one exactly. The tracker never
/// revives a dead mon and never removes one, so the next live read cannot undo a fix. Pure logic on <see cref="NuzlockeState"/>:
/// the Player's pause menu and the app's Nuzlocke run page share it, and the caller saves the run.
/// </summary>
public static class NuzlockeFixes
{
    /// <summary>How many species a game of this generation has (national numbers 1 to n).</summary>
    public static int SpeciesCount(int generation) => generation switch { 1 => 151, 2 => 251, 3 => 386, _ => 493 };

    public static string SpeciesName(int species) => PKHeX.Core.SpeciesName.GetSpeciesName((ushort)species, (int)PKHeX.Core.LanguageID.English);

    /// <summary>Adds a catch on <paramref name="mapKey"/> under the run's rules, as a read catch would be: a duplicate keeps the
    /// route open, a gift/static keeps the route open when <see cref="NuzlockeRules.GiftStaticClause"/> is on, a second catch on a
    /// used route is an extra, else the catch claims the route. <paramref name="level"/> 0 = not known.</summary>
    public static NuzlockeFix AddCatch(NuzlockeState state, string mapKey, int species, string speciesName, int level, bool isGiftOrStatic = false)
    {
        ArgumentNullException.ThrowIfNull(state);
        var fix = new NuzlockeFix { Kind = NuzlockeFixKind.AddCatch, MapKey = mapKey, SpeciesName = speciesName, WasNextId = state.NextId };
        var mon = new NuzlockeMon
        {
            Id = state.NextId++,
            Species = species,
            SpeciesName = speciesName,
            Level = level,
            Route = mapKey,
            Manual = true,
            GiftOrStatic = isGiftOrStatic,
        };
        var owned = NuzlockeTracker.IsDuplicate(state, species);
        var routeUsed = state.Routes.Any(r => r.MapKey == mapKey);
        if (state.Rules.GiftStaticClause && isGiftOrStatic)
        {
            mon.Free = true;
        }
        else if (owned)
        {
            mon.Free = true;
        }
        else if (routeUsed && state.Rules.FirstEncounterOnly)
        {
            mon.Extra = true;
        }
        else if (!routeUsed)
        {
            state.Routes.Add(new NuzlockeRoute { MapKey = mapKey, Species = species, SpeciesName = speciesName });
            fix.RouteAdded = true;
        }

        state.Mons.Add(mon);
        fix.MonId = mon.Id;
        state.Fixes.Add(fix);
        return fix;
    }

    /// <summary>Marks a living mon fainted (it joins the graveyard); null when there is no living mon with that id.</summary>
    public static NuzlockeFix? MarkDead(NuzlockeState state, int monId, string? mapKey, string? killer = null, string? cause = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Mons.FirstOrDefault(m => m.Id == monId && m.Alive) is not { } mon)
        {
            return null;
        }

        var fix = new NuzlockeFix
        {
            Kind = NuzlockeFixKind.MarkDead,
            MonId = mon.Id,
            MapKey = mapKey ?? "",
            SpeciesName = mon.SpeciesName,
            WasDiedOn = mon.DiedOn,
            WasDiedAtLevel = mon.DiedAtLevel,
            WasKiller = mon.Killer,
            WasCause = mon.Cause,
            WasNextId = state.NextId,
        };
        mon.Alive = false;
        mon.DiedOn = mapKey;
        mon.DiedAtLevel = mon.Level;
        mon.Killer = string.IsNullOrWhiteSpace(killer) ? null : killer.Trim();
        mon.Cause = string.IsNullOrWhiteSpace(cause) ? null : cause.Trim();
        state.Fixes.Add(fix);
        return fix;
    }

    /// <summary>Updates the killer and/or cause of a graveyard (fainted) mon. Returns false when no fainted mon with <paramref name="monId"/> exists.</summary>
    public static bool SetDeathDetails(NuzlockeState state, int monId, string? killer, string? cause)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Mons.FirstOrDefault(m => m.Id == monId && !m.Alive) is not { } mon)
        {
            return false;
        }

        mon.Killer = string.IsNullOrWhiteSpace(killer) ? null : killer.Trim();
        mon.Cause = string.IsNullOrWhiteSpace(cause) ? null : cause.Trim();
        return true;
    }

    /// <summary>Marks a route's encounter used (nothing to add) or failed (lost); null when nothing changes or the route has a catch.</summary>
    public static NuzlockeFix? MarkRoute(NuzlockeState state, string mapKey, bool failed)
    {
        ArgumentNullException.ThrowIfNull(state);
        var kind = failed ? NuzlockeFixKind.MarkRouteFailed : NuzlockeFixKind.MarkRouteUsed;
        var route = state.Routes.FirstOrDefault(r => r.MapKey == mapKey);
        if (route is null)
        {
            state.Routes.Add(new NuzlockeRoute { MapKey = mapKey, Failed = failed });
            return Add(state, new NuzlockeFix { Kind = kind, MapKey = mapKey, RouteAdded = true, WasNextId = state.NextId });
        }

        if (route.Species != 0 || route.Failed == failed)
        {
            return null;
        }

        var fix = new NuzlockeFix { Kind = kind, MapKey = mapKey, WasFailed = route.Failed, WasNextId = state.NextId };
        route.Failed = failed;
        return Add(state, fix);
    }

    /// <summary>Takes back the last fix exactly and returns it; null when there is none.</summary>
    public static NuzlockeFix? Undo(NuzlockeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Fixes.Count == 0)
        {
            return null;
        }

        var fix = state.Fixes[^1];
        state.Fixes.RemoveAt(state.Fixes.Count - 1);
        switch (fix.Kind)
        {
            case NuzlockeFixKind.AddCatch:
                var mon = state.Mons.FirstOrDefault(m => m.Id == fix.MonId);
                if (mon is not null)
                {
                    state.Mons.Remove(mon);
                }

                if (fix.RouteAdded && state.Routes.FindLastIndex(r => r.MapKey == fix.MapKey) is var at and >= 0)
                {
                    state.Routes.RemoveAt(at);
                }

                if (state.NextId == fix.MonId + 1)
                {
                    state.NextId = fix.WasNextId; // nothing was added since, so the id is free again
                }

                break;
            case NuzlockeFixKind.MarkDead:
                if (state.Mons.FirstOrDefault(m => m.Id == fix.MonId) is { } dead)
                {
                    dead.Alive = true;
                    dead.DiedOn = fix.WasDiedOn;
                    dead.DiedAtLevel = fix.WasDiedAtLevel;
                    dead.Killer = fix.WasKiller;
                    dead.Cause = fix.WasCause;
                }

                break;
            default:
                var index = state.Routes.FindLastIndex(r => r.MapKey == fix.MapKey);
                if (index >= 0 && fix.RouteAdded)
                {
                    state.Routes.RemoveAt(index);
                }
                else if (index >= 0)
                {
                    state.Routes[index].Failed = fix.WasFailed;
                }

                break;
        }

        return fix;
    }

    /// <summary>"Added Ralts on Route 101", "Marked Torchic fainted", "Marked Route 102 used" or "... failed".</summary>
    public static string Describe(NuzlockeFix fix, string? liveMapId = null)
    {
        ArgumentNullException.ThrowIfNull(fix);
        var route = NuzlockePanelModel.RouteName(fix.MapKey, liveMapId);
        return fix.Kind switch
        {
            NuzlockeFixKind.AddCatch => $"Added {fix.SpeciesName} on {route}",
            NuzlockeFixKind.MarkDead => $"Marked {fix.SpeciesName} fainted",
            NuzlockeFixKind.MarkRouteUsed => $"Marked {route} used",
            _ => $"Marked {route} failed",
        };
    }

    private static NuzlockeFix Add(NuzlockeState state, NuzlockeFix fix)
    {
        state.Fixes.Add(fix);
        return fix;
    }
}

/// <summary>
/// V200-32: the pause menu's four fix rows while a run is on (Add catch, Mark fainted, Mark route, Undo). Left and Right choose
/// (the species, the living mon, used or failed), A applies to the map the game is on now. The player calls <see cref="Refresh"/>
/// when the menu opens and <see cref="ApplyPending"/> when the menu returns <see cref="MenuAction.NuzlockeFix"/>.
/// </summary>
public sealed class NuzlockeFixSetting(int generation)
{
    private const int RouteWidth = 18;

    private NuzlockeState? state;
    private string? liveMapId;
    private int deadIndex;
    private int foeSpecies;
    private int foeLevel;
    private MenuRow? pending;

    /// <summary>The map the game is on (its <see cref="NuzlockeTracker.MapKey"/>), or null before a good read.</summary>
    public string? MapKey { get; private set; }

    public int CatchSpecies { get; private set; } = 1;

    public bool RouteFailed { get; private set; }

    private List<NuzlockeMon> Living => state?.Mons.Where(m => m.Alive).ToList() ?? [];

    /// <summary>Takes the run, the map now and the wild foe (if a battle is on: it becomes the catch choice, with its level).</summary>
    public void Refresh(NuzlockeState? state, string? mapKey, string? liveMapId, int? foeSpecies, int? foeLevel)
    {
        this.state = state;
        this.liveMapId = liveMapId;
        MapKey = mapKey;
        if (foeSpecies is { } foe && foe >= 1 && foe <= NuzlockeFixes.SpeciesCount(generation))
        {
            CatchSpecies = foe;
            this.foeSpecies = foe;
            this.foeLevel = foeLevel ?? 0;
        }

        pending = null;
    }

    public string CatchLabel => MapKey is null ? "Add catch: no map read yet" : $"Add catch: {NuzlockeFixes.SpeciesName(CatchSpecies)}";

    public string DeadLabel => Living is { Count: > 0 } living ? $"Mark fainted: {living[Math.Clamp(deadIndex, 0, living.Count - 1)].SpeciesName}" : "Mark fainted: none alive";

    public string RouteLabel => MapKey is null ? "Mark route: no map read yet" : $"Mark {Clip(NuzlockePanelModel.RouteName(MapKey, liveMapId))}: {(RouteFailed ? "failed" : "used")}";

    /// <summary>The Undo row names what it will take back in a few words ("Charmander caught", "Route 103 failed"): the long form
    /// ("Added Charmander on Route 101") lost its end in the row's value column.</summary>
    public string UndoLabel => state?.Fixes is { Count: > 0 } fixes ? $"Undo: {Short(fixes[^1])}" : "Undo: nothing to undo";

    private string Short(NuzlockeFix fix) => fix.Kind switch
    {
        NuzlockeFixKind.AddCatch => $"{fix.SpeciesName} caught",
        NuzlockeFixKind.MarkDead => $"{fix.SpeciesName} fainted",
        NuzlockeFixKind.MarkRouteUsed => $"{Clip(NuzlockePanelModel.RouteName(fix.MapKey, liveMapId))} used",
        _ => $"{Clip(NuzlockePanelModel.RouteName(fix.MapKey, liveMapId))} failed",
    };

    public void StepCatch(int direction)
    {
        var count = NuzlockeFixes.SpeciesCount(generation);
        CatchSpecies = ((CatchSpecies - 1 + direction) % count + count) % count + 1;
    }

    public void StepDead(int direction)
    {
        var count = Living.Count;
        deadIndex = count == 0 ? 0 : ((Math.Clamp(deadIndex, 0, count - 1) + direction) % count + count) % count;
    }

    public void ToggleRoute() => RouteFailed = !RouteFailed;

    /// <summary>A pressed on a fix row: true when there is something to apply (the menu then returns <see cref="MenuAction.NuzlockeFix"/>).</summary>
    public bool Request(MenuRow row)
    {
        var can = state is not null && row switch
        {
            MenuRow.NuzlockeAddCatch or MenuRow.NuzlockeMarkRoute => MapKey is not null,
            MenuRow.NuzlockeMarkDead => Living.Count > 0,
            MenuRow.NuzlockeUndo => state.Fixes.Count > 0,
            _ => false,
        };
        pending = can ? row : null;
        return can;
    }

    /// <summary>Applies the requested fix to the run and says what changed (for the toast), or null when nothing did. The caller saves.</summary>
    public string? ApplyPending()
    {
        var row = pending;
        pending = null;
        if (state is null || row is null)
        {
            return null;
        }

        NuzlockeFix? fix = row switch
        {
            MenuRow.NuzlockeAddCatch when MapKey is not null =>
                NuzlockeFixes.AddCatch(state, MapKey, CatchSpecies, NuzlockeFixes.SpeciesName(CatchSpecies), CatchSpecies == foeSpecies ? foeLevel : 0),
            MenuRow.NuzlockeMarkDead when Living is { Count: > 0 } living =>
                NuzlockeFixes.MarkDead(state, living[Math.Clamp(deadIndex, 0, living.Count - 1)].Id, MapKey),
            MenuRow.NuzlockeMarkRoute when MapKey is not null => NuzlockeFixes.MarkRoute(state, MapKey, RouteFailed),
            MenuRow.NuzlockeUndo => NuzlockeFixes.Undo(state),
            _ => null,
        };
        if (fix is null)
        {
            return row != MenuRow.NuzlockeMarkRoute ? null
                : state.Routes.Any(r => r.MapKey == MapKey && r.Species != 0) ? "That route already has its catch" : "No change: the route is marked so already";
        }

        var text = NuzlockeFixes.Describe(fix, liveMapId);
        return row == MenuRow.NuzlockeUndo ? $"Undone: {text}" : text;
    }

    private static string Clip(string text) => text.Length <= RouteWidth ? text : text[..(RouteWidth - 3)] + "...";
}
