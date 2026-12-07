using System.Globalization;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One Pokemon held in a save (party or box) or in the Vault, as the Living Dex counts it. <see cref="Where"/> is the game's
/// title or "Vault".</summary>
/// <param name="Level">0 when unknown.</param>
/// <param name="Nature">Null for Gen 1-2 and for Vault Pokemon (the Vault index does not keep it).</param>
/// <param name="Spot">"Party slot 2", "Box 3, slot 7" or "Vault".</param>
/// <param name="Data">The Pokemon as a PKHeX file (party form) for an export; null for a Vault Pokemon (its file is <paramref name="VaultFile"/>).</param>
/// <param name="Extension">The PKHeX file type: "pk1", "pk3" ...</param>
/// <param name="VaultFile">The Vault file name of a Vault Pokemon; null for one held in a save.</param>
/// <param name="Form">PKHeX's form number (V146-5); a Vault Pokemon's is read only for a species in <see cref="DexForms.Species"/>, else 0.</param>
public sealed record DexHolding(int Species, bool Shiny, bool Legal, string Where, int Level = 0, string? Nature = null, string Ot = "", string Spot = "",
    byte[]? Data = null, string Extension = "", string? VaultFile = null, int Form = 0);

/// <summary>What one game's save says it has caught (the game's own Pokedex flags), whether or not the Pokemon is still held.
/// <paramref name="MaxSpecies"/> is the highest species number the save can hold (the "one save" filter of the Collection page).</summary>
public sealed record DexCaught(string Where, IReadOnlySet<int> Species, int MaxSpecies = 649);

/// <summary>Everything the Living Dex reads: the Pokemon held right now and each save's own caught flags.</summary>
public sealed record LivingDexInput(IReadOnlyList<DexHolding> Holdings, IReadOnlyList<DexCaught> Caught);

public enum DexState
{
    /// <summary>Held in a save or the Vault (matching the filters).</summary>
    Owned,

    /// <summary>A game's Pokedex says it was caught, but no matching Pokemon is held any more.</summary>
    CaughtGone,

    Missing,
}

/// <summary>A generation's species range, or the National Dex (every species Tallgrass plays: Gen 1 to 5).</summary>
public sealed record DexScope(string Name, int First, int Last)
{
    public int Total => Last - First + 1;
}

public sealed record DexRow(int Species, string Name, DexState State, IReadOnlyList<string> Where)
{
    /// <summary>"#025 Pikachu - owned (POKEMON RED, Vault)", "#019 Rattata - caught, not held", "#020 Raticate - missing".</summary>
    public string Text => $"#{Species.ToString("000", CultureInfo.InvariantCulture)} {Name} - " + State switch
    {
        DexState.Owned => "owned (" + string.Join(", ", Where) + ")",
        DexState.CaughtGone => "caught, not held",
        _ => "missing",
    };
}

public sealed record DexScopeReport(DexScope Scope, int Owned, int CaughtGone, int Missing, IReadOnlyList<DexRow> Rows)
{
    public int Percent => Scope.Total == 0 ? 0 : (int)Math.Round(100.0 * Owned / Scope.Total, MidpointRounding.AwayFromZero);

    /// <summary>"Gen 1 (Kanto): 23 of 151 (15%) - caught but not held 4, missing 124".</summary>
    public string Summary => $"{Scope.Name}: {Owned} of {Scope.Total} ({Percent}%) - caught but not held {CaughtGone}, missing {Missing}";
}

/// <summary>Task V15-7: the Living Dex read model. Per generation and for the National Dex it says which species are held in any save or
/// the Vault (owned), which a game's own Pokedex says were caught but are no longer held, and which are missing. "Shiny only" counts only
/// shiny Pokemon as owned; "legal only" counts only Pokemon PKHeX calls legal; a species held only in a way the filter rejects is shown
/// as caught-but-gone when a Pokedex has it, else missing. Pure (no files): <see cref="LivingDexService"/> builds the input.</summary>
public static class LivingDex
{
    public static readonly IReadOnlyList<DexScope> Scopes =
    [
        new("Gen 1 (Kanto)", 1, 151),
        new("Gen 2 (Johto)", 152, 251),
        new("Gen 3 (Hoenn)", 252, 386),
        new("Gen 4 (Sinnoh)", 387, 493),
        new("Gen 5 (Unova)", 494, 649),
        new("National", 1, 649),
    ];

