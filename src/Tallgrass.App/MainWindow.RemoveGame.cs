using Avalonia.Controls;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V179-2 (plans/V179-1.md): "Remove from library..." on the Game page's Options menu and a cover card's menu. A confirm
/// dialog, then Core's <see cref="LibraryRemoval"/> off the UI thread; the tile goes, the toast offers Undo for
/// <see cref="UndoToastSeconds"/>. The game file and its saves never leave the disk.</summary>
public partial class MainWindow
{
    /// <summary>An undo needs longer than the plain toast's 8 s.</summary>
    private const double UndoToastSeconds = 15;

    /// <summary>The confirm step (arguments: the game, its older versions that go too; true = remove). Null shows <see cref="RemoveGameWindow"/>. Tests replace it.</summary>
    internal Func<LibraryEntry, int, Task<bool>>? ConfirmRemove { get; set; }

    private RemovalReceipt? _undoReceipt;

    /// <summary>Test-only: whether the toast's Undo button is showing.</summary>
    internal bool UndoRemoveOffered => UndoRemoveButton.IsVisible;

    /// <summary>The menu item for the Options menu and the card menu; off, with a reason, while the game runs.</summary>
    internal MenuItem BuildRemoveItem(LibraryEntry entry, string name)
    {
        var playing = _launcher.IsRunning(entry);
        var item = new MenuItem { Header = "Remove from library...", Name = name, IsEnabled = !playing };
        if (playing)
        {
            ToolTip.SetTip(item, "Close the game first, then remove it.");
            ToolTip.SetShowOnDisabled(item, true);
        }

        item.Click += (_, _) => CrashNet.SafeAsync(() => RemoveGameAsync(entry));
        return item;
    }

