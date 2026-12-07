using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V114-7: the Profiles page (Tools). One library per person on this PC: pick who is playing, add, rename or delete a
/// profile. Nothing happens until a button is pressed. A switch is saved at once but only takes effect after Tallgrass restarts (the
/// library, the Player and the Vault all read the active profile once at start-up), and is refused while a game is open. Delete asks
/// once, then <see cref="ProfileStore.Delete"/> backs the whole library up and reads the backup back before removing anything.</summary>
internal sealed class ProfilesView : StackPanel
{
    private readonly ProfileStore _store;
    private readonly Func<bool>? _gameRunning;
    private readonly Action? _restartNow;
    private readonly Action<string> _log;
    private readonly string? _runningRoot;
    private readonly Action<bool> _busyChanged;
    private bool _busy;

    private readonly TextBlock _notice = Ui.Hint("");
    private readonly ListBox _list = new() { MaxHeight = 260, [AutomationProperties.NameProperty] = "Profiles" };
    private readonly Button _switch = new() { Content = "Switch to this profile", IsEnabled = false };
    private readonly StackPanel _restartRow = new() { Spacing = 8, IsVisible = false };
    private readonly Button _restart = new() { Content = "Restart now" };
    private readonly TextBox _newName = new() { MinWidth = 220, PlaceholderText = "Name for a new profile", [AutomationProperties.NameProperty] = "New profile name" };
    private readonly Button _add = new() { Content = "Add profile" };
    private readonly TextBox _renameTo = new() { MinWidth = 220, PlaceholderText = "New name for the selected profile", [AutomationProperties.NameProperty] = "Rename to" };
    private readonly Button _rename = new() { Content = "Rename", IsEnabled = false };
    private readonly Button _delete = new() { Content = "Delete this profile", IsEnabled = false };
    private readonly StackPanel _deleteConfirmRow = new() { Spacing = 8, IsVisible = false };
    private readonly TextBlock _deleteConfirmText = Ui.Text("");
    private readonly Button _deleteConfirm = new() { Content = "Yes, delete it" };
    private readonly Button _deleteCancel = new() { Content = "Cancel" };
    private readonly TextBlock _status = Ui.Text("");

    private IReadOnlyList<ProfileInfo> _profiles = [];

    public ProfilesView(ProfileStore store, Func<bool>? gameRunning = null, Action? restartNow = null, Action<string>? log = null, string? runningRoot = null, Action<bool>? busyChanged = null)
    {
        _store = store;
        _runningRoot = runningRoot;
        _busyChanged = busyChanged ?? (_ => { });
        _gameRunning = gameRunning;
        _restartNow = restartNow;
        _log = log ?? (_ => { });

        Spacing = 8;
        Children.Add(Ui.PageHeader("Profiles",
            "One library for each person on this PC: their own games list, saves and settings. Nothing changes until you press a button, "
            + "and a switch only takes effect after Tallgrass restarts. Close your games first."));
        Children.Add(_notice);
        // LF3-1a: three sections on the shared page layout: who plays, add a profile, rename or delete.
        _restartRow.Children.Add(Ui.Text("Restart Tallgrass to use the new profile."));
        _restartRow.Children.Add(_restart);
        Children.Add(Ui.PageSection("Who is playing", _list, _switch, _restartRow));

        Children.Add(Ui.PageSection("Add a profile",
            Ui.Hint("A new profile starts with an empty library. Your current library is not touched."),
            _newName,
            _add));

        _deleteConfirmRow.Children.Add(_deleteConfirmText);
        var deleteButtons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        deleteButtons.Children.Add(_deleteConfirm);
        deleteButtons.Children.Add(_deleteCancel);
        _deleteConfirmRow.Children.Add(deleteButtons);
        Children.Add(Ui.PageSection("Rename or delete",
            Ui.Hint("Pick a profile above. The default profile can be renamed but not deleted, and you cannot delete the one in use. "
                + "Deleting keeps a verified backup of the whole library first."),
            _renameTo,
            _rename,
            _delete,
            _deleteConfirmRow,
            _status));

        _list.SelectionChanged += (_, _) => RefreshButtons();
        _switch.Click += (_, _) => SwitchToChosen();
        _restart.Click += (_, _) => _restartNow?.Invoke();
        _add.Click += (_, _) => AddProfile();
        _rename.Click += (_, _) => RenameChosen();
        _delete.Click += (_, _) => AskDelete();
        _deleteConfirm.Click += (_, _) => CrashNet.SafeAsync(ConfirmDelete);
        _deleteCancel.Click += (_, _) => CancelDelete();

        Reload();
    }

    private ProfileInfo? Chosen => _list.SelectedIndex >= 0 && _list.SelectedIndex < _profiles.Count ? _profiles[_list.SelectedIndex] : null;

