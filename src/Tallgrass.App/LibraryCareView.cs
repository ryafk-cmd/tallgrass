using System.Security.Cryptography;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V114-3: the Library care page (Tools). Two parts, and nothing runs until a button is pressed. "Check my saves" runs
/// <see cref="SaveHealth.Scan"/> (read-only) and lists each game's result; Repair on a Gen 1-5 save with a bad checksum asks once, then
/// <see cref="SaveHealth.Repair"/> backs the file up into the save history, fixes the number and reads it back. "Backups" lists a game's
/// save history, newest first; Restore asks once, then <see cref="SaveHistory.Restore"/> backs the current file up first and the page
/// compares the restored file with the backup's hash. Never while a game is open.</summary>
internal sealed class LibraryCareView : StackPanel
{
    private readonly string _libraryRoot;
    private readonly IReadOnlyList<LibraryEntry> _entries;
    private readonly Func<bool>? _gameRunning;
    private readonly Func<byte[], PKHeX.Core.SaveFile?>? _loadSave;
    private readonly Action<string> _log;

    private readonly Button _check = new() { Content = "Check my saves" };
    private readonly TextBlock _checkSummary = Ui.Text("");
    private readonly ListBox _results = new() { MaxHeight = 260, [AutomationProperties.NameProperty] = "Save check results" };
    private readonly Button _repair = new() { Content = "Repair checksum", IsEnabled = false };
    private readonly StackPanel _repairConfirmRow = new() { Spacing = 8, IsVisible = false };
    private readonly TextBlock _repairConfirmText = Ui.Text("");
    private readonly Button _repairConfirm = new() { Content = "Yes, repair it" };
    private readonly Button _repairCancel = new() { Content = "Cancel" };
    private readonly TextBlock _repairStatus = Ui.Text("");
    private readonly TextBlock _repairWhy = Ui.Hint("");
    private readonly TextBlock _restoreWhy = Ui.Hint("");

    private readonly ComboBox _game = new() { MinWidth = 260, PlaceholderText = "Pick a game", [AutomationProperties.NameProperty] = "Game" };
    private readonly TextBlock _backupsEmpty = Ui.EmptyState("");
    private readonly ListBox _backups = new() { MaxHeight = 260, [AutomationProperties.NameProperty] = "Save backups" };
    private readonly Button _restore = new() { Content = "Restore this backup", IsEnabled = false };
    private readonly StackPanel _restoreConfirmRow = new() { Spacing = 8, IsVisible = false };
    private readonly TextBlock _restoreConfirmText = Ui.Text("");
    private readonly Button _restoreConfirm = new() { Content = "Yes, restore it" };
    private readonly Button _restoreCancel = new() { Content = "Cancel" };
    private readonly TextBlock _restoreStatus = Ui.Text("");

    private readonly List<LibraryEntry> _withSave;
    private List<(LibraryEntry Game, SaveHealthReport Report)> _scan = [];
    private IReadOnlyList<SaveVersion> _versions = [];

