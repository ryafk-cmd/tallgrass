using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>The library window (task 1.8): shows imported games on shelves grouped by system, launches the
/// player process on double-click or Enter, and adds games through a file picker or drag-and-drop (task V1-10).
/// The games are a cover grid (task V17-6c3b); Tab moves between covers, Enter plays the focused one, gamepad navigation is task 1.12's job.</summary>
public partial class MainWindow : Window
{
    internal LibraryWindowController _controller;
    // Task D1-7: the filter chips + search text. A field, so it survives every shelf rebuild (import, restore) for the
    // whole app session; deliberately not saved to disk.
    internal LibraryFilter _filter = LibraryFilter.None;
    private readonly AppServices _services;
    internal readonly string _libraryRoot;
    internal readonly MigrationResult? _migration;
    internal readonly string _logFolder;
    internal readonly GameLauncher _launcher;
    internal readonly UpdateCoordinator? _updater;
    private RecoveryOffer? _recovery;
    private string? _corruptManifestPath;
    private Action? _stopCoverPictures;

    public MainWindow() : this(AppServices.ForLibrary(LibraryPaths.DefaultRoot), null)
    {
    }

    /// <summary>V200-13: the services this window and its views share (one instance; tests read it).</summary>
    internal AppServices Services => _services;

    /// <summary>V124-1: the box a focused control asks to have scrolled into view: itself plus 8 px for its ring on every side. A control
    /// taller than the scroll viewport asks for its top (viewport tall) so the page does not jump past its first row.</summary>
    internal static Avalonia.Rect FocusRevealRect(Avalonia.Size size, double viewportHeight)
    {
        var height = size.Height + 16;
        if (viewportHeight > 0 && height > viewportHeight)
        {
            height = viewportHeight;
        }

        return new Avalonia.Rect(-8, -8, size.Width + 16, height);
    }

    /// <summary>Internal constructor so tests can point at a scratch library and observe launches without
    /// spawning a real player process. No debounce here: tests activate repeatedly.</summary>
    internal MainWindow(string libraryRoot, Action<LibraryEntry> launch, MigrationResult? migration = null, string? logFolder = null, UpdateCoordinator? updater = null)
        : this(libraryRoot, new GameLauncher(entry => { launch(entry); return () => false; }, debounce: TimeSpan.Zero), migration, logFolder, updater)
    {
    }

    /// <summary>The test overload (V200-13: kept so tests do not change): builds the services for one library folder.</summary>
    internal MainWindow(string libraryRoot, GameLauncher? launcher, MigrationResult? migration = null, string? logFolder = null, UpdateCoordinator? updater = null)
        : this(AppServices.ForLibrary(libraryRoot, migration, logFolder, updater), launcher)
    {
    }

    /// <summary>The real constructor. A null launcher means the production one: spawn Tallgrass.Player, one per game.</summary>
    internal MainWindow(AppServices services, GameLauncher? launcher)
    {
        _services = services;
        var libraryRoot = services.LibraryRoot;
        InitializeComponent();
        // V142-1 (V141-OPS1): TitleBar.HideDrawnTitle blanks Window.Title (the brand mark is the caption), which left the native title
        // empty: blank taskbar and Alt-Tab, and the second instance's FindWindow("Tallgrass") found nothing. Write the name natively
        // (WM_SETTEXT, not the Avalonia property) once the window exists; the bar still draws no caption text.
        Opened += (_, _) => WindowsShell.SetWindowTitle(TryGetPlatformHandle()?.Handle ?? 0, Avalonia.Automation.AutomationProperties.GetName(this) ?? "Tallgrass");
        // V115-11b: arrow keys and the pad move focus to the nearest control in that direction (the pad bridge already did, through
        // TryMoveFocus); at the root so every page gets it, and text fields keep their own arrows (they handle the key first).
        Avalonia.Input.XYFocus.SetNavigationModes(this, Avalonia.Input.XYFocusNavigationModes.Keyboard | Avalonia.Input.XYFocusNavigationModes.Gamepad);
        // V123-6: a control reached by keyboard or pad scrolls into view with room for its focus ring (up to 8 px outside it), so a card
        // on the last row is not left flush against the window edge with a clipped ring.
        AddHandler(GotFocusEvent, (_, e) =>
        {
            if (e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional && e.Source is Control { IsEffectivelyVisible: true } focused)
            {
                // V200-13: the nearest viewer that scrolls up and down (the cover pills sit in a sideways-only one 44 tall, which cut the ring room off)
                var viewport = focused.GetVisualAncestors().OfType<ScrollViewer>()
                    .FirstOrDefault(s => s.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled)?.Viewport.Height ?? 0;
                var reveal = FocusRevealRect(focused.Bounds.Size, viewport);
                // V200-6: a control with a focus lift grows past each edge, so its ring needs that much more room; the always-on Today card put the cover row where
                // the lifted ring sat 5 px off the window. V200-10: the cover focus lift is scale(1.08) (Theme/ControlFamily.axaml), 4% per edge plus 1 px rounding.
                if (focused.RenderTransform is not null)
                {
                    reveal = reveal.Inflate(new Avalonia.Thickness((focused.Bounds.Width * 0.04) + 1, (focused.Bounds.Height * 0.04) + 1));
                    if (viewport > 0 && reveal.Height > viewport)
                    {
                        reveal = reveal.WithHeight(viewport);
                    }
                }

                focused.BringIntoView(reveal);
            }
        }, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        InitToast();
        // Property observation, not the TextChanged event: it fires synchronously on every assignment (typing or code).
        SearchBox.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) { Home.OnSearchTextChanged(); } };
        FilterMenuItem.Click += (_, _) => Home.FilterOpen = !Home.FilterOpen;
        _libraryRoot = libraryRoot;
        InitPages();
        _migration = services.Migration;
        _logFolder = services.LogFolder;
        _launcher = launcher ?? new GameLauncher(
            entry => StartPlayer(libraryRoot, entry, ReportLaunchFailure, ExitHandler(entry)),
            entry => PlayerInstance.IsRunning(Path.Combine(libraryRoot, entry.LibraryFileName)))
        {
            StartFromSlot = (entry, slot) => StartPlayer(libraryRoot, entry, ReportLaunchFailure, ExitHandler(entry), slot),
            StartWithArgs = (entry, extra) => StartPlayer(libraryRoot, entry, ReportLaunchFailure, ExitHandler(entry), extraArgs: extra),
        };
        _updater = services.Updater;
        if (_updater is not null)
        {
            _updater.Changed += SettingsPage.OnUpdaterChanged;
            Closed += (_, _) => _updater.Changed -= SettingsPage.OnUpdaterChanged;
        }

        // The start-up upgrade result, or (rolled-back app) the friendly version of NewerSchemaException: the library
        // was written by a newer Tallgrass, so show an empty window with the reason instead of crashing.
        var notice = DiagnosticsReport.DescribeMigration(_migration);
        if (launcher is null)
        {
            // V200-4: the real app paints its window first, then reads library.json, builds the shelves and starts the dex read
            // (all on the UI thread, so nothing else can run between). Tests (a launcher passed in) keep the old synchronous start.
            _controller = new LibraryWindowController([], LaunchGame);
            Opened += (_, _) => RequestAnimationFrame(_ => Avalonia.Threading.Dispatcher.UIThread.Post(
                () => LoadLibrary(notice, startCovers: true), Avalonia.Threading.DispatcherPriority.Background));
        }
        else
        {
            LoadLibrary(notice, startCovers: false);
        }

        SettingsPage.RefreshUpdateUi();

        // Tunnel (fires before any child, e.g. a ListBoxItem's own Enter handling, can mark the event
        // Handled and stop it bubbling back up) - confirmed necessary via headless testing: a bubble-only
        // handler on the ListBox itself never saw Enter presses from a focused ListBoxItem.
        AddHandler(KeyDownEvent, OnWindowKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        DragDrop.AddDragOverHandler(this, OnDragOver);
        DragDrop.AddDropHandler(this, OnDrop);
        ShowFirstRunIfDue(); // V200-16

        // Task V15-8: bring in what the other PC saved (and send ours) before anything is played.
        SyncInBackground();
        AutoBackupInBackground();
    }

    /// <summary>Reads library.json, shows any start-up notice, builds the shelves and starts the dex read (and, in the real app, the
    /// title-capture run).</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_controller))]
    private void LoadLibrary(string? migrationNotice, bool startCovers)
    {
        StartupTrace.Mark("load");
        (_controller, var loadNotice) = LoadController();
        StartupTrace.Mark("loaded");
        var notice = loadNotice ?? migrationNotice;
        if (notice is not null)
        {
            ShowStatus(notice);
        }

        Home.BuildShelves();
        TvLibraryLoaded(); // V200-17: Big Picture opened on Opened (TV mode on) before the games were read
        StartupTrace.Mark("shelves");
        RefreshDexStatus(); // Home is the first page, so only a later Navigate(Play) would have read the dex
        StartupTrace.Mark("dex");
        if (startCovers)
        {
            StartCoverPictures();
        }
    }

    private int _syncing;

