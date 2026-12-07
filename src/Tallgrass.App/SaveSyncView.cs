using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V15-8: the Save sync settings, shown in <see cref="SaveSyncWindow"/>: the folder (Choose folder, Turn off), Sync now,
/// the last result, and one row per file changed on both PCs with "Keep this PC's" / "Use the other PC's". The strings come from
/// <see cref="SaveSyncPage"/> in Core; every action goes through <see cref="SaveSync"/>, which refuses while a game is open.</summary>
internal sealed class SaveSyncView : StackPanel
{
    private readonly string _libraryRoot;
    private readonly Func<Task<string?>> _pickFolder;
    private readonly Func<bool> _gameRunning;
    private readonly StackPanel _state = new() { Spacing = 4 };
    private readonly StackPanel _conflicts = new() { Spacing = 8 };
    private readonly TextBlock _result = new() { TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button _choose = new() { Content = "Choose folder..." };
    private readonly Button _syncNow = new() { Content = "Sync now" };
    private readonly Button _off = new() { Content = "Turn off" };

    public SaveSyncView(string libraryRoot, Func<Task<string?>> pickFolder, Func<bool>? gameRunning = null)
    {
        _libraryRoot = libraryRoot;
        _pickFolder = pickFolder;
        _gameRunning = gameRunning ?? PlayerProcessCheck.AnyPlayerRunningFromInstall;
        Spacing = 8;
        foreach (var fact in SaveSyncPage.Facts)
        {
            Children.Add(Ui.Hint(fact));
        }

        Children.Add(_state);
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _choose, _syncNow, _off } });
        Children.Add(_result);
        Children.Add(_conflicts);
        HowItWorks = Ui.Fold(SaveSyncPage.HowItWorksTitle, [.. SaveSyncPage.HowItWorks.Select(Ui.Hint)]);
        Children.Add(HowItWorks);

        _choose.Click += (_, _) => CrashNet.SafeAsync(ChooseFolderAsync);
        _syncNow.Click += (_, _) => CrashNet.SafeAsync(SyncNowAsync);
        _off.Click += (_, _) => TurnOff();
        Rebuild();
    }

    private bool _busy;

    internal async Task ChooseFolderAsync()
    {
        if (_busy)
        {
            return;
        }

        var folder = await _pickFolder();
        if (folder is null)
        {
            return;
        }

        if (SaveSync.SetFolder(_libraryRoot, folder) is { } why)
        {
            Show(why);
            Rebuild();
            return;
        }

        await SyncNowAsync();
    }

    /// <summary>Review L3: copying saves can take a while (OneDrive, a slow USB stick), so a sync or a conflict answer runs off the UI
    /// thread, the buttons stay off until it ends, and <see cref="LibraryGuard"/> keeps it from overlapping the background sync or a Vault move.</summary>
    internal async Task SyncNowAsync()
    {
        if (_busy)
        {
            return;
        }

        var r = await Busy("Syncing...", () => SaveSync.Run(_libraryRoot, _gameRunning, DateTimeOffset.Now));
        AppDiagnostics.Log.Info($"save sync: {r.Status} sent={r.Sent.Count} in={r.BroughtIn.Count} conflicts={r.NewConflicts.Count}");
        Show(r.Message);
        Rebuild();
    }

    internal void TurnOff()
    {
        if (_busy)
        {
            return;
        }

        SaveSync.SetFolder(_libraryRoot, null);
        Show("Save sync is off. Nothing in the sync folder was deleted.");
        Rebuild();
    }

    internal async Task ResolveAsync(string rel, bool keepMine)
    {
        if (_busy)
        {
            return;
        }

        var r = await Busy("Settling...", () => SaveSync.Resolve(_libraryRoot, rel, keepMine, _gameRunning, DateTimeOffset.Now));
        AppDiagnostics.Log.Info($"save sync resolve {rel} keepMine={keepMine}: {r.Status}");
        Show(r.Message);
        Rebuild();
    }

    private async Task<SaveSyncResult> Busy(string text, Func<SaveSyncResult> work)
    {
        _busy = true;
        Show(text);
        SetButtons(false);
        try
        {
            return await Task.Run(work);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("save sync failed", ex);
            return SaveSyncResult.Failure($"Save sync could not finish ({ex.Message}). Nothing was lost; try again.");
        }
        finally
        {
            _busy = false;
            SetButtons(true);
        }
    }

    private void SetButtons(bool on)
    {
        _choose.IsEnabled = _syncNow.IsEnabled = _off.IsEnabled = on;
        foreach (var button in _conflicts.GetVisualDescendants().OfType<Button>())
        {
            button.IsEnabled = on;
        }
    }

    private void Show(string text)
    {
        _result.Text = text;
        _result.IsVisible = true;
    }

    private void Rebuild()
    {
        var state = new SaveSyncStore(_libraryRoot).Read();
        _state.Children.Clear();
        foreach (var line in SaveSyncPage.Lines(state))
        {
            _state.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
        }

        _syncNow.IsVisible = _off.IsVisible = state.Folder is not null;
        _choose.Content = state.Folder is null ? "Choose folder..." : "Change folder...";
        _conflicts.Children.Clear();
        foreach (var c in state.Conflicts)
        {
            var mine = new Button { Content = "Keep this PC's" };
            var theirs = new Button { Content = "Use the other PC's" };
            mine.Click += (_, _) => CrashNet.SafeAsync(() => ResolveAsync(c.Rel, keepMine: true));
            theirs.Click += (_, _) => CrashNet.SafeAsync(() => ResolveAsync(c.Rel, keepMine: false));
            _conflicts.Children.Add(new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new TextBlock { Text = SaveSyncPage.ConflictLine(c), TextWrapping = TextWrapping.Wrap },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { mine, theirs } },
                },
            });
        }
    }

    internal FoldPanel HowItWorks { get; }

    /// <summary>The fact lines at the top (the state lines and the fold's own rows are not counted).</summary>
    internal IReadOnlyList<string> FactLines => Children.OfType<TextBlock>().Where(t => t.Classes.Contains("hint")).Select(t => t.Text ?? "").ToList();

    internal string ResultText => _result.IsVisible ? _result.Text ?? "" : "";

    internal IReadOnlyList<string> StateLines => _state.Children.OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    internal int ConflictCount => _conflicts.Children.Count;
}

/// <summary>Task V15-8: the window that holds <see cref="SaveSyncView"/>, opened by the library window's "Save sync" button.</summary>
internal sealed class SaveSyncWindow : Window
{
    internal SaveSyncWindow(string libraryRoot, Func<bool>? gameRunning = null)
    {
        Title = "Save sync";
        SizeToContent = SizeToContent.Height;
        DialogShell.Style(this, 560);
        View = new SaveSyncView(libraryRoot, PickFolderAsync, gameRunning);
        var close = DialogShell.Primary("Close");
        close.IsCancel = true;
        close.Click += (_, _) => Close();
        Content = DialogShell.Build("ArrowsLeftRight", "Save sync", new ScrollViewer { Content = View, MaxHeight = 560 }, [close]);
    }

    internal SaveSyncView View { get; }

    private async Task<string?> PickFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Pick a folder your other PC also sees (OneDrive, USB stick, Syncthing)",
            AllowMultiple = false,
        });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }
}
