using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V150-4: the team picture (a PNG of six Pokémon, saved on this PC; nothing uploaded). A Comfort feature: off in Classic.
/// Two doors, one feature: Team builder > Team > "Save team picture" and a game page's Options > "Team picture" (its newest save's party).</summary>
public partial class MainWindow
{
    /// <summary>Asks for a folder (default Pictures\Tallgrass), writes the picture there (never over an older one) and shows it in Explorer.</summary>
    internal async Task<string> SaveTeamPictureAsync(byte[] png, string fileName)
    {
        var folder = await PickCardFolderAsync("Where should the team picture go?");
        if (folder is null)
        {
            return "No picture saved: no folder chosen.";
        }

        var path = YearCardRenderer.WriteCard(png, folder, fileName);
        RevealFile(path);
        return $"Saved to {path}";
    }

    /// <summary>The game page's "Team picture": the party in the game's newest save.</summary>
    internal async Task<string> CreateTeamPictureAsync(LibraryEntry entry)
    {
        try
        {
            var now = DateTimeOffset.Now;
            var party = await Task.Run(() => GameParty.FromGame(entry.System, Path.Combine(_libraryRoot, entry.LibraryFileName)));
            if (party.Count == 0)
            {
                return $"{entry.Title}: no party to draw (the save has none, or it could not be read).";
            }

            var model = TeamPicture.ForGame(entry.Title, party, now);
            var sprites = new SpriteImages(SpriteLibrary.ForLibrary(_libraryRoot, AllEntries(), SpriteLibrary.DefaultCacheRoot));
            var png = await TeamCardRenderer.RenderAsync(model, sprites);
            return $"{entry.Title}: " + await SaveTeamPictureAsync(png, TeamPicture.FileName(entry.Title, now));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // never in the async void menu handler (it would crash the app), as Journey card (review L8)
            AppDiagnostics.Log.Error($"team picture for {entry.Title} failed", ex);
            return $"{entry.Title}: the team picture could not be saved ({ex.Message}).";
        }
    }
}
