using System.Globalization;
using System.Threading;
using Avalonia;
using Tallgrass.Core;
using Tallgrass.Platform.Windows;
using Velopack;

namespace Tallgrass.App;

internal static class Program
{
    // Task V1-15 finding 5: one window at a time. A named mutex is the single source of truth for "am I the first
    // instance"; a second launch just brings the first window to the front and exits without ever creating one.
    private const string SingleInstanceMutexName = "Local\\Tallgrass.App.SingleInstance";
    private const string MainWindowTitle = "Tallgrass";

    // Avalonia's designer/publish tooling looks for this exact method by reflection.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();

    [STAThread]
    private static int Main(string[] args)
    {
        // No console window (WinExe, task V1-10): the command-line verbs below still print to the parent console.
        WindowsShell.AttachParentConsole();

        // Velopack must run first: it handles the installer's own hook arguments (install, update, uninstall) and
        // exits before any UI starts. A no-op when the app is not an installed copy.
        VelopackApp.Build().Run();
        AppDiagnostics.Start(args);

        if (args.Length > 0 && args[0] == "--crash-test")
        {
            // Task V1-8 verification verb: raises an unhandled exception on a worker thread, so the real crash handler
            // (crash file + log line) runs exactly as it would for a real fault. Exits non-zero by design.
            var t = new Thread(() => throw new InvalidOperationException("forced test crash (--crash-test)"));
            t.Start();
            t.Join();
            return 0;
        }

        if (args.Length > 0 && args[0] == "--diagnostics")
        {
            // Task V1-8: prints what Settings -> Copy diagnostics would put on the clipboard.
            Console.Write(DiagnosticsReport.Build(LogPaths.DefaultFolder, AppDiagnostics.Facts(LibraryPaths.DefaultRoot, null, null), DateTimeOffset.Now));
            return 0;
        }

        if (args.Length > 0 && args[0] == "--frame-check")
        {
            // Task V115-QA6 (C6): `--frame-check <cards> [seconds] [result file]` opens the real window over a throwaway library of
            // that many games and prints a RESULT line; exit 0 only when the frame budget holds. Run via tools/win/frame-check.ps1.
            FrameCheck.Prepare(args.Length > 1 && int.TryParse(args[1], out var frameCards) ? frameCards : 40,
                args.Length > 2 && int.TryParse(args[2], out var frameSeconds) ? frameSeconds : 6,
                args.Length > 3 && !args[3].StartsWith("--", StringComparison.Ordinal) ? args[3] : null,
                reduceMotion: args.Contains("--reduce-motion"), walk: !args.Contains("--no-walk"),
                probe: Array.IndexOf(args, "--probe") is var probeAt and >= 0 && probeAt + 1 < args.Length ? args[probeAt + 1] : null,
                scene: FrameCheck.SceneArg(args)); // V200-18 B6: `--scene hero` times the tile-to-hero move
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        if (args.Length > 0 && args[0] == "--selftest")
        {
            var outDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "test-results");
            return RunSelfTest(outDir);
        }

        if (args.Length > 0 && args[0] == "--golden")
        {
            var outDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "test-results");
            var gamesDir = args.Length > 2 ? args[2] : Path.Combine(AppContext.BaseDirectory, "test-games");
            return RunGolden(outDir, gamesDir);
        }

        if (args.Length >= 3 && args[0] == "--3ds-info")
        {
            // Task V13-1 verification verb: title, product code, crypto state and icon of real 3DS dumps (zip or bare).
            return Run3dsInfo(args[1], args.Skip(2));
        }

        if (args.Length > 0 && args[0] == "--migrate-now")
        {
            // Task V1-7 verification verb: the same manifest upgrade the app runs at start, without a window.
            var r = LibraryMigrator.Migrate(LibraryPaths.DefaultRoot, "migrate-" + VelopackUpdateSource.CurrentVersion, App.LibraryMigrations);
            Console.WriteLine($"migration={r.Outcome} backup={r.BackupFolder} error={r.Error}");
            return r.Outcome is MigrationOutcome.RolledBack or MigrationOutcome.NewerThanSupported or MigrationOutcome.Unreadable ? 1 : 0;
        }

