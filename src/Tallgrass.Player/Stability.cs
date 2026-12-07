using System.Diagnostics;
using System.Globalization;
using Tallgrass.Core;
using Tallgrass.Player.Libretro;

namespace Tallgrass.Player;

/// <summary>Stability checks (task V114-9). <c>--soak</c> cycles the golden games (boot, run, unload, next) for a set time, logging process
/// memory and frame time to a CSV, and fails on a crash, on memory that keeps growing from pass to pass, or on frame time that
/// slows down. <c>--startup-check</c> boots each game once and compares load time and memory with tools/startup-baseline.txt.
/// Both write a RESULT line; no save or game file is ever written (scratch core folder only).</summary>
internal static class Stability
{
    public const int DefaultSeconds = 3600;
    public const int DefaultCycleFrames = 3600;
    public const double DefaultMaxGrowthMb = 150;

    private static readonly (string Key, string NameContains)[] Games =
    [
        ("red", "- Red Version"),
        ("gold", "- Gold Version"),
        ("emerald", "- Emerald Version"),
        ("platinum", "Platinum"),
    ];

    public static int Soak(string gamesDir, string outDir, string mgbaCore, int seconds, int cycleFrames, double maxGrowthMb)
    {
        Directory.CreateDirectory(outDir);
        var lines = new List<string> { $"Tallgrass soak (V114-9) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}", $"core: {mgbaCore}", $"seconds: {seconds}, frames per cycle: {cycleFrames}, max growth {maxGrowthMb:0} MB" };
        var csv = new List<string> { "elapsed_s,pass,game,frames,working_set_mb,private_mb,managed_mb,avg_frame_ms,max_frame_ms" };
        var games = FindGames(gamesDir, mgbaCore, lines);
        if (games.Count == 0)
        {
            lines.Add("FAIL no golden game was found to soak");
            return Finish(lines, csv, outDir, "soak", 1);
        }

        var samples = new List<SoakSample>();
        var clock = Stopwatch.StartNew();
        var pass = 0;
        try
        {
            do
            {
                pass++;
                foreach (var game in games)
                {
                    if (pass > 1 && clock.Elapsed.TotalSeconds >= seconds)
                    {
                        break;
                    }

                    samples.Add(CycleGame(game, pass, cycleFrames, clock, csv));
                }
            }
            while (clock.Elapsed.TotalSeconds < seconds);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or DllNotFoundException or BadImageFormatException)
        {
            lines.Add($"FAIL core stopped: {ex.Message}");
            return Finish(lines, csv, outDir, "soak", 1);
        }

        lines.Add($"ran {pass} pass(es) over {games.Count} game(s) in {clock.Elapsed.TotalMinutes:0.0} min");
        var failed = 0;
        foreach (var line in StabilityJudge.Judge(samples, maxGrowthMb, ref failed))
        {
            lines.Add(line);
        }

        return Finish(lines, csv, outDir, "soak", failed == 0 ? 0 : 1);
    }

    private static SoakSample CycleGame((string Key, string File, byte[] Rom, GameSystem System, string CorePath) game, int pass, int cycleFrames, Stopwatch clock, List<string> csv)
    {
        var scratch = TempScratch.ForRun("soak-" + game.Key); // V200 S0: this run's own folder (instance and pid), the only one it deletes
        if (Directory.Exists(scratch))
        {
            Directory.Delete(scratch, recursive: true);
        }

        Directory.CreateDirectory(scratch);
        double total = 0, max = 0;
        try
        {
            using (var core = new LibretroCore())
            {
                RomFile.ApplyCoreOptions(core, game.System, game.CorePath);
                core.Load(game.CorePath, scratch);
                if (!RomFile.LoadInto(core, game.System, game.File, game.Rom))
                {
                    throw new InvalidOperationException($"retro_load_game failed for {game.Key}");
                }

                var window = 0.0;
                var windowMax = 0.0;
                for (var i = 1; i <= cycleFrames; i++)
                {
                    var t0 = Stopwatch.GetTimestamp();
                    core.Run();
                    var ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                    total += ms;
                    window += ms;
                    max = Math.Max(max, ms);
                    windowMax = Math.Max(windowMax, ms);
                    if (i % 600 == 0 || i == cycleFrames)
                    {
                        var n = i % 600 == 0 ? 600 : i % 600;
                        csv.Add(Row(clock, pass, game.Key, i, window / n, windowMax));
                        window = 0;
                        windowMax = 0;
                    }
                }
            }

            ForceCollect();
            csv.Add(Row(clock, pass, game.Key + "-unloaded", 0, 0, 0));
            return new SoakSample(game.Key, pass, PrivateMb(), total / Math.Max(1, cycleFrames));
        }
        finally
        {
            try
            {
                Directory.Delete(scratch, recursive: true);
            }
            catch (IOException)
            {
                // a core may still hold its scratch folder for a moment; the OS temp cleaner takes it later
            }
        }
    }