    public LibraryCareView(string libraryRoot, IReadOnlyList<LibraryEntry> entries, Func<bool>? gameRunning = null,
        Func<byte[], PKHeX.Core.SaveFile?>? loadSave = null, Action<string>? log = null, string? portableDataPath = null)
    {
        _libraryRoot = libraryRoot;
        _entries = entries;
        _gameRunning = gameRunning;
        _loadSave = loadSave;
        _log = log ?? (_ => { });
        _withSave = [.. _entries.Where(e => File.Exists(SavePath(e))).OrderBy(e => e.Title, StringComparer.OrdinalIgnoreCase)];

        Spacing = 8;
        Children.Add(Ui.PageHeader("Library care",
            "Look after your saves. Nothing here runs by itself: checking only reads, and anything that changes a save keeps a copy in that game's "
            + "save history first and reads the file back afterwards. Close the games first."));

        PortableText = portableDataPath is null ? "" : $"Portable mode: your library, saves and logs are in {portableDataPath}. Updates keep that folder.";
        if (portableDataPath is not null)
        {
            Children.Add(Ui.Hint(PortableText));
        }

        // D-18/D-19: each part is one card; a disabled action says why in a hint line right under it.
        // LF3-1c: both parts are PageSections (h3 plus rows at the shared 8 px rhythm).
        _repairConfirmRow.Children.Add(_repairConfirmText);
        var repairButtons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        repairButtons.Children.Add(_repairConfirm);
        repairButtons.Children.Add(_repairCancel);
        _repairConfirmRow.Children.Add(repairButtons);
        Children.Add(Ui.PageSection("Check my saves",
            Ui.Hint("Looks at every game's save for a checksum that does not match, a wrong size or a file that cannot be read. "
                + "A repair fixes the checksum number the game checks, not the contents of the save."),
            _check, _checkSummary, _results, _repair, _repairWhy, _repairConfirmRow, _repairStatus));

        _restoreConfirmRow.Children.Add(_restoreConfirmText);
        var restoreButtons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        restoreButtons.Children.Add(_restoreConfirm);
        restoreButtons.Children.Add(_restoreCancel);
        _restoreConfirmRow.Children.Add(restoreButtons);
        Children.Add(Ui.PageSection("Backups",
            Ui.Hint("Every time you stop playing, Tallgrass keeps a copy of the save (the newest 20). Pick a game to see them."),
            Ui.FormRow("Game", _game), _backupsEmpty, _backups, _restore, _restoreWhy, _restoreConfirmRow, _restoreStatus));

        _check.Click += (_, _) => RunCheck();
        _results.SelectionChanged += (_, _) => RefreshRepair();
        _repair.Click += (_, _) => AskRepair();
        _repairConfirm.Click += (_, _) => ConfirmRepair();
        _repairCancel.Click += (_, _) => CancelRepair();
        _game.SelectionChanged += (_, _) => LoadBackups();
        _backups.SelectionChanged += (_, _) => RefreshRestore();
        _restore.Click += (_, _) => AskRestore();
        _restoreConfirm.Click += (_, _) => ConfirmRestore();
        _restoreCancel.Click += (_, _) => CancelRestore();

        _checkSummary.Text = "Not checked yet.";
        _game.ItemsSource = _withSave.Select(g => g.Title).ToList();
        LoadBackups();
        RefreshRepair();
        RefreshRestore();
    }

    private string RomPath(LibraryEntry game) => Path.Combine(_libraryRoot, game.LibraryFileName);

    private string SavePath(LibraryEntry game) => LibrarySavePaths.ResumeSavePath(RomPath(game), game.System);

    private SaveHistory HistoryOf(LibraryEntry game) => new(LibrarySavePaths.HistoryFolder(RomPath(game)));

    private (LibraryEntry Game, SaveHealthReport Report)? ChosenResult =>
        _results.SelectedIndex >= 0 && _results.SelectedIndex < _scan.Count ? _scan[_results.SelectedIndex] : null;

    private LibraryEntry? ChosenGame => _game.SelectedIndex >= 0 && _game.SelectedIndex < _withSave.Count ? _withSave[_game.SelectedIndex] : null;

    private SaveVersion? ChosenVersion => _backups.SelectedIndex >= 0 && _backups.SelectedIndex < _versions.Count ? _versions[_backups.SelectedIndex] : null;

    private static string ResultLine((LibraryEntry Game, SaveHealthReport Report) r) =>
        $"{r.Game.Title}: {(r.Report.State == SaveHealthState.Ok ? "OK" : r.Report.State == SaveHealthState.Blank ? "No save data yet" : "Problem")}. {r.Report.Line}"
        + (r.Report.CanRepair ? " It can be repaired." : "");

    internal void RunCheck()
    {
        CancelRepair();
        _repairStatus.Text = "";
        var reports = SaveHealth.Scan(_libraryRoot, _loadSave);
        _scan = [];
        foreach (var report in reports)
        {
            if (_withSave.FirstOrDefault(g => string.Equals(SavePath(g), report.Path, StringComparison.OrdinalIgnoreCase)) is { } game)
            {
                _scan.Add((game, report));
            }
        }

        _scan = [.. _scan.OrderByDescending(r => r.Report.IsProblem).ThenBy(r => r.Game.Title, StringComparer.OrdinalIgnoreCase)];
        _results.ItemsSource = _scan.Select(ResultLine).ToList();
        var problems = _scan.Count(r => r.Report.IsProblem);
        _checkSummary.Text = _scan.Count == 0
            ? "No game has a save file yet, so there is nothing to check. Play one and save in it, then check again."
            : problems == 0
                ? $"Checked {_scan.Count} save{(_scan.Count == 1 ? "" : "s")}: no problems found."
                : $"Checked {_scan.Count} save{(_scan.Count == 1 ? "" : "s")}: {problems} need{(problems == 1 ? "s" : "")} a look. Nothing was changed.";
        RefreshRepair();
    }

