using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V14-6: a game's party as Pokemon Showdown text (PKHeX.Core's own exporter), for the "Copy team" action.
/// <see cref="Text"/> is null when there is nothing to copy and <see cref="Message"/> then says why in plain English.</summary>
public sealed record ShowdownTeamResult(string? Text, string Message);

public static class ShowdownTeam
{
    /// <summary>The Showdown export of every non-empty party slot, one set per block, blank line between sets.</summary>
    public static string? FromSave(SaveFile sav)
    {
        var sets = sav.PartyData.Where(p => p.Species != 0).Select(p => ShowdownParsing.GetShowdownText(p).TrimEnd()).ToList();
        return sets.Count == 0 ? null : string.Join(Environment.NewLine + Environment.NewLine, sets) + Environment.NewLine;
    }

    /// <summary>Reads the newest save next to <paramref name="romPath"/> (the file the game writes on quit or in-game save).</summary>
    public static ShowdownTeamResult ForGame(string title, GameSystem system, string romPath, Func<byte[], SaveFile?>? loadSave = null)
    {
        if (system is GameSystem.Nintendo3DS)
        {
            return new ShowdownTeamResult(null, $"{title}: Tallgrass cannot read 3DS saves yet, so there is no team to copy.");
        }

        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (!File.Exists(savePath))
        {
            return new ShowdownTeamResult(null, $"{title} has no save yet. Play it and save in the game first.");
        }

        try
        {
            var bytes = File.ReadAllBytes(savePath);
            var sav = loadSave is not null ? loadSave(bytes) : SaveUtil.TryGetSaveFile(bytes, out var found) ? found : null;
            if (sav is null)
            {
                return new ShowdownTeamResult(null, $"{title}: the save could not be read.");
            }

            var text = FromSave(sav);
            return text is null
                ? new ShowdownTeamResult(null, $"{title}: the saved party is empty.")
                : new ShowdownTeamResult(text, $"{title}: team copied.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ShowdownTeamResult(null, $"{title}: the save could not be opened ({ex.Message}).");
        }
    }
}
