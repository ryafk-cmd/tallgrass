using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V200-2 (reports/audit-2026-11/02-codebase.md section 7 item 4): the UI-thread safety net. An exception that
/// escapes a click handler or an <c>async void</c> continuation reaches <see cref="Dispatcher.UnhandledException"/>; without a hook it
/// ends the process. <see cref="Install"/> hooks it: the exception goes to a crash file (and the app log), a notice says
/// "Something went wrong. Your save is safe." and the window stays open. <see cref="SafeAsync"/> is the one <c>async void</c> the
/// click handlers go through, so their failures take the same path without waiting for the dispatcher.</summary>
internal static class CrashNet
{
    /// <summary>The sentence the notice shows. Saves are only ever written by Core code that writes a whole file or none, so it is true.</summary>
    // The heading already says "Something went wrong", so the line under it does not repeat it (V200-9 picture check).
    internal const string Message = "Your save is safe. You can carry on where you left off.";

    private static readonly object Gate = new();
    private static bool installed;
    private static Window? notice;

    /// <summary>Where crash files go: the app's log folder (<see cref="LogPaths.DefaultFolder"/>) unless a test points it elsewhere.</summary>
    internal static string Folder { get; set; } = LogPaths.DefaultFolder;

    /// <summary>The notice window while one is open (test-only view of what the player sees).</summary>
    internal static Window? Notice => notice;

    /// <summary>Hooks the dispatcher once. Safe to call again.</summary>
    internal static void Install()
    {
        lock (Gate)
        {
            if (installed)
            {
                return;
            }

            installed = true;
        }

        Dispatcher.UIThread.UnhandledException += OnDispatcherException;
    }

    /// <summary>Real-window check only (V200-2 picture, tools/win/v200-2-shots.ps1): when this variable is "1" the app throws once
    /// on the UI thread a few seconds after the main window opens, so the notice the player would see can be pictured.</summary>
    internal const string TestThrowEnvVar = "TALLGRASS_UI_CRASH_TEST";

    /// <summary>The exception the check throws (its text lands in the crash file).</summary>
    internal const string TestThrowText = "forced UI test crash (" + TestThrowEnvVar + ")";

    /// <summary>Arms the one test throw when <paramref name="flag"/> is "1"; returns whether it was armed. A normal launch has no flag.</summary>
    internal static bool ArmTestThrow(Window window, string? flag, TimeSpan delay)
    {
        if (flag != "1")
        {
            return false;
        }

        static void Throw() => throw new InvalidOperationException(TestThrowText);
        window.Opened += (_, _) =>
        {
            AppDiagnostics.Log.Info("ui crash test: window open, throwing in " + delay.TotalSeconds + " s");
            if (delay <= TimeSpan.Zero)
            {
                Dispatcher.UIThread.Post(Throw); // the headless tests' path
            }
            else
            {
                // A posted job, as in the tests (a DispatcherTimer tick that threw never reached the hook in the real window).
                _ = Task.Delay(delay).ContinueWith(_ => Dispatcher.UIThread.Post(Throw), TaskScheduler.Default);
            }
        };
        return true;
    }

    /// <summary>Test-only: unhooks the dispatcher again so other tests keep the plain behaviour.</summary>
    internal static void Uninstall()
    {
        lock (Gate)
        {
            installed = false;
        }

        Dispatcher.UIThread.UnhandledException -= OnDispatcherException;
    }

    private static void OnDispatcherException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Report(e.Exception);
        e.Handled = true;
    }

    /// <summary>Runs <paramref name="work"/> and reports anything it throws instead of letting it end the app. Use for
    /// <see cref="DispatcherTimer"/> ticks, which bypass <see cref="Dispatcher.UnhandledException"/> on Win32.</summary>
    internal static void Safe(Action work)
    {
        try
        {
            work();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Report(ex);
        }
    }

    /// <summary>Runs <paramref name="work"/> and reports anything it throws, returning <paramref name="fallback"/> on failure.</summary>
    internal static bool Safe(Func<bool> work, bool fallback = false)
    {
        try
        {
            return work();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Report(ex);
            return fallback;
        }
    }

    /// <summary>Runs <paramref name="work"/> and reports anything it throws instead of letting it end the app. The click handlers'
    /// only <c>async void</c>.</summary>
    internal static async void SafeAsync(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Report(ex);
        }
    }

    /// <summary>Writes the crash file and the log line, then shows the notice. Never throws.</summary>
    internal static void Report(Exception ex)
    {
        string? path = null;
        try
        {
            path = CrashReporter.Write(Folder, "app", ex, VelopackUpdateSource.CurrentVersion);
            var log = Folder == LogPaths.DefaultFolder ? AppDiagnostics.Log : new DiagnosticsLog(Folder, "app"); // a test's folder gets its own log
            log.Error("exception in a UI handler, crash file " + (path ?? "could not be written"), ex);
            ShowNotice(path);
        }
        catch (Exception inner) when (inner is not OutOfMemoryException)
        {
            // A crash handler must not become the next crash.
        }
    }

    private static void ShowNotice(string? crashFile)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => ShowNoticeOnUiThread(crashFile));
            return;
        }

        ShowNoticeOnUiThread(crashFile);
    }

    private static void ShowNoticeOnUiThread(string? crashFile)
    {
        try
        {
            if (notice is not null)
            {
                return; // one at a time: a timer that throws every tick must not stack windows
            }

            var window = new CrashNoticeWindow(Message, crashFile);
            BackgroundLaunch.Apply(window); // a script launch keeps the notice off-screen and unfocused, as the main window
            window.Closed += (_, _) => notice = null;
            notice = window;
            var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            if (owner is { IsVisible: true })
            {
                window.Show(owner);
            }
            else
            {
                window.Show();
            }
        }
        catch (Exception inner) when (inner is not OutOfMemoryException)
        {
            // A crash handler must not become the next crash.
        }
    }
}
