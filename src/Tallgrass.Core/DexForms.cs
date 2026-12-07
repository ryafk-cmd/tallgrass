using System.Globalization;
using System.Text;
using System.Text.Json;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One collectible form: the species, PKHeX's form number and name, and the games (display names) it can be found in.</summary>
public sealed record DexForm(int Species, string SpeciesName, int Form, string FormName, IReadOnlyList<string> Games)
{
    /// <summary>"Unown !", "Shellos East", "Rattata Alola".</summary>
    public string Name => $"{SpeciesName} {FormName}";
}

/// <summary>One Forms row of the Living Dex: a form, whether a matching Pokemon is held and where.</summary>
public sealed record FormRow(DexForm Form, bool Owned, IReadOnlyList<string> Where)
{
    /// <summary>"#201 Unown ! - owned (Vault)", "#422 Shellos East - missing (find it in Diamond, Pearl)".</summary>
    public string Text => $"#{Form.Species.ToString("000", CultureInfo.InvariantCulture)} {Form.Name} - " + (Owned
        ? "owned (" + string.Join(", ", Where) + ")"
        : Form.Games.Count == 0 ? "missing (event only)" : "missing (find it in " + string.Join(", ", Form.Games) + ")");
}

public sealed record FormReport(int Owned, int Total, IReadOnlyList<FormRow> Rows)
{
    public int Percent => Total == 0 ? 0 : (int)Math.Round(100.0 * Owned / Total, MidpointRounding.AwayFromZero);

    /// <summary>"Forms: 12 of 120 (10%)".</summary>
    public string Summary => $"{DexForms.ScopeName}: {Owned} of {Total} ({Percent}%)";
}

/// <summary>Task V146-5: the forms collection. Which alternate forms (Unown letters, Burmy cloaks, Deerling seasons, Alolan forms ...)
/// of the Living Dex's species are held in a save or the Vault. Form counts and names are PKHeX.Core's; which forms count and which
/// games have them is the hand-written table Data/forms.json (sources in its "source" field and plans/V146-5.md). Pure: the
/// holdings come from <see cref="LivingDexService"/>.</summary>
public static class DexForms
{
    public const string ScopeName = "Forms";

    /// <summary>The line above the Forms rows: what is counted and what is not.</summary>
    public const string Note = "Forms a Pokémon keeps in the box, for Pokémon #001 to #649. Battle-only forms (Castform, Cherrim, Darmanitan, Meloetta), "
        + "held-item forms (Giratina, Arceus, Genesect), Shaymin Sky, Keldeo Resolute and event-only forms are not counted.";

    private static readonly Lazy<IReadOnlyList<DexForm>> Embedded = new(Load);

    /// <summary>Every counted form, in species then form order.</summary>
    public static IReadOnlyList<DexForm> Entries => Embedded.Value;

    /// <summary>The species that have counted forms (the Vault reads a file only for these).</summary>
    public static IReadOnlySet<int> Species { get; } = new HashSet<int>(Embedded.Value.Select(f => f.Species));

    public static FormReport Build(LivingDexInput input, bool shinyOnly = false, bool legalOnly = false)
    {
        var held = input.Holdings
            .Where(h => (!shinyOnly || h.Shiny) && (!legalOnly || h.Legal) && Species.Contains(h.Species))
            .GroupBy(h => (h.Species, h.Form))
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(h => h.Where).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase)]);
        var rows = Entries.Select(f => held.TryGetValue((f.Species, f.Form), out var where) ? new FormRow(f, true, where) : new FormRow(f, false, [])).ToList();
        return new FormReport(rows.Count(r => r.Owned), rows.Count, rows);
    }

    /// <summary>One species' heading on the Forms list: "#201 Unown · 1 of 28".</summary>
    public static string Heading(IReadOnlyList<FormRow> species) =>
        $"#{species[0].Form.Species.ToString("000", CultureInfo.InvariantCulture)} {species[0].Form.SpeciesName} · {species.Count(r => r.Owned)} of {species.Count}";

    /// <summary>One species' detail lines, one per shared answer instead of one per form: "East: owned (Vault)",
    /// "A, B, C: find in Gold and Silver, Crystal" (Unown A to Z share their games; ! and ? get their own line).</summary>
    public static IReadOnlyList<string> WhereLines(IReadOnlyList<FormRow> species) =>
    [
        .. species.Where(r => r.Owned).GroupBy(r => string.Join(", ", r.Where))
            .Select(g => $"{Names([.. g])}: owned ({g.Key})"),
        .. species.Where(r => !r.Owned).GroupBy(r => string.Join(", ", r.Form.Games))
            .Select(g => $"{Names([.. g])}: " + (g.Key.Length == 0 ? "event only" : "find in " + g.Key)),
    ];

    /// <summary>"A to Z" for a long run of forms in a row (Unown), else the names ("Heat, Wash, Frost, Fan, Mow": "Heat to Mow" says nothing).</summary>
    private static string Names(List<FormRow> rows) =>
        rows.Count >= 8 && rows[^1].Form.Form - rows[0].Form.Form == rows.Count - 1
            ? $"{rows[0].Form.FormName} to {rows[^1].Form.FormName}"
            : string.Join(", ", rows.Select(r => r.Form.FormName));

    private static List<DexForm> Load()
    {
        var asm = typeof(DexForms).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith(".forms.json", StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        using var doc = JsonDocument.Parse(reader.ReadToEnd());
        var games = doc.RootElement.GetProperty("games").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal);
        var strings = GameInfo.Strings;
        var list = new List<DexForm>();
        foreach (var s in doc.RootElement.GetProperty("species").EnumerateArray())
        {
            var species = (ushort)s.GetProperty("species").GetInt32();
            var names = FormConverter.GetFormList(species, strings.types, strings.forms, GameInfo.GenderSymbolUnicode, EntityContext.Gen7);
            var speciesName = SpeciesName.GetSpeciesName(species, (int)LanguageID.English);
            foreach (var g in s.GetProperty("groups").EnumerateArray())
            {
                var where = g.GetProperty("games").GetString()!.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Where(c => c != "event").Select(c => games[c]).ToList();
                foreach (var form in Range(g.GetProperty("forms").GetString()!))
                {
                    list.Add(new DexForm(species, speciesName, form, names[form], where));
                }
            }
        }

        return [.. list.OrderBy(f => f.Species).ThenBy(f => f.Form)];
    }

    /// <summary>"0-25" or "3" to the form numbers.</summary>
    private static IEnumerable<int> Range(string text)
    {
        var parts = text.Split('-');
        var first = int.Parse(parts[0], CultureInfo.InvariantCulture);
        var last = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : first;
        return Enumerable.Range(first, last - first + 1);
    }
}
