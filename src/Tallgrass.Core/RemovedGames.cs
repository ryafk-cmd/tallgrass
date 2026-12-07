using System.Globalization;

namespace Tallgrass.Core;

/// <summary>One row of the Removed games list: the removal, the game it was made for, and whether Restore can bring it back.</summary>
public sealed record RemovedGameRow(RemovalReceipt Receipt, LibraryEntry Main, string ConsoleLabel, string WhenLine, int OlderVersions, bool CanRestore, string? Why);

/// <summary>Task V182-3 (plans/V182-1.md part 2): the removals still on record, as rows for the Removed games window. Restore itself is
/// <see cref="LibraryRemoval.Undo"/>.</summary>
public static class RemovedGames
{
    /// <summary>Newest removal first. A removal whose games are all listed again (re-imported or restored) is left out; one whose game
    /// file is gone cannot be restored, so <see cref="RemovedGameRow.Why"/> says how to bring it back. A damaged list reads as no rows.
    /// Times show in <paramref name="now"/>'s offset.</summary>
    public static IReadOnlyList<RemovedGameRow> Rows(string libraryRoot, DateTimeOffset now)
    {
        var listed = new LibraryImporter(libraryRoot).ReadManifest().Select(e => e.Sha256).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = new List<RemovedGameRow>();
        foreach (var receipt in LibraryRemoval.ReadList(libraryRoot).OrderByDescending(r => r.RemovedAtUtc))
        {
            if (receipt.Games.All(g => listed.Contains(g.Entry.Sha256)) || LibraryRemoval.MainEntry(receipt) is not { } main)
            {
                continue;
            }

            var rom = Path.Combine(libraryRoot, main.LibraryFileName);
            var canRestore = File.Exists(rom);
            // The file name, not the whole folder path: a long path wrapped mid-word in the dialog (V182-3 shots).
            var why = canRestore ? null : $"{Path.GetFileName(rom)} is missing from the library folder. Add the game again to bring it back.";
            var when = "Removed " + receipt.RemovedAtUtc.ToOffset(now.Offset).ToString("d MMM, HH:mm", CultureInfo.InvariantCulture);
            rows.Add(new(receipt, main, main.System.DisplayName(), when, receipt.Games.Count - 1, canRestore, why));
        }

        return rows;
    }

    /// <summary>"+1 older version" / "+2 older versions" for a hack chain; empty for a single game.</summary>
    public static string OlderLine(int olderVersions) => olderVersions switch
    {
        <= 0 => "",
        1 => "+1 older version",
        _ => $"+{olderVersions} older versions",
    };
}