    // The running app keeps its start-up library until it restarts, so after a switch is saved that profile is still the one in use now.
    private bool RunsNow(ProfileInfo p) => _runningRoot is not null
        && string.Equals(Path.GetFullPath(p.LibraryRoot).TrimEnd('\\', '/'), Path.GetFullPath(_runningRoot).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private string Line(ProfileInfo p) => $"{p.Name}{(p.IsActive ? " (in use)" : RunsNow(p) ? " (running now)" : "")}{(p.IsDefault ? " (default)" : "")} - {p.LibraryRoot}";

    private void Reload(string? selectId = null)
    {
        _profiles = _store.List();
        _notice.Text = _store.Notice;
        _notice.IsVisible = _notice.Text.Length > 0;
        _list.ItemsSource = _profiles.Select(Line).ToList();
        var index = selectId is null ? -1 : _profiles.ToList().FindIndex(p => p.Id == selectId);
        _list.SelectedIndex = index;
        RefreshButtons();
    }

    private void RefreshButtons()
    {
        var chosen = Chosen;
        var asking = _deleteConfirmRow.IsVisible || _busy;
        _add.IsEnabled = !_busy;
        _switch.IsEnabled = chosen is { IsActive: false } && !asking;
        _rename.IsEnabled = chosen is not null && !asking;
        _delete.IsEnabled = chosen is { IsDefault: false, IsActive: false } && !RunsNow(chosen) && !asking;
    }

    private bool GameOpen()
    {
        if (_gameRunning?.Invoke() != true)
        {
            return false;
        }

        _status.Text = "Close your games first: profiles cannot be changed while one is open.";
        return true;
    }

    internal void SwitchToChosen()
    {
        if (_busy || Chosen is not { IsActive: false } p || GameOpen())
        {
            return;
        }

        var result = _store.SetActive(p.Id);
        _log($"profiles: switch to {p.Name}: {(result.Ok ? "ok" : "refused")}: {result.Message}");
        Reload(result.Ok ? p.Id : null);
        _status.Text = result.Message;
        _restartRow.IsVisible = result.Ok;
        _restart.IsVisible = _restartNow is not null;
    }

    internal void AddProfile()
    {
        if (_busy || GameOpen())
        {
            return;
        }

        var result = _store.Create(_newName.Text ?? "");
        _log($"profiles: create \"{_newName.Text}\": {(result.Ok ? "ok" : "refused")}: {result.Message}");
        if (result.Ok)
        {
            _newName.Text = "";
        }

        Reload(result.Profile?.Id);
        _status.Text = result.Message;
    }

    internal void RenameChosen()
    {
        if (_busy || Chosen is not { } p || GameOpen())
        {
            return;
        }

        var result = _store.Rename(p.Id, _renameTo.Text ?? "");
        _log($"profiles: rename {p.Name}: {(result.Ok ? "ok" : "refused")}: {result.Message}");
        if (result.Ok)
        {
            _renameTo.Text = "";
        }

        Reload(p.Id);
        _status.Text = result.Message;
    }

    private void AskDelete()
    {
        if (_busy || Chosen is not { IsDefault: false, IsActive: false } p || RunsNow(p))
        {
            return;
        }

        _deleteConfirmText.Text = $"Delete the profile \"{p.Name}\"? Its whole library, games included, is copied to "
            + $"{_store.DeleteBackupTarget(p.Id)} and read back first; nothing is removed unless that backup checks out.";
        _deleteConfirmRow.IsVisible = true;
        _status.Text = "";
        RefreshButtons();
        _deleteCancel.Focus();
    }

    private void CancelDelete()
    {
        _deleteConfirmRow.IsVisible = false;
        RefreshButtons();
    }

    /// <summary>Copies, verifies and removes the profile's library off the UI thread (V1141-2: a big library froze the window), with a busy
    /// line; the buttons stay off and no game can start (<c>busyChanged</c>) until it is done.</summary>
    internal async Task ConfirmDelete()
    {
        if (_busy || !_deleteConfirmRow.IsVisible || Chosen is not { } p)
        {
            return;
        }

        _deleteConfirmRow.IsVisible = false;
        _busy = true;
        _busyChanged(true);
        _status.Text = $"Deleting \"{p.Name}\": copying its library to the backup first, then checking the copy. This can take a while; please wait.";
        RefreshButtons();
        ProfileResult result;
        try
        {
            result = await Task.Run(() => _store.Delete(p.Id, _gameRunning, _runningRoot));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error($"Profile delete stopped for {p.Name}", ex);
            _status.Text = $"The delete stopped ({ex.Message}). Check the profile's folder before trying again.";
            _busy = false;
            Reload(p.Id);
            return;
        }
        finally
        {
            _busy = false;
            _busyChanged(false);
        }

        _log($"profiles: delete {p.Name}: {(result.Ok ? "ok" : "refused")}: {result.Message}");
        Reload();
        _status.Text = result.Message;
        _list.Focus();
    }

    internal IReadOnlyList<string> ProfileLines => _list.ItemsSource?.Cast<string>().ToList() ?? [];

    internal string StatusText => _status.Text ?? "";

    internal string NoticeText => _notice.IsVisible ? _notice.Text ?? "" : "";

    internal string DeleteConfirmText => _deleteConfirmRow.IsVisible ? _deleteConfirmText.Text ?? "" : "";

    internal bool CanSwitch => _switch.IsEnabled;

    internal bool CanRename => _rename.IsEnabled;

    internal bool CanDelete => _delete.IsEnabled;

    internal bool DeleteConfirming => _deleteConfirmRow.IsVisible;

    internal bool RestartShown => _restartRow.IsVisible && _restart.IsVisible;

    internal bool RestartRowShown => _restartRow.IsVisible;

    internal void Select(int index) => _list.SelectedIndex = index;

    internal void SetNewName(string name) => _newName.Text = name;

    internal void SetRenameTo(string name) => _renameTo.Text = name;

    internal void AskDeleteNow() => AskDelete();

    internal void CancelDeleteNow() => CancelDelete();

    internal void PressRestart() => _restart.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    internal IReadOnlyList<string> AllTexts => this.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    internal IReadOnlyList<Control> Focusables =>
        [.. this.GetVisualDescendants().OfType<Control>().Where(c => c is Button or ListBox or TextBox)];
}