    public static IReadOnlyList<DexScopeReport> Build(LivingDexInput input, bool shinyOnly = false, bool legalOnly = false)
    {
        var held = input.Holdings
            .Where(h => (!shinyOnly || h.Shiny) && (!legalOnly || h.Legal))
            .GroupBy(h => h.Species)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(h => h.Where).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase)]);
        var caught = input.Caught.SelectMany(c => c.Species).ToHashSet();

        var rows = new List<DexRow>(649);
        for (var species = 1; species <= 649; species++)
        {
            var name = SpeciesName.GetSpeciesName((ushort)species, (int)LanguageID.English);
            rows.Add(held.TryGetValue(species, out var where)
                ? new DexRow(species, name, DexState.Owned, where)
                : new DexRow(species, name, caught.Contains(species) ? DexState.CaughtGone : DexState.Missing, []));
        }

        return [.. Scopes.Select(scope =>
        {
            var scoped = rows.Where(r => r.Species >= scope.First && r.Species <= scope.Last).ToList();
            return new DexScopeReport(scope, scoped.Count(r => r.State == DexState.Owned), scoped.Count(r => r.State == DexState.CaughtGone),
                scoped.Count(r => r.State == DexState.Missing), scoped);
        })];
    }

    /// <summary>The National Dex report, found by its scope name so a change of scope order cannot pick the wrong row (V142-1).</summary>
    public static DexScopeReport National(IReadOnlyList<DexScopeReport> reports) => reports.First(r => r.Scope.Name == "National");

    /// <summary>The report for one scope by name ("Gen 3", "gen3", "3", "national"); null when no scope matches.</summary>
    public static DexScopeReport? Pick(IReadOnlyList<DexScopeReport> reports, string text)
    {
        var t = text.Trim();
        if (t.Equals("national", StringComparison.OrdinalIgnoreCase))
        {
            return National(reports);
        }

        var digits = new string([.. t.Where(char.IsAsciiDigit)]);
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var gen) && gen >= 1 && gen <= reports.Count - 1 ? reports[gen - 1] : null;
    }

    /// <summary>The page text: one summary line per scope, then (when a scope is given) its rows; "missing only" hides owned rows.</summary>
    public static IEnumerable<string> Lines(IReadOnlyList<DexScopeReport> reports, DexScopeReport? scope, bool missingOnly = false)
    {
        foreach (var r in reports)
        {
            yield return r.Summary;
        }

        if (scope is null)
        {
            yield break;
        }

        yield return "";
        yield return $"{scope.Scope.Name}{(missingOnly ? " - not owned" : "")}";
        foreach (var row in scope.Rows.Where(r => !missingOnly || r.State != DexState.Owned))
        {
            yield return row.Text;
        }
    }
}

