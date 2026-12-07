using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V115-QA6 (C6): the <c>--frame-check &lt;cards&gt; [seconds] [result file]</c> verb. Opens the real MainWindow on Home over a
/// throwaway library of <c>cards</c> games, walks keyboard focus across the cover cards every 150 ms and records the UI-thread frame
/// intervals. The budget is the one from research_notes/ui-research/05 section 4: at least 57 fps, p95 at most 20 ms, p99 at most 34 ms.
/// Run it through tools/win/frame-check.ps1, which holds logs/quiet-cpu.flag around it (LANES.md rule 5).</summary>
internal static class FrameCheck
{
    public const double MinFps = 57;
    public const double MaxP95Ms = 20;
    public const double MaxP99Ms = 34;

    /// <summary>V200-18 B6: the hero scene's budget on top of the frame budget: at least this many flights measured, and at most this
    /// share of the in-flight frames over 33 ms (two vblanks at 60 Hz: a visible hitch).</summary>
    public const int MinFlights = 20;
    public const double MaxLateShare = 0.02;
    public const double LateMs = 33;

    /// <summary>The scene names <c>--scene</c> takes: "cards" (the default walk of card lifts) and "hero" (the tile-to-hero move).</summary>
    internal const string HeroScene = "hero";

    private static (int Cards, int Seconds, string? ResultFile)? _request;
    private static bool _walk = true;
    private static string? _probe;
    private static string _scene = "cards";

    /// <summary>True when this run is a frame check, so <see cref="App"/> skips migration and the updater.</summary>
    public static bool Active => _request is not null;

    /// <summary>The value after <c>--scene</c> ("cards" when absent or unknown).</summary>
    internal static string SceneArg(string[] args) =>
        Array.IndexOf(args, "--scene") is var at and >= 0 && at + 1 < args.Length && args[at + 1] == HeroScene ? HeroScene : "cards";

    /// <summary>Builds the sample library and points this process at it (before <c>LibraryPaths</c> is first read).</summary>
    public static void Prepare(int cards, int seconds, string? resultFile, bool reduceMotion = false, bool walk = true, string? probe = null, string scene = "cards")
    {
        _request = (cards, seconds, resultFile);
        _probe = probe;
        _walk = walk;
        _scene = scene;
        var root = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-frames-").FullName, "library");
        BuildLibrary(root, cards, reduceMotion, captures: scene == HeroScene);
        Environment.SetEnvironmentVariable("TALLGRASS_LIBRARY", root);
    }

