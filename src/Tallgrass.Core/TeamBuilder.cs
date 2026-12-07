using System.Security.Cryptography;
using System.Text;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V111-4: one Pokemon Ryan owns, as the team builder offers it: held in a save (party or box) or in the Vault.
/// <see cref="Key"/> names the place it is held ("POKEMON RED|Box 1, slot 3" or "vault|Charmander Lv5.pk1"), which is what a saved set remembers.</summary>
public sealed record TeamPoolMon(string Key, DexHolding Holding)
{
    public int Species => Holding.Species;

    public string Name => SpeciesName.GetSpeciesName((ushort)Holding.Species, (int)LanguageID.English);

    /// <summary>"Charmander Lv5 (POKEMON RED, Box 1, slot 3)", without the legality word (V200-19 LF B2: the row shows a badge for it).</summary>
    public string Label => $"{Name}{(Holding.Shiny ? " (shiny)" : "")}{(Holding.Level > 0 ? $" Lv{Holding.Level}" : "")} ({Holding.Where}{(Holding.VaultFile is null ? ", " + Holding.Spot : "")})";

    /// <summary><see cref="Label"/> plus " - not legal" when PKHeX's legality check fails it (V200-19 LF B2: was the raw word "flagged").</summary>
    public string Text => Label + (Holding.Legal ? "" : " - not legal");

    /// <summary>The row text, so a list item that shows this record reads (and is announced) as <see cref="Text"/>.</summary>
    public override string ToString() => Text;

    public static string KeyOf(DexHolding h) => h.VaultFile is { } v ? "vault|" + v : h.Where + "|" + h.Spot;
}

/// <summary>One member of a saved set: where the Pokemon was held when the set was saved, plus enough to recognise it again.</summary>
public sealed class TeamSetMember
{
    public string Key { get; set; } = "";
    public int Species { get; set; }
    public int Level { get; set; }
    public string Where { get; set; } = "";
    public string Ot { get; set; } = "";
}

/// <summary>A named team of up to <see cref="TeamStore.MaxMembers"/> Pokemon (teams/&lt;name&gt;.json). It stores references, never the
/// Pokemon: saves and the Vault stay the only place a Pokemon lives.</summary>
public sealed class TeamSet
{
    public string Name { get; set; } = "";
    public List<TeamSetMember> Members { get; set; } = [];
    public string SavedAt { get; set; } = "";
}

/// <summary>A set member matched against what is held now. <see cref="Mon"/> is null when the Pokemon is not held any more.</summary>
public sealed record ResolvedTeamMember(TeamSetMember Member, TeamPoolMon? Mon)
{
    /// <summary>"Charmander Lv5 (POKEMON RED, Box 1, slot 3) - legal", or "Charmander Lv5 (POKEMON RED): not held any more".</summary>
    public string Text => Mon is null
        ? $"{SpeciesName.GetSpeciesName((ushort)Member.Species, (int)LanguageID.English)} Lv{Member.Level} ({Member.Where}): not held any more"
        : $"{Mon.Label} - {(Mon.Holding.Legal ? "legal" : "not legal")}";
}

