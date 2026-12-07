using System.Globalization;
using System.Text;
using System.Text.Json;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>
/// Task V142-3: the species a player wants (Comfort, want-list), kept in <library>\want-list.json as
/// <c>{"version":1,"species":[150,151]}</c>. A missing file is an empty list. An unreadable file is also an empty list, and the next
/// save first moves it aside to want-list.json.unreadable so nothing typed by hand is lost. Only National Dex numbers 1-649 are kept.
/// </summary>
public sealed class WantList
{
    public const string FileName = "want-list.json";
    public const int MaxSpecies = SpeciesFinder.LastSpecies;

    private readonly SortedSet<int> _species;

    private WantList(IEnumerable<int> species, bool unreadable)
    {
        _species = [.. species.Where(Valid)];
        Unreadable = unreadable;
    }

    public static WantList Empty => new([], false);

    /// <summary>True when the file was there but could not be read; the list then starts empty.</summary>
    public bool Unreadable { get; private set; }

    public IReadOnlyCollection<int> Species => _species;

    public bool Contains(int species) => _species.Contains(species);

    /// <summary>False when the number is outside 1-649 or already on the list.</summary>
    public bool Add(int species) => Valid(species) && _species.Add(species);

    public bool Remove(int species) => _species.Remove(species);

    public static string PathFor(string libraryRoot) => Path.Combine(libraryRoot, FileName);

    private static bool Valid(int species) => species is >= 1 and <= MaxSpecies;

    public static WantList Load(string libraryRoot, Action<string>? log = null)
    {
        var path = PathFor(libraryRoot);
        if (!File.Exists(path))
        {
            return Empty;
        }

        try
        {
            return new(Parse(File.ReadAllText(path, Encoding.UTF8)), false);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or FormatException or InvalidOperationException)
        {
            log?.Invoke($"want list: {path} not readable: {ex.Message}");
            return new([], true);
        }
    }

    /// <summary>The species numbers in the file text; throws <see cref="JsonException"/> or <see cref="FormatException"/> when it is not a want list.</summary>
    public static IReadOnlyList<int> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("species", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("no species list");
        }

        return [.. list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out _)).Select(e => e.GetInt32())];
    }

    public string ToJson() => "{\"version\":1,\"species\":[" + string.Join(',', _species.Select(s => s.ToString(CultureInfo.InvariantCulture))) + "]}";

    public void Save(string libraryRoot)
    {
        var path = PathFor(libraryRoot);
        if (Unreadable && File.Exists(path))
        {
            File.Move(path, path + ".unreadable", overwrite: true);
            Unreadable = false;
        }

        Directory.CreateDirectory(libraryRoot);
        AtomicFile.WriteAllText(path, ToJson());
    }

    public static string Name(int species) => SpeciesFinder.NameOf(species);

    /// <summary>"#150 Mewtwo".</summary>
    public static string Label(int species) => $"#{species.ToString("000", CultureInfo.InvariantCulture)} {Name(species)}";
}

/// <summary>What the have and want export did: a sentence for the page, and the two files when it worked.</summary>
public sealed record HaveWantResult(bool Ok, string Message, string? CsvFile = null, string? TextFile = null);

/// <summary>
/// Task V142-3: the have and want sheet for a trade partner. Have = every species held now in a save or the Vault (the National Living
/// Dex, no filters) with where; Want = the want list with each species' state now. Written beside the Vault CSV in <library>\Exports as
/// a CSV (UTF-8 with BOM, CRLF) and a plain text file to paste into a chat. Local files only; saves and the Vault are only read.
/// </summary>
public static class HaveWantExport
{
    public static readonly string[] Header = ["List", "Number", "Species", "Notes"];

    public static IReadOnlyList<string[]> Rows(DexScopeReport national, WantList want)
    {
        var rows = new List<string[]>();
        foreach (var row in national.Rows.Where(r => r.State == DexState.Owned))
        {
            rows.Add(["Have", Number(row.Species), row.Name, string.Join(", ", row.Where)]);
        }

        var bySpecies = national.Rows.ToDictionary(r => r.Species);
        foreach (var species in want.Species)
        {
            rows.Add(["Want", Number(species), WantList.Name(species), bySpecies.TryGetValue(species, out var r) ? StateText(r) : "missing"]);
        }

        return rows;
    }

    /// <summary>The paste-into-a-chat text: a Have block and a Want block, one "#025 Pikachu (where)" line each, "(none)" when empty.</summary>
    public static string Text(IReadOnlyList<string[]> rows, DateTimeOffset now)
    {
        var text = new StringBuilder();
        text.Append("Have and want list, ").Append(now.ToString("d MMM yyyy", CultureInfo.InvariantCulture)).Append("\r\n");
        foreach (var list in new[] { "Have", "Want" })
        {
            var part = rows.Where(r => r[0] == list).ToList();
            text.Append("\r\n").Append(list).Append(" (").Append(part.Count.ToString(CultureInfo.InvariantCulture)).Append(")\r\n");
            if (part.Count == 0)
            {
                text.Append("(none)\r\n");
            }

            foreach (var r in part)
            {
                text.Append('#').Append(r[1]).Append(' ').Append(r[2]);
                if (r[3].Length > 0)
                {
                    text.Append(" (").Append(r[3]).Append(')');
                }

                text.Append("\r\n");
            }
        }

        return text.ToString();
    }

    /// <summary>"Have and want 2026-10-15 0300"; a "(2)" suffix when either file of that name is taken.</summary>
    public static string Stem(DateTimeOffset now, Func<string, bool> taken)
    {
        var stem = "Have and want " + now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture);
        var name = stem;
        for (var n = 2; taken(name + ".csv") || taken(name + ".txt"); n++)
        {
            name = $"{stem} ({n})";
        }

        return name;
    }

    public static HaveWantResult Export(string libraryRoot, DexScopeReport national, WantList want, DateTimeOffset now)
    {
        var rows = Rows(national, want);
        if (rows.Count == 0)
        {
            return new(false, "Nothing to export yet: you hold no Pokémon and the want list is empty.");
        }

        try
        {
            var folder = CollectionExport.Folder(libraryRoot);
            Directory.CreateDirectory(folder);
            var stem = Path.Combine(folder, Stem(now, n => File.Exists(Path.Combine(folder, n))));
            var utf8 = new UTF8Encoding(true);
            byte[] csv = [.. utf8.GetPreamble(), .. utf8.GetBytes(CollectionCsv.Build(Header, rows))];
            byte[] txt = [.. utf8.GetPreamble(), .. utf8.GetBytes(Text(rows, now))];
            AtomicFile.WriteAllBytes(stem + ".csv", csv);
            try
            {
                AtomicFile.WriteAllBytes(stem + ".txt", txt);
            }
            catch
            {
                // Both files or neither: a lone .csv would look like a finished export.
                try { File.Delete(stem + ".csv"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }

            var have = rows.Count(r => r[0] == "Have");
            return new(true, $"Exported {have} you have and {rows.Count - have} you want to {stem}.csv and .txt.", stem + ".csv", stem + ".txt");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, $"The files could not be written ({ex.Message}). Check that the library folder is not read-only and has free space, then try again.");
        }
    }

    private static string Number(int species) => species.ToString("000", CultureInfo.InvariantCulture);

    private static string StateText(DexRow row) => row.State switch
    {
        DexState.Owned => "held now (" + string.Join(", ", row.Where) + ")",
        DexState.CaughtGone => "caught, not held",
        _ => "missing",
    };
}
