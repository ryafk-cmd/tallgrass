using System.Globalization;
using System.Text;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>What a CSV export did: a sentence for the status line, and the file and row count when it worked.</summary>
public sealed record CsvExportResult(bool Ok, string Message, string? File = null, int Rows = 0);

/// <summary>
/// Task V138-5: the Vault as a spreadsheet file in <library>\Exports (the same folder as a single-Pokemon export). One row per Vault Pokemon:
/// species, level, nature, ability, IVs (HP/Atk/Def/SpA/SpD/Spe), ball, shiny, OT, game and save (the Vault file's name). Nature, ability
/// and ball are blank for Game Boy and Game Boy Color Pokemon, which have none. The file is written locally and never uploaded; the
/// Vault and every save are only read.
/// </summary>
public static class CollectionCsv
{
    public static readonly string[] Header = ["Species", "Level", "Nature", "Ability", "IVs", "Ball", "Shiny", "OT", "Game", "Save"];

    /// <summary>One CSV field: quoted when it holds a comma, quote or line break (quotes doubled). A text that starts with = + - @ or a tab
    /// gets a leading apostrophe so a spreadsheet shows it as text instead of running it as a formula (trainer names are free text).</summary>
    public static string Quote(string text)
    {
        if (text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            text = "'" + text;
        }

        return text.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : text;
    }

    /// <summary>The whole file text: the header and one line per row, lines ended with CRLF (what spreadsheets expect).</summary>
    public static string Build(IEnumerable<IReadOnlyList<string>> rows) => Build(Header, rows);

    /// <summary>The same with another header (V142-3: the have and want sheet).</summary>
    public static string Build(IReadOnlyList<string> header, IEnumerable<IReadOnlyList<string>> rows)
    {
        var text = new StringBuilder();
        text.Append(string.Join(',', header.Select(Quote))).Append("\r\n");
        foreach (var row in rows)
        {
            text.Append(string.Join(',', row.Select(Quote))).Append("\r\n");
        }

        return text.ToString();
    }

    /// <summary>The row for one Pokemon read from its file. Anything the format does not hold is blank, never guessed.</summary>
    public static string[] Row(PKM pk, string game, string save)
    {
        var strings = GameInfo.Strings;
        var modern = pk.Format >= 3;
        var ability = modern && pk.Ability > 0 && pk.Ability < strings.abilitylist.Length ? strings.abilitylist[pk.Ability] : "";
        var ball = modern && pk.Ball > 0 && pk.Ball < strings.balllist.Length ? strings.balllist[pk.Ball] : "";
        var nature = modern && (int)pk.Nature < strings.natures.Length ? strings.natures[(int)pk.Nature] : "";
        return
        [
            SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English),
            pk.CurrentLevel.ToString(CultureInfo.InvariantCulture),
            nature,
            ability,
            string.Create(CultureInfo.InvariantCulture, $"{pk.IV_HP}/{pk.IV_ATK}/{pk.IV_DEF}/{pk.IV_SPA}/{pk.IV_SPD}/{pk.IV_SPE}"),
            ball,
            pk.IsShiny ? "Yes" : "No",
            pk.OriginalTrainerName,
            game,
            save,
        ];
    }

    /// <summary>The row for a Vault entry whose file could not be read: only what the index holds, the rest blank.</summary>
    public static string[] Row(VaultEntry entry) =>
    [
        entry.SpeciesName, entry.Level.ToString(CultureInfo.InvariantCulture), "", "", "", "", entry.IsShiny ? "Yes" : "No",
        entry.OriginalTrainer, entry.FromGame, entry.FileName,
    ];

    /// <summary>"Vault 2026-10-12 2015.csv".</summary>
    public static string FileName(DateTimeOffset now, Func<string, bool> taken)
    {
        var stem = "Vault " + now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture);
        var name = stem + ".csv";
        for (var n = 2; taken(name); n++)
        {
            name = $"{stem} ({n}).csv";
        }

        return name;
    }

    /// <summary>Writes the Vault to <library>\Exports as a UTF-8 file with a byte-order mark (so Excel reads the accents). Never changes the Vault.</summary>
    public static CsvExportResult ExportVault(string libraryRoot, DateTimeOffset now, Action<string>? log = null)
    {
        try
        {
            var store = new VaultStore(libraryRoot);
            var entries = VaultService.List(libraryRoot, log, repair: false);
            if (entries.Count == 0)
            {
                return new(false, "The Vault is empty, so there is nothing to export.");
            }

            var rows = new List<string[]>();
            var unread = 0;
            foreach (var entry in entries)
            {
                string[]? row = null;
                try
                {
                    var data = File.ReadAllBytes(store.PathFor(entry));
                    var context = EntityFileExtension.GetContextFromExtension(entry.Format, EntityContext.None);
                    if (EntityFormat.GetFromBytes(data, context) is { Species: > 0 } pk)
                    {
                        row = Row(pk, entry.FromGame, entry.FileName);
                    }
                }
                catch (Exception ex)
                {
                    log?.Invoke($"csv export: {entry.FileName} not readable: {ex.Message}");
                }

                if (row is null)
                {
                    unread++;
                    row = Row(entry);
                }

                rows.Add(row);
            }

            var folder = CollectionExport.Folder(libraryRoot);
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, FileName(now, n => File.Exists(Path.Combine(folder, n))));
            var utf8 = new UTF8Encoding(true);
            AtomicFile.WriteAllBytes(file, [.. utf8.GetPreamble(), .. utf8.GetBytes(Build(rows))]);
            var note = unread > 0 ? $" {unread} could not be read in full and have blank columns." : "";
            return new(true, $"Exported {rows.Count} Pokémon to {file}.{note}", file, rows.Count);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, $"The file could not be written ({ex.Message}). Check that the library folder is not read-only and has free space, then try again.");
        }
    }
}