    public static int StartupCheck(string gamesDir, string outDir, string mgbaCore, string baselinePath, bool updateBaseline)
    {
        Directory.CreateDirectory(outDir);
        var lines = new List<string> { $"Tallgrass startup check (V114-9) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}", $"core: {mgbaCore}" };
        var csv = new List<string>();
        var baseline = ReadStartupBaseline(baselinePath);
        var games = FindGames(gamesDir, mgbaCore, lines);
        if (games.Count == 0)
        {
            lines.Add("FAIL no golden game was found to measure");
            return Finish(lines, csv, outDir, "startup", 1);
        }

        var fresh = new List<string>();
        var failed = 0;
        foreach (var game in games)
        {
            var (loadMs, memMb, detail) = MeasureStartup(game);
            lines.Add($"INFO {game.Key}: {detail}");
            fresh.Add($"{game.Key}|{loadMs:0}|{memMb:0}");
            var problem = baseline.TryGetValue(game.Key, out var b) ? StabilityJudge.CompareStartup(loadMs, memMb, b.LoadMs, b.MemMb) : null;
            if (problem is null)
            {
                lines.Add($"PASS {game.Key}: load {loadMs:0} ms, memory +{memMb:0} MB{(baseline.ContainsKey(game.Key) ? "" : " (no baseline yet)")}");
            }
            else
            {
                lines.Add($"FAIL {game.Key}: {problem}");
                failed++;
            }
        }

        if (updateBaseline && failed == 0)
        {
            File.WriteAllLines(baselinePath, ["# key|load ms (core load + game load + first frame)|memory MB added after 600 frames  (tools/startup-baseline.txt; regenerate with --startup-check ... --update-baseline)", .. fresh]);
            lines.Add($"baseline written: {baselinePath}");
        }

        return Finish(lines, csv, outDir, "startup", failed == 0 ? 0 : 1);
    }

    /// <summary>V200-27c: where a startup's memory goes. Private bytes (commit, what the limit judges) after each stage, as
    /// MB added over the "before" figure; working set beside it (resident pages only).</summary>
    internal static string StartupDetail(double coreLoaded, double gameLoaded, double firstFrame, double settled, double workingSetAdded, string coreFile) =>
        string.Create(CultureInfo.InvariantCulture,
            $"private MB added: core loaded +{coreLoaded:0}, game loaded +{gameLoaded:0}, first frame +{firstFrame:0}, after {GoldenBoot.Frames} frames +{settled:0} (judged); working set +{workingSetAdded:0}; core {coreFile}");