/// <summary>Task V15-7: builds a <see cref="LivingDexInput"/> from the library's saves (read only, nothing is written) and the Vault.</summary>
public static class LivingDexService
{
    /// <summary>The library games that have a save a Pokedex can be read from (Game Boy, GBA and DS games with a battery save on disk),
    /// as (title, library ROM path); the same games the Vault page offers.</summary>
    public static IReadOnlyList<(string Title, string RomPath)> Games(string libraryRoot, IEnumerable<LibraryEntry> entries) =>
    [
        .. entries
            .Where(e => e.System is not (GameSystem.Nintendo3DS or GameSystem.Unknown))
            .Select(e => (e.Title, RomPath: Path.Combine(libraryRoot, e.LibraryFileName)))
            .Where(g => File.Exists(LibrarySavePaths.BatterySavePath(g.RomPath)))
            .OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>Every readable save in <paramref name="games"/> (one ROM path per game) plus the Vault. A save Tallgrass cannot read is
    /// logged and skipped; eggs are not counted; legality is PKHeX's own check, run once per Pokemon.</summary>
    public static LivingDexInput Load(string libraryRoot, IEnumerable<(string Title, string RomPath)> games,
        Func<byte[], SaveFile?>? loadSave = null, Action<string>? log = null)
    {
        var holdings = new List<DexHolding>();
        var caught = new List<DexCaught>();
        foreach (var (title, rom) in games)
        {
            SaveFile? sav;
            try
            {
                sav = VaultService.OpenSave(rom, loadSave);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                log?.Invoke($"the save of {title} could not be read for the Living Dex: {ex.Message}");
                continue;
            }

            if (sav is null)
            {
                continue;
            }

            var found = new List<(PKM Pk, string Spot)>();
            for (var i = 0; i < sav.PartyCount; i++)
            {
                found.Add((sav.GetPartySlotAtIndex(i), $"Party slot {i + 1}"));
            }

            for (var b = 0; b < sav.BoxCount; b++)
            {
                for (var s = 0; s < sav.BoxSlotCount; s++)
                {
                    found.Add((sav.GetBoxSlotAtIndex(b, s), $"Box {b + 1}, slot {s + 1}"));
                }
            }

            found = [.. found.Where(f => f.Pk.Species > 0 && !f.Pk.IsEgg)];
            var legal = new bool[found.Count];
            Parallel.For(0, found.Count, i => legal[i] = VaultService.IsLegal(found[i].Pk));
            var natures = GameInfo.Strings.natures;
            for (var i = 0; i < found.Count; i++)
            {
                var pk = found[i].Pk;
                var nature = pk.Format >= 3 && (int)pk.Nature < natures.Length ? natures[(int)pk.Nature] : null;
                holdings.Add(new DexHolding(pk.Species, pk.IsShiny, legal[i], title, pk.Stat_Level > 0 ? pk.Stat_Level : pk.CurrentLevel, nature,
                    pk.OriginalTrainerName, found[i].Spot, CollectionExport.PartyBytes(pk), pk.Extension, Form: pk.Form));
            }

            var flagged = new HashSet<int>();
            for (var species = 1; species <= sav.MaxSpeciesID; species++)
            {
                if (sav.GetCaught((ushort)species))
                {
                    flagged.Add(species);
                }
            }

            caught.Add(new DexCaught(title, flagged, sav.MaxSpeciesID));
        }

        var store = new VaultStore(libraryRoot);
        foreach (var e in VaultService.List(libraryRoot, log))
        {
            var form = DexForms.Species.Contains(e.Species) ? VaultForm(store, e, log) : 0;
            holdings.Add(new DexHolding(e.Species, e.IsShiny, e.Legal, "Vault", e.Level, null, e.OriginalTrainer, "Vault", null, e.Format, e.FileName, form));
        }

        return new LivingDexInput(holdings, caught);
    }

    /// <summary>V146-5: the Vault index keeps no form, so the file is read for a species with counted forms; 0 when it cannot be read.</summary>
    private static int VaultForm(VaultStore store, VaultEntry entry, Action<string>? log)
    {
        try
        {
            var pk = EntityFormat.GetFromBytes(File.ReadAllBytes(store.PathFor(entry)), EntityFileExtension.GetContextFromExtension(entry.Format, EntityContext.None));
            return pk?.Form ?? 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"the Vault file {entry.FileName} could not be read for its form: {ex.Message}");
            return 0;
        }
    }
}

public static partial class VaultService
{
    /// <summary>The readable save of the game at <paramref name="romPath"/> (null when there is none); read only.</summary>
    internal static SaveFile? OpenSave(string romPath, Func<byte[], SaveFile?>? loadSave = null) =>
        Load(LibrarySavePaths.BatterySavePath(romPath), loadSave)?.Save;

    internal static bool IsLegal(PKM pk) => Legality(pk).Legal;
}
