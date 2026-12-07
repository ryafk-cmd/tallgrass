namespace Tallgrass.App;

/// <summary>V200-32: the Nuzlocke run page (fix a run by hand), opened from a game's page; the page itself is NuzlockeRunView.</summary>
public partial class MainWindow
{
    private NuzlockeRunView? _nuzlockeRunView;

    internal NuzlockeRunView? NuzlockeRunPage => _nuzlockeRunView;

    private void OpenNuzlockeRun(Core.LibraryEntry game)
    {
        NuzlockeRunPanel.Children.Clear();
        // Review fix: the fixes are off while this game is open (the Player would save over them); the run shows its Pokémon as pictures.
        _nuzlockeRunView = new NuzlockeRunView(_libraryRoot, game, () => _launcher.IsRunning(game),
            BreedingSprites ?? new SpriteImages(Core.SpriteLibrary.ForLibrary(_libraryRoot, AllEntries(), Core.SpriteLibrary.DefaultCacheRoot)));
        NuzlockeRunPanel.Children.Add(_nuzlockeRunView);
    }
}
