using Avalonia;
using Avalonia.Platform.Storage;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V200-15: "Add folder", the import's progress and Stop in the toast, and the skipped-files report.</summary>
public partial class MainWindow
{
    /// <summary>Cancels the running import (null when none runs). The token source itself is a local of ImportPathsAsync.</summary>
    private Action? _stopImport;

    /// <summary>The last finished import (what "See skipped files" shows). Test-only reads it.</summary>
    internal ImportSummary? LastImport { get; private set; }

    /// <summary>Test seam: the folder "Add folder" imports (null = cancelled). Null shows the Windows folder picker.</summary>
    internal Func<Task<string?>>? AddFolderPicker { get; set; }

    /// <summary>Test seam: shows the skipped-files report. Null opens <see cref="ImportReportWindow"/>.</summary>
    internal Action<ImportSummary>? ImportReportShower { get; set; }

    /// <summary>Test seam: called on the UI thread with each progress report while an import runs.</summary>
    internal Action<ImportProgress>? ImportProgressSeen { get; set; }

    /// <summary>True while an import runs (the Stop button cancels it).</summary>
    internal bool Importing => _stopImport is not null;

    private void OnAddFolderClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => CrashNet.SafeAsync(async () =>
    {
        var folder = AddFolderPicker is not null ? await AddFolderPicker() : await PickGamesFolderAsync();
        if (folder is not null)
        {
            await ImportPathsAsync([folder]);
        }
    });

    private async Task<string?> PickGamesFolderAsync()
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Add a folder of games (sub-folders too)",
                AllowMultiple = false,
            });
            return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppDiagnostics.Log.Warn("folder picker failed: " + ex.Message);
            ShowStatus("The folder picker could not open. Drag the folder onto the window instead.");
            return null;
        }
    }

    internal void OnImportStopClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _stopImport?.Invoke();
        ImportStopButton.IsEnabled = false;
        StatusText.Text = "Stopping after this file...";
    }

    internal void OnImportSkippedClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (LastImport is not { } summary)
        {
            return;
        }

        if (ImportReportShower is not null)
        {
            ImportReportShower(summary);
            return;
        }

        var report = new ImportReportWindow(summary);
        AttachDialogPad(report); // V200-17: B closes it with the pad (from Big Picture, X opens it)
        report.Show(this);
    }

    /// <summary>The toast while an import runs: the count, the file being looked at, the bar and Stop. It stays up until the end.</summary>
    private void ShowImportProgress(ImportProgress p)
    {
        _toastTimer?.Stop();
        DropUndo();
        StatusText.Text = p.Total == 0 ? "Adding games..."
            : p.Done >= p.Total ? $"Looked at {p.Total} files."
            : $"Adding games: {p.Done + 1} of {p.Total}" + (p.Name.Length > 0 ? $" ({p.Name})" : "") + "...";
        StatusText.IsVisible = true;
        ImportProgressBar.Value = p.Total == 0 ? 0 : (double)p.Done / p.Total;
        ImportProgressBar.IsVisible = true;
        ImportStopButton.IsVisible = true;
        ImportSkippedButton.IsVisible = false;
        ImportActions.IsVisible = true;
        FirstRun?.OnImportProgress(p, _firstRunCountBefore);
        ImportProgressSeen?.Invoke(p);
    }

    /// <summary>V200-19 F3: the toast while a picked folder is searched: the line, an empty bar and Stop.</summary>
    private void ShowImportScanning()
    {
        _toastTimer?.Stop();
        DropUndo();
        StatusText.Text = "Looking for games in the folder...";
        StatusText.IsVisible = true;
        ImportProgressBar.Value = 0;
        ImportProgressBar.IsVisible = true;
        ImportStopButton.IsVisible = true;
        ImportSkippedButton.IsVisible = false;
        ImportActions.IsVisible = true;
    }

    /// <summary>After an import: the bar and Stop go; "See skipped files" shows when anything was skipped and more than one file
    /// was looked at (a single file's reason is already in the summary line).</summary>
    private void EndImportProgress(ImportSummary summary)
    {
        LastImport = summary;
        ImportProgressBar.IsVisible = false;
        ImportStopButton.IsVisible = false;
        ImportStopButton.IsEnabled = true;
        // V200-19 G3: files a folder search left out count too, so "See skipped files" also names them.
        var report = summary.Skipped.Count + summary.LeftOut > 0 && summary.Files.Count + summary.LeftOut > 1;
        ImportSkippedButton.IsVisible = report;
        ImportActions.IsVisible = report;
    }

    /// <summary>The status line for one skipped file: its name and reason, so a single drop needs no report.</summary>
    internal static string DescribeImport(ImportSummary summary) =>
        summary.Files.Count == 1 && summary.Skipped.Count == 1 && summary.PatchProblems.Count == 0
            ? $"{Path.GetFileName(summary.Skipped[0].Path.TrimEnd('\\', '/'))} was not added: {summary.Skipped[0].Reason}."
            : summary.Describe();

    private void HideImportActions()
    {
        ImportProgressBar.IsVisible = false;
        ImportActions.IsVisible = false;
    }

    /// <summary>The toast's own margin from the window edge (MainWindow.axaml ToastHost).</summary>
    private const double ToastEdge = 24;

    /// <summary>V200-19 G3: the toast never lies over the All games row (Add folder, Add games, More, the console pills): while that row
    /// is on screen where the toast would sit, the toast rises to just above it; when there is no room above, it stays at the bottom.
    /// Runs after every layout pass while the toast shows, so a scroll, a resize or new shelves after an import move it too.</summary>
    internal void PlaceToast()
    {
        if (!ToastHost.IsVisible)
        {
            return;
        }

        var bottom = ToastEdge;
        var height = ToastHost.Bounds.Height;
        if (AllGamesRow.IsEffectivelyVisible && AllGamesRow.TranslatePoint(default, this) is { } row)
        {
            var toastTop = Bounds.Height - ToastEdge - height;
            var rowBottom = row.Y + AllGamesRow.Bounds.Height;
            var lifted = Math.Ceiling((Bounds.Height - row.Y + 8) / 4) * 4; // 8 px above the row, on the 4 px grid
            if (row.Y < Bounds.Height && rowBottom > toastTop && lifted + height + ToastEdge <= Bounds.Height)
            {
                bottom = lifted;
            }
        }

        var margin = new Avalonia.Thickness(ToastEdge, ToastEdge, ToastEdge, bottom);
        if (ToastHost.Margin != margin)
        {
            ToastHost.Margin = margin;
        }
    }
}