    /// <summary>The five systems cycled over zero-filled ROM files; titles and dates are fixed so every run draws the same shelf.
    /// <paramref name="captures"/> (the hero scene) also writes a striped title capture per game, so each card and Game page hero has a
    /// picture (the tile-to-hero move lands in the hero's art box).</summary>
    internal static void BuildLibrary(string root, int cards, bool reduceMotion = false, bool captures = false)
    {
        var systems = new (GameSystem System, string Title, string Code, int Gen, string Ext)[]
        {
            (GameSystem.GameBoy, "Pokémon Red Version", "POKEMON RED", 1, "gb"),
            (GameSystem.GameBoyColor, "Pokémon Crystal Version", "BYTE", 2, "gbc"),
            (GameSystem.GameBoyAdvance, "Pokémon Emerald Version", "BPEE", 3, "gba"),
            (GameSystem.NintendoDS, "Pokémon Platinum Version", "CPUE", 4, "nds"),
        };
        var imported = new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
        var entries = new List<LibraryEntry>();
        for (var i = 0; i < cards; i++)
        {
            var s = systems[i % systems.Length];
            var file = $"game{i:000}.{s.Ext}";
            var relative = Path.Combine(s.System.ToString(), file);
            Directory.CreateDirectory(Path.Combine(root, s.System.ToString()));
            File.WriteAllBytes(Path.Combine(root, relative), new byte[0x8000]);
            var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(file)));
            entries.Add(new LibraryEntry(s.System, $"{s.Title} {i + 1}", s.Code, "USA", s.Gen, relative, sha, imported.AddMinutes(i), file, IsHack: i % 7 == 6));
        }

        VersionedJson.Write(Path.Combine(root, "library.json"), entries);
        if (captures)
        {
            var (w, h) = (160, 144);
            for (var i = 0; i < entries.Count; i++)
            {
                var pixels = new byte[w * h * 3];
                for (var p = 0; p < pixels.Length; p++)
                {
                    pixels[p] = (byte)((p / 3 / w * 3) + (i * 40) + (p % 3 * 80)); // horizontal colour bands, shifted per game
                }

                var path = TitlePictureCache.PathFor(root, entries[i]);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, PngWriter.Write(pixels, (uint)w, (uint)h));
            }
        }

        AppServices.ForLibrary(root).Prefs.Store.Save(AppPrefs.For(PlayStyle.Classic, "1.15.0") with { Theme = ThemeChoice.Dark, ReduceMotion = reduceMotion });
    }

    /// <summary>Called by <see cref="App"/> once the real window exists: warm up 1 s, then measure for the requested seconds.</summary>
    public static void Start(Window window, IClassicDesktopStyleApplicationLifetime life, bool bareHost = false)
    {
        var (cards, seconds, resultFile) = _request!.Value;
        if (_probe == "transparent")
        {
            window.TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        }

        var isBare = !bareHost && _probe is "bare" or "nostyle";
        if (!isBare)
        {
            window.ShowActivated = false;   // OPS-10: a test window never takes Ryan's focus
            window.Show();
        }

        TopLevel host = window;
        if (isBare)
        {
            // Diagnosis: a bare Window with a plain Grid (the spike's shape), timed instead of the real one; "nostyle" first drops
            // the Tallgrass theme from the application styles (only Fluent stays, as in the spike).
            if (_probe == "nostyle" && Avalonia.Application.Current is { } app && app.Styles.Count > 1)
            {
                app.Styles.RemoveAt(app.Styles.Count - 1);
            }

            host = new Window { Width = 1400, Height = 820, Content = new Grid(), ShowActivated = false };
            ((Window)host).Show();
        }
        else if (_probe is { Length: > 0 })
        {
            DispatcherTimer.RunOnce(() => CrashNet.Safe(() => ApplyProbe(window, _probe)), TimeSpan.FromSeconds(0.5));
        }

        var stamps = new List<double>();
        var watch = Stopwatch.StartNew();
        var measuring = false;
        var done = false;
        var hero = _scene == HeroScene && !isBare;
        var flightIntervals = new List<double>(); // hero scene: frame intervals with both frames inside a flight
        double? inFlight = null;
        var flights0 = 0;
        var picks = 0;
        var lateAt = new List<int>(); // which frame of its flight each late frame was (0 = the first interval)
        var frameInFlight = 0;
        var seen = 0;

        void Frame(TimeSpan ts)
        {
            if (done)
            {
                return;
            }

            if (measuring && !hero)
            {
                stamps.Add(ts.TotalMilliseconds);
            }
            else if (measuring && Theme.HeroFlight.Flying)
            {
                if (inFlight is { } last)
                {
                    flightIntervals.Add(ts.TotalMilliseconds - last);
                    if (ts.TotalMilliseconds - last > LateMs)
                    {
                        lateAt.Add(frameInFlight);
                    }

                    frameInFlight++;
                }
                else
                {
                    frameInFlight = 0;
                }

                inFlight = ts.TotalMilliseconds;
            }
            else
            {
                inFlight = null;
            }

            host.RequestAnimationFrame(Frame);
        }

        host.RequestAnimationFrame(Frame);

        var focus = 0;
        CoverCardView? lifted = null;
        var mainWindow = window as MainWindow;
        DispatcherTimer.Run(() => CrashNet.Safe(() =>
        {
            if (done)
            {
                return false;
            }

            if (hero && mainWindow is not null)
            {
                // V200-18 B6: every 700 ms a cover on screen is picked (the tile-to-hero move), then 350 ms later Back closes the page.
                if (!mainWindow.GameHub.CloseGamePage())
                {
                    var cardsNow = mainWindow.GetVisualDescendants().OfType<CoverCardView>().ToList();
                    seen = Math.Max(seen, cardsNow.Count);
                    var onScreen = cardsNow
                        .Where(c => c.IsEffectivelyVisible && c.CoverBox is not null
                            && Avalonia.VisualExtensions.TranslatePoint(c, new Avalonia.Point(c.Bounds.Width / 2, c.Bounds.Height / 2), mainWindow) is { } mid
                            && mid.X >= 0 && mid.Y >= 0 && mid.X <= mainWindow.ClientSize.Width && mid.Y <= mainWindow.ClientSize.Height)
                        .ToList();
                    if (onScreen.Count > 0)
                    {
                        mainWindow._coverGrid?.ClearSelection(); // a click on the picked card would play it
                        picks++;
                        onScreen[focus++ % onScreen.Count].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                    }
                }

                return true;
            }

            if (!_walk)
            {
                return true;
            }

            var buttons = window.GetVisualDescendants().OfType<CoverCardView>().ToList();
            if (buttons.Count > 0)
            {
                var next = buttons[focus++ % buttons.Count];
                next.Focus(NavigationMethod.Tab);
                Lift(lifted, false);
                lifted = next;
                Lift(next, true);
            }

            return true;
        }), TimeSpan.FromSeconds(hero ? 0.35 : 0.15));

        var proc = Process.GetCurrentProcess();
        TimeSpan cpu0 = default;
        double t0 = 0;
        DispatcherTimer.RunOnce(() => CrashNet.Safe(() =>
        {
            proc.Refresh();
            cpu0 = proc.TotalProcessorTime;
            t0 = watch.Elapsed.TotalMilliseconds;
            flights0 = Theme.HeroFlight.Started;
            measuring = true;
        }), TimeSpan.FromSeconds(1));

        DispatcherTimer.RunOnce(() => CrashNet.Safe(() =>
        {
            done = true;
            measuring = false;
            proc.Refresh();
            var wall = watch.Elapsed.TotalMilliseconds - t0;
            var cpuPct = (proc.TotalProcessorTime - cpu0).TotalMilliseconds / wall * 100 / Environment.ProcessorCount;
            var shown = window.GetVisualDescendants().OfType<CoverCardView>().Count();
            bool pass;
            var line = hero
                ? SummariseFlights(cards, Theme.HeroFlight.Started - flights0, window.RenderScaling, flightIntervals, cpuPct, out pass)
                : Summarise(cards, shown, window.RenderScaling, stamps, wall, cpuPct, out pass);
            line += hero ? $" picks={picks} lateat={string.Join(",", lateAt.GroupBy(i => i).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"))} cardviews={seen} window={mainWindow?.ClientSize.Width:0}x{mainWindow?.ClientSize.Height:0} lastcut=\"{Theme.HeroFlight.LastCut}\"" : "";
            line += $" transparency={window.ActualTransparencyLevel}";
            Console.WriteLine(line);
            if (resultFile is not null)
            {
                File.AppendAllText(resultFile, line + Environment.NewLine);
            }

            life.Shutdown(pass ? 0 : 1);
        }), TimeSpan.FromSeconds(1 + seconds));
    }

    /// <summary>The motion the check measures under: a 150 ms scale transition on the focused card, like a hover lift. Avalonia only paces
    /// frames at the display rate while something repaints; an idle window's animation-frame callbacks arrive at uneven 1 to 2 vblank
    /// gaps (V115-QA7), so an idle measurement says nothing about the frame cost of real motion.</summary>
    private static void Lift(CoverCardView? card, bool up)
    {
        if (card is null)
        {
            return;
        }

        if (card.Transitions?.OfType<Avalonia.Animation.TransformOperationsTransition>().Any() != true)
        {
            // The card style already owns a Transitions list (opacity); a local copy plus the lift keeps both and leaves the shared one alone.
            var all = new Avalonia.Animation.Transitions();
            all.AddRange(card.Transitions ?? []);
            all.Add(new Avalonia.Animation.TransformOperationsTransition
            {
                Property = Avalonia.Visual.RenderTransformProperty,
                Duration = TimeSpan.FromSeconds(0.15),
                Easing = new Avalonia.Animation.Easings.CubicEaseOut(),
            });
            card.RenderTransformOrigin = Avalonia.RelativePoint.Center;
            card.Transitions = all;
        }
        card.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse(up ? "scale(1.04)" : "scale(1)");
    }

    /// <summary>Diagnosis only (<c>--probe shadows|grid|effects</c>): switches one cost off after the window has loaded, to see which part
    /// of the real window costs frames.</summary>
    private static void ApplyProbe(Window window, string mode)
    {
        if (mode == "blank")
        {
            window.Content = new Border();
            return;
        }

        if (mode == "noghost")
        {
            Theme.HeroFlight.HideGhostForProbe = true;
            return;
        }

        if (mode == "tinyghost")
        {
            Theme.HeroFlight.TinyGhostForProbe = true;
            return;
        }

        if (mode == "size")
        {
            window.Width = 1400;
            window.Height = 820;
            return;
        }


        foreach (var v in window.GetVisualDescendants().ToList())
        {
            if (mode == "shadows" && v is Border b)
            {
                b.BoxShadow = default;
            }
            else if (mode == "effects" && v is Control c)
            {
                c.Effect = null;
                c.ClearValue(Avalonia.Visual.OpacityProperty);
            }
            else if (mode == "grid" && v is CoverGridView g)
            {
                g.IsVisible = false;
            }
            else if (mode == "noambient" && v is AmbientBackdrop a)
            {
                a.IsVisible = false;
            }
        }
    }

    /// <summary>V200-18 B6: the hero scene's RESULT line from the frame intervals measured inside tile-to-hero flights. Passes when at least
    /// <see cref="MinFlights"/> flights ran, fps (frames per second of flight time) >= <see cref="MinFps"/>, p95 <= <see cref="MaxP95Ms"/>,
    /// p99 <= <see cref="MaxP99Ms"/> and at most <see cref="MaxLateShare"/> of the frames took over <see cref="LateMs"/>.</summary>
    internal static string SummariseFlights(int cards, int flights, double scale, IReadOnlyList<double> intervals, double cpuPct, out bool pass)
    {
        var d = intervals.Order().ToList();
        double P(double q) => d.Count == 0 ? 0 : d[Math.Min(d.Count - 1, (int)(q * d.Count))];
        var flightMs = d.Sum();
        var fps = flightMs <= 0 ? 0 : d.Count / (flightMs / 1000);
        var late = d.Count(x => x > LateMs);
        var p95 = P(0.95);
        var p99 = P(0.99);
        pass = flights >= MinFlights && d.Count > 0 && fps >= MinFps && p95 <= MaxP95Ms && p99 <= MaxP99Ms && late <= MaxLateShare * d.Count;
        return $"RESULT frame-check {(pass ? "PASSED" : "FAILED")} scene=hero cards={cards} flights={flights} scale={scale:0.##} frames={d.Count} " +
               $"fps={fps:0.0} mean={(d.Count == 0 ? 0 : d.Average()):0.00} p50={P(0.5):0.00} p95={p95:0.00} p99={p99:0.00} " +
               $"max={(d.Count == 0 ? 0 : d[^1]):0.0} late>{LateMs}ms={late} cpu={cpuPct:0.0}% " +
               $"budget=flights>={MinFlights},fps>={MinFps},p95<={MaxP95Ms},p99<={MaxP99Ms},late>{LateMs}ms<={MaxLateShare:P0}";
    }

    /// <summary>The RESULT line (and whether the budget held) for frame timestamps in milliseconds measured over <paramref name="wallMs"/>.</summary>
    internal static string Summarise(int cards, int shown, double scale, IReadOnlyList<double> stamps, double wallMs, double cpuPct, out bool pass)
    {
        var d = new List<double>();
        for (var i = 1; i < stamps.Count; i++)
        {
            d.Add(stamps[i] - stamps[i - 1]);
        }

        d.Sort();
        double P(double q) => d.Count == 0 ? 0 : d[Math.Min(d.Count - 1, (int)(q * d.Count))];
        var fps = d.Count / (wallMs / 1000);
        var p95 = P(0.95);
        var p99 = P(0.99);
        pass = d.Count > 0 && shown > 0 && fps >= MinFps && p95 <= MaxP95Ms && p99 <= MaxP99Ms;
        return $"RESULT frame-check {(pass ? "PASSED" : "FAILED")} cards={cards} shown={shown} scale={scale:0.##} frames={d.Count} fps={fps:0.0} " +
               $"mean={(d.Count == 0 ? 0 : d.Average()):0.00} p50={P(0.5):0.00} p95={p95:0.00} p99={p99:0.00} max={(d.Count == 0 ? 0 : d[^1]):0.0} " +
               $"late>20ms={d.Count(x => x > 20)} cpu={cpuPct:0.0}% budget=fps>={MinFps},p95<={MaxP95Ms},p99<={MaxP99Ms}";
    }
}