    private void RefreshRepair()
    {
        _repair.IsEnabled = ChosenResult is { Report.CanRepair: true } && !_repairConfirmRow.IsVisible;
        _repairWhy.Text = _repair.IsEnabled || _repairConfirmRow.IsVisible ? ""
            : _scan.Count == 0 ? "Run Check my saves first, then pick a save that needs a repair."
            : ChosenResult is null ? "Pick a save in the list above."
            : "This save does not need a checksum repair (or cannot be repaired here).";
        _repairWhy.IsVisible = _repairWhy.Text.Length > 0;
    }

    private void AskRepair()
    {
        if (ChosenResult is not { Report.CanRepair: true } r)
        {
            return;
        }

        _repairConfirmText.Text = $"Repair the checksum of {r.Game.Title}? A copy of the save goes into its save history first "
            + $"({Path.GetFileName(LibrarySavePaths.HistoryFolder(RomPath(r.Game)))}), the file is rewritten and read back, and the copy is put back if the read-back is not healthy."
            + (r.Report.Line.Contains(SaveHealth.TwoCopiesNote, StringComparison.Ordinal) ? " " + SaveHealth.TwoCopiesNote : "");
        _repairConfirmRow.IsVisible = true;
        _repair.IsEnabled = false;
        _repairStatus.Text = "";
        _repairCancel.Focus();
    }

    private void CancelRepair()
    {
        _repairConfirmRow.IsVisible = false;
        RefreshRepair();
    }

    internal void ConfirmRepair()
    {
        if (!_repairConfirmRow.IsVisible || ChosenResult is not { } r)
        {
            return;
        }

        _repairConfirmRow.IsVisible = false;
        SaveRepairResult result;
        try
        {
            result = SaveHealth.Repair(SavePath(r.Game), HistoryOf(r.Game), _gameRunning, _loadSave);
        }
        catch (Exception ex)
        {
            AppDiagnostics.Log.Error($"Save repair stopped for {r.Game.Title}", ex);
            _repairStatus.Text = "The repair stopped. Your save history holds a copy of the save from before; check the save before trying again. "
                + "Use Copy diagnostics in Settings if it repeats.";
            return;
        }

        _log($"library care: repair {r.Game.Title}: {(result.Ok ? "ok" : "refused")}: {result.Message}");
        var chosen = _results.SelectedIndex;
        RunCheck();
        _repairStatus.Text = $"{r.Game.Title}: {result.Message}";
        _results.SelectedIndex = Math.Min(chosen, _scan.Count - 1);
        LoadBackups();
        _results.Focus();
    }

    private void LoadBackups()
    {
        CancelRestore();
        _restoreStatus.Text = "";
        var game = ChosenGame;
        _versions = game is null ? [] : HistoryOf(game).ListVersions();
        _backups.ItemsSource = _versions.Select(v => $"{v.SavedAtUtc.ToLocalTime():d MMM yyyy HH:mm} ({v.SizeBytes / 1024.0:0.#} KB)").ToList();
        _backupsEmpty.Text = _withSave.Count == 0
            ? "No game has a save file yet, so there are no backups."
            : game is null
                ? "Pick a game to see its backups."
                : _versions.Count == 0
                    ? $"{game.Title} has no backups yet. One is kept each time you stop playing."
                    : "";
        _backupsEmpty.IsVisible = _backupsEmpty.Text.Length > 0;
        RefreshRestore();
    }

    private void RefreshRestore()
    {
        _restore.IsEnabled = ChosenVersion is not null && ChosenGame is not null && !_restoreConfirmRow.IsVisible;
        _restoreWhy.Text = _restore.IsEnabled || _restoreConfirmRow.IsVisible ? ""
            : ChosenGame is null ? "Pick a game to see its backups."
            : "Pick a backup in the list above to put it back.";
        _restoreWhy.IsVisible = _restoreWhy.Text.Length > 0;
    }

