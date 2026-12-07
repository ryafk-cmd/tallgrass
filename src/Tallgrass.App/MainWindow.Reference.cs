using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V120-3: the Game page's "Pokemon reference" card (plans/V120-1.md section 3). A Comfort feature: with Classic play style
/// the card is not built. It finds species by name prefix in the game's own generation, shows types and base stats, and hides where a
/// Pokemon evolves and what it learns until the player turns the per-game switch on. Encounter places are never shown.</summary>
public partial class MainWindow
{
    /// <summary>V162-3: where "Save as CSV" gets its destination (null = cancelled); argument = the suggested file name. Tests replace it.</summary>
    internal Func<string, Task<string?>>? FinderCsvPicker { get; set; }

    private async Task<string?> PickFinderCsvPathAsync(string suggested)
    {
        if (FinderCsvPicker is not null)
        {
            return await FinderCsvPicker(suggested);
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the finder list",
            SuggestedFileName = suggested,
            DefaultExtension = "csv",
            FileTypeChoices = [new FilePickerFileType("Spreadsheet (.csv)") { Patterns = ["*.csv"] }],
        });
        return file?.TryGetLocalPath();
    }

    /// <summary>V200-13 step 1.5: the card itself is <see cref="ReferenceCardView"/>; the window hands it what is its own.</summary>
    internal void AddReferenceCard(LibraryEntry entry, string romPath) =>
        GameHub._gameLower!.Children.Add(ReferenceCardView.Build(entry, romPath, new ReferenceCardView.Host(
            _libraryRoot,
            () => BreedingSprites ?? new SpriteImages(SpriteLibrary.ForLibrary(_libraryRoot, AllEntries(), SpriteLibrary.DefaultCacheRoot)),
            PickFinderCsvPathAsync,
            ShowStatus,
            () => GetTopLevel(this)?.Clipboard)));
}
