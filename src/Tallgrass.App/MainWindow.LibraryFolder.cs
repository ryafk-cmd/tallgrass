using Avalonia.Platform.Storage;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V200-15: Settings > Library "Library folder": shows where the library is and moves it (LibraryMove: copy, check,
/// pointer, remove the old copy, then restart).</summary>
public partial class MainWindow
{
    private Action? _stopLibraryMove;

    /// <summary>Test seam: the path the row shows (QA pictures pin it, since their library is a random temp folder).</summary>
    internal string? LibraryFolderShownOverride { get; set; }

    /// <summary>Test seam: the folder picked as the new library (null = cancelled). Null shows the Windows folder picker.</summary>
    internal Func<Task<string?>>? LibraryMoveFolderPicker { get; set; }

    /// <summary>Test seam: the app data folder the pointer is written to. Without it, only the real main library
    /// (<see cref="LibraryPaths.HomeRoot"/>) can be moved, so a test window can never write the real pointer.</summary>
    internal string? LibraryPointerHomeOverride { get; set; }

    /// <summary>Test seam: the free space of a drive (null = the real drive).</summary>
    internal Func<string, long?>? LibraryFreeBytes { get; set; }

    /// <summary>V200-19 F1: true while the library is moving (and says so): games and pictures added now would land in the old
    /// folder. The move itself also keeps any file that changes late, so this is the first guard, not the only one.</summary>
    internal bool RefusedWhileMoving()
    {
        if (_stopLibraryMove is null)
        {
            return false;
        }

        ShowStatus("The library is moving. Add games and pictures after it finishes.");
        return true;
    }

    internal void InitLibraryFolder() => LibraryFolderPath.Text = LibraryFolderShownOverride ?? _libraryRoot;

    /// <summary>Why this window's library cannot move now, or null. The pointer home is returned when it can.</summary>
    internal string? LibraryMoveBlocked(out string pointerHome)
    {
        pointerHome = LibraryPointerHomeOverride ?? LibraryPaths.AppHome;
        if (LibraryPointerHomeOverride is null)
        {
            if (LibraryPaths.NotMovableReason is { } why)
            {
                return why;
            }

            if (!Path.GetFullPath(_libraryRoot).TrimEnd('\\').Equals(Path.GetFullPath(LibraryPaths.HomeRoot).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                return "Only the main profile's library can be moved. Switch to the main profile first.";
            }
        }

        // V200-19 I1: these write into (or read all of) the library; one still running would leave its late files in the old folder.
        if (_libraryBusy)
        {
            return "A backup, restore or profile change is running. Wait for it to finish, then move the library.";
        }

        if (Syncing)
        {
            return "Your saves are syncing. Wait a moment, then move the library.";
        }

        if (Volatile.Read(ref _autoBackupRunning) == 1)
        {
            return "An automatic backup is running. Wait for it to finish, then move the library.";
        }

        if (Importing)
        {
            return "Games are being added. Wait for them to finish, then move the library.";
        }

        if (ImportingArt)
        {
            return "Pictures are being added. Wait for them to finish, then move the library.";
        }

        return GameOpenCheck()() ? "Close the game first, then move the library." : null;
    }

    private void ShowLibraryMoveStatus(string text)
    {
        LibraryMoveStatus.Text = text;
        LibraryMoveStatus.IsVisible = true;
    }

    private void OnLibraryMoveStopClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _stopLibraryMove?.Invoke();
        LibraryMoveStopButton.IsEnabled = false;
        ShowLibraryMoveStatus("Stopping; the old library stays as it is...");
    }

    private void OnLibraryMoveClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => CrashNet.SafeAsync(MoveLibraryAsync);

    /// <summary>Picks the new folder and moves the library there. Internal so tests can await it.</summary>
    internal async Task MoveLibraryAsync()
    {
        if (_stopLibraryMove is not null)
        {
            return;
        }

        if (LibraryMoveBlocked(out var pointerHome) is { } blocked)
        {
            ShowLibraryMoveStatus(blocked);
            return;
        }

        var target = LibraryMoveFolderPicker is not null ? await LibraryMoveFolderPicker() : await PickLibraryFolderAsync();
        if (target is null)
        {
            return;
        }

        var from = _libraryRoot;
        var free = LibraryFreeBytes ?? LibraryMove.FreeBytes;
        if (LibraryMove.Refusal(from, target, free) is { } refusal)
        {
            ShowLibraryMoveStatus(refusal);
            return;
        }

        // V200-19 I2: the cover-picture run writes into the library; it stops now and starts again if the library stays here.
        var coversWereOn = _stopCoverPictures is not null;
        _stopCoverPictures?.Invoke();
        TitlePictureRunner.KillRunning();
        using var stop = new CancellationTokenSource();
        LibraryMoveResult result;
        // V200-19 G2: the try starts where the busy state is set, so any throw in between still clears it.
        _stopLibraryMove = stop.Cancel;
        try
        {
            _libraryBusy = true;
            LibraryMoveButton.IsEnabled = false;
            LibraryMoveStopButton.IsEnabled = true;
            LibraryMoveStopButton.IsVisible = true;
            LibraryMoveProgress.Value = 0;
            LibraryMoveProgress.IsVisible = true;
            ShowLibraryMoveStatus("Getting ready to move the library...");
            var progress = new Progress<LibraryMoveProgress>(p =>
            {
                if (_stopLibraryMove is null || stop.IsCancellationRequested)
                {
                    return;
                }

                LibraryMoveProgress.Value = p.TotalBytes == 0 ? 1 : (double)p.DoneBytes / p.TotalBytes;
                ShowLibraryMoveStatus($"{p.Stage} {WholeLibraryBackup.Size(p.DoneBytes)} of {WholeLibraryBackup.Size(p.TotalBytes)}...");
            });
            result = await Task.Run(() => LibraryMove.Move(from, target, pointerHome, progress, free, stop.Token));
        }
        finally
        {
            _stopLibraryMove = null;
            _libraryBusy = false;
            LibraryMoveButton.IsEnabled = true;
            LibraryMoveStopButton.IsVisible = false;
            LibraryMoveProgress.IsVisible = false;
        }

        AppDiagnostics.Log.Info($"library move {from} -> {target}: {result.Moved} {result.Message}");
        ShowLibraryMoveStatus(result.Moved ? result.Message + " Tallgrass restarts to use it." : result.Message);
        if (result.Moved)
        {
            LibraryFolderPath.Text = target;
            RestartNow();
        }
        else if (coversWereOn)
        {
            StartCoverPictures();
        }
    }

    private async Task<string?> PickLibraryFolderAsync()
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Pick an empty folder for the library",
                AllowMultiple = false,
            });
            return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppDiagnostics.Log.Warn("folder picker failed: " + ex.Message);
            ShowLibraryMoveStatus("The folder picker could not open.");
            return null;
        }
    }
}
