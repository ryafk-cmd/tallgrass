using System.Diagnostics;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace Tallgrass.App;

/// <summary>Task V200-4: the cold-start timing check. With <c>TALLGRASS_STARTUP_TRACE=&lt;file&gt;</c> set, a normal start (migration,
/// updater and all) writes one line to that file: the time from process start to the window's first frame, then opens the Library
/// (Play) page and waits until every cover picture there has loaded, writes that time too and closes. Run it through
/// tools/win/startup-check.ps1, which compares the numbers with the budget.</summary>
internal static class StartupTrace
{
    public const string EnvVar = "TALLGRASS_STARTUP_TRACE";

    /// <summary>How many cover pictures are still being decoded (the cover cache sets it).</summary>
    internal static Func<int> PendingCovers { get; set; } = () => CoverCardView.PendingLoads;

    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly List<string> Marks = [];

    /// <summary>Notes a named step time (ms since this class was first used) when the check is on; the RESULT line lists them.</summary>
    internal static void Mark(string what)
    {
        if (ResultFile is not null)
        {
            Marks.Add($"{what}@{Clock.ElapsedMilliseconds}");
        }
    }

    public static string? ResultFile => Environment.GetEnvironmentVariable(EnvVar) is { Length: > 0 } file ? file : null;

    public static void Attach(MainWindow window, IClassicDesktopStyleApplicationLifetime life)
    {
        if (ResultFile is not { } file)
        {
            return;
        }

        var start = Process.GetCurrentProcess().StartTime.ToUniversalTime();
        double Ms() => (DateTime.UtcNow - start).TotalMilliseconds;
        double firstFrame = 0;
        var first = true;
        window.Opened += (_, _) => window.RequestAnimationFrame(_ =>
        {
            if (!first)
            {
                return;
            }

            first = false;
            firstFrame = Ms();
            Mark("first-frame");
            Dispatcher.UIThread.Post(() =>
            {
                // the Library already showing would not be built again (V200-4), so open it from another page as a player would
                window.LeaveLibraryForTrace();
                var t0 = Ms();
                Mark("navigate");
                window.OpenLibraryForTrace();
                Mark("navigated");
                void Wait(TimeSpan _)
                {
                    var waited = Ms() - t0;
                    if ((window.LibraryCardCount == 0 || window.LibraryCoversShown == 0 || PendingCovers() > 0) && waited < 60000)
                    {
                        window.RequestAnimationFrame(Wait);
                        return;
                    }

                    var ws = Process.GetCurrentProcess().WorkingSet64 / (1024.0 * 1024);
                    var line = $"RESULT startup first-frame={firstFrame:0} library-ready={Ms():0} library-open={waited:0} cards={window.LibraryCardCount} shown={window.LibraryCoversShown} " +
                               $"pending={PendingCovers()} ws={ws:0}MB{(waited >= 60000 ? " TIMEOUT" : "")} marks={string.Join(",", Marks)}";
                    File.AppendAllText(file, line + Environment.NewLine);
                    life.Shutdown(0);
                }

                window.RequestAnimationFrame(Wait);
            }, DispatcherPriority.Background);
        });
    }
}