    private void AskRestore()
    {
        if (ChosenVersion is not { } v || ChosenGame is not { } game)
        {
            return;
        }

        _restoreConfirmText.Text = $"Put the {v.SavedAtUtc.ToLocalTime():d MMM yyyy HH:mm} backup back as {game.Title}'s save? "
            + "Whatever the save is now is kept as a new backup first, so you can undo this.";
        _restoreConfirmRow.IsVisible = true;
        _restore.IsEnabled = false;
        _restoreStatus.Text = "";
        _restoreCancel.Focus();
    }

    private void CancelRestore()
    {
        _restoreConfirmRow.IsVisible = false;
        RefreshRestore();
    }

    internal void ConfirmRestore()
    {
        if (!_restoreConfirmRow.IsVisible || ChosenVersion is not { } v || ChosenGame is not { } game)
        {
            return;
        }

        _restoreConfirmRow.IsVisible = false;
        if (_gameRunning?.Invoke() == true)
        {
            _restoreStatus.Text = "Close the game first: its save must not be changed while it is open.";
            RefreshRestore();
            return;
        }

        var live = SavePath(game);
        try
        {
            HistoryOf(game).Restore(live, v);
            var back = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(live)));
            _restoreStatus.Text = string.Equals(back, v.Sha256, StringComparison.OrdinalIgnoreCase)
                ? $"{game.Title}: the backup is back and read back correctly. The save from before is kept as the newest backup."
                : $"{game.Title}: the file does not match the backup after writing. The save from before is kept in the backups; restore it from the list.";
            _log($"library care: restore {game.Title}: {_restoreStatus.Text}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error($"Save restore stopped for {game.Title}", ex);
            _restoreStatus.Text = $"The restore could not finish ({ex.Message}). The save was not changed, or a copy of it is in the backups.";
        }

        var status = _restoreStatus.Text;
        LoadBackups();
        _restoreStatus.Text = status;
        _backups.Focus();
    }

    internal IReadOnlyList<string> ResultLines => _results.ItemsSource?.Cast<string>().ToList() ?? [];

    /// <summary>Task V114-5: the "Portable mode" line, empty (and not shown) when this build is not portable.</summary>
    internal string PortableText { get; }

    internal string CheckSummaryText => _checkSummary.Text ?? "";

    internal string RepairConfirmText => _repairConfirmRow.IsVisible ? _repairConfirmText.Text ?? "" : "";

    internal string RepairStatusText => _repairStatus.Text ?? "";

    internal bool CanRepair => _repair.IsEnabled;

    internal bool RepairConfirming => _repairConfirmRow.IsVisible;

    internal IReadOnlyList<string> GameTitles => _game.ItemsSource?.Cast<string>().ToList() ?? [];

    internal IReadOnlyList<string> BackupLines => _backups.ItemsSource?.Cast<string>().ToList() ?? [];

    internal string BackupsEmptyText => _backupsEmpty.IsVisible ? _backupsEmpty.Text ?? "" : "";

    internal string RestoreConfirmText => _restoreConfirmRow.IsVisible ? _restoreConfirmText.Text ?? "" : "";

    internal string RestoreStatusText => _restoreStatus.Text ?? "";

    internal bool CanRestore => _restore.IsEnabled;

    internal bool RestoreConfirming => _restoreConfirmRow.IsVisible;

    internal void SelectResult(int index) => _results.SelectedIndex = index;

    internal void AskRepairNow() => AskRepair();

    internal void CancelRepairNow() => CancelRepair();

    internal void SelectGame(int index) => _game.SelectedIndex = index;

    internal void SelectBackup(int index) => _backups.SelectedIndex = index;

    internal void AskRestoreNow() => AskRestore();

    internal void CancelRestoreNow() => CancelRestore();

    internal IReadOnlyList<string> AllTexts => this.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    internal IReadOnlyList<Control> Focusables =>
        [.. this.GetVisualDescendants().OfType<Control>().Where(c => c is Button or ComboBox or ListBox)];
}
