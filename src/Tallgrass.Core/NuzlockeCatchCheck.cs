namespace Tallgrass.Core;

public enum CatchVerdict
{
    Allowed,
    NotAllowed,
    NotSure,
}

/// <summary>Task V200-34: the answer to "May I catch this?" for the wild foe out now. <see cref="SpeciesName"/> is empty when the
/// foe could not be read; <see cref="Reason"/> says why a catch is not allowed or why the app is not sure.</summary>
public sealed record CatchAnswer(CatchVerdict Verdict, string SpeciesName, string Reason = "")
{
    public string Question => SpeciesName.Length > 0 ? $"May I catch {SpeciesName}?" : "May I catch this?";

    public string Text => Verdict switch
    {
        CatchVerdict.Allowed => Reason.Length > 0 ? $"Allowed ({Reason})" : "Allowed",
        CatchVerdict.NotAllowed => $"Not allowed: {Reason}",
        _ => $"Not sure: {Reason}",
    };

    /// <summary>The toast: at most 20 characters, the width of a Game Boy screen in the Player's 8-pixel overlay text.</summary>
    public string ToastText => Verdict switch
    {
        CatchVerdict.Allowed => Reason == NuzlockeCatchCheck.ShinyClause ? "Catch: shiny clause" : "Catch allowed",
        CatchVerdict.NotAllowed => $"No catch: {Reason}",
        _ => "Catch: not sure",
    };

    /// <summary>A second line for the duplicates clause: the duplicate does not use the route, so the route's catch is still to come.</summary>
    public string? Hint => Verdict == CatchVerdict.NotAllowed && Reason == NuzlockeCatchCheck.Duplicate ? "Route stays open" : null;
}

/// <summary>
/// Task V200-34: tells the player, during a wild battle of an active run, whether the run's rules allow catching the foe. Reuses the
/// reads the tracker already makes (<see cref="LiveGameReader"/> for the map, <see cref="LiveEncounterReader"/> for the foe) and the
/// tracker's own rules (<see cref="NuzlockeTracker"/> AddNew, <see cref="NuzlockeFixes.AddCatch"/>): a used route (read or marked by
/// hand) blocks a catch under "first encounter only"; a species the run already has (alive or dead, same species only) is a duplicate
/// under the dupes clause. It never guesses: a foe that is missing, out of range, or that the two foe reads disagree on, and a map read
/// that failed the sane checks, give "Not sure", never "Allowed". Trainer battles, the overworld and no run give no line (null).
/// </summary>
public sealed class NuzlockeCatchCheck
{
    public const string RouteUsed = "route used";
    public const string Duplicate = "duplicate";
    public const string ShinyClause = "Shiny clause";

    private bool inWildBattle;

    /// <summary>As <see cref="Answer"/>, and remembers whether a wild battle was on, so an unreadable battle mid-battle says "Not sure"
    /// (an unreadable battle before any wild battle was seen says nothing: there may be no battle at all).</summary>
    public CatchAnswer? Update(NuzlockeState? state, LiveSnapshot? snapshot, LiveEncounterSnapshot? encounter, int generation)
    {
        if (state is not { Active: true })
        {
            inWildBattle = false;
            return null;
        }

        if (encounter is null)
        {
            return inWildBattle ? new CatchAnswer(CatchVerdict.NotSure, "", "battle not read") : null;
        }

        inWildBattle = encounter is { InBattle: true, Wild: true };
        return Answer(state, snapshot, encounter, generation);
    }

    /// <summary>The answer for one read; null outside a wild battle, without a run, or with the run switched off.</summary>
    public static CatchAnswer? Answer(NuzlockeState? state, LiveSnapshot? snapshot, LiveEncounterSnapshot? encounter, int generation)
    {
        if (state is not { Active: true } || encounter is not { InBattle: true, Wild: true })
        {
            return null;
        }

        // Two reads of the same foe (the wild foe and the battle struct, checksum-checked in Gen 3) must agree.
        if (encounter.Foe is not { } foe || encounter.Opponent is not { } opponent || opponent.Species != foe.Species || opponent.Level != foe.Level
            || foe.Species < 1 || foe.Species > NuzlockeFixes.SpeciesCount(generation))
        {
            return new CatchAnswer(CatchVerdict.NotSure, "", "Pokémon not read");
        }

        if (snapshot is null || !LivePanelModel.IsSane(snapshot, generation))
        {
            return new CatchAnswer(CatchVerdict.NotSure, foe.SpeciesName, "map not read");
        }

        var map = NuzlockeTracker.MapKey(snapshot);
        if (state.Rules.ShinyClause && foe.Shiny)
        {
            return new CatchAnswer(CatchVerdict.Allowed, foe.SpeciesName, ShinyClause);
        }

        if (state.Rules.FirstEncounterOnly && state.Routes.Any(r => r.MapKey == map))
        {
            return new CatchAnswer(CatchVerdict.NotAllowed, foe.SpeciesName, RouteUsed);
        }

        if (NuzlockeTracker.IsDuplicate(state, foe.Species))
        {
            return new CatchAnswer(CatchVerdict.NotAllowed, foe.SpeciesName, Duplicate);
        }

        return new CatchAnswer(CatchVerdict.Allowed, foe.SpeciesName);
    }
}