    /// <summary>Task V15-8: one save sync off the UI thread (at start and after each game closes). Off, already in step or a game
    /// still open says nothing; anything copied, a conflict, a missing folder or a failure shows on the status line.</summary>
    private void SyncInBackground()
    {
        try
        {
            if (new SaveSyncStore(_libraryRoot).Read().Folder is null)
            {
                return; // sync off: never block a launch, not even for a moment
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("save sync settings could not be read", ex);
            return;
        }

        if (Interlocked.Exchange(ref _syncing, 1) == 1)
        {
            return;
        }

        var gameRunning = GameOpenCheck();
        _ = Task.Run(() =>
        {
            try
            {
                var r = SaveSync.Run(_libraryRoot, gameRunning, DateTimeOffset.Now);
                if (r.Status != SaveSyncStatus.Off)
                {
                    AppDiagnostics.Log.Info($"save sync: {r.Status} sent={r.Sent.Count} in={r.BroughtIn.Count} conflicts={r.NewConflicts.Count}");
                }

                if (r.Status is SaveSyncStatus.Failed or SaveSyncStatus.FolderMissing or SaveSyncStatus.Refused
                    || r.Sent.Count + r.BroughtIn.Count + r.NewConflicts.Count > 0)
                {
                    Dispatcher.UIThread.Post(() => ShowStatus("Save sync: " + r.Message));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or NewerSchemaException)
            {
                AppDiagnostics.Log.Error("save sync failed", ex);
            }
            finally
            {
                Volatile.Write(ref _syncing, 0);
            }
        });
    }

    /// <summary>Test-only: true while a background save sync runs.</summary>
    internal bool Syncing => Volatile.Read(ref _syncing) == 1;

    private volatile bool _libraryBusy;

    /// <summary>True while Library care is backing up or restoring the whole library: no game launch, no close, no page change (V114-10 M3).</summary>
    internal bool LibraryBusy
    {
        get => _libraryBusy;
        set => _libraryBusy = value;
    }

    /// <summary>Test-only: the same path a Play click takes.</summary>
    internal void LaunchForTest(LibraryEntry entry) => LaunchGame(entry);

    private void OnSaveSyncClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_stopLibraryMove is not null)
        {
            ShowStatus("The library is moving. Set up save sync after it finishes."); // V200-19 I2: a sync writes into the library
            return;
        }

        CrashNet.SafeAsync(() => new SaveSyncWindow(_libraryRoot, GameOpenCheck()).ShowDialog(this));
    }

    /// <summary>The "is a game open" check the sync and the Vault use: the install's players (or the test override), and also a Link Room
    /// session from the moment Start is pressed, since the link player holds no claim on its games for its first second (V16-6 L10).</summary>
    internal Func<bool> GameOpenCheck()
    {
        var players = _gameRunningOverride ?? PlayerProcessCheck.AnyPlayerRunningFromInstall;
        return () => _linkRoomView is { Running: true } || players();
    }

    /// <summary>Test-only: puts a prepared Link Room page in place (the real one lists only games with a generation).</summary>
    internal void AttachLinkRoomForTest(LinkRoomView view) => _linkRoomView = view;

    /// <summary>Test-only: the check the sync and the Vault use.</summary>
    internal bool GameOpenForTest() => GameOpenCheck()();

    private bool _linkClosing;
    private bool _linkEnded;

    /// <summary>Closing the window while a link session runs would strand the link player (no summary, no save check): end the session
    /// first (the player gets its 10 s to flush both saves), then close (V16-6 L2).</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_libraryBusy)
        {
            e.Cancel = true;
            ShowStatus(_stopLibraryMove is not null
                ? "Your library is moving; wait for it to finish (or press Stop in Settings > Library), then close."
                : "Your library is being backed up or restored; wait for it to finish, then close.");
            return;
        }

        var linkEnded = _linkEnded; // the session was just ended for this close: never wait on it twice (a slow exit would loop)
        _linkEnded = false;
        if (!linkEnded && _linkRoomView is { Running: true } view)
        {
            e.Cancel = true;
            if (!_linkClosing)
            {
                _linkClosing = true;
                ShowStatus("A link session is still running: ending it so both games save, then closing.");
                _ = EndLinkThenCloseAsync(view);
            }

            return;
        }

        // V144-7 review minor 1: a breeding goal typed inside the save pause is written now, before the closing backup.
        PokemonArea._breedingView?.SaveGoal();
        if (!AutoBackupOnClose())
        {
            e.Cancel = true;
            return;
        }

