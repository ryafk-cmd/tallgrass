using Avalonia.Controls;
using Avalonia.Input;
using Tallgrass.Core;
using Tallgrass.App.Theme;

namespace Tallgrass.App;

/// <summary>Task V17-4g3: the TV screen (TvView) laid over the window, opened by the TV mode setting or F11, driven by the controller.</summary>
public partial class MainWindow
{
    private TvView? _tvView;
    private WindowState _stateBeforeTv;

    /// <summary>Test-only: whether the TV screen is showing.</summary>
    internal bool IsTvOpen => _tvView is not null;

    /// <summary>Test-only: the TV screen, or null when closed.</summary>
    internal TvView? Tv => _tvView;

    /// <summary>Shows the TV screen full-screen over the normal window; does nothing when it is already open.</summary>
    internal void OpenTv()
    {
        if (_tvView is not null)
        {
            return;
        }

        _tvView = NewTvView();
        TvHost.Content = _tvView;
        // The Viewbox keeps the 16:9 picture's shape, so a window of another shape shows the host behind the bars: paint it in Big
        // Picture's own look (Dark, or High contrast), and give the window (its caption buttons) that look too (LF3 F5).
        TvBackdrop.Apply(this, TvHost);
        if (Avalonia.Application.Current is { } app)
        {
            app.ActualThemeVariantChanged -= TvFollowTheme;
            app.ActualThemeVariantChanged += TvFollowTheme; // a theme change while Big Picture shows re-picks its look
        }

        TvHost.IsVisible = true;
        MainRoot.IsVisible = false;
        _stateBeforeTv = WindowState;
        WindowState = BackgroundLaunch.TvWindowState(BackgroundLaunch.Requested, WindowState);
    }

    /// <summary>Back to the normal window (B, Esc or F11); the accent returns to the page's own.</summary>
    internal void CloseTv()
    {
        if (_tvView is null)
        {
            return;
        }

        _tvView = null;
        _tvPlaying = null;
        _padBrowser = null;
        TvHost.Content = null;
        TvHost.IsVisible = false;
        StopTvFollowingTheme();
        TvBackdrop.Clear(this);
        MainRoot.IsVisible = true;
        WindowState = _stateBeforeTv == WindowState.FullScreen ? WindowState.Normal : _stateBeforeTv;
        ApplyHeroAccent();
    }

    private void TvFollowTheme(object? sender, EventArgs e)
    {
        if (_tvView is null)
        {
            StopTvFollowingTheme();
            return;
        }

        TvBackdrop.Apply(this, TvHost);
    }

    private void StopTvFollowingTheme()
    {
        if (Avalonia.Application.Current is { } app)
        {
            app.ActualThemeVariantChanged -= TvFollowTheme;
        }
    }

    private TvView NewTvView()
    {
        var profile = ActiveProfiles is { } store && store.List().FirstOrDefault(p => p.IsActive) is { } active
            ? (string.IsNullOrWhiteSpace(active.Name) ? "Default" : active.Name)
            : "";
        var view = new TvView(_libraryRoot, _controller.Shelves.SelectMany(s => s.Games).ToList(), PlayFromTv, LeaveTv, profile, backWithB: !ReadPrefs().TvMode, addGames: OpenPadBrowser);
        if (_clockOverride is not null) view.FreezeClockForTest(_clockOverride);
        view.ShowSkippedPrompt(SkippedReportOffered);
        return view;
    }

    /// <summary>The row, place and game Big Picture left for a game it started; null when no Big Picture game is running.</summary>
    private (TvConsole Console, int Index, string FileName)? _tvPlaying;