    /// <summary>Asks, removes, rebuilds the library page and offers Undo. Returns the line the toast shows ("" when cancelled).</summary>
    internal async Task<string> RemoveGameAsync(LibraryEntry entry)
    {
        IReadOnlyList<LibraryEntry> manifest;
        try
        {
            manifest = new LibraryImporter(_libraryRoot).ReadManifest();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("remove game: the game list could not be read", ex);
            return Say($"Could not read the game list, so {entry.Title} was not removed. See Settings > About > Copy diagnostics.");
        }

        // Taken on the UI thread: the launcher's own game windows are tracked here.
        var running = manifest.Where(_launcher.IsRunning).Select(e => e.LibraryFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (running.Contains(entry.LibraryFileName))
        {
            return Say($"{entry.Title} is running. Close the game first, then remove it.");
        }

        var older = LibraryRemoval.OlderVersionCount(manifest, entry);
        var folder = Path.GetDirectoryName(Path.Combine(_libraryRoot, entry.LibraryFileName)) ?? _libraryRoot;
        var confirmed = ConfirmRemove is { } ask
            ? await ask(entry, older)
            : await NewRemoveGameWindow(entry, folder, older, manifest).ShowDialog<bool>(this);
        if (!confirmed)
        {
            return "";
        }

        RemovalResult result;
        try
        {
            result = await Task.Run(() => LibraryRemoval.Remove(_libraryRoot, entry, e => running.Contains(e.LibraryFileName)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error($"remove game {entry.Title} failed", ex);
            (_controller, _) = LoadController();
            Home.BuildShelves();
            return Say($"Could not remove {entry.Title} ({ex.Message}). Its files were not touched; Copy diagnostics has the details.");
        }

        AppDiagnostics.Log.Info($"remove game {entry.Title}: ok={result.Ok} backup={result.Receipt?.BackupPath}");
        if (result.Receipt is not { } receipt)
        {
            return Say(result.Message);
        }

        (_controller, _) = LoadController();
        Home.BuildShelves();
        ShowStatus(result.Message);
        _undoReceipt = receipt;
        UndoRemoveButton.IsVisible = true;
        RestartToastTimer(UndoToastSeconds);
        return result.Message;
    }

    /// <summary>The toast's Undo: puts the last removal back in its place. Returns the toast's line ("" when nothing is offered).</summary>
    internal async Task<string> UndoRemoveAsync()
    {
        if (_undoReceipt is not { } receipt)
        {
            return "";
        }

        DropUndo();
        RemovalResult result;
        try
        {
            result = await Task.Run(() => LibraryRemoval.Undo(_libraryRoot, receipt));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("undo remove game failed", ex);
            return Say($"Could not put the game back ({ex.Message}). Add the same file again: its saves come back with it.");
        }

        (_controller, _) = LoadController();
        Home.BuildShelves();
        return Say(result.Message);
    }

    private void OnUndoRemoveClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => CrashNet.SafeAsync(UndoRemoveAsync);

    /// <summary>Hides Undo and forgets the receipt (removed.json still lets an import bring the game back).</summary>
    private void DropUndo()
    {
        _undoReceipt = null;
        UndoRemoveButton.IsVisible = false;
    }

    /// <summary>A ghost button's own left padding: pulling the link out by this much puts its label on the grid's edge
    /// (V182-3 shots: 20 put the ink 4 px left of the tiles).</summary>
    private const double RemovedLinkInset = 16;

    /// <summary>The confirm dialog; for a game with other dumps of it in the library it names the version being removed (V182-RL).</summary>
    internal static RemoveGameWindow NewRemoveGameWindow(LibraryEntry entry, string folder, int older, IReadOnlyList<LibraryEntry> manifest)
    {
        var twins = LibraryCards.TwinsOf(entry, manifest).Count;
        return twins == 0 ? new(entry.Title, folder, older) : new(entry.Title, folder, older, LibraryCards.VariantLabel(entry, manifest), twins);
    }

    /// <summary>Test-only: the "Removed games (n)" link at the foot of the library page, or null while nothing is removed.</summary>
    internal Button? RemovedGamesLink => ShelvesPanel.Children.OfType<Button>().SingleOrDefault(b => b.Name == "RemovedGamesButton");

    /// <summary>Task V182-3: the removals still on record; none when either list cannot be read (the dialog is a way back, not a check).</summary>
    private IReadOnlyList<RemovedGameRow> RemovedRows()
    {
        try
        {
            return RemovedGames.Rows(_libraryRoot, DateTimeOffset.Now);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("removed games: the lists could not be read", ex);
            return [];
        }
    }

    /// <summary>Task V182-3: "Removed games (n)" under the library (grid, no-match line or empty library), shown while n &gt; 0.</summary>
    internal void AddRemovedGamesLink()
    {
        var count = RemovedRows().Count;
        if (count == 0)
        {
            return;
        }

        var link = DialogShell.Ghost($"Removed games ({count})", isCancel: false);
        link.Name = "RemovedGamesButton";
        link.Margin = new Avalonia.Thickness(-RemovedLinkInset, 8, 0, 0);
        link.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        link.Click += (_, _) => CrashNet.SafeAsync(() => NewRemovedGamesWindow().ShowDialog(this));
        ShelvesPanel.Children.Add(link);
    }

    /// <summary>The Removed games dialog over the current removals (tests show it without the modal wait).</summary>
    internal RemovedGamesWindow NewRemovedGamesWindow() => new(RemovedRows(), RestoreRemovedAsync);

    /// <summary>Restore on a Removed games row: <see cref="LibraryRemoval.Undo"/> off the UI thread, then the tiles and the toast.</summary>
    private async Task<bool> RestoreRemovedAsync(RemovedGameRow row)
    {
        RemovalResult result;
        try
        {
            result = await Task.Run(() => LibraryRemoval.Undo(_libraryRoot, row.Receipt));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error($"restore removed game {row.Main.Title} failed", ex);
            Say($"Could not put {row.Main.Title} back ({ex.Message}). Add the same file again: its saves come back with it.");
            return false;
        }

        if (_undoReceipt?.Id == row.Receipt.Id)
        {
            DropUndo();
        }

        (_controller, _) = LoadController();
        Home.BuildShelves();
        Say(result.Message);
        return result.Ok;
    }

    private string Say(string text)
    {
        ShowStatus(text);
        return text;
    }
}
