using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V119-4: Export save, Import save and Open save folder in the Game page's Options menu. The work is Core's
/// <see cref="SaveTransfer"/> (an import is checked, then the live save is copied into its save history, then replaced); this file asks for
/// the file and says the result in one plain line. The Vault is not involved.</summary>
public partial class MainWindow
{
    /// <summary>Where "Export save" gets its destination (null = cancelled); argument = the suggested file name. Tests replace it.</summary>
    internal Func<string, Task<string?>>? SaveExportPicker { get; set; }

    /// <summary>Where "Import save" gets the file to bring in (null = cancelled). Tests replace it.</summary>
    internal Func<Task<string?>>? SaveImportPicker { get; set; }

    internal const string NoSaveReason = "This game has no save yet; play it once first.";

    /// <summary>Adds the three menu items. Export is greyed out with its reason when the game has no save; Import stays on (a game with no
    /// save can take one) and refuses while the game is running.</summary>
    internal void AddSaveOptions(MenuFlyout menu, LibraryEntry entry, TextBlock status)
    {
        var savePath = LibrarySavePaths.BatterySavePath(_libraryRoot, entry);
        var hasSave = File.Exists(savePath);

        void Add(string label, bool enabled, string? reason, Func<Task<string>> run)
        {
            var item = new MenuItem { Header = label, Name = "GameOption" + label.Replace(" ", "", StringComparison.Ordinal), IsEnabled = enabled };
            if (!enabled && reason is not null)
            {
                ToolTip.SetTip(item, reason);
            }

            item.Click += (_, _) => CrashNet.SafeAsync(async () =>
            {
                status.Text = await run();
                status.IsVisible = true;
            });
            menu.Items.Add(item);
            GameHub._gameOptionLabels.Add(label);
        }

        if (FeatureCatalogue.GamePageHas("save-export-import", entry))
        {
            Add("Export save", hasSave, NoSaveReason, () => ExportSaveAsync(entry));
            Add("Import save", true, null, () => ImportSaveAsync(entry));
        }

        if (FeatureCatalogue.GamePageHas("open-save-folder", entry))
        {
            Add("Open save folder", true, null, () => Task.FromResult(OpenSaveFolder(entry)));
        }
    }

    internal async Task<string> ExportSaveAsync(LibraryEntry entry)
    {
        var live = LibrarySavePaths.BatterySavePath(_libraryRoot, entry);
        if (!File.Exists(live))
        {
            return $"{entry.Title}: {NoSaveReason}";
        }

        try
        {
            var dest = await PickExportPathAsync(entry);
            if (dest is null)
            {
                return "No save exported: no file chosen.";
            }

            SaveTransfer.Export(live, dest);
            RevealFile(dest);
            return $"{entry.Title}: save copied to {dest}";
        }
        catch (Exception ex)
        {
            AppDiagnostics.Log.Error($"save export for {entry.Title} failed", ex);
            return $"{entry.Title}: the save could not be exported ({ex.Message}).";
        }
    }

    internal async Task<string> ImportSaveAsync(LibraryEntry entry)
    {
        if (_launcher.IsRunning(entry))
        {
            return $"{entry.Title} is running; close it before importing a save.";
        }

        try
        {
            var source = await PickImportPathAsync(entry);
            if (source is null)
            {
                return "No save imported: no file chosen.";
            }

            if (_launcher.IsRunning(entry))
            {
                return $"{entry.Title} was started while you picked the file; close it and import again.";
            }

            var live = LibrarySavePaths.BatterySavePath(_libraryRoot, entry);
            var result = SaveTransfer.Import(live, new SaveHistory(LibrarySavePaths.HistoryFolder(_libraryRoot, entry)), source, system: entry.System);
            if (!result.Written)
            {
                return $"{entry.Title}: {result.Check.Message}";
            }

            var kept = result.BackedUp is null ? "There was no save to back up." : "The save it replaced is kept in the game's save history.";
            var warn = result.Check.ChecksumsBroken ? " Its checksums do not match, so the game may refuse it." : "";
            return $"{entry.Title}: save imported. {kept}{warn}";
        }
        catch (Exception ex)
        {
            AppDiagnostics.Log.Error($"save import for {entry.Title} failed", ex);
            return $"{entry.Title}: the save could not be imported, and the current save is unchanged ({ex.Message}).";
        }
    }

    /// <summary>Shows the game's save in Explorer (its folder when there is no save yet).</summary>
    internal string OpenSaveFolder(LibraryEntry entry)
    {
        var path = LibrarySavePaths.ResumeSavePath(Path.Combine(_libraryRoot, entry.LibraryFileName), entry.System);
        RevealFile(path);
        return File.Exists(path) ? $"{entry.Title}: showing the save in Explorer." : $"{entry.Title}: no save yet; showing the folder it will go in.";
    }

    private async Task<string?> PickExportPathAsync(LibraryEntry entry)
    {
        var suggested = SaveTransfer.SuggestedExportName(entry);
        if (SaveExportPicker is not null)
        {
            return await SaveExportPicker(suggested);
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = $"Export the save of {entry.Title}",
            SuggestedFileName = suggested,
            DefaultExtension = "sav",
            FileTypeChoices = [new FilePickerFileType("Save file (.sav)") { Patterns = ["*.sav"] }],
        });
        return file?.TryGetLocalPath();
    }

    private async Task<string?> PickImportPathAsync(LibraryEntry entry)
    {
        if (SaveImportPicker is not null)
        {
            return await SaveImportPicker();
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Import a save for {entry.Title}",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Save files") { Patterns = ["*.sav", "*.sa1", "*.dsv", "*.bin"] }, FilePickerFileTypes.All],
        });
        return files.Select(f => f.TryGetLocalPath()).OfType<string>().FirstOrDefault();
    }
}