    /// <summary>V200-17 step 2: A (or Enter, or Play) in Big Picture. The launch goes through the usual guard; only when the Player
    /// started does the screen fade out (200 ms, a cut under Reduce motion) and remember the row and cover for the return.
    /// Passes --fullscreen so Big Picture hands off directly to a fullscreen Player window.</summary>
    private void PlayFromTv(LibraryEntry entry)
    {
        if (_tvView is not { } tv || !LaunchGame(entry, null, ["--fullscreen"]))
        {
            return;
        }

        _tvPlaying = (tv.Shelf.Console, tv.Shelf.Index, entry.LibraryFileName);
        tv.SetLaunching(true);
    }

    /// <summary>V200-17 step 2: the Player of the game Big Picture started has closed (posted from its exit). Big Picture is built again
    /// (fresh play facts) on the same row and cover and the window comes forward. Nothing happens when Big Picture was left meanwhile.</summary>
    internal void TvPlayerEnded(LibraryEntry entry)
    {
        if (_tvPlaying is not { } back || back.FileName != entry.LibraryFileName || _tvView is null)
        {
            return;
        }

        _tvPlaying = null;
        var view = NewTvView();
        view.Restore(back.Console, back.Index, back.FileName);
        _tvView = view;
        TvHost.Content = view;
        if (!BackgroundLaunch.Requested)
        {
            Activate(); // the picture tools' windows stay behind the user's (tools/win/background-window)
        }
    }

    /// <summary>V200-17 step 4: the real app reads library.json after the window opens (V200-4), so with TV mode on Big Picture was built
    /// on an empty library and showed only the Add games tile. Once the games are read it is built again (first tile focused).</summary>
    internal void TvLibraryLoaded()
    {
        if (_tvView is null || _tvPlaying is not null || _padBrowser is not null)
        {
            return;
        }

        _tvView = NewTvView();
        TvHost.Content = _tvView;
    }

    private PadFolderBrowser? _padBrowser;

    /// <summary>Test-only: the pad folder browser while it shows, else null.</summary>
    internal PadFolderBrowser? PadBrowser => _padBrowser;

    /// <summary>Test seam: the browser's places list (null = Desktop, Documents, Downloads and the drives).</summary>
    internal IReadOnlyList<FolderRow>? PadBrowserPlaces { get; set; }

    /// <summary>V200-17 step 3: A on Big Picture's Add games tile. The pad folder browser takes the screen; Big Picture stays open under it.</summary>
    internal void OpenPadBrowser()
    {
        if (_tvView is null || _padBrowser is not null)
        {
            return;
        }

        _padBrowser = new PadFolderBrowser(FolderBrowser.Open(PadBrowserPlaces), ChosePadFolder, ClosePadBrowser);
        TvHost.Content = _padBrowser;
    }

    private void ClosePadBrowser()
    {
        _padBrowser = null;
        TvHost.Content = _tvView;
    }

    /// <summary>"Use this folder": back to Big Picture, where the V200-15 folder import runs with its live count and skip reasons in the
    /// toast (over Big Picture); when it ends Big Picture is built again with the new games, on the same row and cover.</summary>
    private void ChosePadFolder(string folder)
    {
        ClosePadBrowser();
        CrashNet.SafeAsync(async () =>
        {
            await ImportPathsAsync([folder]);
            if (_tvView is { } tv && _tvPlaying is null && _padBrowser is null)
            {
                var view = NewTvView();
                view.Restore(tv.Shelf.Console, tv.Shelf.OnAddTile ? int.MaxValue : tv.Shelf.Index, tv.Shelf.Selected?.LibraryFileName); // the tile stays last
                _tvView = view;
                TvHost.Content = view;
            }
        });
    }

    /// <summary>The window was brought back while a Big Picture game still runs: show the screen again instead of the faded-out one.</summary>
    private void TvReactivated()
    {
        if (_tvView is { Launching: true } tv)
        {
            tv.SetLaunching(false);
        }
    }

    /// <summary>V200-14 step 2.7 (migration table, TV): Back from the TV screen (B, Esc, F11) lands on Home; switching TV mode off in
    /// Settings closes it and stays on Settings.</summary>
    private void LeaveTv()
    {
        CloseTv();
        Navigate(AppPage.Home);
    }