        if (args.Length > 0 && args[0] == "--add-files")
        {
            // Task V12-1 verification verb: the same import the "Add games" / "Add a ROM hack" buttons run, without a window.
            // `--add-files [--base <part of a game title>] <path>...`: --base answers the "which game?" question for IPS patches.
            var rest = args.Skip(1).ToList();
            string? basePart = null;
            if (rest.Count >= 2 && rest[0] == "--base")
            {
                basePart = rest[1];
                rest.RemoveRange(0, 2);
            }

            var summary = LibraryImportBatch.Run(LibraryPaths.DefaultRoot, rest, m => Console.Error.WriteLine(m),
                (_, fits) => basePart is null ? null : fits.FirstOrDefault(e => e.Title.Contains(basePart, StringComparison.OrdinalIgnoreCase)));
            Console.WriteLine(summary.Describe());
            return summary.PatchProblems.Count == 0 && summary.Failed == 0 ? 0 : 1;
        }

        if (args.Length >= 2 && args[0] == "--hack-health")
        {
            // Task V126-1 verification verb: the hack health check without a window. `--hack-health <rom or zip> [--boot [<player exe>]]`;
            // --boot also plays a scratch copy for 60 s (the original and its saves are never touched).
            var report = HackHealth.CheckFile(args[1]);
            if (args.Contains("--boot"))
            {
                var bootAt = Array.IndexOf(args, "--boot");
                var player = bootAt + 1 < args.Length ? args[bootAt + 1] : Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "Tallgrass.Player.exe" : "Tallgrass.Player");
                report = report.With(HackBootCheck.Run(args[1], player));
            }