public static class TeamPool
{
    /// <summary>Every Pokemon held in a save or the Vault, in species order (then game, then spot). Read only.</summary>
    public static IReadOnlyList<TeamPoolMon> Build(LivingDexInput input) =>
    [
        .. input.Holdings
            .Select(h => new TeamPoolMon(TeamPoolMon.KeyOf(h), h))
            .OrderBy(m => m.Species)
            .ThenBy(m => m.Holding.Where, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.Holding.Spot, StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>Reads the library's saves and the Vault (nothing is written).</summary>
    public static IReadOnlyList<TeamPoolMon> Load(string libraryRoot, IEnumerable<LibraryEntry> entries,
        Func<byte[], SaveFile?>? loadSave = null, Action<string>? log = null) =>
        Build(LivingDexService.Load(libraryRoot, LivingDexService.Games(libraryRoot, entries), loadSave, log));

    /// <summary>The Pokemon as PKHeX would show it, or null when its file is gone or unreadable.</summary>
    public static PKM? Pokemon(string libraryRoot, TeamPoolMon mon)
    {
        try
        {
            var h = mon.Holding;
            var data = h.Data ?? (h.VaultFile is { } f ? File.ReadAllBytes(Path.Combine(new VaultStore(libraryRoot).FolderPath, Path.GetFileName(f))) : null);
            if (data is null)
            {
                return null;
            }

            // V166-RL: a Gen 5 party record is 220 bytes, the same size as a BK4 file, so size-guessing returned a BK4 (species 33537) and the calculator refused it.
            return h.Extension == "pk5" && data.Length == 220
                ? new PK5(data)
                : EntityFormat.GetFromBytes(data, EntityFileExtension.GetContextFromExtension(h.Extension, EntityContext.None));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>Reads and writes the saved sets: one JSON file per set under the library's teams folder (listed in
/// <see cref="LibraryBackup.TallgrassDataFolders"/>).</summary>
public sealed class TeamStore(string libraryRoot)
{
    public const string FolderName = "teams";
    public const int MaxMembers = 6;
    public const int MaxNameLength = 40;

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    /// <summary>The name as it is kept: trimmed, inner spaces collapsed, at most <see cref="MaxNameLength"/> characters, no control characters.</summary>
    public static string CleanName(string? name)
    {
        var parts = (name ?? "").Where(c => !char.IsControl(c)).ToArray();
        var text = string.Join(' ', new string(parts).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return text.Length > MaxNameLength ? text[..MaxNameLength].TrimEnd() : text;
    }

    /// <summary>Two names that differ only by case are the same set; the hash keeps names that clean to the same letters apart.</summary>
    public string PathFor(string name)
    {
        var clean = CleanName(name);
        var safe = new string([.. clean.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(clean.ToUpperInvariant())))[..6].ToLowerInvariant();
        return Path.Combine(FolderPath, (safe.Length == 0 ? "team" : safe) + "-" + hash + ".json");
    }

    /// <summary>Every saved set, by name. A damaged file is moved aside (and reported through <paramref name="onQuarantined"/>); it is not listed.</summary>
    public IReadOnlyList<TeamSet> List(Action<string>? onQuarantined = null)
    {
        if (!Directory.Exists(FolderPath))
        {
            return [];
        }

        var sets = new List<TeamSet>();
        foreach (var file in Directory.EnumerateFiles(FolderPath, "*.json"))
        {
            var set = ManifestRecovery.ReadOrQuarantine<TeamSet?>(file, null, onQuarantined);
            if (set is { Name.Length: > 0 })
            {
                sets.Add(set);
            }
        }

        return [.. sets.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)];
    }

    public TeamSet? Read(string name, Action<string>? onQuarantined = null)
    {
        var path = PathFor(name);
        return File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<TeamSet?>(path, null, onQuarantined) : null;
    }

    /// <summary>Saves (or replaces) the set called <paramref name="name"/> with <paramref name="members"/>. Returns a plain-English
    /// message; the set is written only when it says "Saved".</summary>
    public string Save(string name, IReadOnlyList<TeamPoolMon> members, DateTimeOffset now)
    {
        var clean = CleanName(name);
        if (clean.Length == 0)
        {
            return "Give the team a name first.";
        }

        if (members.Count == 0)
        {
            return "Add at least one Pokémon to the team first.";
        }

        if (members.Count > MaxMembers)
        {
            return $"A team holds at most {MaxMembers} Pokémon.";
        }

        var set = new TeamSet
        {
            Name = clean,
            SavedAt = now.ToString("o", System.Globalization.CultureInfo.InvariantCulture),
            Members = [.. members.Select(m => new TeamSetMember
            {
                Key = m.Key, Species = m.Species, Level = m.Holding.Level, Where = m.Holding.Where, Ot = m.Holding.Ot,
            })],
        };
        try
        {
            Directory.CreateDirectory(FolderPath);
            VersionedJson.Write(PathFor(clean), set);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"The team could not be saved ({ex.Message}).";
        }

        return $"Saved team \"{clean}\" ({members.Count} Pokémon).";
    }

    public bool Delete(string name)
    {
        var path = PathFor(name);
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

public static class TeamSets
{
    /// <summary>Matches each member to what is held now: the same place with the same species first; otherwise the same game, species,
    /// level and trainer (the Pokemon was moved to another box slot); otherwise it is not held any more. One held Pokemon is never used twice.</summary>
    public static IReadOnlyList<ResolvedTeamMember> Resolve(TeamSet set, IReadOnlyList<TeamPoolMon> pool)
    {
        var used = new HashSet<string>();
        var result = new ResolvedTeamMember[set.Members.Count];
        for (var i = 0; i < set.Members.Count; i++)
        {
            var m = set.Members[i];
            var exact = pool.FirstOrDefault(p => p.Key == m.Key && p.Species == m.Species && !used.Contains(p.Key));
            var found = exact ?? pool.FirstOrDefault(p => !used.Contains(p.Key) && p.Species == m.Species && p.Holding.Level == m.Level
                && string.Equals(p.Holding.Where, m.Where, StringComparison.Ordinal) && p.Holding.Ot == m.Ot);
            if (found is not null)
            {
                used.Add(found.Key);
            }

            result[i] = new ResolvedTeamMember(m, found);
        }

        return result;
    }

    /// <summary>"6 Pokemon: 5 legal, 1 not legal" and, where it applies, how many are no longer held.</summary>
    public static string Summary(IReadOnlyList<ResolvedTeamMember> members)
    {
        var held = members.Where(m => m.Mon is not null).ToList();
        var flagged = held.Count(m => !m.Mon!.Holding.Legal);
        var text = $"{members.Count} Pokémon: {held.Count - flagged} legal, {flagged} not legal";
        var gone = members.Count - held.Count;
        return gone > 0 ? text + $", {gone} not held any more" : text;
    }

    /// <summary>The held members as Pokemon Showdown text (PKHeX's own exporter), or null when none of them can be read.</summary>
    public static string? Showdown(string libraryRoot, IEnumerable<TeamPoolMon> members)
    {
        var sets = members.Select(m => TeamPool.Pokemon(libraryRoot, m)).OfType<PKM>()
            .Select(p => ShowdownParsing.GetShowdownText(p).TrimEnd()).ToList();
        return sets.Count == 0 ? null : string.Join(Environment.NewLine + Environment.NewLine, sets) + Environment.NewLine;
    }
}