    /// <summary>V200-17 step 4: the toast offers "See skipped files" (an import skipped files and the toast still shows its buttons).</summary>
    private bool SkippedReportOffered => ImportActions.IsVisible && ImportSkippedButton.IsVisible;

    private void SkippedPromptFollows(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty)
        {
            _tvView?.ShowSkippedPrompt(SkippedReportOffered);
        }
    }

    internal void WireTvMode()
    {
        WireBigPictureOffer();
        ImportActions.PropertyChanged += SkippedPromptFollows;
        ImportSkippedButton.PropertyChanged += SkippedPromptFollows;
        Activated += (_, _) => TvReactivated();
        TvModeCheck.IsCheckedChanged += (_, _) =>
        {
            if (_settingsLoading)
            {
                return;
            }

            var on = TvModeCheck.IsChecked == true;
            SaveSetting(() => Prefs.Apply(s => s.SetTvMode(on)));
            // The on-screen keyboard follows TV mode until the player chooses for it, so its switch follows too.
            _settingsLoading = true;
            OnScreenKeyboardCheck.IsChecked = ReadPrefs().OnScreenKeyboardOn();
            _settingsLoading = false;
            if (on)
            {
                OpenTv();
            }
            else
            {
                CloseTv();
            }
        };
        Closed += (_, _) => StopTvFollowingTheme();
        Opened += (_, _) =>
        {
            if (ReadPrefs().TvMode)
            {
                OpenTv();
            }
        };
    }

    /// <summary>V200-17: the toast line that offers Big Picture.</summary>
    internal const string BigPictureOfferText = "Controller found. Big Picture shows your games big, for a TV and a pad. Press Start or choose Open Big Picture.";

    private bool _bigPictureOfferDone;
    private bool _startWasHeld;

    /// <summary>Test-only: whether the Big Picture offer is showing in the toast.</summary>
    internal bool BigPictureOfferShowing => BigPictureOfferButton.IsVisible;

    /// <summary>V200-17 (06-experience.md change 6): one poll's check for the offer. The first time a controller is found in the desktop
    /// window (not during the first run, Big Picture closed, the TV mode setting off, never offered before) the toast offers Big Picture
    /// once; Start on the pad or the toast's button opens it. Called by <see cref="GamepadTick"/> before the buttons are applied.</summary>
    private bool BigPictureOfferPoll(IGamepadSource pad, IReadOnlySet<GamepadButton> held)
    {
        var start = held.Contains(GamepadButton.Start);
        var pressed = start && !_startWasHeld;
        _startWasHeld = start;
        if (BigPictureOfferButton.IsVisible)
        {
            if (pressed)
            {
                AcceptBigPictureOffer();
                return true;
            }

            return false;
        }

        if (_bigPictureOfferDone || _tvView is not null || FirstRun is not null || (pad.PadCount == 0 && pad.PadNames.Count == 0))
        {
            return false;
        }

        _bigPictureOfferDone = true;
        var prefs = ReadPrefs();
        if (!prefs.TvMode && !prefs.BigPictureOffered)
        {
            OfferBigPicture();
        }

        return false;
    }

    /// <summary>Shows the offer in the toast and marks it offered, so it never comes back (the Settings switch stays).</summary>
    internal void OfferBigPicture()
    {
        SaveSetting(() => Prefs.Apply(s => s.MarkBigPictureOffered()));
        ShowStatus(BigPictureOfferText);
        BigPictureOfferButton.IsVisible = true;
    }

    private void AcceptBigPictureOffer()
    {
        BigPictureOfferButton.IsVisible = false;
        StatusText.IsVisible = false;
        OpenTv();
    }

    private void OnBigPictureOfferClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => AcceptBigPictureOffer();

    /// <summary>The offer's button goes with its line: when the toast hides the line (timer, dismiss) or shows another message.</summary>
    private void WireBigPictureOffer() =>
        StatusText.PropertyChanged += (_, e) =>
        {
            if ((e.Property == IsVisibleProperty && !StatusText.IsVisible) || (e.Property == TextBlock.TextProperty && StatusText.Text != BigPictureOfferText))
            {
                BigPictureOfferButton.IsVisible = false;
            }
        };

    /// <summary>Keys while the TV screen is open (and F11 to toggle it when the setting is on). Returns true when the key was used.</summary>
    private bool TvKeyDown(KeyEventArgs e)
    {
        if (_padBrowser is { } browser)
        {
            // V200-17 step 3: the folder browser has the keys while it shows (F11 still leaves Big Picture).
            switch (e.Key)
            {
                case Key.Up:
                    browser.Step(-1);
                    return true;
                case Key.Down:
                    browser.Step(1);
                    return true;
                case Key.Enter or Key.Return:
                    browser.Accept();
                    return true;
                case Key.Escape or Key.Back:
                    browser.Back();
                    return true;
                case Key.F11:
                    CloseTv();
                    return true;
                default:
                    return true; // Left, Right and the rest do nothing here, and never reach the window under it
            }
        }

        if (_tvView is { } tv)
        {
            switch (e.Key)
            {
                case Key.Left:
                    tv.Step(-1);
                    return true;
                case Key.Right:
                    tv.Step(1);
                    return true;
                case Key.Up:
                    tv.StepConsole(-1); // V200-17: Up and Down move between the rows
                    return true;
                case Key.Down:
                    tv.StepConsole(1);
                    return true;
                case Key.Enter or Key.Return:
                    tv.PlaySelected();
                    return true;
                case Key.Escape or Key.F11:
                    tv.GoBack();
                    return true;
                default:
                    return false;
            }
        }

        if (e.Key == Key.F11 && ReadPrefs().TvMode)
        {
            OpenTv();
            return true;
        }

        return false;
    }

    /// <summary>A controller action while the TV screen is open: Left/Right pick a card, the shoulders switch console, A plays, B leaves.</summary>
    private bool TvApply(NavAction action)
    {
        if (_tvView is not { } tv)
        {
            return false;
        }

        if (_padBrowser is { } browser)
        {
            // V200-17 step 3: the pad drives the folder browser: Up/Down move, A opens or chooses, B goes up a level (and out).
            switch (action)
            {
                case NavAction.Up:
                    browser.Step(-1);
                    break;
                case NavAction.Down:
                    browser.Step(1);
                    break;
                case NavAction.Accept:
                    browser.Accept();
                    break;
                case NavAction.Back:
                    browser.Back();
                    break;
                case NavAction.Option:
                    return browser.UseShownFolder(); // V200-17 step 4: X chooses the folder shown
            }

            return true;
        }

        switch (action)
        {
            case NavAction.Left:
                tv.Step(-1);
                break;
            case NavAction.Right:
                tv.Step(1);
                break;
            case NavAction.PreviousHub or NavAction.Up: // V200-17: Up/Down and the shoulders move between the rows
                tv.StepConsole(-1);
                break;
            case NavAction.NextHub or NavAction.Down:
                tv.StepConsole(1);
                break;
            case NavAction.Accept:
                tv.PlaySelected();
                break;
            case NavAction.Option:
                // V200-17 step 4: X opens the skipped-files report while the toast offers it (the report closes on B).
                if (!SkippedReportOffered)
                {
                    return false;
                }

                OnImportSkippedClick(null, new Avalonia.Interactivity.RoutedEventArgs());
                break;
            case NavAction.Back:
                // V17-8 (L5): with TV mode on, B stays on the TV screen (a pad-only player would land in the desktop UI with no
                // way back); Esc and F11 still leave, and a one-off TV screen (setting off) closes on B.
                if (!ReadPrefs().TvMode)
                {
                    tv.GoBack();
                }

                break;
        }

        return true;
    }
}