            Console.Write(report.ToText());
            return report.Worst == HealthLevel.Problem ? 1 : 0;
        }

        if (args.Length > 0 && args[0] == "--milestones")
        {
            // Task V14-5 verification verb: the library tiles' milestone evaluation without a window. One line per game:
            // `<title> | <n> of 6 | <id>@<date>(<source>)...`, read from the save next to each game (or what play stored).
            foreach (var entry in new LibraryImporter(LibraryPaths.DefaultRoot).ReadManifest())
            {
                var state = MilestoneService.Refresh(LibraryPaths.DefaultRoot, entry.System, Path.Combine(LibraryPaths.DefaultRoot, entry.LibraryFileName), log: m => Console.Error.WriteLine(m));
                Console.WriteLine($"{entry.Title} | {MilestoneView.TileLine(state) ?? "none"} | {string.Join(" ", state.Unlocked.Select(u => $"{u.Id}({u.Source})"))}");
            }

            return 0;
        }

        if (args.Length > 0 && args[0] == "--journal")
        {
            // Task V15-1 verification verb: the journal's read model without a window (`--journal [library root]`). One line per
            // game, then the totals, streaks and the cross-game timeline.
            var journalRoot = args.Length > 1 ? args[1] : LibraryPaths.DefaultRoot;
            foreach (var line in JournalService.Describe(JournalService.Load(journalRoot, log: m => Console.Error.WriteLine(m))))
            {
                Console.WriteLine(line);
            }

            return 0;
        }

        if (args.Length > 0 && args[0] == "--journal-page")
        {
            // Task V15-2 verification verb: the Journal page's text without a window (`--journal-page [library root]`); the
            // window draws exactly these lines.
            var pageRoot = args.Length > 1 ? args[1] : LibraryPaths.DefaultRoot;
            var now = DateTimeOffset.Now;
            foreach (var line in JournalService.LoadPage(pageRoot, now, m => Console.Error.WriteLine(m)).Lines())
            {
                Console.WriteLine(line);
            }

            return 0;
        }

        if (args.Length > 0 && args[0] == "--vault-routes")
        {
            // Task V15-5: the Vault's move table, one line per generation pair.
            foreach (var route in VaultRoutes.Table)
            {
                Console.WriteLine(VaultRoutes.Line(route));
            }

            return 0;
        }

        if (args.Length > 0 && args[0] is "--vault-list" or "--vault-deposit" or "--vault-withdraw" or "--vault-move")
        {
            return VaultVerb(args);
        }

        if (args.Length > 0 && args[0] == "--living-dex")
        {
            return LivingDexVerb(args);
        }

        if (args.Length > 0 && args[0] is "--sync" or "--sync-folder" or "--sync-status" or "--sync-resolve")
        {
            return SyncVerb(args);
        }

        if (args.Length >= 3 && args[0] == "--journey-card")
        {
            // Task V15-3 verification verb: writes a game's journey card PNG without opening the window.
            // `--journey-card <part of the title> <output folder> [library root]`; prints the card's text lines, then the file path.
            var cardRoot = args.Length > 3 ? args[3] : LibraryPaths.DefaultRoot;
            var wanted = new LibraryImporter(cardRoot).ReadManifest()
                .FirstOrDefault(e => e.Title.Contains(args[1], StringComparison.OrdinalIgnoreCase));
            if (wanted is null)
            {
                Console.Error.WriteLine($"no game in the library has \"{args[1]}\" in its title");
                return 1;
            }

            BuildAvaloniaApp().SetupWithoutStarting();
            var cardNow = DateTimeOffset.Now;
            var (cardModel, _) = JourneyCard.ForEntry(cardRoot, wanted, cardNow, m => Console.Error.WriteLine(m));
            Console.WriteLine(cardModel.Title + " | " + cardModel.Subtitle);
            foreach (var (label, value) in cardModel.Stats)
            {
                Console.WriteLine($"  {label}: {value}");
            }

            Console.WriteLine("  party: " + (cardModel.Party.Count == 0 ? "none" : string.Join(", ", cardModel.Party.Select(p => $"{p.Name} Lv{p.Level}"))));
            Console.WriteLine("  milestones: " + string.Join("; ", cardModel.Milestones.Select(m => (m.Unlocked ? "[x] " : "[ ] ") + m.Text)));
            Console.WriteLine(JourneyCardRenderer.WriteCard(cardRoot, wanted, args[2], cardNow, m => Console.Error.WriteLine(m)));
            return 0;
        }

        if (args.Length >= 3 && args[0] == "--update-hack")
        {
            // Task V12-5 verification verb: the tile's "Update this hack..." without a window.
            // `--update-hack <part of the hack's title> <patch> [--carry]`: --carry answers "bring the save across?" with yes.
            var carry = args.Contains("--carry");
            if (FindHackTile(args[1]) is not { } hack)
            {
                return 1;
            }

            var r = HackUpdates.Update(LibraryPaths.DefaultRoot, hack, args[2], (_, _) => carry);
            Console.WriteLine($"status={r.Status} verdict={r.Verdict} carried={r.SaveCarried} title={r.Entry?.Title} file={r.Entry?.LibraryFileName} backup={r.BackupFolder}");
            Console.WriteLine(r.Message);
            return r.Status == HackUpdateStatus.Updated ? 0 : 1;
        }

        if (args.Length > 0 && args[0] == "--randomize")
        {
            // Task V12-6 verification verb: "Randomize a game" without a window. `--randomize` alone prints what the randomizer
            // folder holds (or what to supply); `--randomize <part of a game title> <part of a preset name>` runs it.
            var setup = RandomizerLauncher.Locate(RandomizerLauncher.DefaultFolder);
            Console.WriteLine($"folder={setup.Folder} jar={setup.JarPath} java={setup.JavaPath} presets={string.Join(", ", setup.Presets.Select(p => p.Name))}");
            if (!setup.Ready)
            {
                Console.WriteLine(setup.WhatToSupply);
                return 1;
            }

            if (args.Length < 3)
            {
                return 0;
            }

            var games = new LibraryImporter(LibraryPaths.DefaultRoot).ReadManifest()
                .Where(e => RandomizerLauncher.CanRandomize(e) && e.Title.Contains(args[1], StringComparison.OrdinalIgnoreCase)).ToList();
            var preset = setup.Presets.FirstOrDefault(p => p.Name.Contains(args[2], StringComparison.OrdinalIgnoreCase));
            if (games.Count != 1 || preset is null)
            {
                Console.WriteLine($"{games.Count} games match \"{args[1]}\"; preset \"{args[2]}\" {(preset is null ? "not found" : "found")}");
                return 1;
            }

            var r = RandomizerLauncher.Randomize(LibraryPaths.DefaultRoot, games[0], preset, setup);
            Console.WriteLine($"status={r.Status} title={r.Entry?.Title} file={r.Entry?.LibraryFileName}");
            Console.WriteLine(r.Message);
            return r.Status == RandomizeStatus.Randomized ? 0 : 1;
        }

        if (args.Length >= 2 && args[0] == "--rollback-hack")
        {
            // Task V12-5 verification verb: the tile's "Roll back to ..." without a window.
            if (FindHackTile(args[1]) is not { } hack)
            {
                return 1;
            }

            var r = HackUpdates.RollBack(LibraryPaths.DefaultRoot, hack);
            Console.WriteLine($"status={r.Status} restored={r.Restored?.Title} kept={r.KeptFolder}");
            Console.WriteLine(r.Message);
            return r.Status == RollBackStatus.RolledBack ? 0 : 1;
        }

        if (args.Length > 0 && args[0] == "--update-now")
        {
            return RunUpdateNow();
        }

        // The one-shot verbs above never open a window, so they run freely alongside a real instance. Only the
        // GUI launch itself is guarded: a second one just activates the first instance's window and exits.
        // TALLGRASS_INSTANCE (V116-1, real-window checks): a separate guard name so a scripted check copy can run beside the person's own window.
        var instanceSuffix = Environment.GetEnvironmentVariable("TALLGRASS_INSTANCE");
        using var singleInstance = new Mutex(initiallyOwned: true, SingleInstanceName(instanceSuffix), out var isFirstInstance);
        if (!isFirstInstance)
        {
            if (!ActivatesTheFirstWindow(instanceSuffix))
            {
                AppDiagnostics.Log.Info("another Tallgrass window of this instance is already open; exiting without activating any window");
                return 0;
            }

            AppDiagnostics.Log.Info("another Tallgrass window is already open; activating it instead of starting a second one");
            WindowsShell.ActivateWindow(MainWindowTitle);
            return 0;
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>The single-instance guard's name: one for Ryan's own window, a separate one per TALLGRASS_INSTANCE (V116-1).</summary>
    internal static string SingleInstanceName(string? instance) =>
        string.IsNullOrWhiteSpace(instance) ? SingleInstanceMutexName : SingleInstanceMutexName + "." + instance.Trim();

    /// <summary>V200 S0 step 8: only a bare second launch (Ryan's double-click) activates the open window. A copy with TALLGRASS_INSTANCE
    /// set (a check or track run) exits without activating anything: activation finds a window by title, which may be Ryan's.</summary>
    internal static bool ActivatesTheFirstWindow(string? instance) => string.IsNullOrWhiteSpace(instance);

    /// <summary>The one hack tile on the shelves whose title contains <paramref name="titlePart"/> (versions kept for roll back
    /// are not tiles); prints why when there is none or several.</summary>
    private static LibraryEntry? FindHackTile(string titlePart)
    {
        var tiles = HackUpdates.Current(new LibraryImporter(LibraryPaths.DefaultRoot).ReadManifest())
            .Where(e => e.IsHack && e.Title.Contains(titlePart, StringComparison.OrdinalIgnoreCase)).ToList();
        if (tiles.Count != 1)
        {
            Console.WriteLine($"{tiles.Count} hack tiles match \"{titlePart}\"{(tiles.Count > 1 ? ": " + string.Join(", ", tiles.Select(t => t.Title)) : "")}");
            return null;
        }

        return tiles[0];
    }

    /// <summary>Task V15-7 verb: the Living Dex page's text without a window. `--living-dex [shiny] [legal] [missing] [gen1..gen5|national]
    /// [library root]`: one summary line per generation, then the rows of the named scope. Reads saves and the Vault only.</summary>
    private static int LivingDexVerb(string[] args)
    {
        var rest = args.Skip(1).ToList();
        bool Take(string flag) => rest.RemoveAll(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase)) > 0;
        var shiny = Take("shiny");
        var legal = Take("legal");
        var missing = Take("missing");
        var scopeText = rest.FirstOrDefault(a => a.Equals("national", StringComparison.OrdinalIgnoreCase)
            || (a.StartsWith("gen", StringComparison.OrdinalIgnoreCase) && a.Length == 4 && char.IsAsciiDigit(a[3])));
        if (scopeText is not null)
        {
            rest.Remove(scopeText);
        }

        var root = rest.Count > 0 ? rest[0] : LibraryPaths.DefaultRoot;
        var input = LivingDexService.Load(root, LivingDexService.Games(root, new LibraryImporter(root).ReadManifest()),
            log: m => Console.Error.WriteLine(m));
        var reports = LivingDex.Build(input, shiny, legal);
        var scope = scopeText is null ? null : LivingDex.Pick(reports, scopeText);
        foreach (var line in LivingDex.Lines(reports, scope, missing))
        {
            Console.WriteLine(line);
        }

        return 0;
    }

    /// <summary>Task V15-8 save sync verbs (the Save sync window's actions without a window): `--sync-folder &lt;folder|off&gt; [library root]`,
    /// `--sync [library root]`, `--sync-status [library root]`, `--sync-resolve &lt;file&gt; &lt;mine|theirs&gt; [library root]`. Refuses while a
    /// Tallgrass.Player from this install runs, like the window.</summary>
    private static int SyncVerb(string[] args)
    {
        string RootAt(int i) => args.Length > i ? args[i] : LibraryPaths.DefaultRoot;
        var now = DateTimeOffset.Now;
        SaveSyncResult? result = null;
        string root;
        switch (args[0])
        {
            case "--sync-folder" when args.Length >= 2:
                root = RootAt(2);
                if (SaveSync.SetFolder(root, args[1].Equals("off", StringComparison.OrdinalIgnoreCase) ? null : args[1]) is { } why)
                {
                    Console.WriteLine("refused: " + why);
                    return 1;
                }

                break;
            case "--sync":
                root = RootAt(1);
                result = SaveSync.Run(root, PlayerProcessCheck.AnyPlayerRunningFromInstall, now);
                break;
            case "--sync-resolve" when args.Length >= 3 && args[2] is "mine" or "theirs":
                root = RootAt(3);
                result = SaveSync.Resolve(root, args[1], args[2] == "mine", PlayerProcessCheck.AnyPlayerRunningFromInstall, now);
                break;
            case "--sync-status":
                root = RootAt(1);
                break;
            default:
                Console.Error.WriteLine("usage: --sync-folder <folder|off> | --sync | --sync-status | --sync-resolve <file> <mine|theirs>, each then [library root]");
                return 2;
        }

        if (result is not null)
        {
            Console.WriteLine($"status={result.Status} sent={result.Sent.Count} in={result.BroughtIn.Count} conflicts={result.NewConflicts.Count} backup={result.BackupFolder}");
            Console.WriteLine(result.Message);
            foreach (var rel in result.Sent)
            {
                Console.WriteLine("  sent " + rel);
            }

            foreach (var rel in result.BroughtIn)
            {
                Console.WriteLine("  in " + rel);
            }
        }

        var state = new SaveSyncStore(root).Read();
        foreach (var line in SaveSyncPage.Lines(state).Concat(state.Conflicts.Select(SaveSyncPage.ConflictLine)))
        {
            Console.WriteLine(line);
        }

        return result is null || result.Status is SaveSyncStatus.Synced ? 0 : 1;
    }

    /// <summary>Task V15-4 Vault verbs (box and slot numbers are 1-based here, as the games show them):
    /// `--vault-list [library root]`, `--vault-deposit &lt;title part&gt; &lt;party|box&gt; &lt;slot&gt; [library root]`,
    /// `--vault-withdraw &lt;vault id&gt; &lt;title part&gt; [&lt;box&gt; &lt;slot&gt;] [library root]` (no box: the first free slot).
    /// Exit 0 = done, 1 = refused or failed (the reason is printed; the save is unchanged).</summary>
    private static int VaultVerb(string[] args)
    {
        void Log(string m) => Console.Error.WriteLine(m);
        static bool Number(string s, out int n) => int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > 0;
        if (args[0] == "--vault-list")
        {
            var listRoot = args.Length > 1 ? args[1] : LibraryPaths.DefaultRoot;
            var entries = VaultService.List(listRoot, Log);
            foreach (var e in entries)
            {
                Console.WriteLine(VaultService.Line(e));
            }

            Console.WriteLine($"vault: {entries.Count} Pokemon");
            return 0;
        }

        VaultMoveResult result;
        if (args[0] == "--vault-move")
        {
            // Task V15-6: what a drag from one game's box to another's does in the Vault window.
            var fromParty = args.Length > 3 && args[2].Equals("party", StringComparison.OrdinalIgnoreCase);
            if (args.Length < 5 || !(fromParty || Number(args[2], out _)) || !Number(args[3], out var fromSlot))
            {
                Console.WriteLine("usage: --vault-move <from title part> <party|box> <slot> <to title part> [<box> <slot>] [library root]");
                return 1;
            }

            var toPlaced = args.Length > 6 && Number(args[5], out _) && Number(args[6], out _);
            var moveRoot = args.Length > (toPlaced ? 7 : 5) ? args[toPlaced ? 7 : 5] : LibraryPaths.DefaultRoot;
            if (FindGame(moveRoot, args[1]) is not { } fromRom || FindGame(moveRoot, args[4]) is not { } toRom)
            {
                return 1;
            }

            int? toBox = toPlaced ? int.Parse(args[5], CultureInfo.InvariantCulture) - 1 : null;
            int? toSlot = toPlaced ? int.Parse(args[6], CultureInfo.InvariantCulture) - 1 : null;
            result = VaultService.Transfer(moveRoot, fromRom, fromParty ? VaultService.Party : int.Parse(args[2], CultureInfo.InvariantCulture) - 1,
                fromSlot - 1, toRom, toBox, toSlot, DateTimeOffset.Now, log: Log);
        }
        else if (args[0] == "--vault-deposit")
        {
            var party = args.Length > 3 && args[2].Equals("party", StringComparison.OrdinalIgnoreCase);
            if (args.Length < 4 || !(party || Number(args[2], out _)) || !Number(args[3], out var slot))
            {
                Console.WriteLine("usage: --vault-deposit <title part> <party|box> <slot> [library root]");
                return 1;
            }

            var root = args.Length > 4 ? args[4] : LibraryPaths.DefaultRoot;
            if (FindGame(root, args[1]) is not { } rom)
            {
                return 1;
            }

            var box = party ? VaultService.Party : int.Parse(args[2], CultureInfo.InvariantCulture) - 1;
            result = VaultService.Deposit(root, rom, box, slot - 1, DateTimeOffset.Now, log: Log);
        }
        else
        {
            if (args.Length < 3)
            {
                Console.WriteLine("usage: --vault-withdraw <vault id> <title part> [<box> <slot>] [library root]");
                return 1;
            }

            var placed = args.Length > 4 && Number(args[3], out _) && Number(args[4], out _);
            var rest = placed ? 5 : 3;
            var root = args.Length > rest ? args[rest] : LibraryPaths.DefaultRoot;
            if (FindGame(root, args[2]) is not { } rom)
            {
                return 1;
            }

            int? box = placed ? int.Parse(args[3], CultureInfo.InvariantCulture) - 1 : null;
            int? slot = placed ? int.Parse(args[4], CultureInfo.InvariantCulture) - 1 : null;
            result = VaultService.Withdraw(root, args[1], rom, box, slot, log: Log);
        }

        Console.WriteLine((result.Ok ? "ok: " : "refused: ") + result.Message + (result.Backup is null ? "" : $" (save backed up first: {result.Backup})"));
        if (result.Entry is { } moved)
        {
            Console.WriteLine(VaultService.Line(moved));
        }

        return result.Ok ? 0 : 1;
    }

    /// <summary>The ROM path of the one library game whose title contains <paramref name="titlePart"/> (an exact title wins);
    /// prints why when there is none or several.</summary>
    private static string? FindGame(string libraryRoot, string titlePart)
    {
        var games = new LibraryImporter(libraryRoot).ReadManifest().Where(e => e.Title.Contains(titlePart, StringComparison.OrdinalIgnoreCase)).ToList();
        var exact = games.Where(e => e.Title.Equals(titlePart, StringComparison.OrdinalIgnoreCase)).ToList();
        var pick = exact.Count == 1 ? exact : games;
        if (pick.Count != 1)
        {
            Console.WriteLine($"{pick.Count} games match \"{titlePart}\"{(pick.Count > 1 ? ": " + string.Join(", ", pick.Select(g => g.Title)) : "")}");
            return null;
        }

        return Path.Combine(libraryRoot, pick[0].LibraryFileName);
    }

    // Task V1-6 verification/diagnostic verb: the same check -> download -> apply-on-exit flow the app runs on launch,
    // without a window. Prints the outcome; exit 0 = up to date or update queued (applies right after this process
    // exits), 1 = failed or not an installed copy.
    private static int RunUpdateNow()
    {
        var feed = VelopackUpdateSource.DefaultFeed();
        var source = new VelopackUpdateSource(feed);
        Console.WriteLine($"installed={source.IsInstalled} feed={feed}");
        if (!source.IsInstalled)
        {
            return 1;
        }

        var updater = new UpdateCoordinator(source, VelopackUpdateSource.IsPlayerRunning, VelopackUpdateSource.BackupLibrary);
        updater.CheckAndDownloadAsync().GetAwaiter().GetResult();
        Console.WriteLine($"state={updater.State} version={updater.Update?.Version} error={updater.Error}");
        if (updater.State == UpdateState.Ready)
        {
            Console.WriteLine($"apply-queued={updater.ApplyOnExit()}");
        }

        return updater.State == UpdateState.Failed ? 1 : 0;
    }

    private static int RunSelfTest(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var t = new SelfTest();
        t.Check("runtime", () => ".NET " + Environment.Version);
        t.Check("hardware", () => HardwareInfo.Describe().Split('\n')[0].Trim());
        t.Check("write-access", () =>
        {
            var probe = Path.Combine(outDir, ".probe");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return outDir;
        });

        File.WriteAllText(Path.Combine(outDir, "hardware.txt"), HardwareInfo.Describe());
        var report = t.Render(DateTimeOffset.Now);
        File.WriteAllText(Path.Combine(outDir, "latest.txt"), report);
        Console.Write(report);
        return t.Failed == 0 ? 0 : 1;
    }

    private static int Run3dsInfo(string outDir, IEnumerable<string> files)
    {
        Directory.CreateDirectory(outDir);
        var failed = 0;
        // A folder argument expands to its zip/3ds files, of which only the ones that identify as 3DS are reported.
        var candidates = files.SelectMany(p => Directory.Exists(p)
            ? Directory.EnumerateFiles(p).Where(f => f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".3ds", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase).Select(f => (Path: f, Filter: true))
            : [(Path: p, Filter: false)]);
        foreach (var (file, filter) in candidates)
        {
            var info = RomInfo.Identify(file);
            if (filter && info.System != GameSystem.Nintendo3DS)
            {
                continue;
            }

            var crypto = ThreeDsCrypto.Inspect(file);
            var smdh = ThreeDsTitle.LocateSmdh(file);
            var icon = SmdhInfo.ReadLargeIconRgb(smdh);
            var png = "";
            if (icon is not null)
            {
                png = Path.Combine(outDir, Path.GetFileNameWithoutExtension(file) + ".png");
                File.WriteAllBytes(png, IconCoverCompositor.ComposeToPng(icon, SmdhInfo.LargeIconSize, SmdhInfo.LargeIconSize));
            }

            var ok = info.System == GameSystem.Nintendo3DS && info.Title.Length > 0 && icon is not null;
            failed += ok ? 0 : 1;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{(ok ? "OK" : "FAIL")} {Path.GetFileName(file)}: {info.System} '{info.Title}' {crypto.ProductCode} {crypto.ProgramId:X16} crypto={crypto.State} smdh={smdh.Length}B icon={png}"));
        }

        return failed == 0 ? 0 : 1;
    }

    // Golden regression suite, identify half: identifies every supplied game. The boot half (600 frames, frame hash
    // and audio count against tools/golden-baseline.txt) is Tallgrass.Player --golden-boot, run by run-selftest.cmd.
    private static int RunGolden(string outDir, string gamesDir)
    {
        Directory.CreateDirectory(outDir);
        var t = new SelfTest();
        if (Directory.Exists(gamesDir))
        {
            foreach (var file in Directory.EnumerateFiles(gamesDir).Where(f => !f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".sav", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
            {
                t.Check("identify " + Path.GetFileName(file), () =>
                {
                    var info = RomInfo.Identify(file);
                    var crypto = "";
                    if (info.System == GameSystem.Nintendo3DS)
                    {
                        var c = ThreeDsCrypto.Inspect(file);
                        crypto = string.Create(CultureInfo.InvariantCulture, $" [{c.ProductCode} {c.ProgramId:X16} crypto={c.State}{(c.SeedCrypto ? "+seed" : "")}]");
                    }

                    return info.System == GameSystem.Unknown
                        ? throw new InvalidDataException("not recognised")
                        : string.Create(CultureInfo.InvariantCulture, $"{info.System} '{info.Title}' {info.GameCode} ({info.SourceName}){crypto}");
                });
            }
        }

        var report = t.Render(DateTimeOffset.Now);
        File.WriteAllText(Path.Combine(outDir, "golden.txt"), report);
        Console.Write(report);
        return t.Failed == 0 ? 0 : 1;
    }
}
