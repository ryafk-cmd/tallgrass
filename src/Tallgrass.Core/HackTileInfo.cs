namespace Tallgrass.Core;

/// <summary>Task V12-3: what a hack's shelf tile says beyond its title: the base game it is built on, its author and (when the
/// title does not already carry it) its version, read from the library manifest and <see cref="HackCatalogue"/>. Facts the
/// catalogue does not know stay null, so a tile never shows "unknown".</summary>
public sealed record HackTileInfo(string? BasedOn, string? Author, string? Version, string? Provenance = null)
{
    /// <summary>Null for an official game. A hack the catalogue does not know still shows its base game.</summary>
    public static HackTileInfo? For(LibraryEntry entry, IReadOnlyList<LibraryEntry> manifest, HackCatalogue catalogue)
    {
        if (!entry.IsHack)
        {
            return null;
        }

        var record = catalogue.FindById(entry.HackId);
        var baseEntry = entry.BaseSha256 is null
            ? null
            : manifest.FirstOrDefault(e => string.Equals(e.Sha256, entry.BaseSha256, StringComparison.OrdinalIgnoreCase));
        var basedOn = baseEntry is null ? record?.BaseGame.FriendlyName : HackCatalogue.FriendlyGameName(baseEntry.Title);
        return new HackTileInfo(basedOn, record?.DisplayAuthor, record?.UsableVersion, record?.Provenance);
    }

    /// <summary>The lines under the title, each shown only when known: "Based on Pokémon Crystal", "by Vortyne".</summary>
    public IReadOnlyList<string> Lines
    {
        get
        {
            var lines = new List<string>();
            if (BasedOn is not null)
            {
                lines.Add("Based on " + BasedOn);
            }

            if (Author is not null)
            {
                lines.Add("by " + Author);
            }

            if (Provenance is not null)
            {
                lines.Add("From the " + Provenance);
            }

            return lines;
        }
    }
}
