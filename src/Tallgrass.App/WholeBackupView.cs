using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V114-4: the "Back up everything" section of the Library care page. Pick a folder (a USB stick or a local folder; cloud-sync
/// folders and anything inside the library are refused), tick "Include game files" if wanted (the size is shown first), then Back up copies
/// the library with <see cref="WholeLibraryBackup.Create"/> off the UI thread, with progress and a Cancel, and reads every file back.
/// Backups found in the folder are listed; Restore asks once, verifies the whole backup first, keeps the current library in its update
/// backups and reads every restored file back. Nothing runs until a button is pressed, and never while a game is open.</summary>
internal sealed class WholeBackupView : StackPanel
{
    private readonly string _libraryRoot;
    private readonly Func<Task<string?>> _pickFolder;
    private readonly Func<bool>? _gameRunning;
    private readonly Action<string> _log;

    private readonly Button _choose = new() { Content = "Choose folder" };
    private readonly TextBlock _folderText = Ui.Text("No folder chosen yet.");
    private readonly CheckBox _roms = new() { Content = "Include game files (ROMs)", [AutomationProperties.NameProperty] = "Include game files" };
    private readonly TextBlock _sizeText = Ui.Hint("");
    private readonly Button _backUp = new() { Content = "Back up everything", IsEnabled = false };
    private readonly Button _cancel = new() { Content = "Cancel", IsVisible = false };
    private readonly ProgressBar _progress = new() { Minimum = 0, Maximum = 1, Value = 0, IsVisible = false, [AutomationProperties.NameProperty] = "Backup progress" };
    private readonly TextBlock _status = Ui.Text("");

    private readonly TextBlock _backupsEmpty = Ui.EmptyState("");
    private readonly ListBox _backups = new() { MaxHeight = 200, [AutomationProperties.NameProperty] = "Library backups" };
    private readonly Border _backupsCard;
    private readonly Button _restore = new() { Content = "Restore this backup", IsEnabled = false };
    private readonly StackPanel _restoreConfirmRow = new() { Spacing = 8, IsVisible = false };
    private readonly TextBlock _restoreConfirmText = Ui.Text("");
    private readonly Button _restoreConfirm = new() { Content = "Yes, restore it" };
    private readonly Button _restoreCancel = new() { Content = "Cancel" };
    private readonly TextBlock _restoreStatus = Ui.Text("");

    private string? _target;
    private IReadOnlyList<WholeBackupInfo> _found = [];
    private Action? _stop;
    private bool _busy;
    private readonly Action<bool> _busyChanged;

    public WholeBackupView(string libraryRoot, Func<Task<string?>> pickFolder, Func<bool>? gameRunning = null, Action<string>? log = null,
        Action<bool>? busyChanged = null)
    {
        _busyChanged = busyChanged ?? (_ => { });
        _libraryRoot = libraryRoot;
        _pickFolder = pickFolder;
        _gameRunning = gameRunning;
        _log = log ?? (_ => { });

        Spacing = 8;
        Children.Add(Ui.H3("Back up everything"));
        Children.Add(Ui.Hint("Copies your whole Tallgrass library (saves, save states, save history, Vault, journal, settings) to a folder you pick, such as a "
            + "USB stick, then reads every file back to prove the copy is good. Backups stay on your own drives: cloud-sync folders are refused."));
        Children.Add(_choose);
        Children.Add(_folderText);
        Children.Add(_roms);
        Children.Add(_sizeText);
        var buttons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_backUp);
        buttons.Children.Add(_cancel);
        Children.Add(buttons);
        Children.Add(_progress);
        Children.Add(_status);

        Children.Add(Ui.H3("Backups in that folder"));
        Children.Add(_backupsEmpty);
        _backupsCard = Ui.Card(_backups);
        Children.Add(_backupsCard);
        Children.Add(_restore);
        _restoreConfirmRow.Children.Add(_restoreConfirmText);
        var restoreButtons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        restoreButtons.Children.Add(_restoreConfirm);
        restoreButtons.Children.Add(_restoreCancel);
        _restoreConfirmRow.Children.Add(restoreButtons);
        Children.Add(_restoreConfirmRow);
        Children.Add(_restoreStatus);

        _choose.Click += (_, _) => CrashNet.SafeAsync(ChooseFolderAsync);
        _roms.IsCheckedChanged += (_, _) => RefreshSize();
        _backUp.Click += (_, _) => CrashNet.SafeAsync(BackUpAsync);
        _cancel.Click += (_, _) => _stop?.Invoke();
        _backups.SelectionChanged += (_, _) => RefreshRestore();
        _restore.Click += (_, _) => AskRestore();
        _restoreConfirm.Click += (_, _) => CrashNet.SafeAsync(ConfirmRestoreAsync);
        _restoreCancel.Click += (_, _) => CancelRestore();

        RefreshSize();
        LoadBackups();
    }

    private bool IncludeRoms => _roms.IsChecked == true;

    private WholeBackupInfo? ChosenBackup => _backups.SelectedIndex >= 0 && _backups.SelectedIndex < _found.Count ? _found[_backups.SelectedIndex] : null;

    private void RefreshSize()
    {
        try
        {
            var bytes = WholeLibraryBackup.EstimateBytes(_libraryRoot, IncludeRoms);
            _sizeText.Text = $"About {WholeLibraryBackup.Size(bytes)} will be copied{(IncludeRoms ? "" : " (game files left out)")}. Make sure the drive has room.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            _sizeText.Text = "The size could not be worked out. You can still back up.";
        }
    }

    private void RefreshButtons()
    {
        _choose.IsEnabled = !_busy;
        _roms.IsEnabled = !_busy;
        _backUp.IsEnabled = !_busy && _target is not null;
        _cancel.IsVisible = _busy;
        _restoreConfirm.IsEnabled = !_busy;
        RefreshRestore();
    }

    internal async Task ChooseFolderAsync()
    {
        if (_busy)
        {
            return;
        }

        var folder = await _pickFolder();
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        CancelRestore();
        _status.Text = "";
        _restoreStatus.Text = "";
        if (WholeLibraryBackup.Refusal(_libraryRoot, folder) is { } why)
        {
            _target = null;
            _folderText.Text = $"Not usable: {folder}";
            _status.Text = why;
        }
        else
        {
            _target = folder;
            _folderText.Text = folder;
        }

        LoadBackups();
        RefreshButtons();
    }

    private void LoadBackups()
    {
        CancelRestore();
        _found = _target is null ? [] : WholeLibraryBackup.List(_target);
        _backups.ItemsSource = _found.Select(Line).ToList();
        _backupsEmpty.Text = _target is null ? "Choose a folder to see the backups in it." : _found.Count == 0 ? "No Tallgrass backups in that folder yet." : "";
        _backupsEmpty.IsVisible = _backupsEmpty.Text.Length > 0;
        // V167-3 D2: no empty bordered list and no greyed Restore before the folder holds a backup; the hint above says what to do.
        _backupsCard.IsVisible = _found.Count > 0;
        _restore.IsVisible = _found.Count > 0;
        RefreshRestore();
    }

    private static string Line(WholeBackupInfo i) =>
        i.Complete
            ? $"{i.Created?.ToLocalTime():d MMM yyyy HH:mm}: {i.Files} files{(i.RomsIncluded ? ", with game files" : ", no game files")}"
            : $"{i.Name}: unfinished, cannot be used";

    private void RefreshRestore() => _restore.IsEnabled = !_busy && ChosenBackup is { Complete: true } && !_restoreConfirmRow.IsVisible;

    internal async Task BackUpAsync()
    {
        if (_busy || _target is not { } target)
        {
            return;
        }

        _status.Text = "";
        _restoreStatus.Text = "";
        _busy = true;
        _busyChanged(true);
        using var cts = new CancellationTokenSource();
        _stop = cts.Cancel;
        var token = cts.Token;
        _progress.Value = 0;
        _progress.IsVisible = true;
        _status.Text = "Backing up. Keep this window open.";
        RefreshButtons();
        var includeRoms = IncludeRoms;
        WholeBackupResult result;
        try
        {
            result = await Task.Run(() => WholeLibraryBackup.Create(_libraryRoot, target, includeRoms, new UiProgress(Dispatcher, Show), _gameRunning, cancel: token));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error("whole-library backup failed", ex);
            result = new(false, $"The backup could not finish ({ex.Message}). The library was not touched.", null, 0, 0);
        }
        finally
        {
            _busy = false;
            _busyChanged(false);
            _stop = null;
            _progress.IsVisible = false;
        }

        _log($"library care: whole backup: {(result.Ok ? "ok" : "not done")}: {result.Message}");
        _status.Text = result.Message;
        LoadBackups();
        RefreshButtons();
    }

    private void Show(BackupProgress p)
    {
        _progress.Value = p.Total == 0 ? 0 : (double)p.Done / p.Total;
        if (p.Current.Length > 0)
        {
            _status.Text = $"Backing up: {p.Current}";
        }
    }

    private void AskRestore()
    {
        if (ChosenBackup is not { Complete: true } b)
        {
            return;
        }

        _restoreConfirmText.Text = $"Restore the {b.Created?.ToLocalTime():d MMM yyyy HH:mm} backup ({b.Files} files) into your library? Every file in it is checked first, "
            + "and nothing changes if any is damaged. Files it holds replace the ones you have now; a safety copy of your saves and settings as they are now goes in the backups folder inside your library (no ROMs, and Tallgrass cannot restore from it itself: copy files back by hand).";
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

    internal async Task ConfirmRestoreAsync()
    {
        if (_busy || !_restoreConfirmRow.IsVisible || ChosenBackup is not { } b)
        {
            return;
        }

        _restoreConfirmRow.IsVisible = false;
        _busy = true;
        _busyChanged(true);
        _progress.Value = 0;
        _progress.IsVisible = true;
        _restoreStatus.Text = "Restoring. Keep this window open.";
        RefreshButtons();
        WholeBackupResult result;
        try
        {
            result = await Task.Run(() => WholeLibraryBackup.Restore(b.Folder, _libraryRoot, new UiProgress(Dispatcher, p => _progress.Value = p.Total == 0 ? 0 : (double)p.Done / p.Total), _gameRunning));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error("whole-library restore failed", ex);
            result = new(false, $"The restore could not finish ({ex.Message}). A safety copy of your saves and settings from before is in the backups folder inside your library.", null, 0, 0);
        }
        finally
        {
            _busy = false;
            _busyChanged(false);
            _progress.IsVisible = false;
        }

        _log($"library care: whole restore: {(result.Ok ? "ok" : "not done")}: {result.Message}");
        _restoreStatus.Text = result.Ok ? result.Message + " Close and reopen Tallgrass so every page shows the restored library." : result.Message;
        RefreshButtons();
        _backups.Focus();
    }

    /// <summary>Reports on the owning view's own UI thread (not the static Dispatcher.UIThread: headless tests run one dispatcher per test class instance, V1141-1); Progress&lt;T&gt; would post to a context a headless test does not have.</summary>
    private sealed class UiProgress(Avalonia.Threading.Dispatcher owner, Action<BackupProgress> show) : IProgress<BackupProgress>
    {
        public void Report(BackupProgress value) => owner.Post(() => show(value));
    }

    internal string FolderText => _folderText.Text ?? "";

    internal string SizeText => _sizeText.Text ?? "";

    internal bool IncludeGameFiles
    {
        get => IncludeRoms;
        set => _roms.IsChecked = value;
    }

    internal bool CanBackUp => _backUp.IsEnabled;

    internal bool IsBusy => _busy;

    internal bool CancelVisible => _cancel.IsVisible;

    internal string StatusText => _status.Text ?? "";

    internal IReadOnlyList<string> BackupLines => _backups.ItemsSource?.Cast<string>().ToList() ?? [];

    internal string BackupsEmptyText => _backupsEmpty.IsVisible ? _backupsEmpty.Text ?? "" : "";

    internal bool CanRestore => _restore.IsEnabled;

    internal bool BackupListShown => _backupsCard.IsVisible && _restore.IsVisible;

    internal bool RestoreConfirming => _restoreConfirmRow.IsVisible;

    internal string RestoreConfirmText => _restoreConfirmRow.IsVisible ? _restoreConfirmText.Text ?? "" : "";

    internal string RestoreStatusText => _restoreStatus.Text ?? "";

    internal void SelectBackup(int index) => _backups.SelectedIndex = index;

    internal void AskRestoreNow() => AskRestore();

    internal void CancelRestoreNow() => CancelRestore();

    internal void CancelBackup() => _stop?.Invoke();

    internal IReadOnlyList<string> AllTexts => this.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    internal IReadOnlyList<Control> Focusables =>
        [.. this.GetVisualDescendants().OfType<Control>().Where(c => c is Button or CheckBox or ListBox)];
}
