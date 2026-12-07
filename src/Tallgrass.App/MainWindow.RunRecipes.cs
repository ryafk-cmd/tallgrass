using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V122-3: the Tools > Run recipes page. A Comfort feature: with Classic play style (ComfortFeatures off) the hub card is
/// hidden and Quick jump does not offer the page. The file pickers are the only window-bound part; the page itself is RunRecipesView.</summary>
public partial class MainWindow
{
    private RunRecipesView? _runRecipesView;

    internal RunRecipesView? RunRecipesPage => _runRecipesView;

    /// <summary>Where "Import" gets its file (null = cancelled). Tests replace it.</summary>
    internal Func<Task<string?>>? RunRecipeImportPicker { get; set; }

    /// <summary>Where "Export" gets its destination (null = cancelled); argument = the suggested file name. Tests replace it.</summary>
    internal Func<string, Task<string?>>? RunRecipeExportPicker { get; set; }

    private void OpenRunRecipes()
    {
        RunRecipesPanel.Children.Clear();
        _runRecipesView = new RunRecipesView(_libraryRoot, AllEntries(), PickRecipeImportAsync, PickRecipeExportAsync);
        RunRecipesPanel.Children.Add(_runRecipesView);
    }

    private async Task<string?> PickRecipeImportAsync()
    {
        if (RunRecipeImportPicker is not null)
        {
            return await RunRecipeImportPicker();
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import a run recipe",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Run recipe (.tgrecipe)") { Patterns = ["*.tgrecipe"] }, FilePickerFileTypes.All],
        });
        return files.Select(f => f.TryGetLocalPath()).OfType<string>().FirstOrDefault();
    }

    private async Task<string?> PickRecipeExportAsync(string suggested)
    {
        if (RunRecipeExportPicker is not null)
        {
            return await RunRecipeExportPicker(suggested);
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export a run recipe",
            SuggestedFileName = suggested,
            DefaultExtension = "tgrecipe",
            FileTypeChoices = [new FilePickerFileType("Run recipe (.tgrecipe)") { Patterns = ["*.tgrecipe"] }],
        });
        return file?.TryGetLocalPath();
    }
}