    private static (double LoadMs, double MemMb, string Detail) MeasureStartup((string Key, string File, byte[] Rom, GameSystem System, string CorePath) game)
    {
        ForceCollect();
        var before = PrivateMb();
        var beforeWs = WorkingSetMb();
        var beforeMap = MemoryMap.Snapshot();
        var scratch = TempScratch.ForRun("startup-" + game.Key); // V200 S0: this run's own folder
        if (Directory.Exists(scratch))
        {
            Directory.Delete(scratch, recursive: true);
        }

        Directory.CreateDirectory(scratch);
        try
        {
            var t0 = Stopwatch.GetTimestamp();
            using var core = new LibretroCore();
            RomFile.ApplyCoreOptions(core, game.System, game.CorePath);
            core.Load(game.CorePath, scratch);
            var coreLoaded = PrivateMb() - before;
            if (!RomFile.LoadInto(core, game.System, game.File, game.Rom))
            {
                throw new InvalidOperationException($"retro_load_game failed for {game.Key}");
            }

            var gameLoaded = PrivateMb() - before;
            core.Run();
            var loadMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            var firstFrame = PrivateMb() - before;
            for (var i = 1; i < GoldenBoot.Frames; i++)
            {
                core.Run();
            }

            var settled = PrivateMb() - before;
            var grown = MemoryMap.Describe(MemoryMap.Grown(beforeMap, MemoryMap.Snapshot(), 4), 4);
            return (loadMs, settled, StartupDetail(coreLoaded, gameLoaded, firstFrame, settled, WorkingSetMb() - beforeWs, Path.GetFileName(game.CorePath)) + "; " + grown);
        }
        finally
        {
            try
            {
                Directory.Delete(scratch, recursive: true);
            }
            catch (IOException)
            {
                // see CycleGame
            }
        }
    }

    private static List<(string Key, string File, byte[] Rom, GameSystem System, string CorePath)> FindGames(string gamesDir, string mgbaCore, List<string> lines)
    {
        var found = new List<(string, string, byte[], GameSystem, string)>();
        foreach (var (key, nameContains) in Games)
        {
            var file = Directory.Exists(gamesDir)
                ? Directory.EnumerateFiles(gamesDir, "*.zip").Order(StringComparer.Ordinal)
                    .FirstOrDefault(f => Path.GetFileName(f).Contains(nameContains, StringComparison.Ordinal))
                : null;
            var rom = file is null ? null : RomFile.Read(file);
            if (file is null || rom is null)
            {
                lines.Add($"SKIP {key}: no game with '{nameContains}' in {gamesDir}");
                continue;
            }

            var system = RomInfo.Identify(file).System;
            var core = system == GameSystem.NintendoDS ? Path.Combine(Path.GetDirectoryName(mgbaCore) ?? ".", SystemCores.DsCoreFileName()) : mgbaCore;
            if (!File.Exists(core))
            {
                lines.Add($"SKIP {key}: core not found: {core}");
                continue;
            }

            found.Add((key, file, rom, system, core));
        }

        return found;
    }

    private static Dictionary<string, (double LoadMs, double MemMb)> ReadStartupBaseline(string path)
    {
        var map = new Dictionary<string, (double, double)>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return map;
        }

        foreach (var line in File.ReadLines(path).Where(l => l.Length > 0 && l[0] != '#'))
        {
            var p = line.Split('|');
            if (p.Length == 3
                && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var ms)
                && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var mb))
            {
                map[p[0]] = (ms, mb);
            }
        }

        return map;
    }

    private static string Row(Stopwatch clock, int pass, string game, int frames, double avgMs, double maxMs)
    {
        using var p = Process.GetCurrentProcess();
        return string.Create(CultureInfo.InvariantCulture,
            $"{clock.Elapsed.TotalSeconds:0},{pass},{game},{frames},{Mb(p.WorkingSet64):0.0},{Mb(p.PrivateMemorySize64):0.0},{Mb(GC.GetTotalMemory(false)):0.0},{avgMs:0.000},{maxMs:0.000}");
    }

    private static double Mb(long bytes) => bytes / 1048576.0;

    private static double PrivateMb()
    {
        using var p = Process.GetCurrentProcess();
        return Mb(p.PrivateMemorySize64);
    }

    private static double WorkingSetMb()
    {
        using var p = Process.GetCurrentProcess();
        return Mb(p.WorkingSet64);
    }

    private static void ForceCollect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static int Finish(List<string> lines, List<string> csv, string outDir, string name, int rc)
    {
        lines.Add(rc == 0 ? "RESULT PASSED" : "RESULT FAILED");
        var text = string.Join('\n', lines) + "\n";
        File.WriteAllText(Path.Combine(outDir, name + ".txt"), text);
        if (csv.Count > 0)
        {
            File.WriteAllLines(Path.Combine(outDir, name + ".csv"), csv);
        }

        Console.Write(text);
        return rc;
    }
}