        _stopCoverPictures?.Invoke();
        TitlePictureRunner.KillRunning();
        base.OnClosing(e);
    }

    /// <summary>Task V17-6c1: makes the missing title pictures in the background (production window only; tests pass a launcher).
    /// The cover cards of V17-6c3 pick the pictures up from the Covers folder.</summary>
    private void StartCoverPictures()
    {
        var player = PlayerPath();
        if (!File.Exists(player))
        {
            return;
        }

        _stopCoverPictures?.Invoke(); // a restart after an import replaces the run that holds the old game list
        var cts = new CancellationTokenSource();
        var token = cts.Token;
        _stopCoverPictures = () =>
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        };
        var games = _controller.Shelves.SelectMany(s => s.Games).ToList();
        var runner = new TitlePictureRunner(_libraryRoot, TitlePictureRunner.RealPlayer(player, TimeSpan.FromMinutes(2)), GameOpenCheck());
        runner.PictureReady += entry => Dispatcher.UIThread.Post(() =>
        {
            _coverGrid?.ReloadPicture(entry);
            RefreshAmbient(entry);
        });
        _ = Task.Run(async () =>
        {
            try
            {
                await runner.RunAsync(games, false, token).ConfigureAwait(false);
                if (runner.Failed.Count > 0)
                {
                    AppDiagnostics.Log.Warn("Cover pictures not made for: " + string.Join(", ", runner.Failed));
                }

                // V115-8: look-alike covers get other capture moments (up to 3 tries per game), then what is still alike is logged.
                foreach (var pair in await runner.RetryLookAlikesAsync(games, token).ConfigureAwait(false))
                {
                    AppDiagnostics.Log.Warn($"Look-alike covers (d={pair.Distance}): {pair.A} ~ {pair.B}");
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                AppDiagnostics.Log.Warn("Cover pictures stopped: " + ex.Message);
            }
            finally
            {
                cts.Dispose();
            }
        }, token);
    }

    private async Task EndLinkThenCloseAsync(LinkRoomView view)
    {
        try
        {
            await view.EndSessionAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppDiagnostics.Log.Error("ending the link session before closing failed", ex);
        }
        finally
        {
            _linkClosing = false;
            _linkEnded = true;
            Close();
        }
    }

    /// <summary>Loads the shelves. A library written by a newer Tallgrass opens empty with a friendly message; a damaged
    /// library.json (task V1-11) is moved aside as library.json.corrupt, the window opens empty, and the newest readable
    /// backup copy is offered through the "Restore last backup" button. Never throws for either.</summary>
    private (LibraryWindowController Controller, string? Notice) LoadController()
    {
        try
        {
            return (LibraryWindowController.Load(_libraryRoot, LaunchGame), null);
        }
        catch (NewerSchemaException ex)
        {
            AppDiagnostics.Log.Warn(ex.Message);
            return (new LibraryWindowController([], LaunchGame), DiagnosticsReport.DescribeMigration(new MigrationResult(MigrationOutcome.NewerThanSupported, null, ex.Message)));
        }
        catch (CorruptManifestException ex)
        {
            AppDiagnostics.Log.Error("library.json is damaged: " + ex.Message);
            _corruptManifestPath = ex.ManifestPath;
            _recovery = ManifestRecovery.Quarantine(_libraryRoot, ex.ManifestPath);
            RestoreBackupButton.IsVisible = _recovery.BackupManifestPath is not null;
            var notice = "Your game list file was damaged, so Tallgrass started with an empty library. Nothing was deleted"
                + (_recovery.CorruptCopyPath is null ? "." : $": the damaged file was kept as {Path.GetFileName(_recovery.CorruptCopyPath)}.")
                + (_recovery.BackupManifestPath is null ? " No backup was found. Games you add again will be recognised." : $" Press \"Restore last backup\" to get your list back from the backup for {_recovery.BackupLabel}.");
            return (new LibraryWindowController([], LaunchGame), notice);
        }
    }

    private void OnRestoreBackupClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_recovery?.BackupManifestPath is not { } backup || _corruptManifestPath is null)
        {
            return;
        }

        try
        {
            ManifestRecovery.Restore(_corruptManifestPath, backup);
            var label = _recovery.BackupLabel;
            RestoreBackupButton.IsVisible = false;
            (_controller, var notice) = LoadController();
            Home.BuildShelves();
            ShowStatus(notice ?? $"Restored your game list from the backup for {label}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error("restoring the game list failed: " + ex.Message);
            ShowStatus($"Could not restore the backup ({ex.Message}). Your current game list was not changed; close other programs that use the Tallgrass folder and try again.");
        }
    }

    /// <summary>Test-only: shows a toast line as ShowStatus does.</summary>
    internal void ShowToastForTest(string text) => ShowStatus(text);

    /// <summary>Test-only: whether the "Restore last backup" button is showing.</summary>
    internal bool RestoreOffered => RestoreBackupButton.IsVisible;

    /// <summary>Test-only: press "Restore last backup".</summary>
    internal void RestoreLastBackup() => OnRestoreBackupClick(null, new Avalonia.Interactivity.RoutedEventArgs());

    /// <summary>V115-11a: shows a line in the toast. It hides itself after <see cref="ToastSeconds"/> unless the restore button is offered
    /// (that notice has to stay until the player has seen the choice).</summary>
    internal void ShowStatus(string text)
    {
        DropUndo();
        StatusText.Text = text;
        StatusText.IsVisible = true;
        RestartToastTimer();
    }

    private const double ToastSeconds = 8;
    private Avalonia.Threading.DispatcherTimer? _toastTimer;

    private void SyncToast() =>
        ToastHost.IsVisible = StatusText.IsVisible || UpdateStatusText.IsVisible || RestoreBackupButton.IsVisible || UndoRemoveButton.IsVisible
            || ImportActions.IsVisible;

    /// <summary>Wires the toast host to its lines, so any code that shows or hides one of them (there are direct sets) moves the plate.</summary>
    private void InitToast()
    {
        foreach (var line in new Control[] { StatusText, UpdateStatusText, RestoreBackupButton, UndoRemoveButton, ImportActions })
        {
            line.PropertyChanged += (_, e) =>
            {
                if (e.Property == IsVisibleProperty) SyncToast();
            };
        }

        LayoutUpdated += (_, _) => PlaceToast(); // V200-19 G3: keeps the toast off the All games row
    }

    internal void RestartToastTimer(double seconds = ToastSeconds)
    {
        _toastTimer?.Stop();
        _toastTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        _toastTimer.Tick += (_, _) => CrashNet.Safe(() =>
        {
            _toastTimer?.Stop();
            DropUndo();
            if (Importing)
            {
                return; // V200-15: the import's own toast stays until it ends
            }

            StatusText.IsVisible = false;
            HideImportActions();
            if (_updater?.State != UpdateState.Ready) UpdateStatusText.IsVisible = false;
        });
        _toastTimer.Start();
    }

    private void OnToastDismissClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _toastTimer?.Stop();
        DropUndo();
        StatusText.IsVisible = false;
        UpdateStatusText.IsVisible = false;
        if (!Importing)
        {
            HideImportActions();
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (ScreensaverKey())
        {
            e.Handled = true;
            return;
        }

        // V119-5: Ctrl+K opens Quick jump; while it is open it owns the arrows, Enter, Esc and Tab (typing reaches its box).
        if (QuickJumpKey(e))
        {
            e.Handled = true;
            return;
        }

        if (PadKeyboardKey(e))
        {
            e.Handled = true;
            return;
        }

        CueForKey(e);

        // Enter and Return are distinct Key values in Avalonia (main-row vs numpad varies by
        // platform/layout - confirmed empirically via headless test), so accept either.
        if (TvKeyDown(e))
        {
            e.Handled = true;
            return;
        }

        // V115-10d: hidden Style gallery (no menu entry).
        if (e.Key == Key.F9 && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            new StyleGalleryWindow().Show(this);
            e.Handled = true;
            return;
        }

        if (e.Key is Key.Enter or Key.Return)
        {
            if (FocusManager?.GetFocusedElement() is CoverCardView focused && _coverGrid is not null)
            {
                // Enter on a focused cover plays that game; handled, so the card's own button click does not play it twice.
                _coverGrid.SelectEntry(focused.Card.Entry);
                e.Handled = true;
            }

            _controller.Activate();
            return;
        }

        // V17-5b: Ctrl+1..4 jump to the four hubs; Esc goes Back from a page to its hub. An open drop-down keeps its own Esc.
        if (e.KeyModifiers == KeyModifiers.Control && HubForDigit(e.Key) is { } hub)
        {
            Navigate(hub);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && TryGoBack())
        {
            e.Handled = true;
        }
    }

    /// <summary>Back from a sub-page to its hub (Esc, and B on a controller). An open drop-down keeps its own Esc, so it is not Back.</summary>
    private bool TryGoBack()
    {
        if (FocusManager?.GetFocusedElement() is ComboBox { IsDropDownOpen: true })
        {
            return false;
        }

        if (GameHub.CloseGamePage())
        {
            return true;
        }

        if (ShellNavigator.HubOf(_page) == _page || PokemonAreaView.IsTab(_page))
        {
            return false;
        }

        GoBackFromPage();
        return true;
    }

    private static AppPage? HubForDigit(Key key) => key switch
    {
        Key.D1 or Key.NumPad1 => AppPage.Home,
        Key.D2 or Key.NumPad2 => AppPage.Pokemon,
        Key.D3 or Key.NumPad3 => AppPage.Settings,
        Key.D4 or Key.NumPad4 => AppPage.Settings, // V200-14 (decision 3): Ctrl+4 stays an alias of Settings in 2.0
        _ => null,
    };

    /// <summary>Launch through the guard: one player per game, key-repeat and double-click ignored, failures shown.</summary>
    internal void LaunchGame(LibraryEntry entry) => LaunchGame(entry, null);

    /// <returns>True when the Player was started (V200-17: Big Picture fades out only then).</returns>
    internal bool LaunchGame(LibraryEntry entry, int? slot, IReadOnlyList<string>? extraArgs = null)
    {
        if (Syncing)
        {
            ShowStatus("Your saves are syncing; try again in a moment.");
            return false;
        }

        if (_libraryBusy)
        {
            ShowStatus("Your library is being backed up or restored; try again in a moment.");
            return false;
        }

        if (_linkRoomView is { Running: true })
        {
            ShowStatus("A Link Room session is running or starting; end it first.");
            return false;
        }

        var result = _launcher.Launch(entry, slot, extraArgs);
        switch (result.Outcome)
        {
            case LaunchOutcome.Started:
                // V115-12b (D-40): an open game page says "Playing now" (Play off) until the player closes, then refreshes its facts.
                if (GameHub._gameHero?.Entry.LibraryFileName == entry.LibraryFileName && GameDetails.IsVisible)
                {
                    ShowGameDetails(entry);
                }

                GameHub.WatchPlaying(entry);
                return true;
            case LaunchOutcome.AlreadyRunning:
                ShowStatus($"{entry.Title} is already open.");
                break;
            case LaunchOutcome.Failed:
                AppDiagnostics.Log.Error($"could not start {entry.Title}: {result.Error}");
                ShowStatus($"Could not start the game: {result.Error} Try again; if it keeps failing, Copy diagnostics in Settings has the details.");
                break;
        }

        return false;
    }

    private void ReportLaunchFailure(string message) => Dispatcher.UIThread.Post(() => ShowStatus(message));

    /// <summary>Exposed for tests; production code shouldn't need it (the controller already knows).</summary>
    internal IReadOnlyList<LibraryShelf> Shelves => VisibleShelves;

    /// <summary>Test-only: the status line's text ("" while hidden).</summary>
    internal string StatusMessage => StatusText.IsVisible ? StatusText.Text ?? "" : "";

    /// <summary>Test-only: select a game as a click would, then activate it as Enter or a double-click would.</summary>
    internal bool Activate(LibraryEntry entry)
    {
        _controller.Select(entry);
        return _controller.Activate();
    }

    /// <summary>The library's cover grid (task V17-6c3b); null while the library is empty or no game passes the filters. Test-only.</summary>
    internal CoverGridView? CoverGrid => _coverGrid is { Parent: not null } ? _coverGrid : null;

    /// <summary>Test-only: pick the Nth card of the grid as a click would, without playing it.</summary>
    internal void SelectCard(int index) => _coverGrid!.SelectAt(index);

    private void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Formats.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (!e.DataTransfer.Formats.Contains(DataFormat.File) || RefusedWhileMoving())
        {
            return;
        }

        var paths = (e.DataTransfer.TryGetFiles() ?? []).Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (DropArt(paths, (e.Source as Avalonia.Visual)?.FindAncestorOfType<CoverCardView>(includeSelf: true)))
        {
            return;
        }

        CrashNet.SafeAsync(() => ImportPathsAsync(paths));
    }

    /// <summary>V200-10: pictures dropped on the window are art, not games: one picture dropped on a cover tile becomes that game's cover
    /// (or hero, by its name and shape); pictures dropped anywhere else are matched to games by file name. False when the drop holds
    /// anything that is not a picture (it goes to the game import as before).</summary>
    internal bool DropArt(IReadOnlyList<string> paths, CoverCardView? tile)
    {
        if (paths.Count == 0 || !paths.All(p => CustomArt.IsArtFile(p) && File.Exists(p)))
        {
            return false;
        }

        var work = LastArtImport = tile is not null && paths.Count == 1 ? DropOnTileAsync(tile.Card.Entry, paths[0]) : ImportArtAsync(paths);
        CrashNet.SafeAsync(() => work);
        return true;
    }

    /// <summary>V200-19 G4: how many picture imports run now (they decode off the UI thread); a library move waits for them.</summary>
    private int _artImports;

    internal bool ImportingArt => _artImports > 0;

    /// <summary>Test seam: the picture import a drop started last.</summary>
    internal Task? LastArtImport { get; private set; }

    /// <summary>One picture dropped on one tile: decoded and stored off the UI thread, then the tile redraws.</summary>
    private async Task DropOnTileAsync(LibraryEntry entry, string path)
    {
        if (RefusedWhileMoving())
        {
            return;
        }

        var root = _libraryRoot;
        _artImports++;
        (string? Why, ArtKind Kind) done;
        try
        {
            done = await Task.Run(() => (CoverImport.ImportFile(root, entry, path, null, out var kind), kind));
        }
        finally
        {
            _artImports--;
        }

        _coverGrid?.ReloadPicture(entry);
        ShowStatus(done.Why is null
            ? (done.Kind == ArtKind.Hero ? "Saved as the hero picture for " : "Saved as the cover for ") + entry.Title + "."
            : $"That picture {done.Why}, so the cover is unchanged.");
    }

    /// <summary>V17-7c5 (L9): shows the file picker; an empty list when it cannot open (an unguarded throw in an async void click handler
    /// takes the app down).</summary>
    private async Task<List<string>> PickPathsAsync(FilePickerOpenOptions options)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(options);
            return files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppDiagnostics.Log.Warn("file picker failed: " + ex.Message);
            ShowStatus("The file picker could not open. Drag the files onto the window instead.");
            return [];
        }
    }

    /// <summary>V115-12a (D-36): the empty library is one centred panel (a dashed drop area with an icon, a title, one line and the
    /// one primary action) instead of a lone sentence. Add games stays the one entry point; the panel's button shares its handler.</summary>
    internal Border BuildEmptyLibraryPanel()
    {
        var body = new StackPanel { Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center };
        var icon = Ui.Icon("GameController", 48);
        icon.Bind(Avalonia.Controls.PathIcon.ForegroundProperty, icon.GetResourceObservable("TgAccentBrush"));
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        body.Children.Add(icon);
        var title = Ui.H2("Add your first game");
        title.HorizontalAlignment = HorizontalAlignment.Center;
        body.Children.Add(title);
        var line = Ui.Hint("Drop game files or a whole folder onto this window, or pick them.");
        line.HorizontalAlignment = HorizontalAlignment.Center;
        line.TextAlignment = TextAlignment.Center;
        body.Children.Add(line);
        var add = new Button { Content = "Add games", Name = "EmptyAddGamesButton" };
        add.Classes.Add("primary");
        add.Click += OnAddGamesClick;
        // V200-15: a folder of games (sub-folders too) in one step, beside the one primary action.
        var folder = new Button { Content = "Add folder", Name = "EmptyAddFolderButton" };
        folder.Click += OnAddFolderClick;
        body.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Avalonia.Thickness(0, 8, 0, 0),
            Children = { add, folder },
        });
        var panel = new Border { Child = body, Name = "EmptyLibraryPanel", Margin = new Avalonia.Thickness(0, 16, 0, 0) };
        panel.Classes.Add("emptydrop");
        // V200-19 LF D10: the panel sits in the middle of the page height (it was top-aligned with ~280 px empty below), on the 4 px grid,
        // never above its 16 px gap and never so low that the page scrolls.
        void Centre(object? sender, SizeChangedEventArgs e) => Avalonia.Threading.Dispatcher.UIThread.Post(Place, Avalonia.Threading.DispatcherPriority.Loaded);
        void Place()
        {
            if (panel.GetVisualParent() is null || Avalonia.VisualExtensions.TranslatePoint(panel, default, PageScroll) is not { } at)
            {
                return;
            }

            var slotTop = at.Y + PageScroll.Offset.Y - panel.Margin.Top;
            var after = ShelvesPanel.Children.SkipWhile(c => c != panel).Skip(1).Where(c => c.IsVisible).Sum(c => c.Bounds.Height + ShelvesPanel.Spacing);
            var spare = PageScroll.Viewport.Height - slotTop - panel.Bounds.Height - after - ShelvesPanel.Margin.Bottom;
            var top = Math.Max(16, Math.Min(Math.Floor((((PageScroll.Viewport.Height - panel.Bounds.Height) / 2) - slotTop) / 4) * 4, Math.Floor(spare / 4) * 4));
            if (Math.Abs(top - panel.Margin.Top) >= 1)
            {
                panel.Margin = new Avalonia.Thickness(0, top, 0, 0);
            }
        }

        panel.SizeChanged += Centre;
        panel.AttachedToVisualTree += (_, _) => PageScroll.SizeChanged += Centre;
        panel.DetachedFromVisualTree += (_, _) => PageScroll.SizeChanged -= Centre;
        return panel;
    }

    private void OnAddGamesClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => CrashNet.SafeAsync(async () =>
    {
        var paths = await PickPathsAsync(new FilePickerOpenOptions
        {
            Title = "Add games",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Games and ROM hack patches")
                {
                    Patterns = LibraryImportBatch.PickerExtensionsWithPatches.Select(x => "*" + x).ToList(),
                },
            ],
        });

        await ImportPathsAsync(paths);
    });

    /// <summary>"Add a ROM hack" (task V12-1): pick IPS/UPS/BPS patches; each is applied to its base game from the library.</summary>
    internal void OnAddHackClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => CrashNet.SafeAsync(async () =>
    {
        var paths = await PickPathsAsync(new FilePickerOpenOptions
        {
            Title = "Add a ROM hack",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("ROM hack patches (IPS, UPS, BPS, BSP)")
                {
                    Patterns = HackPatching.PatchExtensions.Select(x => "*" + x).ToList(),
                },
            ],
        });

        await ImportPathsAsync(paths);
    });

    /// <summary>Task V12-6: where the user's randomizer jar and saved presets live (a test seam).</summary>
    internal string RandomizerFolder { get; set; } = RandomizerLauncher.DefaultFolder;

    /// <summary>Picks the game and preset to randomize (a test seam; null = the real window). Returns null on Cancel.</summary>
    internal Func<IReadOnlyList<LibraryEntry>, IReadOnlyList<RandomizerPreset>, Task<(LibraryEntry Game, RandomizerPreset Preset)?>> RandomizeChooser { get; set; } = null!;

    /// <summary>"Randomize a game" (task V12-6): without the randomizer, Java or a saved preset, the status line says exactly what
    /// to supply; otherwise pick a game and a preset, run it, and shelve the result as a hack of that game.</summary>
    internal async Task RandomizeAsync(LibraryEntry? only = null)
    {
        var setup = RandomizerLauncher.Locate(RandomizerFolder);
        if (!setup.Ready)
        {
            ShowStatus(setup.WhatToSupply!);
            return;
        }

        // V200-14 step 2.3: a game page's "Randomized copy" offers only that game.
        var games = _allEntries.Where(RandomizerLauncher.CanRandomize).Where(g => only is null || g.LibraryFileName == only.LibraryFileName)
            .OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase).ToList();
        if (games.Count == 0)
        {
            ShowStatus("Add an original Game Boy, Game Boy Advance or DS game first, then randomize it.");
            return;
        }

        (LibraryEntry Game, RandomizerPreset Preset)? choice = RandomizeChooser is null
            ? await new RandomizerWindow(games, setup.Presets).ShowDialog<(LibraryEntry, RandomizerPreset)?>(this)
            : await RandomizeChooser(games, setup.Presets);
        if (choice is not { } pick)
        {
            return;
        }

        ShowStatus($"Randomizing {pick.Game.Title} with \"{pick.Preset.Name}\"...");
        RandomizeResult result;
        try
        {
            result = await Task.Run(() => RandomizerLauncher.Randomize(_libraryRoot, pick.Game, pick.Preset, setup));
        }
        catch (Exception ex)
        {
            AppDiagnostics.Log.Error($"randomize {pick.Game.Title} failed", ex);
            ShowStatus($"Randomizing {pick.Game.Title} failed unexpectedly ({ex.Message}). Nothing was added; Copy diagnostics has the details.");
            return;
        }

        AppDiagnostics.Log.Info($"randomize {pick.Game.Title} ({pick.Preset.Name}): {result.Status} {result.Message}");
        if (result.Status == RandomizeStatus.Randomized)
        {
            (_controller, _) = LoadController();
            Home.BuildShelves();
        }

        ShowStatus(result.Message);
    }

    /// <summary>Asks which game an IPS patch is for. Called from the import worker thread, so it hops to the UI thread and
    /// waits; the UI thread is free (it is awaiting the worker), so this cannot deadlock.</summary>
    internal Func<string, IReadOnlyList<LibraryEntry>, LibraryEntry?> BaseChooser { get; set; } = null!;

    private LibraryEntry? ChooseBaseOnUiThread(string patchName, IReadOnlyList<LibraryEntry> candidates) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var dialog = new BasePickerWindow(patchName, candidates);
            return await dialog.ShowDialog<LibraryEntry?>(this);
        }).GetAwaiter().GetResult();

    /// <summary>Task V183-2: asks whether to apply a patch anyway when its base checksum matches no game. Called from the import
    /// worker thread, like <see cref="BaseChooser"/>. Tests replace it; null shows <see cref="ApplyAnywayWindow"/>.</summary>
    internal Func<PatchMismatch, bool>? ApplyAnywayChooser { get; set; }

    private bool ConfirmApplyAnywayOnUiThread(PatchMismatch mismatch) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var dialog = new ApplyAnywayWindow(mismatch.PatchName, mismatch.Need, mismatch.Base.Title);
            return await dialog.ShowDialog<bool>(this);
        }).GetAwaiter().GetResult();

    /// <summary>Task V183-3d: answers a BSP patch's own menu question (the script's text so far, the options; null = Cancel).
    /// Called from the import worker thread, like <see cref="BaseChooser"/>. Tests replace it; null shows <see cref="BspMenuWindow"/>.</summary>
    internal Func<string, string, IReadOnlyList<string>, int?>? BspMenuChooser { get; set; }

    private int? AskBspMenuOnUiThread(string patchName, string text, IReadOnlyList<string> options) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var dialog = new BspMenuWindow(patchName, text, options);
            return await dialog.ShowDialog<int?>(this);
        }).GetAwaiter().GetResult();

    /// <summary>Imports the given files into the library, reloads the shelves and shows the summary in the status line
    /// (imported / already there / not a supported game). Internal so tests can drive it without a picker.</summary>
    internal async Task ImportPathsAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0 || RefusedWhileMoving())
        {
            return;
        }

        if (Importing)
        {
            ShowStatus("Games are being added already. Wait for them, or press Stop.");
            return;
        }

        ShowStatus(LibraryImportBatch.HasBigGame(paths)
            ? "Adding games... a 3DS game is several GB, so this takes a minute or two per game."
            : "Adding games...");
        // V183-2: "Apply anyway" on a checksum mismatch is Comfort only; Classic keeps the plain refusal.
        var applyAnyway = Offered("patch-apply-anyway") ? ApplyAnywayChooser ?? ConfirmApplyAnywayOnUiThread : null;
        // V200-15: folders are scanned (sub-folders too); progress and Stop live in the toast.
        using var stop = new CancellationTokenSource();
        ImportSummary? summary = null;
        // V200-19 G2: the try starts where the import is marked as running, so any throw in between still clears it.
        _stopImport = stop.Cancel;
        try
        {
            FirstRunImportStarting(); // V200-16: the first run's live count starts from the games already in
            var cancel = stop.Token;
            var progress = new Progress<ImportProgress>(p =>
            {
                if (Importing)
                {
                    ShowImportProgress(p);
                }
            });
            if (paths.Any(Directory.Exists))
            {
                ShowImportScanning(); // V200-19 F3: Stop works while the folder is searched, before the first file
            }

            summary = await Task.Run(() => LibraryImportBatch.Run(_libraryRoot, paths, m => AppDiagnostics.Log.Warn(m), BaseChooser ?? ChooseBaseOnUiThread, applyAnyway,
                BspMenuChooser ?? AskBspMenuOnUiThread, progress, cancel));
        }
        finally
        {
            _stopImport = null;
            if (summary is null)
            {
                EndImportProgress(new ImportSummary([], 0, 0, 0)); // a throw: the bar and Stop go before the crash notice
            }
        }

        EndImportProgress(summary);
        AppDiagnostics.Log.Info("add games: " + summary.Describe());

        if (summary.Imported.Count > 0)
        {
            (_controller, _) = LoadController();
            Home.BuildShelves();
            if (_stopCoverPictures is not null)
            {
                StartCoverPictures(); // V17-7c5 (L1): the new games get their cover pictures too
            }
        }

        // V126-2: Comfort only; points at the Game page card, never runs the check by itself.
        var hint = summary.Imported.Any(g => FeatureCatalogue.GamePageHas("hack-health", g)) && Offered("hack-health")
            ? " Run Check this hack on its page."
            : "";
        ShowStatus(DescribeImport(summary) + hint);
        if (ImportActions.IsVisible)
        {
            RestartToastTimer(ToastSeconds * 3); // time to press "See skipped files"
        }

        if (FirstRun is { } firstRun)
        {
            // V200-16: the first run's games screen says the count and the skips itself (with its own "See skipped files"), so the
            // result toast would only cover its buttons.
            firstRun.OnImportDone(summary);
            OnToastDismissClick(null, new Avalonia.Interactivity.RoutedEventArgs());
        }
    }

    internal CoverGridView? _coverGrid;

    internal CoverGridView CreateCoverGrid()
    {
        var grid = new CoverGridView(_libraryRoot)
        {
            CardMenu = BuildCardMenu,
        };
        ConfigureCardBadges(grid);
        Home.ConfigureShelves(grid);
        grid.GroupRevisions = () => Offered("group-revisions");
        grid.Selected += entry =>
        {
            // V200-18 (look rule 13): a pick from a cover on screen flies that cover into the Game page hero; anything else is a cut.
            var from = entry is null || GameDetails.IsVisible ? null : Tallgrass.App.Theme.HeroFlight.Take(grid.PickedView(entry)?.CoverBox);
            _controller.Select(entry);
            ShowGameDetails(entry, bringIntoView: true);
            if (from is not null)
            {
                Tallgrass.App.Theme.HeroFlight.Fly(from, GameHub._gameArt);
            }
        };
        grid.Activated += _ => _controller.Activate();
        grid.PillChosen += Home.RevealResults;
        return grid;
    }

    /// <summary>The shelves the filter lets through, in shelf order (all of them while no filter is set).</summary>
    internal IReadOnlyList<LibraryShelf> VisibleShelves => _filter.Apply(_controller.Shelves, HasSave, HackFacetsOf);

    internal IReadOnlyList<HackFacetValue> HackFacetsOf(LibraryEntry entry) => HackFacets.For(entry, _tileManifest, _tileCatalogue);

    private bool HasSave(LibraryEntry entry) =>
        SaveFileState.HasProgress(entry.System, Path.Combine(_libraryRoot, entry.LibraryFileName));

    private void OnClearFiltersClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Home.SetFilter(LibraryFilter.None);

    /// <summary>Test-only: filter state and the chip strip.</summary>
    internal LibraryFilter Filter { get => _filter; set => Home.SetFilter(value); }

    internal IReadOnlyList<string> ChipLabels => FilterChips.Children.OfType<ToggleButton>().Select(b => (string)b.Content!).ToList();

    internal void ClickChip(string label) =>
        FilterChips.Children.OfType<ToggleButton>().First(b => (string)b.Content! == label)
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    /// <summary>One shelf tile (task V1-3): the last-played frame (the quick save-state's own thumbnail,
    /// refreshed every time --play quits — task 1.5/V1-3) above a "CONTINUE" label when a battery save
    /// exists for the game, above its title. A game never played yet shows just its title, same as before.</summary>
    internal List<LibraryEntry> _tileManifest = [];
    internal HackCatalogue _tileCatalogue = HackCatalogue.Empty;

    // V12-5: every entry, including hack versions kept for roll back (the shelves hide those).
    internal IReadOnlyList<LibraryEntry> _allEntries = [];

    internal IReadOnlyList<LibraryEntry> AllEntries()
    {
        try
        {
            return new LibraryImporter(_libraryRoot).ReadManifest();
        }
        catch (Exception ex) when (ex is IOException or CorruptManifestException or NewerSchemaException or UnauthorizedAccessException)
        {
            return _tileManifest; // the window already says what is wrong with the list
        }
    }

    /// <summary>Task V115-8 (d): the game page's "Change cover" row. The player picks a Tallgrass screenshot (the dialog opens in the
    /// Screenshots folder) or any PNG/JPG on their PC; it is decoded, re-saved as a PNG beside the captured title picture and never leaves
    /// the PC. "Reset cover" (shown only while a chosen cover exists) deletes it and the capture shows again.</summary>
    /// <summary>What the cover tile shows now (LF2-3: a game with no capture yet shows Tallgrass's system art, so the note never claims one).</summary>
    internal string CoverNote(LibraryEntry entry) =>
        CustomCover.Exists(_libraryRoot, entry) ? "Showing the cover you picked."
        : LivingCover.Showing(_libraryRoot, entry) is not null ? "Cover from your screenshot: the newest one you took of this game. Change it in Settings > Display, or pick your own."
        : File.Exists(TitlePictureCache.PathFor(_libraryRoot, entry)) ? "Showing the picture Tallgrass captured from the game."
        : "Showing Tallgrass's own cover until it captures the title screen. Pick a picture of your own, or match a folder of art by file name.";

    internal async Task<string> ChooseCoverAsync(LibraryEntry entry, bool showGamePage = true)
    {
        var shots = ScreenshotsFolder.Path(_libraryRoot);
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Pick a cover for {entry.Title}",
            AllowMultiple = false,
            SuggestedStartLocation = Directory.Exists(shots) ? await StorageProvider.TryGetFolderFromPathAsync(shots) : null,
            FileTypeFilter = [new FilePickerFileType("Pictures (PNG, JPG, WebP)") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp"] }],
        });
        if (files.Select(f => f.TryGetLocalPath()).OfType<string>().FirstOrDefault() is not { } path)
        {
            return CoverNote(entry);
        }

        return SetCover(entry, path, showGamePage) ? "Saved. This picture is now the cover; it stays on this PC." : "That file could not be used as a cover (PNG, JPG or WebP, at least 64 pixels, up to 32 MB), so the cover is unchanged.";
    }

    /// <summary>Decodes any picture Avalonia can read, stores it as the game's cover PNG and refreshes the card. False when unreadable.
    /// <paramref name="showGamePage"/> false (the Screenshots page) leaves the Game page closed.</summary>
    internal bool SetCover(LibraryEntry entry, string imagePath, bool showGamePage = true)
    {
        // V200-10: CoverImport checks the size and format (png, jpg, webp) and writes atomically; "Change cover" always stores a cover.
        if (CoverImport.ImportFile(_libraryRoot, entry, imagePath, ArtKind.Cover) is not null)
        {
            return false;
        }

        _coverGrid?.ReloadPicture(entry);
        if (showGamePage)
        {
            ShowGameDetails(entry);
        }

        return true;
    }

    /// <summary>V200-10: "Match art from a folder": the player picks a folder; every png/jpg/webp at its top level is matched to games by
    /// file name and stored as cover or hero art. Returns the status line it showed.</summary>
    internal async Task<string> MatchArtFolderAsync()
    {
        IReadOnlyList<Avalonia.Platform.Storage.IStorageFolder> folders;
        try
        {
            folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Pick the folder with your cover art", AllowMultiple = false });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppDiagnostics.Log.Warn("folder picker failed: " + ex.Message);
            folders = [];
        }

        if (folders.Select(f => f.TryGetLocalPath()).OfType<string>().FirstOrDefault() is not { } folder)
        {
            return "";
        }

        return await ImportArtAsync(CoverImport.ArtFilesIn(folder));
    }

    /// <summary>V200-10: stores art files matched to games by name (a picked folder, or pictures dropped on the window) and redraws the
    /// covers that changed. V200-19 G4: the decode, scale and PNG encode run off the UI thread, so a folder of 200 pictures never
    /// freezes the window; a second picture import waits for the first.</summary>
    internal async Task<string> ImportArtAsync(IReadOnlyList<string> files)
    {
        if (RefusedWhileMoving())
        {
            return "";
        }

        if (ImportingArt)
        {
            ShowStatus("Pictures are being added already. Wait for them to finish.");
            return "";
        }

        var library = AllEntries();
        var root = _libraryRoot;
        _artImports++;
        ShowStatus(files.Count == 1 ? "Adding the picture..." : $"Adding {files.Count} pictures...");
        ArtImportResult result;
        try
        {
            result = await Task.Run(() => CoverImport.ImportMatched(root, library, files));
        }
        finally
        {
            _artImports--;
        }

        foreach (var entry in result.Changed)
        {
            _coverGrid?.ReloadPicture(entry);
        }

        var line = CoverImport.Summary(result);
        ShowStatus(line);
        return line;
    }

    /// <summary>Deletes the game's own cover; the captured title picture shows again.</summary>
    internal void ResetCover(LibraryEntry entry)
    {
        CustomCover.Reset(_libraryRoot, entry);
        _coverGrid?.ReloadPicture(entry);
    }

    /// <summary>Task V15-3: where the "pick a folder" step gets its answer (null = cancelled). Tests replace it.</summary>
    internal Func<Task<string?>>? JourneyCardFolderPicker { get; set; }

    /// <summary>Task V15-3: shows the written card in Explorer. Tests replace it.</summary>
    internal Action<string> RevealFile { get; set; } = path =>
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select," + path }, UseShellExecute = false });
            }
            else if (OperatingSystem.IsMacOS())
            {
                Process.Start(new ProcessStartInfo("open") { ArgumentList = { "-R", path }, UseShellExecute = false });
            }
            else if (OperatingSystem.IsLinux() && Path.GetDirectoryName(path) is { Length: > 0 } dir)
            {
                Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { dir }, UseShellExecute = false });
            }
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppDiagnostics.Log.Error("could not open file manager for the journey card", ex);
        }
    };

    internal async Task<string?> PickCardFolderAsync(string title = "Where should the journey card go?")
    {
        if (JourneyCardFolderPicker is not null)
        {
            return await JourneyCardFolderPicker();
        }

        var start = JourneyCard.DefaultFolder();
        try
        {
            Directory.CreateDirectory(start);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error("could not create the default journey card folder", ex);
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(start),
        });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    private string? _dexStatusLine;
    private Task _dexStatusTask = Task.CompletedTask;

    /// <summary>Completes when Home's "owned N / total" status has been read (tests await it).</summary>
    internal Task DexStatusReady => _dexStatusTask;

    /// <summary>The status text Home shows ("3 / 649 owned"), empty while it is hidden; tests read it.</summary>
    internal string DexStatusText => DexStatusButton.IsVisible ? DexStatus.Text ?? "" : "";

    private void OnDexStatusClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Navigate(AppPage.Pokemon);

    /// <summary>LF2-6: Home shows the Living Dex progress ("142 / 649 owned"). The dex is read off the UI thread once per session (the
    /// Collection page refreshes it whenever it opens); until then the status stays hidden rather than guess.</summary>
    private void RefreshDexStatus()
    {
        ShowDexStatus();
        if (_dexStatusLine is not null || !_dexStatusTask.IsCompleted || AllEntries().Count == 0)
        {
            return;
        }

        var root = _libraryRoot;
        var entries = AllEntries();
        var loader = _livingDexLoadSave;
        _dexStatusTask = ReadDexStatusAsync(root, entries, loader);
    }

    private async Task ReadDexStatusAsync(string root, IReadOnlyList<LibraryEntry> entries, Func<byte[], PKHeX.Core.SaveFile?>? loader)
    {
        try
        {
            var line = await Task.Run(() =>
            {
                var input = LivingDexService.Load(root, LivingDexService.Games(root, entries), loader, AppDiagnostics.Log.Info);
                return DexStatusOf(input);
            });
            if (root == _libraryRoot)
            {
                _dexStatusLine = line;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the Living Dex status could not be read", ex);
            return;
        }

        ShowDexStatus();
    }

    private static string? DexStatusOf(LivingDexInput input)
    {
        if (input.Holdings.Count == 0 && input.Caught.Count == 0)
        {
            return null;
        }

        var view = CollectionDex.Build(input, CollectionFilter.None);
        return CollectionHubCounts.OwnedLine(view.Caught, view.Total);
    }

    private void ShowDexStatus()
    {
        DexStatus.Text = _dexStatusLine ?? "";
        DexStatusButton.IsVisible = _page == AppPage.Home && _dexStatusLine is not null;
    }

    /// <summary>Task V18-2: opens a folder in Explorer. Tests replace it.</summary>
    internal Action<string> OpenFolder { get; set; } = path =>
    {
        try
        {
            Directory.CreateDirectory(path);
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path }, UseShellExecute = false });
            }
            else if (OperatingSystem.IsMacOS())
            {
                Process.Start(new ProcessStartInfo("open") { ArgumentList = { path }, UseShellExecute = false });
            }
            else if (OperatingSystem.IsLinux())
            {
                Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { path }, UseShellExecute = false });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppDiagnostics.Log.Error("could not open file manager for the Prints folder", ex);
        }
    };

    private PrintsView? _printsView;

    internal PrintsView? PrintsPage => _printsView;

    private void OpenPrints()
    {
        PrintsPanel.Children.Clear();
        _printsView = new PrintsView(_libraryRoot, path => OpenFolder(path));
        PrintsPanel.Children.Add(_printsView);
    }

    private SoulLinkView? _soulLinkView;

    internal SoulLinkView? SoulLinkPage => _soulLinkView;

    private void OpenSoulLink()
    {
        SoulLinkPanel.Children.Clear();
        _soulLinkView = new SoulLinkView(_libraryRoot, () => ReadPrefs().SoulLink, on => SaveSetting(() => Prefs.Update(p => p with { SoulLink = on })),
            () => ReadPrefs().LastSoulLinkRuns, (a, b) => SaveSetting(() => Prefs.Apply(s => s.SetLastSoulLinkRuns(a, b))));
        SoulLinkPanel.Children.Add(_soulLinkView);
    }

    private void OnProfilesClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Navigate(AppPage.Profiles);

    private ProfilesView? _profilesView;

    internal ProfilesView? ProfilesPage => _profilesView;

    /// <summary>Test-only: the profile store this window uses (null = the install's own, which is none under TALLGRASS_LIBRARY).</summary>
    internal ProfileStore? ProfileStoreOverride { get; set; }

    /// <summary>Test-only: replaces "start a new Tallgrass and close this one" when Restart now is pressed.</summary>
    internal Action? RestartOverride { get; set; }

    internal ProfileStore? ActiveProfiles => ProfileStoreOverride ?? LibraryPaths.Profiles;

    /// <summary>Task V114-7: the Profiles page (Tools). Without a store (verification runs set TALLGRASS_LIBRARY) it says so.</summary>
    private void OpenProfiles()
    {
        ProfilesPanel.Children.Clear();
        if (ActiveProfiles is not { } store)
        {
            ProfilesPanel.Children.Add(Ui.PageHeader("Profiles", "One library for each person on this PC: their own games list, saves and settings."));
            ProfilesPanel.Children.Add(Ui.EmptyState("UsersThree", "Profiles are off in this run", "The library folder was set by hand (TALLGRASS_LIBRARY), so there is no profile store to show."));
            return;
        }

        _profilesView = new ProfilesView(store, GameOpenCheck(), RestartNow, AppDiagnostics.Log.Info, LibraryPaths.DefaultRoot, busy => _libraryBusy = busy);
        ProfilesPanel.Children.Add(_profilesView);
    }

    /// <summary>Helper command for RestartNow (task V115-5): waits until the process with this id has really exited (no fixed delay), then starts the exe.</summary>
    internal static string RestartArguments(int pid, string exe) =>
        $"-NoProfile -WindowStyle Hidden -Command \"Wait-Process -Id {pid} -ErrorAction SilentlyContinue; Start-Process -FilePath '{exe.Replace("'", "''")}'\"";

    /// <summary>Starts a fresh Tallgrass a moment after this one closes (the single-instance guard would otherwise turn it away), then
    /// closes this window. The saved profile choice is read at start-up.</summary>
    internal void RestartNow()
    {
        if (RestartOverride is { } over)
        {
            over();
            return;
        }

        if (!StartAgainAfterExit())
        {
            ShowStatus("Tallgrass could not restart itself. Close it and open it again to use the new profile.");
            return;
        }

        Close();
    }

    /// <summary>Starts a fresh Tallgrass once this process has exited (also used by the missing-library window, V200-19). False when
    /// it could not be started.</summary>
    internal static bool StartAgainAfterExit()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            var exe = Environment.ProcessPath;
            if (exe is not null)
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", RestartArguments(Environment.ProcessId, exe))
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
            }

            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppDiagnostics.Log.Error("Tallgrass could not restart itself", ex);
            return false;
        }
    }

    private void OnLibraryCareClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Navigate(AppPage.LibraryCare);

    private LibraryCareView? _libraryCareView;

    internal LibraryCareView? LibraryCarePage => _libraryCareView;

    /// <summary>Test-only: pretends this build is portable with its data in this folder (task V114-5).</summary>
    internal string? PortableDataPathOverride { get; set; }

    /// <summary>Task V114-3: the Library care page (Tools); it reads saves only when Check my saves is pressed.</summary>
    private void OpenLibraryCare()
    {
        LibraryCarePanel.Children.Clear();
        _libraryCareView = new LibraryCareView(_libraryRoot, AllEntries(), GameOpenCheck(), _livingDexLoadSave, AppDiagnostics.Log.Info,
            PortableDataPathOverride ?? AppDataRoot.PortableDataPath);
        LibraryCarePanel.Children.Add(_libraryCareView);
        _wholeBackupView = new WholeBackupView(_libraryRoot, PickBackupFolderAsync, GameOpenCheck(), AppDiagnostics.Log.Info,
            busyChanged: busy => _libraryBusy = busy);
        LibraryCarePanel.Children.Add(Ui.PageCard(_wholeBackupView));
        var prefs = ReadPrefs();
        if (BackupDays(prefs) > 0)
        {
            var line = new TextBlock { Name = "AutoBackupCareLine", Text = ScheduledBackup.LastLine(ScheduledBackup.FolderFor(prefs, _libraryRoot), AutoBackupNow()), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            line.Classes.Add("hint");
            LibraryCarePanel.Children.Add(line);
        }
    }

    /// <summary>Test-only: the muted last-automatic-backup line on the Library care page (null when automatic backup is off).</summary>
    internal string? AutoBackupCareLineForTest => LibraryCarePanel.Children.OfType<TextBlock>().FirstOrDefault(t => t.Name == "AutoBackupCareLine")?.Text;

    private WholeBackupView? _wholeBackupView;

    internal WholeBackupView? WholeBackupPage => _wholeBackupView;

    /// <summary>Task V114-4: where the whole-library backup gets its folder (null = cancelled). Tests replace it.</summary>
    internal Func<Task<string?>>? WholeBackupFolderPicker { get; set; }

    private async Task<string?> PickBackupFolderAsync()
    {
        if (WholeBackupFolderPicker is not null)
        {
            return await WholeBackupFolderPicker();
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Pick a folder for the backup (a USB stick or a folder on this PC)",
            AllowMultiple = false,
        });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    private PokewalkerView? _pokewalkerView;

    internal PokewalkerView? PokewalkerPage => _pokewalkerView;

    /// <summary>Test-only: replaces how the Pokewalker page reads a save (the Vault's loadSave hook).</summary>
    internal Func<byte[], PKHeX.Core.SaveFile?>? _pokewalkerLoadSave;

    /// <summary>Test-only: the clock the Pokewalker page stamps strolls with.</summary>
    internal Func<DateTimeOffset>? _pokewalkerNow;

    private void OpenPokewalker()
    {
        PokewalkerPanel.Children.Clear();
        _pokewalkerView = new PokewalkerView(_libraryRoot, AllEntries(), GameOpenCheck(), AppDiagnostics.Log.Info, _pokewalkerLoadSave, _pokewalkerNow);
        PokewalkerPanel.Children.Add(_pokewalkerView);
    }

    private void OnLinkRoomClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => ToggleLinkRoom();

    /// <summary>Task V16-3: the Link Room page replaces the shelves (like the Vault) until "Back to library". A session that is
    /// still running keeps its page when the person goes back, so reopening shows it again instead of a fresh page that could start a
    /// second session.</summary>
    internal void ToggleLinkRoom() => Navigate(_page == AppPage.LinkRoom ? AppPage.Home : AppPage.LinkRoom);

    private void OpenLinkRoom()
    {
        if (_linkRoomView is not { Running: true })
        {
            _linkRoomView = new LinkRoomView(
                _libraryRoot,
                AllEntries(),
                _linkStartOverride ?? ((a, b, plan) => LinkSession.StartPlayer(PlayerPath(), a, b, LinkRoomView.PlayerExtraArgs(ReadPrefs().CouchMode && CouchAssignment.Supports(plan.Kind)))),
                _linkRunningOverride,
                () => Syncing,
                () => VaultView.MoveRunning,
                AppDiagnostics.Log.Info,
                _linkLoadSave,
                () => ReadPrefs().CouchMode,
                on => SaveSetting(() => Prefs.Update(p => p with { CouchMode = on })),
                () => _gamepad?.PadCount ?? 0,
                () => ReadPrefs().LastLinkPair,
                (a, b, battle) => SaveSetting(() => Prefs.Apply(s => s.SetLastLinkPair(a, b, battle))),
                () => _gamepad?.PadNames ?? [],
                () => Offered("ds-trade"),
                () => Offered("link-table"),
                // V122-6: Link Room over Wi-Fi is Comfort + Experimental, so Classic players never see the switch.
                Offered("link-wifi")
                    ? new LinkWifiPanel(_libraryRoot, AllEntries(), _linkWireStartOverride ?? (args => LinkWireSession.StartPlayer(PlayerPath(), args)),
                        _linkRunningOverride, log: AppDiagnostics.Log.Info)
                    : null,
                // V127-3: the couch tournament is Comfort too.
                Offered("couch-tournament") ? () => Navigate(AppPage.Tournament) : null);
            LinkRoomPanel.Children.Clear();
            LinkRoomPanel.Children.Add(_linkRoomView);
        }

        if (_linkPreset is { } preset && _linkRoomView is { Running: false })
        {
            _linkRoomView.PresetLeft(preset);
        }

        _linkPreset = null;
    }

    private LibraryEntry? _linkPreset;

    /// <summary>LF2-8: the Game page's "Link with another game" opens the Link Room with this game on the left.</summary>
    internal void OpenLinkRoomWith(LibraryEntry game)
    {
        _linkPreset = game;
        OpenFromGame(game, AppPage.LinkRoom); // V200-14 step 2.3: Back returns to this game's page
    }

    private LinkRoomView? _linkRoomView;

    internal LinkRoomView? LinkRoomPage => _linkRoomView;

    /// <summary>Test-only: replaces the link player process, the "is a game open" check and the save loader the Link Room uses.</summary>
    internal Func<LinkGame, LinkGame, LinkPlan, ILinkProcess>? _linkStartOverride;

    internal Func<string, bool>? _linkRunningOverride;

    /// <summary>Test seam (V122-6): starts a fake Player for a Wi-Fi link session.</summary>
    internal Func<IReadOnlyList<string>, ILinkWireProcess>? _linkWireStartOverride;

    internal Func<byte[], PKHeX.Core.SaveFile?>? _linkLoadSave;

    /// <summary>Test-only: the Journal page's text blocks, top to bottom ("" while the page is closed). The day rows are
    /// two text blocks each (label, hours), so they show as separate entries.</summary>
    internal IReadOnlyList<string> JournalLines => JournalPanel.IsVisible
        ? JournalPanel.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList()
        : [];

    internal bool JournalOpen => JournalPanel.IsVisible;

    /// <summary>Test-only: the labels of the Journal page's buttons (one "Journey card" per game still in the library).</summary>
    internal IReadOnlyList<string> JournalButtonLabels => JournalPanel.IsVisible
        ? JournalPanel.GetVisualDescendants().OfType<Button>().Select(b => b.Content?.ToString() ?? "").ToList()
        : [];

    /// <summary>Test-only: the lines of the game page, top to bottom ("" entries never occur).</summary>
    internal IReadOnlyList<string> GameDetailButtons => GameDetails.IsVisible ? GameDetails.Children.OfType<Button>().Select(b => b.Content?.ToString() ?? "").ToList() : [];

    /// <summary>Test-only: the entries of the game page hero's Options menu (task V17-4c1); empty while no game page is open.</summary>
    internal IReadOnlyList<string> GameOptionLabels => GameDetails.IsVisible ? [.. GameHub._gameOptionLabels] : [];

    internal IReadOnlyList<ToggleSwitch> GameDetailChecks => GameDetails.IsVisible ? GameDetails.GetLogicalDescendants().OfType<ToggleSwitch>().ToList() : [];

    /// <summary>Test-only: the page's blocks top to bottom, with the lower zones (LF2-5 step c; V200-14: one per tab) read through to
    /// their section cards.</summary>
    internal IEnumerable<Control> GameDetailBlocks => GameDetails.Children
        .SelectMany(c => c is Grid zone && zone.Children.OfType<FlowColumnsPanel>().FirstOrDefault() is { } lower ? lower.Children.AsEnumerable() : [c]);

    /// <summary>Test-only: the page's text lines, top to bottom. The section cards (Milestones, Cover picture, Game clock, Comfort) are
    /// read through; a milestone line gets back its "★ " or "☆ " prefix from its star glyph's state.</summary>
    internal IReadOnlyList<string> GameDetailLines => GameDetails.IsVisible
        ? GameDetailBlocks
            .SelectMany(c => c is Border { Child: StackPanel { Name: "MilestonesPanel" or "ClockPanel" or "ComfortPanel" or "CoverPanel" } panel }
                ? panel.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Tag is bool unlocked ? (unlocked ? "★ " : "☆ ") + t.Text : t.Text ?? "")
                : (c is TextBlock t2 ? new[] { t2.Text ?? "" } : []))
            .ToList()
        : [];

    /// <summary>Task V12-5: a patched hack's tile menu (right-click): update it from a newer patch, or roll back to the version
    /// it replaced.</summary>
    private ContextMenu BuildHackMenu(LibraryEntry entry)
    {
        var update = new MenuItem { Header = "Update this hack..." };
        update.Click += (_, _) => CrashNet.SafeAsync(() => PickPatchAndUpdateAsync(entry));
        var menu = new ContextMenu { ItemsSource = new List<MenuItem> { update } };
        if (HackUpdates.Previous(entry, _allEntries) is { } previous)
        {
            var rollBack = new MenuItem { Header = $"Roll back to {previous.Title}" };
            rollBack.Click += (_, _) => RollBackHack(entry);
            menu.ItemsSource = new List<MenuItem> { update, rollBack };
        }

        return menu;
    }

    private async Task PickPatchAndUpdateAsync(LibraryEntry entry)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Update {entry.Title}: pick the new patch",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("ROM hack patches (IPS, UPS, BPS, BSP)")
                {
                    Patterns = HackPatching.PatchExtensions.Select(x => "*" + x).ToList(),
                },
            ],
        });

        if (files.Select(f => f.TryGetLocalPath()).OfType<string>().FirstOrDefault() is { } path)
        {
            await UpdateHackAsync(entry, path);
        }
    }

    /// <summary>Asks whether to bring a save across when the author has not said it works (or said it does not). Called from
    /// the update worker thread; hops to the UI thread and waits, like <see cref="ChooseBaseOnUiThread"/>.</summary>
    internal Func<SaveVerdict, string, bool> SaveCarryChooser { get; set; } = null!;

    private bool AskCarryOnUiThread(SaveVerdict verdict, string why) =>
        Dispatcher.UIThread.InvokeAsync(async () => await new SaveCarryWindow(verdict, why).ShowDialog<bool>(this)).GetAwaiter().GetResult();

    /// <summary>Updates a hack tile from a newer patch (task V12-5). Refused while that game is open, so its save is not
    /// being written during the backup. Internal so tests can drive it without a picker.</summary>
    internal async Task UpdateHackAsync(LibraryEntry entry, string patchPath)
    {
        if (PlayerInstance.IsRunning(Path.Combine(_libraryRoot, entry.LibraryFileName)))
        {
            ShowStatus($"Close {entry.Title} first, then update it.");
            return;
        }

        ShowStatus($"Updating {entry.Title}...");
        HackUpdateResult result;
        try
        {
            result = await Task.Run(() => HackUpdates.Update(_libraryRoot, entry, patchPath, SaveCarryChooser ?? AskCarryOnUiThread));
        }
        catch (Exception ex)
        {
            AppDiagnostics.Log.Error($"update hack {entry.Title} failed", ex);
            (_controller, _) = LoadController();
            Home.BuildShelves();
            ShowStatus($"Updating {entry.Title} failed unexpectedly ({ex.Message}). Your old version and its save were not touched; Copy diagnostics has the details.");
            return;
        }

        AppDiagnostics.Log.Info($"update hack {entry.Title}: {result.Status} verdict={result.Verdict} carried={result.SaveCarried} backup={result.BackupFolder}");
        if (result.Status == HackUpdateStatus.Updated)
        {
            (_controller, _) = LoadController();
            Home.BuildShelves();
        }

        ShowStatus(result.Message);
    }

    /// <summary>One-click roll back (task V12-5): the version this one replaced is the tile again.</summary>
    internal void RollBackHack(LibraryEntry entry)
    {
        if (PlayerInstance.IsRunning(Path.Combine(_libraryRoot, entry.LibraryFileName)))
        {
            ShowStatus($"Close {entry.Title} first, then roll it back.");
            return;
        }

        RollBackResult result;
        try
        {
            result = HackUpdates.RollBack(_libraryRoot, entry);
        }
        catch (Exception ex)
        {
            AppDiagnostics.Log.Error($"roll back {entry.Title} failed", ex);
            (_controller, _) = LoadController();
            Home.BuildShelves();
            ShowStatus($"Rolling back {entry.Title} failed unexpectedly ({ex.Message}). Nothing was deleted; Copy diagnostics has the details.");
            return;
        }

        AppDiagnostics.Log.Info($"roll back {entry.Title}: {result.Status} kept={result.KeptFolder}");
        if (result.Status == RollBackStatus.RolledBack)
        {
            (_controller, _) = LoadController();
            Home.BuildShelves();
        }

        ShowStatus(result.Message);
    }

    internal static string PlayerPath() =>
        Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "Tallgrass.Player.exe" : "Tallgrass.Player");

    /// <summary>Starts the Player for one game (task V1-10) and returns a poll for "still running". Throws with a plain
    /// message when the Player cannot start; a Player that dies within seconds with a non-zero exit (core not found, SDL
    /// failed, ...) is reported through <paramref name="onFailed"/> (it also shows its own error box, --show-errors).</summary>
    private static Func<bool> StartPlayer(string libraryRoot, LibraryEntry entry, Action<string> onFailed, Action onExited, int? slot = null, IReadOnlyList<string>? extraArgs = null)
    {
        var playerPath = PlayerPath();
        if (!File.Exists(playerPath))
        {
            throw new FileNotFoundException("The player program is missing (" + Path.GetFileName(playerPath) + "). Reinstall Tallgrass.");
        }

        var romPath = Path.Combine(libraryRoot, entry.LibraryFileName);
        if (!File.Exists(romPath))
        {
            throw new FileNotFoundException("The game file is missing from the library: " + entry.LibraryFileName);
        }

        var started = DateTimeOffset.UtcNow;
        string[] playerArgs = slot is { } s ? ["--play", romPath, "--show-errors", "--load-slot", s.ToString(System.Globalization.CultureInfo.InvariantCulture)] : ["--play", romPath, "--show-errors"];
        playerArgs = [.. playerArgs, .. extraArgs ?? []]; // V133-4: --record-input / --replay-input from the Game page
        var process = Process.Start(new ProcessStartInfo(playerPath, playerArgs) { UseShellExecute = false })
            ?? throw new InvalidOperationException("The player did not start.");
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) =>
        {
            try
            {
                if (process.ExitCode != 0 && DateTimeOffset.UtcNow - started < TimeSpan.FromSeconds(20))
                {
                    onFailed($"Could not start the game: the player closed with an error (code {process.ExitCode}). See Copy diagnostics.");
                }
            }
            catch (InvalidOperationException)
            {
                // Process object already disposed or gone: nothing to report.
            }

            onExited(); // V15-8: the save is final now, so sync it
        };

        return () =>
        {
            try
            {
                return !process.HasExited;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        };
    }

    /// <summary>Test-only: the update banner's text ("" while hidden).</summary>
    internal string UpdateStatusMessage => UpdateStatusText.IsVisible ? UpdateStatusText.Text ?? "" : "";

    /// <summary>Test-only: whether "Restart to update" is showing.</summary>
    internal bool RestartUpdateVisible => RestartUpdateButton.IsVisible;
}
