using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V1-8: rotating log, crash file, diagnostics text, friendly migration message.</summary>
public sealed class DiagnosticsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tallgrass-diag-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void LogRotatesAtTheSizeLimitAndKeepsOnlyTheNewestFiles()
    {
        var log = new DiagnosticsLog(_dir, "app", maxBytes: 300, keep: 2);
        for (var i = 0; i < 40; i++)
        {
            log.Info("line " + i + " " + new string('x', 40));
        }

        var names = Directory.EnumerateFiles(_dir).Select(f => Path.GetFileName(f)!).Order().ToArray();
        Assert.Equal(["app.1.log", "app.2.log", "app.log"], names);
        Assert.Contains("line 39", File.ReadAllText(Path.Combine(_dir, "app.log")));
        Assert.DoesNotContain("line 0 ", File.ReadAllText(Path.Combine(_dir, "app.2.log")));
    }

    [Fact]
    public void LogLineCarriesTimestampLevelAndProcessName()
    {
        var log = new DiagnosticsLog(_dir, "player");
        log.Warn("careful");
        var line = File.ReadAllLines(log.CurrentPath).Single();
        Assert.Matches(@"^\d{4}-\d\d-\d\dT[\d:.]+Z \[WARN\] player: careful$", line);
    }

    [Fact]
    public void LoggingToAnUnwritableFolderNeverThrows()
    {
        var blocker = Path.Combine(_dir, "file-not-folder");
        File.WriteAllText(blocker, "x");
        new DiagnosticsLog(Path.Combine(blocker, "sub"), "app").Info("nowhere to go");
    }

    [Fact]
    public void TailMergesAppAndPlayerLogsByTimeAndKeepsStackTracesWithTheirEntry()
    {
        File.WriteAllText(Path.Combine(_dir, "app.log"),
            "2026-09-28T10:00:00.0000000Z [INFO] app: a1\n2026-09-28T10:00:02.0000000Z [ERROR] app: a2\n   at Foo()\n");
        File.WriteAllText(Path.Combine(_dir, "player.log"),
            "2026-09-28T10:00:01.0000000Z [INFO] player: p1\n2026-09-28T10:00:03.0000000Z [INFO] player: p2\n");

        var all = DiagnosticsLog.Tail(_dir, 100);
        Assert.Equal(["a1", "p1", "a2", "   at Foo()", "p2"], all.Select(l => l.Contains(": ") ? l[(l.LastIndexOf(": ", StringComparison.Ordinal) + 2)..] : l).ToArray());

        var last2 = DiagnosticsLog.Tail(_dir, 2);
        Assert.Equal(2, last2.Count);
        Assert.EndsWith("p2", last2[1]);
    }

    [Fact]
    public void TailOfAMissingFolderIsEmpty() => Assert.Empty(DiagnosticsLog.Tail(Path.Combine(_dir, "nope"), 200));

    [Fact]
    public void ForcedExceptionProducesACrashFileAndTheDiagnosticsTextShowsIt()
    {
        var log = new DiagnosticsLog(_dir, "app");
        log.Info("before the crash");
        var crash = CrashReporter.Write(_dir, "app", new InvalidOperationException("forced"), "1.0.0-test");

        Assert.NotNull(crash);
        var text = File.ReadAllText(crash!);
        Assert.Contains("InvalidOperationException: forced", text);
        Assert.Contains("Version: 1.0.0-test", text);
        Assert.Equal(crash, CrashReporter.Latest(_dir));

        var report = DiagnosticsReport.Build(_dir, [new("App version", "1.0.0-test")], DateTimeOffset.UnixEpoch);
        Assert.Contains("App version: 1.0.0-test", report);
        Assert.Contains("OS: ", report);
        Assert.Contains("Latest crash: " + Path.GetFileName(crash), report);
        Assert.Contains("InvalidOperationException: forced", report);
        Assert.Contains("before the crash", report);
    }

    [Fact]
    public void ExceptionCaughtInANativeCallbackLeavesOneCrashFilePerPlaceAndKeepsGoing()
    {
        var log = new DiagnosticsLog(_dir, "player");
        CrashReporter.Install(_dir, "player", "1.0.0-test", log);

        var first = CrashReporter.Caught("sdl audio pull", new InvalidOperationException("boom"));
        Assert.NotNull(first);
        var text = File.ReadAllText(first!);
        Assert.Contains("exception in native callback: sdl audio pull", text);
        Assert.Contains("InvalidOperationException: boom", text);
        Assert.Contains("exception in native callback sdl audio pull", File.ReadAllText(log.CurrentPath));

        // The same place again is not written twice (an audio callback fires hundreds of times a second).
        Assert.Null(CrashReporter.Caught("sdl audio pull", new InvalidOperationException("boom again")));
        Assert.Single(Directory.EnumerateFiles(_dir, "crash-*.txt"));

        // A different place gets its own report.
        Assert.NotNull(CrashReporter.Caught("libretro video refresh", new InvalidOperationException("other")));
    }

    [Fact]
    public void OnlyTheNewestTenCrashFilesAreKept()
    {
        for (var i = 0; i < 12; i++)
        {
            File.WriteAllText(Path.Combine(_dir, $"crash-20260101-0000{i:00}-app.txt"), "old");
        }

        CrashReporter.Write(_dir, "app", new InvalidOperationException("new"), "v");
        Assert.Equal(10, Directory.EnumerateFiles(_dir, "crash-*.txt").Count());
    }

    [Fact]
    public void ReportWithNoCrashSaysNoneAndLimitsTheLogToTwoHundredLines()
    {
        File.WriteAllLines(Path.Combine(_dir, "app.log"), Enumerable.Range(0, 300).Select(i => $"2026-09-28T10:00:00.{i:0000000}Z [INFO] app: n{i}"));
        var report = DiagnosticsReport.Build(_dir, [], DateTimeOffset.UnixEpoch);
        Assert.Contains("Latest crash: none", report);
        Assert.Contains("app: n299", report);
        Assert.Contains("app: n100", report);
        Assert.DoesNotContain("app: n99", report);
    }

    [Fact]
    public void ReportListsAllSixCoresWithTheirPinnedCommitOrTheOldTextWhenUnpinned()
    {
        // V200-22: an install folder with the six cores (not real cores, so the pin's own version stands in) and a pins file
        // that knows four of them; the other two keep the old text.
        var app = Directory.CreateDirectory(Path.Combine(_dir, "install")).FullName;
        var cores = Directory.CreateDirectory(Path.Combine(app, "cores")).FullName;
        foreach (var (_, file) in CorePins.Shipped)
        {
            File.WriteAllBytes(Path.Combine(cores, file), [1, 2, 3, 4]);
        }

        static string Pin(string name, string file, string version) =>
            $$"""{ "name": "{{name}}", "file": "{{file}}", "commit": "5819380c2ffb0900219d700a382ee68c464ebb99", "version": "{{version}}", "built": "2026-09-30" }""";
        File.WriteAllText(Path.Combine(cores, CorePins.FileName),
            $"{{ \"cores\": [ {Pin("mGBA", "mgba_libretro.dll", "0.11-212-7a12d6d")}, {Pin("melonDS DS", "melondsds_libretro.dll", "1.4.0")}, " +
            $"{Pin("gpSP", "gpsp_libretro.dll", "v1.1.0-5819380")}, {Pin("Gambatte", "gambatte_libretro.dll", "v0.5.0-netlink d9d6cd0")} ] }}");

        var facts = CorePins.Facts(app);
        Assert.Equal(["Core (mGBA)", "Core (melonDS DS)", "Core (Azahar)", "Core (gpSP)", "Core (SameBoy)", "Core (Gambatte)"], facts.Select(f => f.Key).ToArray());

        var report = DiagnosticsReport.Build(_dir, facts, DateTimeOffset.UnixEpoch);
        Assert.Contains("Core (mGBA): mGBA 0.11-212-7a12d6d, commit 5819380c2ffb, built 2026-09-30", report);
        Assert.Contains("Core (gpSP): gpSP v1.1.0-5819380, commit 5819380c2ffb, built 2026-09-30", report);
        Assert.Contains("Core (Azahar): version unknown (azahar_libretro.dll, 4 bytes)", report);
        Assert.Contains("Core (SameBoy): version unknown (sameboy_libretro.dll, 4 bytes)", report);
        Assert.Contains("Core (Gambatte): Gambatte v0.5.0-netlink d9d6cd0, commit 5819380c2ffb, built 2026-09-30", report);
        Assert.Equal(6, report.Split('\n').Count(l => l.StartsWith("Core (", StringComparison.Ordinal)));
    }

    [Fact]
    public void MigrationOutcomesHaveFriendlyMessages()
    {
        Assert.Null(DiagnosticsReport.DescribeMigration(null));
        Assert.Null(DiagnosticsReport.DescribeMigration(new MigrationResult(MigrationOutcome.UpToDate, null, null)));
        Assert.Contains("upgraded", DiagnosticsReport.DescribeMigration(new MigrationResult(MigrationOutcome.Migrated, "b", null))!);
        Assert.Contains("newer version of Tallgrass", DiagnosticsReport.DescribeMigration(new MigrationResult(MigrationOutcome.NewerThanSupported, null, "x"))!);
        Assert.Contains("left exactly as it was", DiagnosticsReport.DescribeMigration(new MigrationResult(MigrationOutcome.RolledBack, "b", "disk full"))!);
    }
}
