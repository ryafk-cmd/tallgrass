using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V115-S4: the idle screensaver. Once the idle time chosen in Settings > Display has passed (and no game, dialog or TV
/// screen is open) the window shows the player's own captures one at a time, cross-fading slowly (an instant swap under Reduce motion).
/// Any key, click, wheel turn, pointer move or controller button ends it; that first input is swallowed so it does nothing behind.</summary>
public partial class MainWindow
{
    private int _saverMinutes;
    private DateTimeOffset _lastInput = DateTimeOffset.Now;
    private DateTimeOffset _slideShownAt;
    private Point? _lastPointer;
    private DispatcherTimer? _saverTimer;
    private IReadOnlyList<string> _saverPictures = [];
    private int _saverIndex;
    private Bitmap? _saverBitmap;
    private Bitmap? _saverPreviousBitmap;

    /// <summary>Test-only: whether the screensaver is showing.</summary>
    internal bool IsScreensaverOpen => ScreensaverHost.IsVisible;

    /// <summary>Test-only: the caption of the picture on screen.</summary>
    internal string ScreensaverCaptionForTest => SaverCaption.Text ?? "";

    internal void InitScreensaver()
    {
        ScreensaverCombo.ItemsSource = Screensaver.MinuteChoices.Select(Screensaver.Label).ToList();
        ScreensaverCombo.SelectionChanged += (_, _) =>
        {
            if (!_settingsLoading && ScreensaverCombo.SelectedIndex >= 0)
            {
                var minutes = Screensaver.MinuteChoices[ScreensaverCombo.SelectedIndex];
                SaveSetting(() => Prefs.Apply(s => s.SetScreensaverMinutes(minutes)));
                SetScreensaverMinutes(minutes);
            }
        };
        SetScreensaverMinutes(Offered("screensaver") ? ReadPrefs().ScreensaverMinutes : 0); // V200-6: an Extra

        // Tunnel and handledEventsToo: any input counts even when a control below would use it, and while the saver shows it is swallowed.
        AddHandler(PointerPressedEvent, OnSaverPointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnSaverPointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerWheelChangedEvent, OnSaverPointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        _saverTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => CrashNet.Safe(() => ScreensaverTick(DateTimeOffset.Now)));
        _saverTimer.Start();
        Closed += (_, _) => _saverTimer?.Stop();
    }

    internal void SetScreensaverMinutes(int minutes)
    {
        _saverMinutes = Screensaver.Normalise(minutes);
        _lastInput = DateTimeOffset.Now;
        if (_saverMinutes == 0)
        {
            EndScreensaver();
        }
    }

    internal void LoadScreensaverSetting(AppPrefs prefs) =>
        ScreensaverCombo.SelectedIndex = Math.Max(0, Screensaver.MinuteChoices.ToList().IndexOf(Screensaver.Normalise(prefs.ScreensaverMinutes)));

    /// <summary>Records that the person is here. Returns true when the screensaver was showing, so the caller swallows the input.</summary>
    private bool NoteInput(DateTimeOffset now)
    {
        _lastInput = now;
        if (!ScreensaverHost.IsVisible)
        {
            return false;
        }

        EndScreensaver();
        return true;
    }

    private void OnSaverPointer(object? sender, PointerEventArgs e)
    {
        if (e.RoutedEvent == PointerMovedEvent)
        {
            // A move event at the same spot is the layout shifting under a still pointer, not a person.
            var at = e.GetPosition(this);
            var moved = _lastPointer is not { } last || Math.Abs(last.X - at.X) > 3 || Math.Abs(last.Y - at.Y) > 3;
            _lastPointer = at;
            if (!moved)
            {
                return;
            }
        }

        if (NoteInput(DateTimeOffset.Now))
        {
            e.Handled = true;
        }
    }

    /// <summary>A key press: ends the screensaver when it shows. True means the press is consumed.</summary>
    private bool ScreensaverKey() => NoteInput(DateTimeOffset.Now);

    /// <summary>One look at the clock (the timer calls it once a second, a test with a fixed time): starts the saver when the idle time is
    /// up, moves to the next picture when the slide time is up.</summary>
    internal void ScreensaverTick(DateTimeOffset now)
    {
        if (ScreensaverHost.IsVisible)
        {
            if (now - _slideShownAt >= TimeSpan.FromSeconds(Screensaver.SlideSeconds))
            {
                ShowNextSlide(now);
            }

            return;
        }

        if (!Screensaver.IsDue(_saverMinutes, now - _lastInput))
        {
            return;
        }

        // Not while something else owns the person's attention; the clock restarts so the saver does not jump out the moment it ends.
        if (TvHost.IsVisible || WindowState == WindowState.Minimized || OwnedWindows.Count > 0 || GameOpenCheck()())
        {
            _lastInput = now;
            return;
        }

        _saverPictures = Screensaver.Pictures(_libraryRoot);
        if (_saverPictures.Count == 0)
        {
            _lastInput = now;
            return;
        }

        _saverIndex = Random.Shared.Next(_saverPictures.Count) - 1;
        SaverStage.Child = null;
        ScreensaverHost.IsVisible = true;
        ShowNextSlide(now);
    }

    private void ShowNextSlide(DateTimeOffset now)
    {
        _slideShownAt = now;
        for (var tries = 0; tries < _saverPictures.Count; tries++)
        {
            _saverIndex = Screensaver.Next(_saverIndex, _saverPictures.Count);
            var path = _saverPictures[_saverIndex];
            Bitmap bitmap;
            try
            {
                using var stream = File.OpenRead(path);
                bitmap = new Bitmap(stream);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                continue;
            }

            // The shared Crossfade fades the new picture in over the old one; with Reduce motion on it swaps at once. A slide lasts far longer
            // than the fade, so the picture before the old one is safe to free.
            Tallgrass.App.Theme.Crossfade.Swap(SaverStage, new Image { Source = bitmap, Stretch = Avalonia.Media.Stretch.Uniform });
            _saverPreviousBitmap?.Dispose();
            _saverPreviousBitmap = _saverBitmap;
            _saverBitmap = bitmap;
            SaverCaption.Text = Screensaver.Caption(path);
            return;
        }

        EndScreensaver();
    }

    private void EndScreensaver()
    {
        if (!ScreensaverHost.IsVisible)
        {
            return;
        }

        ScreensaverHost.IsVisible = false;
        SaverStage.Child = null;
        _saverBitmap?.Dispose();
        _saverPreviousBitmap?.Dispose();
        _saverBitmap = null;
        _saverPreviousBitmap = null;
        _lastInput = DateTimeOffset.Now;
    }
}
