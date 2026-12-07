using System.Globalization;
using System.IO.Compression;
using System.Net;
using Tallgrass.Core;
using Tallgrass.Player.Libretro;
using Tallgrass.Player.Sdl;

namespace Tallgrass.Player;

internal static class Program
{
    /// <summary>This build's version ("2.0.0"), without the commit; V200-24 also writes it into each state's stamp.</summary>
    internal static string AppVersion { get; } = (typeof(Program).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
        .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "0.0.0").Split('+')[0];

    /// <summary>The --show-errors box for a failed --play run. V200-27 decision 10: a failed DS safety copy shows exactly
    /// <see cref="DsSaveMigration.FailedText"/>; every other failure keeps its text and the diagnostics hint.</summary>
    internal static (string Title, string Body) PlayErrorBox(string lastResult) =>
        ("Tallgrass could not start this game", lastResult == "FAILED: " + DsSaveMigration.FailedText
            ? DsSaveMigration.FailedText
            : lastResult + "\n\nDetails are in the Tallgrass log folder (Settings > Copy diagnostics).");

    private static int Main(string[] args)
    {
        // No console window (WinExe, task V1-10): command-line verbs still print to the parent console.
        WindowsShell.AttachParentConsole();
        // Task V1-8: player.log in the shared log folder plus the crash handler (crash file on any unhandled exception).
        var log = new DiagnosticsLog(LogPaths.DefaultFolder, "player");
        var version = AppVersion;
        CrashReporter.Install(LogPaths.DefaultFolder, "player", version, log);
        if (IsUnattended(args))
        {
            WindowsShell.SuppressErrorBoxes();
        }

        log.Info($"start version={version} args={string.Join(' ', args)}");

        if (args.Length > 0 && args[0] == "--crash-test")
        {
            // Task V1-8 verification verb: an unhandled exception on a worker thread, to prove the Player's crash file.
            var t = new Thread(() => throw new InvalidOperationException("forced test crash (--crash-test)"));
            t.Start();
            t.Join();
            return 0;
        }

        // Task V200-27: --ds-core legacy|melondsds picks the DS core for this run only (link windows use it).
        if (Array.IndexOf(args, "--ds-core") is var dsCoreIndex && dsCoreIndex >= 0 && dsCoreIndex + 1 < args.Length)
        {
            Environment.SetEnvironmentVariable(SystemCores.DsCoreVariable, args[dsCoreIndex + 1]);
            args = [.. args[..dsCoreIndex], .. args[(dsCoreIndex + 2)..]]; // never read as a positional argument by a verb
        }

        var repoRoot = FindRepoRoot() ?? Environment.CurrentDirectory;
        // Installed copy: the cores ship in a cores folder next to the exe (task V1-6). Dev checkout: repo-root cores.
        var installedCore = Path.Combine(AppContext.BaseDirectory, "cores", "mgba_libretro.dll");
        var defaultCore = File.Exists(installedCore) ? installedCore : Path.Combine(repoRoot, "cores", "mgba_libretro.dll");
        var defaultRom = FirstGbZip(Path.Combine(repoRoot, "test-games"));
        // Reports and logs never land in the working directory (V1-11): a dev checkout keeps test-results, anything else uses the log folder.
        var defaultOut = FindRepoRoot() is null ? LogPaths.DefaultFolder : Path.Combine(repoRoot, "test-results");
        // Task D1-2: the core that plays a game's system (melonDS for DS, mGBA for GB/GBC/GBA), same two folders.
        string CoreFor(string? rom) => rom is null ? defaultCore
            : SystemCores.ResolveCorePath(RomInfo.Identify(rom).System, Path.Combine(AppContext.BaseDirectory, "cores"), Path.Combine(repoRoot, "cores"))
              ?? defaultCore;

        if (args.Length > 0 && args[0] == "--apply-patch")
        {
            // Task RH-1: --apply-patch <patch> <base> <out>. IPS/UPS/BPS via Tallgrass.Core.RomPatcher; a base that
            // does not match the patch's own source CRC32/size is refused (exit 2), never forced.
            return HandleApplyPatch(args);
        }

        if (args.Length > 0 && args[0] == "--golden-boot")
        {
            // Task V1-5: --golden-boot [gamesDir] [outDir] [core] [--update-baseline]; boots Red, Gold, Emerald for 600
            // frames and compares frame hash + audio count with tools/golden-baseline.txt. Exit 1 on any failure.
            var positional = args.Skip(1).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
            return GoldenBoot.Run(
                positional.Length > 0 ? positional[0] : Path.Combine(repoRoot, "test-games"),
                positional.Length > 1 ? positional[1] : defaultOut,
                positional.Length > 2 ? positional[2] : defaultCore,
                Path.Combine(repoRoot, "tools", "golden-baseline.txt"),
                args.Contains("--update-baseline"));
        }

        if (args.Length > 0 && (args[0] == "--soak" || args[0] == "--startup-check"))
        {
            // Task V114-9: --soak [gamesDir] [outDir] [core] [--seconds N] [--cycle-frames N] [--max-growth-mb N]
            // and --startup-check [gamesDir] [outDir] [core] [--update-baseline]; see Stability.cs.
            int Opt(string name, int fallback) => args.SkipWhile(a => a != name).Skip(1).Select(a => int.TryParse(a, CultureInfo.InvariantCulture, out var v) ? v : fallback).FirstOrDefault(fallback);
            var rest = new List<string>();
            for (var i = 1; i < args.Length; i++)
            {
                if (args[i].StartsWith("--", StringComparison.Ordinal))
                {
                    i += args[i] == "--update-baseline" ? 0 : 1;
                }
                else
                {
                    rest.Add(args[i]);
                }
            }

            var games = rest.Count > 0 ? rest[0] : Path.Combine(repoRoot, "test-games");
            var outDir = rest.Count > 1 ? rest[1] : defaultOut;
            var core = rest.Count > 2 ? rest[2] : defaultCore;
            return args[0] == "--soak"
                ? Stability.Soak(games, outDir, core, Opt("--seconds", Stability.DefaultSeconds), Opt("--cycle-frames", Stability.DefaultCycleFrames), Opt("--max-growth-mb", (int)Stability.DefaultMaxGrowthMb))
                : Stability.StartupCheck(games, outDir, core, Path.Combine(repoRoot, "tools", "startup-baseline.txt"), args.Contains("--update-baseline"));
        }

        if (args.Length == 2 && args[0] == "--patch-info")
        {
            // Task RH-1: format plus the source/target size and CRC32 a UPS/BPS patch demands (IPS carries none).
            return RunPatchInfo(args[1]);
        }

        if (args.Length == 2 && args[0] == "--hash")
        {
            // Task RH-1: size, CRC32 and SHA-1 of a ROM file, or of the largest entry inside a .zip.
            return RunHash(args[1]);
        }

        if (args.Length == 2 && args[0] == "--save-summary")
        {
            // Task V200-27: save type, checksums and play time PKHeX reads in a save file (v200-27-save-check.ps1).
            return RunSaveSummary(args[1]);
        }

        if (args.Length == 2 && args[0] == "--recording-info")
        {
            // Task V133-3: reads a .tgin input recording back and prints its header and size (checks; V133-4 replays it).
            return RunRecordingInfo(args[1]);
        }

        if (args.Length > 0 && args[0] == "--spike-a")
        {
            var corePath = args.Length > 1 ? args[1] : defaultCore;
            var romZip = args.Length > 2 ? args[2] : defaultRom;
            var outDir = args.Length > 3 ? args[3] : defaultOut;
            return RunSpikeA(corePath, romZip, outDir);
        }

        if (args.Length > 0 && args[0] == "--spike-b")
        {
            // Spike B (0.5): drive a new game to its first in-game save with tools/spike-b-input.txt, dump the
            // battery SRAM as a .sav, then read it back with PKHeX.Core.
            var outDir = args.Length > 1 ? args[1] : defaultOut;
            var script = File.ReadAllText(Path.Combine(repoRoot, "tools", "spike-b-input.txt"));
            var rc = RunDebugScript(script, defaultCore, defaultRom, Path.Combine(outDir, "spike-b"));
            return rc != 0 ? rc : RunSpikeB(Path.Combine(outDir, "spike-b", "red-scripted.sav"), defaultRom, outDir);
        }

        if (args.Length > 0 && args[0] == "--spike-d")
        {
            // 1800 frames is where the actual "Pokémon Red Version" title screen sits for the SGB-enhanced
            // Red ROM in test-games (past the mGBA/Nintendo/Game Freak logos) — found by inspecting
            // screenshots while building Spike B's scripted input. A different ROM may need a different N.
            var frames = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 1800;
            var corePath = args.Length > 2 ? args[2] : defaultCore;
            var romZip = args.Length > 3 ? args[3] : defaultRom;
            var outDir = args.Length > 4 ? args[4] : defaultOut;
            return RunSpikeD(frames, corePath, romZip, outDir);
        }

        if (args.Length > 0 && args[0] == "--cover")
        {
            // Task 1.9: capture the title screen (same approach as --spike-d) and run it through
            // Tallgrass.Core.CoverCompositor to add the designed frame; writes <outDir>/cover.png.
            var frames = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 1800;
            var corePath = args.Length > 2 ? args[2] : defaultCore;
            var romZip = args.Length > 3 ? args[3] : defaultRom;
            var outDir = args.Length > 4 ? args[4] : defaultOut;
            return RunCover(frames, corePath, romZip, outDir);
        }

        if (args.Length > 0 && args[0] == "--battery-save-check")
        {
            // Task 1.4: drives tools/spike-b-input.txt (proven in 0.5 to reach a real in-game save) to get
            // a real battery save, persists it through BatterySaveManager (not a raw dump), then loads it
            // into a brand-new core the same way the player would after a relaunch, and compares SRAM.
            var corePath = args.Length > 1 ? args[1] : defaultCore;
            var romZip = args.Length > 2 ? args[2] : defaultRom;
            var libraryDir = args.Length > 3 ? args[3] : Path.Combine(defaultOut, "battery-save-check-library");
            var outDir = args.Length > 4 ? args[4] : defaultOut;
            return RunBatterySaveCheck(corePath, romZip, libraryDir, outDir, repoRoot);
        }

        if (args.Length > 0 && args[0] == "--save-state-check")
        {
            // Task 1.5: proves a save-state round trip against a real core (Windows check; the slot
            // manager itself is unit-tested against a fake in Tallgrass.Core.Tests). Protocol: run to
            // frame N, save state, run one more frame to get a reference hash, run <advance> further
            // frames to diverge, load the saved state back, run one more frame — that must match the
            // reference hash exactly, since the core's execution is deterministic from a given state.
            var framesToSave = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 1800;
            var framesToAdvance = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 600;
            var corePath = args.Length > 3 ? args[3] : defaultCore;
            var romZip = args.Length > 4 ? args[4] : defaultRom;
            var outDir = args.Length > 5 ? args[5] : defaultOut;
            return RunSaveStateCheck(framesToSave, framesToAdvance, corePath, romZip, outDir);
        }

        if (args.Length > 0 && args[0] == PacingBenchArgs.Flag)
        {
            // Task V200-20: the pacing benchmark. A normal play window (focus pause forced off, sound as set) that discards
            // the warm-up, measures --seconds more and writes pacing-bench.txt beside play-report.txt in --out.
            PacingBenchArgs bench;
            bool benchQos;
            try
            {
                bench = PacingBenchArgs.Parse(args);
                benchQos = PlaySwitches.ParseQos(args); // V200-21: --qos on|off (default off); --display-sync on refused
            }
            catch (ArgumentException e)
            {
                log.Error("pacing bench refused: " + e.Message); // V200-21: the bench script cannot see stderr
                Console.Error.WriteLine(e.Message);
                return 2;
            }

            var benchRefusal = TestGamesGuard.Refusal(bench.RomPath, args.Contains(TestGamesGuard.AllowFlag));
            if (benchRefusal is not null)
            {
                log.Error(benchRefusal);
                Console.Error.WriteLine(benchRefusal);
                return 2;
            }

            using var benchClaim = PlayerInstance.TryClaim(bench.RomPath);
            if (benchClaim is null)
            {
                Console.Error.WriteLine("another player already has this game open");
                return 2;
            }

            var coreIndex = Array.IndexOf(args, "--core");
            var benchExit = PlaySession.Run(new PlayOptions(
                CorePath: coreIndex >= 0 && coreIndex + 1 < args.Length ? args[coreIndex + 1] : CoreFor(bench.RomPath),
                RomPath: bench.RomPath,
                OutDir: bench.OutDir ?? LogPaths.DefaultFolder,
                Scale: 0,
                Seconds: null,
                ScriptPath: null,
                ScriptViaGamepad: false,
                Bench: new PacingBench(bench.Seconds, bench.WarmupSeconds),
                Qos: benchQos));
            log.Info($"pacing bench ended exit={benchExit}");
            return benchExit;
        }

        if (args.Length > 0 && args[0] == "--play")
        {
            // Task 1.1 / V1-2: the playable SDL3 player window. `--play <rom .zip/.gb/.gbc/.gba/.nds/.3ds>` plus optional
            //   --core <dll>  --out <dir> (play-report.txt, dropped-frames.log)  --scale <n> (initial window scale)
            //   --fullscreen (start directly in fullscreen, e.g. Big Picture handoff)
            //   --seconds <n> (stop after n s)  --script <file> [--script-gamepad] (verification: scripted input
            //   through SDL key events, or a virtual SDL gamepad; same DSL as --debug-run plus resize:WxH).
            PlayOptions playOptions;
            try
            {
                playOptions = PlayArgs.Parse(args, defaultRom, CoreFor, LogPaths.DefaultFolder);
            }
            catch (ArgumentException e)
            {
                log.Error(e.Message);
                Console.Error.WriteLine(e.Message);
                return 2;
            }

            var romPath = string.IsNullOrEmpty(playOptions.RomPath) ? null : playOptions.RomPath;
            var refusal = TestGamesGuard.Refusal(romPath, args.Contains(TestGamesGuard.AllowFlag));
            if (refusal is not null)
            {
                log.Error(refusal);
                Console.Error.WriteLine(refusal);
                return 2;
            }

            log.Info($"play rom={romPath}");
            using var claim = romPath is null ? null : PlayerInstance.TryClaim(romPath);
            if (romPath is not null && claim is null)
            {
                log.Warn("another player already has this game open; exiting");
                return 0;
            }

            var playExit = PlaySession.Run(playOptions);
            log.Info($"play ended exit={playExit}");
            if (playExit != 0)
            {
                log.Error("play failed: " + PlaySession.LastResult);
                if (args.Contains("--show-errors"))
                {
                    var (title, body) = PlayErrorBox(PlaySession.LastResult);
                    WindowsShell.ShowError(title, body);
                }
            }

            if (PlaySession.SaveWarning is { } saveWarning)
            {
                log.Error("3ds save: " + saveWarning);
                if (args.Contains("--show-errors"))
                {
                    WindowsShell.ShowError("Tallgrass could not save this game", saveWarning);
                }
            }

            return playExit;
        }

        if (args.Length > 0 && args[0] == "--controller-setup")
        {
            // Task V1-4: interactive "press a button for each action" screen, its own small SDL window.
            // Saves the finished mapping under every Gen 1-3 GameSystem for whichever pad connects first.
            var libraryRoot = args.Length > 1 ? args[1] : LibraryPaths.DefaultRoot;
            // Task V120-4: "--for-game <rom>" saves the mapping into that game's own settings instead (DS and 3DS get the 12-button layout).
            var forGame = args.Length > 3 && args[2] == "--for-game" ? args[3] : null;
            if (forGame is not null)
            {
                var gameSystem = RomInfo.Identify(forGame).System;
                return ControllerSetupSession.Run(libraryRoot, system: gameSystem is GameSystem.NintendoDS or GameSystem.Nintendo3DS ? GameSystem.NintendoDS : GameSystem.Unknown, forGameRom: forGame);
            }

            return ControllerSetupSession.Run(libraryRoot);
        }

        if (args.Length > 0 && args[0] == "--controller-setup-ds")
        {
            // Task D1-6: same screen, DS's own 12-button layout (adds X, Y, L, R); saves under NintendoDS only.
            var libraryRoot = args.Length > 1 ? args[1] : LibraryPaths.DefaultRoot;
            return ControllerSetupSession.Run(libraryRoot, system: GameSystem.NintendoDS);
        }

        if (args.Length > 0 && args[0] == "--vpad-diag")
        {
            return RunVirtualPadDiag();
        }

        if (args.Length > 0 && args[0] == "--controller-setup-check")
        {
            // Verification only (task V1-4; no real gamepad on this machine): drives a virtual gamepad
            // through the whole setup flow, deliberately swapping South/East from ControllerMapping's own
            // "Other" default so the saved mapping is provably custom, not just the default reapplied.
            var libraryRoot = args.Length > 1 ? args[1] : Path.Combine(defaultOut, "controller-setup-check-library");
            Directory.CreateDirectory(libraryRoot);
            nint joystick = 0;
            return ControllerSetupSession.Run(
                libraryRoot,
                TimeSpan.FromSeconds(10),
                beforeLoop: () => joystick = AttachVirtualControllerForCheck(),
                onPromptShown: prompt => PressForPrompt(joystick, prompt));
        }

        if (args.Length > 0 && args[0] == "--controller-setup-game-check")
        {
            // Verification only (task V120-4): the --controller-setup-check drive, but with forGameRom set. Asserts the
            // mapping lands in that game's settings file and that controllers.json is NOT written.
            var libraryRoot = args.Length > 1 ? args[1] : Path.Combine(defaultOut, "controller-setup-game-check-library");
            Directory.CreateDirectory(libraryRoot);
            var rom = Path.Combine(libraryRoot, "check-game.gba");
            File.WriteAllBytes(rom, new byte[256]);
            nint joystick = 0;
            var exit = ControllerSetupSession.Run(
                libraryRoot,
                TimeSpan.FromSeconds(10),
                beforeLoop: () => joystick = AttachVirtualControllerForCheck(),
                onPromptShown: prompt => PressForPrompt(joystick, prompt),
                forGameRom: rom);
            var saved = new GameSettingsStore(libraryRoot).Read(rom).ControllerOverride;
            var profilesWritten = Directory.GetFiles(libraryRoot, "controllers*.json", SearchOption.AllDirectories).Length;
            var ok = exit == 0 && saved is { Count: > 0 } && profilesWritten == 0;
            Console.WriteLine($"controller-setup-game-check: exit={exit} gameBindings={saved?.Count ?? 0} controllersJsonFiles={profilesWritten} {(ok ? "PASSED" : "FAILED")}");
            return ok ? 0 : 1;
        }

        if (args.Length > 0 && args[0] == "--controller-setup-ds-check")
        {
            // Verification only (task D1-6; no real gamepad on this machine): same virtual-gamepad drive as
            // --controller-setup-check, but for DS's own 12-button layout (adds X, Y, L, R), asserting the
            // saved mapping lands under NintendoDS only.
            var libraryRoot = args.Length > 1 ? args[1] : Path.Combine(defaultOut, "controller-setup-ds-check-library");
            Directory.CreateDirectory(libraryRoot);
            nint joystick = 0;
            return ControllerSetupSession.Run(
                libraryRoot,
                TimeSpan.FromSeconds(10),
                beforeLoop: () => joystick = AttachVirtualControllerForCheck(),
                onPromptShown: prompt => PressForPrompt(joystick, prompt),
                system: GameSystem.NintendoDS);
        }

        if (args.Length > 0 && args[0] == "--spike-c")
        {
            var corePath = args.Length > 1 ? args[1] : Path.Combine(repoRoot, "cores", "azahar_libretro.dll");
            var romZip = args.Length > 2 ? args[2] : Directory.EnumerateFiles(Path.Combine(repoRoot, "test-games"), "*.zip")
                .FirstOrDefault(z => RomInfo.Identify(z).System == GameSystem.Nintendo3DS);
            var outDir = args.Length > 3 ? args[3] : defaultOut;
            var frames = args.Length > 4 ? int.Parse(args[4], CultureInfo.InvariantCulture) : 0;
            var options = args.Length > 5 ? args[5] : ""; // core options as key=value;key=value
            return RunSpikeC(corePath, romZip, outDir, Path.Combine(repoRoot, "artifacts", "spike-c"), frames, options);
        }

        // Dev tool: drives the core with a small scripted-input DSL and dumps PNG snapshots, so a scripted
        // sequence (e.g. Spike B's "reach the first save") can be built up by looking at what actually
        // happened instead of guessing frame counts blind. Script = comma-separated steps:
        //   wait:<frames>            run N frames, no input
        //   press:<Button>:<frames>  hold a JoypadButton for N frames, then release and run one more frame
        //   snap:<name>              write <outDir>/<name>.png of the current frame
        //   sram:<name>              write <outDir>/<name>.sav (battery save RAM, i.e. the in-game save)
        //   cheat:<code>[;<code>]    retro_cheat_reset + retro_cheat_set for each code, lines of one code joined by + (task V1201-5)
        //   touch:<x>:<y>:<frames>   DS: hold the stylus on touch-screen pixel (x, y) (task D1-3)
        if (args.Length > 2 && args[0] == "--title-shot")
        {
            // Task V17-6b: --title-shot <game> <out.png> [frames]
            return RunTitleShot(args[1], args[2], args.Length > 3 ? int.Parse(args[3], CultureInfo.InvariantCulture) : null, defaultCore);
        }

        if (args.Length > 1 && (args[0] == "--debug-run" || args[0] == "--debug-run-file"))
        {
            // Core "auto" (task D1-2) picks the game's own core by system, e.g. melonDS for a DS game.
            var script = args[0] == "--debug-run-file" ? File.ReadAllText(args[1]) : args[1];
            var romZip = args.Length > 3 ? args[3] : defaultRom;
            var corePath = args.Length > 2 && args[2] != "auto" ? args[2] : args.Length > 2 ? CoreFor(romZip) : defaultCore;
            var outDir = args.Length > 4 ? args[4] : defaultOut;
            var extraOptions = args.Length > 5 ? args[5] : ""; // core options key=value;key=value, over the system's own
            return RunDebugScript(script, corePath, romZip, outDir, extraOptions);
        }

        if (args.Length > 2 && args[0] == "--link-play")
        {
            // Task V16-2: --link-play <gameA> <gameB> [--out dir] [--scale n] [--seconds n] [--script-a f] [--script-b f]
            //   [--unpaced] [--show-errors]: two games on Tallgrass's link cable in one window (LinkPlaySession).
            string? Opt(string name)
            {
                var i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            }

            foreach (var rom in new[] { args[1], args[2] })
            {
                if (TestGamesGuard.Refusal(rom, args.Contains(TestGamesGuard.AllowFlag)) is { } refusal)
                {
                    log.Error(refusal);
                    Console.Error.WriteLine(refusal);
                    return 2;
                }
            }

            var seconds = Opt("--seconds");
            log.Info($"link play {args[1]} + {args[2]}");
            var linkExit = LinkPlaySession.Run(new LinkPlayOptions(
                RomA: args[1],
                RomB: args[2],
                CoreDirs: [Path.Combine(AppContext.BaseDirectory, "cores"), Path.Combine(repoRoot, "cores")],
                OutDir: Opt("--out") ?? LogPaths.DefaultFolder,
                Scale: int.Parse(Opt("--scale") ?? "0", CultureInfo.InvariantCulture),
                Seconds: seconds is null ? null : double.Parse(seconds, CultureInfo.InvariantCulture),
                ScriptA: Opt("--script-a"),
                ScriptB: Opt("--script-b"),
                Unpaced: args.Contains("--unpaced"),
                Couch: args.Contains("--couch")));
            log.Info($"link play ended exit={linkExit}: {LinkPlaySession.LastResult}");
            Console.WriteLine("link-play: " + LinkPlaySession.LastResult);
            if (linkExit != 0 && args.Contains("--show-errors"))
            {
                WindowsShell.ShowError("Tallgrass could not link these games", LinkPlaySession.LastResult);
            }

            return linkExit;
        }

        if (args.Length > 1 && args[0] is "--wire-host" or "--wire-join")
        {
            // Task V122-6: --wire-host <rom> --bind <ip> --gen <n> | --wire-join <rom> --host <ip> --port <n> --gen <n>
            //   [--out dir] [--seconds n] [--script f]. The pairing code is stdin line 1 (never the command line);
            //   status goes to stdout as LinkWireLines.
            string? Opt(string name)
            {
                var i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            }

            if (TestGamesGuard.Refusal(args[1], args.Contains(TestGamesGuard.AllowFlag)) is { } refusal)
            {
                Console.WriteLine(LinkWireLines.Refused(LinkWireProblem.Closed, refusal));
                return 2;
            }

            var hosting = args[0] == "--wire-host";
            var address = Opt(hosting ? "--bind" : "--host");
            var code = Console.In.ReadLine();
            if (address is null || !IPAddress.TryParse(address, out var ip) || PairingCode.Normalize(code) is null)
            {
                Console.WriteLine(LinkWireLines.Refused(LinkWireProblem.WrongCode, "The game window was started without an address or pairing code."));
                return 2;
            }

            var seconds = Opt("--seconds");
            log.Info($"wire link {(hosting ? "host" : "join")} {args[1]} {address}");
            var wireExit = WireLinkPlaySession.Run(new WireLinkPlayOptions(
                Rom: args[1],
                Generation: int.Parse(Opt("--gen") ?? "3", CultureInfo.InvariantCulture),
                Code: code!,
                Bind: hosting ? ip : null,
                Host: hosting ? null : ip,
                Port: int.Parse(Opt("--port") ?? "0", CultureInfo.InvariantCulture),
                CoreDirs: [Path.Combine(AppContext.BaseDirectory, "cores"), Path.Combine(repoRoot, "cores")],
                OutDir: Opt("--out") ?? LogPaths.DefaultFolder,
                Seconds: seconds is null ? null : double.Parse(seconds, CultureInfo.InvariantCulture),
                Script: Opt("--script")));
            log.Info($"wire link ended exit={wireExit}: {WireLinkPlaySession.LastResult}");
            return wireExit;
        }

        if (args.Length > 2 && args[0] == "--link-session")
        {
            // Task V16-2 check: runs LinkSession (refusals, both saves backed up, crash handling) over a real --link-play
            // child. --link-session <gameA> <gameB> [--abort-after <s>] [--timeout <s>] -- <extra --link-play args>.
            // --abort-after kills the child without asking (the crash check); otherwise it waits for the child to end.
            var sep = Array.IndexOf(args, "--");
            var extra = sep >= 0 ? args[(sep + 1)..] : [];
            var own = sep >= 0 ? args[..sep] : args;
            string? Opt(string name)
            {
                var i = Array.IndexOf(own, name);
                return i >= 0 && i + 1 < own.Length ? own[i + 1] : null;
            }

            static LinkGame Game(string rom)
            {
                var info = RomInfo.Identify(rom);
                return new LinkGame(rom, info.System, Catalogue.Match(info)?.Generation ?? 0);
            }

            var a = Game(args[1]); // V118-3: two DS games start two game windows ({side} in the extra args = a / b)
            var b = Game(args[2]);
            var before = new[] { LinkRoom.Snapshot(a.RomPath), LinkRoom.Snapshot(b.RomPath) };
            var session = new LinkSession(a, b, (x, y, _) => LinkSession.StartPlayer(Environment.ProcessPath!, x, y, extra));
            var result = session.Start();
            if (result is null)
            {
                result = Opt("--abort-after") is { } abortAfter
                    ? (session.WaitForEnd(TimeSpan.FromSeconds(double.Parse(abortAfter, CultureInfo.InvariantCulture))) ?? session.Abort())
                    : (session.WaitForEnd(TimeSpan.FromSeconds(double.Parse(Opt("--timeout") ?? "600", CultureInfo.InvariantCulture))) ?? session.Stop(TimeSpan.FromSeconds(10)));
            }

            Console.WriteLine($"link-session: {result.Outcome}: {result.Message}");
            foreach (var save in result.Saves)
            {
                Console.WriteLine($"link-session save: {Path.GetFileName(save.RomPath)} backup={save.BackupFileName ?? "none"} restored={save.Restored} ({save.Note})");
            }

            // Task V16-3: the Link Room's own summary of what moved, read from the saves with PKHeX.
            if (result.Outcome != LinkOutcome.Refused)
            {
                foreach (var line in LinkRoom.Lines(result, LinkRoom.Summarise(result, before)))
                {
                    Console.WriteLine("link-room: " + line);
                }
            }

            return result.Outcome == LinkOutcome.Refused ? 2 : 0;
        }

        // Task V14-1a verification: build a party test save from a real one; compare a live:<name> dump with PKHeX's read
        // of the save pulled at the same frame.
        if (args.Length > 2 && args[0] == "--live-test-save")
        {
            return LiveCheck.MakeTestSave(args[1], args[2], args.Length > 3 && int.TryParse(args[3], out var size) ? size : 3, args.Length > 4 && args[4] == "faint", args.Length > 5 && int.TryParse(args[5], out var badgeBits) ? badgeBits : null, args.Length > 6 && args[6] == "shiny", args.Length > 7 && args[7] == "hof");
        }

        // Task V19-2/V19-3 check aid: --comfort-set <rom> <instant text 0|1> <run anywhere 0|1> [skip intro 0|1] [fast bars 0|1]
        // [battle animations off 0|1] turns Comfort features on for the library the ROM sits in (a scratch copy) and stores the game's
        // switches, so a --play run applies them.
        if (args.Length > 3 && args[0] == "--comfort-set")
        {
            var comfortRoot = LibraryPaths.RootFor(args[1]);
            bool On(int i) => args.Length > i && args[i] == "1";
            new AppPrefsStore(comfortRoot).Choose(PlayStyle.Comfortable, "");
            new GameSettingsStore(comfortRoot).SaveComfort(args[1], new ComfortSwitches(On(2), On(3), On(4), On(5), On(6)));
            Console.WriteLine($"comfort-set: {comfortRoot} instant={args[2]} run={args[3]} intro={On(4)} bars={On(5)} anim={On(6)}");
            return 0;
        }

        if (args.Length > 3 && args[0] == "--live-compare")
        {
            return LiveCheck.Compare(args[1], args[2], args[3]);
        }

        // Task DS-FW verification: a PKHeX blank save for a game (e.g. HG, B), to reach a main menu that has CONTINUE.
        if (args.Length > 2 && args[0] == "--blank-save")
        {
            var blank = PKHeX.Core.BlankSaveFile.Get(Enum.Parse<PKHeX.Core.GameVersion>(args[1]), "TALL");
            File.WriteAllBytes(args[2], blank.Write().ToArray());
            Console.WriteLine($"wrote {args[2]}: {blank.Version} {blank.GetType().Name} ({blank.Data.Length} bytes)");
            return 0;
        }

        Console.WriteLine("Tallgrass.Player: libretro host. Try --play <rom>, --spike-a, --spike-d, --cover, --save-state-check, --battery-save-check or --debug-run.");
        return 0;
    }

    private static int RunCover(int frames, string corePath, string? romZip, string outDir)
    {
        Directory.CreateDirectory(outDir);
        if (!File.Exists(corePath))
        {
            return CoverFail(outDir, $"core not found: {corePath} (run tools\\win\\get-cores.ps1)");
        }

        if (romZip is null || !File.Exists(romZip))
        {
            return CoverFail(outDir, $"no .gb game found under test-games (looked from: {romZip})");
        }

        var rom = ExtractFirstGbRom(romZip);
        if (rom is null)
        {
            return CoverFail(outDir, $"no .gb/.gbc entry inside {romZip}");
        }

        var scratchDir = TempScratch.Shared("cover");
        Directory.CreateDirectory(scratchDir);

        using var core = new LibretroCore();
        core.Load(corePath, scratchDir);
        if (!core.LoadGame(null, rom))
        {
            return CoverFail(outDir, "retro_load_game failed");
        }

        for (var i = 0; i < frames; i++)
        {
            core.Run();
        }

        var titleScreenRgb = FrameBufferPng.DecodeToRgb(
            core.LastFrameBytes(), core.LastFrameWidth, core.LastFrameHeight, core.LastFramePitch, core.PixelFormat);
        var png = CoverCompositor.ComposeToPng(titleScreenRgb, (int)core.LastFrameWidth, (int)core.LastFrameHeight);
        File.WriteAllBytes(Path.Combine(outDir, "cover.png"), png);

        var report = string.Create(CultureInfo.InvariantCulture, $"""
            Tallgrass cover (task 1.9) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}
            game: {Path.GetFileName(romZip)}
            captured after {frames} frames: {core.LastFrameWidth}x{core.LastFrameHeight} {core.PixelFormatName()}, border {CoverCompositor.DefaultBorderWidth}px -> cover.png
            RESULT PASSED
            """);
        File.WriteAllText(Path.Combine(outDir, "cover.txt"), report);
        Console.Write(report);
        return 0;
    }

    private static int CoverFail(string outDir, string reason)
    {
        var report = $"Tallgrass cover (task 1.9) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}\nRESULT FAILED: {reason}\n";
        File.WriteAllText(Path.Combine(outDir, "cover.txt"), report);
        Console.Write(report);
        return 1;
    }

    private static int RunBatterySaveCheck(string corePath, string? romZip, string libraryDir, string outDir, string repoRoot)
    {
        Directory.CreateDirectory(outDir);
        Directory.CreateDirectory(libraryDir);
        if (!File.Exists(corePath))
        {
            return BatterySaveCheckFail(outDir, $"core not found: {corePath} (run tools\\win\\get-cores.ps1)");
        }

        if (romZip is null || !File.Exists(romZip))
        {
            return BatterySaveCheckFail(outDir, $"no .gb game found under test-games (looked from: {romZip})");
        }

        var rom = ExtractFirstGbRom(romZip);
        if (rom is null)
        {
            return BatterySaveCheckFail(outDir, $"no .gb/.gbc entry inside {romZip}");
        }

        var scriptPath = Path.Combine(repoRoot, "tools", "spike-b-input.txt");
        if (!File.Exists(scriptPath))
        {
            return BatterySaveCheckFail(outDir, $"scripted-input file not found: {scriptPath}");
        }

        var script = File.ReadAllText(scriptPath);
        var savePath = Path.Combine(libraryDir, "battery-save-check.sav");
        if (File.Exists(savePath))
        {
            File.Delete(savePath);
        }

        byte[] sramAfterSave;
        using (var core1 = new LibretroCore())
        {
            core1.Load(corePath, TempScratch.Shared("battery-check-1"));
            if (!core1.LoadGame(null, rom))
            {
                return BatterySaveCheckFail(outDir, "retro_load_game failed (session 1)");
            }

            DriveScript(core1, script, outDir);
            using var battery1 = new BatterySaveManager(core1, savePath);
            battery1.FlushNow();
            sramAfterSave = core1.GetSaveRam();
        }

        if (!File.Exists(savePath))
        {
            return BatterySaveCheckFail(outDir, "BatterySaveManager never wrote " + savePath + " (no save RAM to flush?)");
        }

        byte[] sramAfterReload;
        using (var core2 = new LibretroCore())
        {
            core2.Load(corePath, TempScratch.Shared("battery-check-2"));
            if (!core2.LoadGame(null, rom))
            {
                return BatterySaveCheckFail(outDir, "retro_load_game failed (session 2)");
            }

            var battery2 = new BatterySaveManager(core2, savePath);
            battery2.LoadIfPresent();
            sramAfterReload = core2.GetSaveRam();
        }

        var match = sramAfterSave.AsSpan().SequenceEqual(sramAfterReload);
        var report = string.Create(CultureInfo.InvariantCulture, $"""
            Tallgrass battery-save check (task 1.4) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}
            game: {Path.GetFileName(romZip)}
            save file: {savePath} ({sramAfterSave.Length} bytes)
            session 1 SRAM (in-game save via {Path.GetFileName(scriptPath)}, flushed by BatterySaveManager)
              == session 2 SRAM (fresh core, BatterySaveManager.LoadIfPresent before the first Run): {match}
            RESULT {(match ? "PASSED" : "FAILED: SRAM mismatch after reload")}
            """);
        File.WriteAllText(Path.Combine(outDir, "battery-save-check.txt"), report);
        Console.Write(report);
        return match ? 0 : 1;
    }

    private static int BatterySaveCheckFail(string outDir, string reason)
    {
        var report = $"Tallgrass battery-save check (task 1.4) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}\nRESULT FAILED: {reason}\n";
        File.WriteAllText(Path.Combine(outDir, "battery-save-check.txt"), report);
        Console.Write(report);
        return 1;
    }

    private static int RunSaveStateCheck(int framesToSave, int framesToAdvance, string corePath, string? romZip, string outDir)
    {
        Directory.CreateDirectory(outDir);
        if (!File.Exists(corePath))
        {
            return SaveStateCheckFail(outDir, $"core not found: {corePath} (run tools\\win\\get-cores.ps1)");
        }

        if (romZip is null || !File.Exists(romZip))
        {
            return SaveStateCheckFail(outDir, $"no .gb game found under test-games (looked from: {romZip})");
        }

        var rom = ExtractFirstGbRom(romZip);
        if (rom is null)
        {
            return SaveStateCheckFail(outDir, $"no .gb/.gbc entry inside {romZip}");
        }

        // V200 S0: the slots folder is this run's own (keyed by instance and pid), so the delete below never reaches another run's.
        var scratchDir = TempScratch.Shared("save-state-check");
        Directory.CreateDirectory(scratchDir);
        var slotsDir = TempScratch.ForRun("save-state-check-slots");
        if (Directory.Exists(slotsDir))
        {
            Directory.Delete(slotsDir, recursive: true);
        }

        using var core = new LibretroCore();
        core.Load(corePath, scratchDir);
        if (!core.LoadGame(null, rom))
        {
            return SaveStateCheckFail(outDir, "retro_load_game failed");
        }

        for (var i = 0; i < framesToSave; i++)
        {
            core.Run();
        }

        var manager = new SaveStateManager(slotsDir);
        manager.Save(core, 0);

        core.Run();
        var referenceHash = core.LastFrameHash();

        for (var i = 0; i < framesToAdvance; i++)
        {
            core.Run();
        }

        if (!manager.Load(core, 0))
        {
            return SaveStateCheckFail(outDir, "SaveStateManager.Load returned false");
        }

        core.Run();
        var reloadedHash = core.LastFrameHash();

        var result = reloadedHash == referenceHash ? "PASSED" : "FAILED: frame hash mismatch after reload";
        var report = string.Create(CultureInfo.InvariantCulture, $"""
            Tallgrass save-state check (task 1.5) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}
            game: {Path.GetFileName(romZip)}
            saved at frame {framesToSave}, advanced {framesToAdvance} frames, then reloaded
            reference hash (frame {framesToSave + 1}, no reload): {referenceHash}
            reloaded hash   (frame {framesToSave + 1}, after reload): {reloadedHash}
            RESULT {result}
            """);
        File.WriteAllText(Path.Combine(outDir, "save-state-check.txt"), report);
        Console.Write(report);
        try
        {
            Directory.Delete(slotsDir, recursive: true);
        }
        catch (IOException)
        {
        }

        return result == "PASSED" ? 0 : 1;
    }

    private static int SaveStateCheckFail(string outDir, string reason)
    {
        var report = $"Tallgrass save-state check (task 1.5) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}\nRESULT FAILED: {reason}\n";
        File.WriteAllText(Path.Combine(outDir, "save-state-check.txt"), report);
        Console.Write(report);
        return 1;
    }

    private static int RunSpikeD(int frames, string corePath, string? romZip, string outDir)
    {
        Directory.CreateDirectory(outDir);
        if (!File.Exists(corePath))
        {
            return SpikeDFail(outDir, $"core not found: {corePath} (run tools\\win\\get-cores.ps1)");
        }

        if (romZip is null || !File.Exists(romZip))
        {
            return SpikeDFail(outDir, $"no .gb game found under test-games (looked from: {romZip})");
        }

        var rom = ExtractFirstGbRom(romZip);
        if (rom is null)
        {
            return SpikeDFail(outDir, $"no .gb/.gbc entry inside {romZip}");
        }

        var scratchDir = TempScratch.Shared("spike-d");
        Directory.CreateDirectory(scratchDir);

        using var core = new LibretroCore();
        core.Load(corePath, scratchDir);
        if (!core.LoadGame(null, rom))
        {
            return SpikeDFail(outDir, "retro_load_game failed");
        }

        for (var i = 0; i < frames; i++)
        {
            core.Run();
        }

        var png = FrameBufferPng.Encode(core.LastFrameBytes(), core.LastFrameWidth, core.LastFrameHeight, core.LastFramePitch, core.PixelFormat);
        File.WriteAllBytes(Path.Combine(outDir, "spike-d.png"), png);

        var report = string.Create(CultureInfo.InvariantCulture, $"""
            Tallgrass Spike D (task 0.7) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}
            game: {Path.GetFileName(romZip)}
            captured after {frames} frames: {core.LastFrameWidth}x{core.LastFrameHeight} {core.PixelFormatName()} -> spike-d.png
            RESULT PASSED
            """);
        File.WriteAllText(Path.Combine(outDir, "spike-d.txt"), report);
        Console.Write(report);
        return 0;
    }

    // Spike C (0.6): can the Azahar libretro core accept Pokémon Sun through this frontend? Records system info,
    // the ROM's NCCH crypto state, every environment call the core makes and its log, then tries retro_load_game.
    // The 4 GiB .3ds is extracted once to artifacts/spike-c (gitignored); 3DS cores need a real path, not a buffer.
    private static int RunSpikeC(string corePath, string? romZip, string outDir, string cacheDir, int frames, string options)
    {
        Directory.CreateDirectory(outDir);
        var lines = new List<string> { $"Tallgrass Spike C (task 0.6) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}" };
        int Finish(string result)
        {
            lines.Add("RESULT " + result);
            var text = string.Join('\n', lines) + "\n";
            File.WriteAllText(Path.Combine(outDir, "spike-c.txt"), text);
            Console.Write(text);
            return result.StartsWith("PASSED", StringComparison.Ordinal) ? 0 : 1;
        }

        if (!File.Exists(corePath))
        {
            return Finish($"FAILED: core not found: {corePath} (run tools\\win\\get-cores.ps1)");
        }

        if (romZip is null || !File.Exists(romZip))
        {
            return Finish("FAILED: no 3DS zip under test-games");
        }

        var crypto = ThreeDsCrypto.Inspect(romZip);
        lines.Add($"game: {Path.GetFileName(romZip)} product={crypto.ProductCode} programId={crypto.ProgramId:X16} crypto={crypto.State}{(crypto.SeedCrypto ? "+seed" : "")}");

        Directory.CreateDirectory(cacheDir);
        string romPath;
        using (var zip = ZipFile.OpenRead(romZip))
        {
            var entry = zip.Entries.First(e => e.Name.EndsWith(".3ds", StringComparison.OrdinalIgnoreCase));
            romPath = Path.Combine(cacheDir, entry.Name);
            if (!File.Exists(romPath) || new FileInfo(romPath).Length != entry.Length)
            {
                Console.WriteLine($"extracting {entry.Name} ({entry.Length / (1 << 20)} MiB) to {cacheDir} ...");
                entry.ExtractToFile(romPath, overwrite: true);
            }
        }

        var scratchDir = Path.Combine(cacheDir, "system");
        Directory.CreateDirectory(scratchDir);

        using var core = new LibretroCore { AllowOpenGl = true };
        foreach (var kv in options.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = kv.IndexOf('=', StringComparison.Ordinal);
            core.Variables[kv[..eq]] = kv[(eq + 1)..];
        }

        if (core.Variables.Count > 0)
        {
            lines.Add("options: " + string.Join("; ", core.Variables.Select(v => $"{v.Key}={v.Value}")));
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        core.Load(corePath, scratchDir);
        var sys = core.GetSystemInfo();
        lines.Add($"core: {System.Runtime.InteropServices.Marshal.PtrToStringUTF8(sys.LibraryName)} {System.Runtime.InteropServices.Marshal.PtrToStringUTF8(sys.LibraryVersion)} exts={System.Runtime.InteropServices.Marshal.PtrToStringUTF8(sys.ValidExtensions)} need_fullpath={sys.NeedFullpath}");

        bool loaded;
        try
        {
            loaded = core.LoadGame(romPath, null);
        }
        finally
        {
            // Unset core options each log a "Fetching variable X failed" line; count them instead of listing ~35.
            var unset = core.Diagnostics.Count(d => d.Contains("Fetching variable", StringComparison.Ordinal));
            lines.Add($"retro_load_game took {sw.ElapsedMilliseconds} ms; {unset} core options left at defaults; diagnostics:");
            lines.AddRange(core.Diagnostics.Where(d => !d.Contains("Fetching variable", StringComparison.Ordinal)).Select(d => "  " + d));
        }

        if (!loaded)
        {
            return Finish("FAILED: retro_load_game returned false (see diagnostics above)");
        }

        var diagnosticsAtLoad = core.Diagnostics.Count;
        var av = core.GetSystemAvInfo();
        lines.Add(string.Create(CultureInfo.InvariantCulture, $"av: {av.Geometry.BaseWidth}x{av.Geometry.BaseHeight} max {av.Geometry.MaxWidth}x{av.Geometry.MaxHeight} fps={av.Timing.Fps:F2} rate={av.Timing.SampleRate}"));
        for (var i = 0; i < frames; i++)
        {
            core.Run();
        }

        lines.Add($"ran {frames} frames in {sw.ElapsedMilliseconds} ms total: video callbacks={core.FrameCount} audio frames={core.AudioFrameCount} last={core.LastFrameWidth}x{core.LastFrameHeight} hash={core.LastFrameHash()}");
        if (core.LastFrameWidth > 0)
        {
            File.WriteAllBytes(Path.Combine(outDir, "spike-c.png"), FrameBufferPng.Encode(core.LastFrameBytes(), core.LastFrameWidth, core.LastFrameHeight, core.LastFramePitch, core.PixelFormat));
            lines.Add("last frame -> spike-c.png");
        }

        var newLog = core.Diagnostics.Skip(diagnosticsAtLoad).Where(d => !d.Contains("Fetching variable", StringComparison.Ordinal)).Take(40).ToList();
        if (newLog.Count > 0)
        {
            lines.Add("diagnostics while running (first 40):");
            lines.AddRange(newLog.Select(d => "  " + d));
        }
        return Finish("PASSED: retro_load_game accepted the ROM");
    }

    private static int RunSpikeB(string savPath, string? romZip, string outDir)
    {
        var data = File.Exists(savPath) ? File.ReadAllBytes(savPath) : [];
        var lines = new List<string>
        {
            $"Tallgrass Spike B (task 0.5) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}",
            $"game: {Path.GetFileName(romZip)}",
            $"save: {savPath} ({data.Length} bytes, pulled via retro_get_memory_data(RETRO_MEMORY_SAVE_RAM))",
            $"reader: PKHeX.Core {typeof(PKHeX.Core.SaveFile).Assembly.GetName().Version}",
        };
        string result;
        if (!PKHeX.Core.SaveUtil.TryGetSaveFile(data, out var sav) || sav is not PKHeX.Core.SAV1 red)
        {
            result = $"FAILED: PKHeX.Core did not recognise the file as a Gen 1 save (got {sav?.GetType().Name ?? "nothing"})";
        }
        else
        {
            lines.Add($"version: {red.Version}  checksum valid: {red.ChecksumsValid}");
            lines.Add($"trainer name: {red.OT}  TID: {red.TID16}");
            lines.Add($"badges: {System.Numerics.BitOperations.PopCount((uint)red.Badges)}/8 (flags 0x{red.Badges:X2})");
            lines.Add($"pokedex: seen {red.SeenCount}, caught {red.CaughtCount}");
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"play time: {red.PlayedHours}:{red.PlayedMinutes:00}:{red.PlayedSeconds:00}"));
            lines.Add($"money: {red.Money}");
            result = red.OT == "RED" && red.ChecksumsValid ? "PASSED" : "FAILED: unexpected trainer name or bad checksum";
        }

        lines.Add("RESULT " + result);
        var text = string.Join('\n', lines) + "\n";
        File.WriteAllText(Path.Combine(outDir, "spike-b.txt"), text);
        Console.Write(text);
        return result == "PASSED" ? 0 : 1;
    }

    private static int SpikeDFail(string outDir, string reason)
    {
        var report = $"Tallgrass Spike D (task 0.7) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}\nRESULT FAILED: {reason}\n";
        File.WriteAllText(Path.Combine(outDir, "spike-d.txt"), report);
        Console.Write(report);
        return 1;
    }

    /// <summary>Task V17-6b, --title-shot &lt;game&gt; &lt;out.png&gt; [frames]: boots the game with no input (unpaced, nothing persists),
    /// runs the system's title-screen frame count (TitlePictureCache.FramesFor, or [frames]) and writes one PNG to out.png.
    /// Exit 3 = this system has no title frame (3DS), 1 = the game did not load.</summary>
    private static int RunTitleShot(string game, string outPng, int? framesOverride, string defaultCore)
    {
        var info = RomInfo.Identify(game);
        var frames = framesOverride ?? TitlePictureCache.FramesFor(info.System, info.GameCode);
        if (frames is null)
        {
            Console.WriteLine($"title-shot: no title frame for {info.System}");
            return 3;
        }

        var core = SystemCores.ResolveCorePath(info.System, Path.Combine(AppContext.BaseDirectory, "cores"), Path.Combine(FindRepoRoot() ?? Environment.CurrentDirectory, "cores")) ?? defaultCore;
        var tempDir = TempScratch.ForRun("title-shot");
        try
        {
            Directory.CreateDirectory(tempDir);
            var step = TitlePictureCache.TopScreenOnly(info.System) ? "snaptop" : "snap";
            var code = RunDebugScript($"wait:{frames},{step}:title", core, game, tempDir);
            var shot = Path.Combine(tempDir, "title.png");
            if (code != 0 || !File.Exists(shot))
            {
                return code != 0 ? code : 1;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPng))!);
            File.Copy(shot, outPng, overwrite: true);
            Console.WriteLine($"title-shot: {outPng} after {frames} frames");
            return 0;
        }
        finally
        {
            try
            {
                Directory.Delete(tempDir, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    internal static bool TryParseExtraOptions(string extraOptions, IDictionary<string, string> target, out string? error)
    {
        foreach (var kv in extraOptions.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = kv.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
            {
                error = $"invalid core option (expected key=value): {kv}";
                return false;
            }

            target[kv[..eq]] = kv[(eq + 1)..];
        }

        error = null;
        return true;
    }

    private static int RunDebugScript(string script, string corePath, string? romZip, string outDir, string extraOptions = "")
    {
        Directory.CreateDirectory(outDir);
        if (!File.Exists(corePath) || romZip is null || !File.Exists(romZip))
        {
            Console.WriteLine($"core or game missing: core={corePath} rom={romZip}");
            return 1;
        }

        var rom = RomFile.Read(romZip) ?? throw new InvalidOperationException("no playable ROM entry in " + romZip);
        var scratchDir = TempScratch.Shared("debug-run");
        Directory.CreateDirectory(scratchDir);

        var system = RomInfo.Identify(romZip).System;
        using var core = new LibretroCore();
        RomFile.ApplyCoreOptions(core, system, corePath);
        if (!TryParseExtraOptions(extraOptions, core.Variables, out var optionError))
        {
            Console.WriteLine(optionError);
            return 1;
        }

        core.Load(corePath, scratchDir);
        if (!RomFile.LoadInto(core, system, romZip, rom))
        {
            Console.WriteLine("retro_load_game failed");
            foreach (var d in core.Diagnostics.Where(d => !d.Contains("Fetching variable", StringComparison.Ordinal)))
            {
                Console.WriteLine("  " + d);
            }

            return 1;
        }

        Console.WriteLine($"core {Path.GetFileName(corePath)} loaded {Path.GetFileName(romZip)} ({system}, {rom.Length} bytes)");

        DriveScript(core, script, outDir, RomInfo.Identify(romZip));
        return 0;
    }

    /// <summary>Runs a scripted-input DSL (see the --debug-run help comment above) against an already
    /// loaded core. Shared by --debug-run/--debug-run-file and --battery-save-check, which drives
    /// tools/spike-b-input.txt (the script proven in task 0.5 to reach a real in-game save) to test battery
    /// save persistence against a real save rather than a synthetic one.</summary>
    internal static void DriveScript(LibretroCore core, string script, string outDir, RomInfo? rom = null)
    {
        var frame = 0;
        byte[]? debugState = null;
        foreach (var step in script.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = step.Split(':');
            switch (p[0])
            {
                case "wait":
                    var waitFrames = int.Parse(p[1], CultureInfo.InvariantCulture);
                    for (var i = 0; i < waitFrames; i++)
                    {
                        core.Run();
                    }

                    frame += waitFrames;
                    break;
                case "press":
                    var chord = p[1].Split('+').Select(Enum.Parse<JoypadButton>).ToArray(); // "L+R+Start+Select" holds a chord
                    var holdFrames = int.Parse(p[2], CultureInfo.InvariantCulture);
                    foreach (var button in chord)
                    {
                        core.SetButton(button, true);
                    }

                    for (var i = 0; i < holdFrames; i++)
                    {
                        core.Run();
                    }

                    foreach (var button in chord)
                    {
                        core.SetButton(button, false);
                    }

                    core.Run();
                    frame += holdFrames + 1;
                    break;
                case "touch":
                    // Task D1-3: touch:X:Y:frames holds the stylus on DS touch-screen pixel (X, Y).
                    var (px, py) = DsScreens.FramePointer(int.Parse(p[1], CultureInfo.InvariantCulture), int.Parse(p[2], CultureInfo.InvariantCulture));
                    var touchFrames = int.Parse(p[3], CultureInfo.InvariantCulture);
                    core.SetPointer(px, py, pressed: true);
                    for (var i = 0; i < touchFrames; i++)
                    {
                        core.Run();
                    }

                    core.ReleasePointer();
                    core.Run();
                    frame += touchFrames + 1;
                    break;
                case "wtouch":
                    // Task D1-10: wtouch:winW:winH:X:Y:frames clicks window pixel (X, Y) of a winW x winH default (stacked) DS window,
                    // going through the same DsViewState.Place -> StylusMapping -> DsScreens.FramePointer chain PlaySession uses.
                    var winW = int.Parse(p[1], CultureInfo.InvariantCulture);
                    var winH = int.Parse(p[2], CultureInfo.InvariantCulture);
                    var placed = new DsViewState().Place(winW, winH);
                    var hit = StylusMapping.MapWindowPointToTouch(int.Parse(p[3], CultureInfo.InvariantCulture), int.Parse(p[4], CultureInfo.InvariantCulture), placed.Screen2, DsScreens.ScreenWidth, DsScreens.ScreenHeight)
                        ?? throw new InvalidOperationException($"wtouch: window point {p[3]},{p[4]} is not on the touch screen of a {winW}x{winH} window");
                    var (wpx, wpy) = DsScreens.FramePointer(hit.NativeX, hit.NativeY);
                    var wtouchFrames = int.Parse(p[5], CultureInfo.InvariantCulture);
                    core.SetPointer(wpx, wpy, pressed: true);
                    for (var i = 0; i < wtouchFrames; i++)
                    {
                        core.Run();
                    }

                    core.ReleasePointer();
                    core.Run();
                    frame += wtouchFrames + 1;
                    break;
                case "reset":
                    // V200-27d D5: retro_reset (the path a refused resume state and quick reset take), then frames run as usual.
                    core.Reset();
                    Console.WriteLine($"reset at frame {frame}");
                    break;
                case "stsave":
                    // V200-27d D5: one in-memory save state (retro_serialize); stload puts it back (retro_unserialize).
                    debugState = core.Serialize();
                    Console.WriteLine($"stsave at frame {frame}: {debugState.Length} bytes");
                    break;
                case "stload":
                    Console.WriteLine($"stload at frame {frame}: {(debugState is null ? "no state" : core.Unserialize(debugState) ? "loaded" : "refused")}");
                    break;
                case "diag":
                    // V200-27 B3: diag prints the core's environment trail and log lines (a check greps them for file requests).
                    foreach (var line in core.Diagnostics)
                    {
                        Console.WriteLine("diag " + line);
                    }

                    break;
                case "snap":
                    var png =FrameBufferPng.Encode(core.LastFrameBytes(), core.LastFrameWidth, core.LastFrameHeight, core.LastFramePitch, core.PixelFormat);
                    File.WriteAllBytes(Path.Combine(outDir, p[1] + ".png"), png);
                    Console.WriteLine($"snap {p[1]} @ frame {frame}");
                    break;
                case "snaptop":
                    // Task V17-6b: snaptop:<name> is snap for a DS frame (two screens stacked), keeping the top screen only.
                    var topPng = FrameBufferPng.Encode(core.LastFrameBytes(), core.LastFrameWidth, core.LastFrameHeight / 2, core.LastFramePitch, core.PixelFormat);
                    File.WriteAllBytes(Path.Combine(outDir, p[1] + ".png"), topPng);
                    Console.WriteLine($"snaptop {p[1]} @ frame {frame}");
                    break;
                case "sram":
                    var sram = core.GetSaveRam();
                    File.WriteAllBytes(Path.Combine(outDir, p[1] + ".sav"), sram);
                    Console.WriteLine($"sram {p[1]}.sav ({sram.Length} bytes) @ frame {frame}");
                    break;
                case "live" when rom is not null:
                    // Task V14-1a: what the live game reader sees at this frame.
                    File.WriteAllText(Path.Combine(outDir, p[1] + ".live.json"), LiveCheck.Dump(core, rom));
                    Console.WriteLine($"live {p[1]}.live.json @ frame {frame}");
                    break;
                case "cheat":
                    // Task V1201-5: cheat:<code lines joined by +> (several codes: cheat:A;B). Needs the core to take retro_cheat_set.
                    Console.WriteLine($"cheat {p[1]} -> {(core.ApplyCheats(p[1].Split(';')) ? "applied" : "core has no cheat functions")} @ frame {frame}");
                    break;
                case "ram":
                    // Task V14-1b: a copy of RETRO_MEMORY_SYSTEM_RAM, for finding a game's RAM layout.
                    File.WriteAllBytes(Path.Combine(outDir, p[1] + ".ram"), LiveCheck.SystemRamCopy(core));
                    Console.WriteLine($"ram {p[1]}.ram @ frame {frame}");
                    break;
                default:
                    throw new FormatException("unknown debug-run step: " + step);
            }
        }

        Console.WriteLine($"done, frame={frame}");
    }

    /// <summary>Verification only (task V1-4, --controller-setup-check): attaches a virtual gamepad, same
    /// SDL_AttachVirtualJoystick technique as ScriptedInput's --script-gamepad. Returns the joystick handle
    /// so PressForPrompt can drive it once each prompt actually appears — SDL only turns a virtual pad's
    /// button-state changes into SDL_EVENT_GAMEPAD_BUTTON_DOWN events once it's been opened as a gamepad,
    /// which only happens inside the caller's own loop once it processes this ADDED event, so presses can't
    /// be queued any earlier than that.</summary>
    private static unsafe nint AttachVirtualControllerForCheck()
    {
        var name = System.Runtime.InteropServices.Marshal.StringToHGlobalAnsi("Tallgrass virtual pad (setup check)");
        var desc = new Sdl3.VirtualJoystickDesc
        {
            Version = (uint)sizeof(Sdl3.VirtualJoystickDesc),
            Type = Sdl3.JoystickTypeGamepad,
            NButtons = 15,
            ButtonMask = (1u << 15) - 1,
            Name = name,
        };
        var virtualId = Sdl3.SDL_AttachVirtualJoystick(in desc);
        System.Runtime.InteropServices.Marshal.FreeHGlobal(name);
        if (virtualId == 0)
        {
            throw new InvalidOperationException("SDL_AttachVirtualJoystick failed: " + Sdl3.GetError());
        }

        return Sdl3.SDL_OpenJoystick(virtualId);
    }

    /// <summary>Verification only: presses the physical button bound to whichever action
    /// ControllerSetupSession is currently prompting for (ControllerSetupSession polls SDL_GetGamepadButton
    /// for the rising edge, so a never-released press is fine here since every prompt uses a distinct
    /// physical button). A and B deliberately press the OPPOSITE physical buttons from
    /// ControllerMapping.DefaultFor(Other) (East for A, South for B) so the resulting saved mapping is
    /// provably a real custom mapping, not just the default reapplied.</summary>
    /// <summary>Task D1-6: L, R, X, Y use ControllerMapping.DefaultFor's own physical buttons (shoulders for
    /// L/R, North/West for DS's X/Y) so --controller-setup-ds-check exercises the same 12-button DS layout.</summary>
    private static readonly Dictionary<JoypadButton, GamepadButton> CheckPhysicalButtons = new()
    {
        [JoypadButton.Up] = GamepadButton.DpadUp,
        [JoypadButton.Down] = GamepadButton.DpadDown,
        [JoypadButton.Left] = GamepadButton.DpadLeft,
        [JoypadButton.Right] = GamepadButton.DpadRight,
        [JoypadButton.A] = GamepadButton.East,
        [JoypadButton.B] = GamepadButton.South,
        [JoypadButton.Start] = GamepadButton.Start,
        [JoypadButton.Select] = GamepadButton.Back,
        [JoypadButton.L] = GamepadButton.LeftShoulder,
        [JoypadButton.R] = GamepadButton.RightShoulder,
        [JoypadButton.X] = GamepadButton.North,
        [JoypadButton.Y] = GamepadButton.West,
    };

    /// <summary>`--vpad-diag`: reproduces a real, confirmed SDL gap found while building task V1-4 (see
    /// findings-inbox.md) — on this machine's SDL 3.4.16, SDL_SetJoystickVirtualButton reports success
    /// (return true, no error) but SDL_GetJoystickButton and SDL_GetGamepadButton both report the button
    /// still up, forever, for an SDL_AttachVirtualJoystick-backed pad; a fresh clean-scratch A/B comparison
    /// of --script-gamepad vs the equivalent --script (keyboard) run against the same ROM confirms the
    /// pad's state genuinely never reaches the core either (every checkpoint's frame hash differs from the
    /// keyboard run's, and one checkpoint is bit-identical to the title screen — the game never left it).
    /// This means neither ScriptedInput's --script-gamepad nor a virtual pad can currently verify real
    /// gamepad input end-to-end on this machine; a real controller is the only way, same class of gap as
    /// V1-2/V1-1's W4/W11. Kept as a standing diagnostic for whoever investigates the SDL side of this.</summary>
    private static unsafe int RunVirtualPadDiag()
    {
        if (!Sdl3.SDL_Init(Sdl3.InitVideo | Sdl3.InitGamepad))
        {
            Console.WriteLine("SDL_Init failed: " + Sdl3.GetError());
            return 1;
        }

        Sdl3.SDL_CreateWindowAndRenderer("vpad-diag", 200, 100, 0, out var window, out var renderer);

        var name = System.Runtime.InteropServices.Marshal.StringToHGlobalAnsi("diag pad");
        var desc = new Sdl3.VirtualJoystickDesc
        {
            Version = (uint)sizeof(Sdl3.VirtualJoystickDesc),
            Type = Sdl3.JoystickTypeGamepad,
            NButtons = 15,
            ButtonMask = (1u << 15) - 1,
            Name = name,
        };
        var virtualId = Sdl3.SDL_AttachVirtualJoystick(in desc);
        System.Runtime.InteropServices.Marshal.FreeHGlobal(name);
        Console.WriteLine($"virtualId={virtualId} err={Sdl3.GetError()}");
        var joystick = Sdl3.SDL_OpenJoystick(virtualId);
        Console.WriteLine($"joystickHandle={joystick} err={Sdl3.GetError()}");

        nint gamepadHandle = 0;
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(3);
        while (DateTime.UtcNow < deadline)
        {
            while (Sdl3.SDL_PollEvent(out var e))
            {
                Console.WriteLine($"event type=0x{e.Type:x} which={e.GamepadWhich}");
                if (e.Type == Sdl3.EventGamepadAdded && gamepadHandle == 0)
                {
                    Console.WriteLine($"IsGamepad={Sdl3.SDL_IsGamepad(e.GamepadWhich)}");
                    gamepadHandle = Sdl3.SDL_OpenGamepad(e.GamepadWhich);
                    Console.WriteLine($"gamepadHandle={gamepadHandle} err={Sdl3.GetError()}");
                }
            }

            var setOk = Sdl3.SDL_SetJoystickVirtualButton(joystick, 0, true);
            var joyBtn = Sdl3.SDL_GetJoystickButton(joystick, 0);
            var gpBtn = gamepadHandle != 0 && Sdl3.SDL_GetGamepadButton(gamepadHandle, 0);
            Console.WriteLine($"tick setOk={setOk} SDL_GetJoystickButton(0)={joyBtn} SDL_GetGamepadButton(0)={gpBtn} err={Sdl3.GetError()}");
            Sdl3.SDL_DelayPrecise(200_000_000); // 200 ms
        }

        Sdl3.SDL_Quit();
        return 0;
    }

    private static void PressForPrompt(nint joystick, JoypadButton? prompt)
    {
        if (prompt is not { } action || !CheckPhysicalButtons.TryGetValue(action, out var physical))
        {
            return;
        }

        Sdl3.SDL_SetJoystickVirtualButton(joystick, PlayerInput.SdlButtonOf(physical), true);
    }

    internal static int HandleApplyPatch(string[] args, TextWriter? errorOut = null, TextWriter? standardOut = null)
    {
        errorOut ??= Console.Error;
        standardOut ??= Console.Out;
        if (args.Length != 4 && args.Length != 5)
        {
            errorOut.WriteLine("usage: --apply-patch <patch> <base> <out> [bsp-menu-answer]");
            return 1;
        }

        int? menuAnswer = null;
        if (args.Length == 5)
        {
            if (!int.TryParse(args[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var answer))
            {
                errorOut.WriteLine("the menu answer must be a number");
                return 1;
            }

            menuAnswer = answer;
        }

        return RunApplyPatch(args[1], args[2], args[3], menuAnswer, errorOut, standardOut);
    }

    private static int RunApplyPatch(string patchPath, string basePath, string outPath, int? menuAnswer = null, TextWriter? errorOut = null, TextWriter? standardOut = null)
    {
        errorOut ??= Console.Error;
        standardOut ??= Console.Out;
        try
        {
            byte[] result;
            if (string.Equals(Path.GetExtension(patchPath), ".bsp", StringComparison.OrdinalIgnoreCase))
            {
                var bsp = BspPatcher.Apply(RomPatcher.ReadPatchFile(patchPath), File.ReadAllBytes(basePath), (text, options) =>
                {
                    standardOut.WriteLine("patch asks: " + text + " | options: " + string.Join(" / ", options));
                    return menuAnswer;
                });
                if (bsp.Message.Length > 0)
                {
                    standardOut.WriteLine("patch says: " + bsp.Message);
                }

                result = bsp.Output;
            }
            else
            {
                result = RomPatcher.Apply(RomPatcher.ReadPatchFile(patchPath), File.ReadAllBytes(basePath));
            }

            var dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllBytes(outPath, result);
            standardOut.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"patched: {outPath} size={result.Length} crc32={RomHashes.Crc32Hex(result)} sha1={RomHashes.Sha1Hex(result)}"));
            return 0;
        }
        catch (PatchException ex)
        {
            errorOut.WriteLine("patch refused: " + ex.Message);
            return 2;
        }
        catch (IOException ex)
        {
            errorOut.WriteLine("file error: " + ex.Message);
            return 1;
        }
    }

    private static int RunPatchInfo(string patchPath)
    {
        try
        {
            var info = RomPatcher.Inspect(RomPatcher.ReadPatchFile(patchPath));
            Console.WriteLine(info.SourceCrc32 is null
                ? $"{info.Format} (no source check data)"
                : string.Create(CultureInfo.InvariantCulture,
                    $"{info.Format} sourceSize={info.SourceSize} sourceCrc32={info.SourceCrc32:X8} targetSize={info.TargetSize} targetCrc32={info.TargetCrc32:X8}"));
            return 0;
        }
        catch (PatchException ex)
        {
            Console.Error.WriteLine("patch unreadable: " + ex.Message);
            return 2;
        }
    }

    /// <summary>Task V200-27 (save check 13): what PKHeX reads in a save file, one line.</summary>
    private static int RunSaveSummary(string path)
    {
        if (!File.Exists(path) || !PKHeX.Core.SaveUtil.TryGetSaveFile(File.ReadAllBytes(path), out var sav))
        {
            Console.WriteLine($"summary none: {path} is not a save PKHeX reads");
            return 1;
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"summary type={sav.GetType().Name} checksums={sav.ChecksumsValid} played={sav.PlayedHours}:{sav.PlayedMinutes:00}:{sav.PlayedSeconds:00}"));
        return 0;
    }

    private static int RunHash(string path)
    {
        byte[] data;
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.Entries.OrderByDescending(e => e.Length).First();
            using var ms = new MemoryStream();
            using (var s = entry.Open())
            {
                s.CopyTo(ms);
            }

            data = ms.ToArray();
            Console.Write(entry.FullName + " ");
        }
        else
        {
            data = File.ReadAllBytes(path);
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"size={data.Length} crc32={RomHashes.Crc32Hex(data)} sha1={RomHashes.Sha1Hex(data)}"));
        return 0;
    }

    private static int RunRecordingInfo(string path)
    {
        var (recording, error) = InputRecording.Read(File.ReadAllBytes(path));
        if (recording is null)
        {
            Console.WriteLine($"FAIL {error}");
            return 1;
        }

        var h = recording.Header;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"OK system={h.System} rom={h.RomSha256} save={h.SaveSha256 ?? "none"} clock={h.ClockSeedUnix} core={h.Core} fps={h.Fps:0.###} comfortWrites={h.ComfortWrites} startState={recording.StartState.Length} frames={recording.FrameCount} runs={recording.Runs.Count} pressedFrames={recording.Frames().Count(f => f.Buttons != 0)} checkpoints={recording.Checkpoints.Count} distinctPictures={recording.Checkpoints.Select(c => c.Hash).Where(x => x != 0).Distinct().Count()}"));
        return 0;
    }

    private static int RunSpikeA(string corePath, string? romZip, string outDir)
    {
        Directory.CreateDirectory(outDir);
        if (!File.Exists(corePath))
        {
            return Fail(outDir, $"core not found: {corePath} (run tools\\win\\get-cores.ps1)");
        }

        if (romZip is null || !File.Exists(romZip))
        {
            return Fail(outDir, $"no .gb game found under test-games (looked from: {romZip})");
        }

        var rom = ExtractFirstGbRom(romZip);
        if (rom is null)
        {
            return Fail(outDir, $"no .gb/.gbc entry inside {romZip}");
        }

        var scratchDir = TempScratch.Shared("spike-a");
        Directory.CreateDirectory(scratchDir);

        using var core = new LibretroCore();
        core.Load(corePath, scratchDir);
        var sysInfo = core.GetSystemInfo();
        var libraryName = ReadAnsi(sysInfo.LibraryName);
        var libraryVersion = ReadAnsi(sysInfo.LibraryVersion);

        if (!core.LoadGame(null, rom))
        {
            return Fail(outDir, "retro_load_game failed");
        }

        const int frames = 600;
        for (var i = 0; i < frames; i++)
        {
            core.Run();
        }

        var report = string.Create(CultureInfo.InvariantCulture, $"""
            Tallgrass Spike A (task 0.4) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}
            core: {libraryName} {libraryVersion} ({Path.GetFileName(corePath)})
            game: {Path.GetFileName(romZip)}
            pixel format: {core.PixelFormatName()}
            video callbacks: {core.FrameCount} (requested {frames} retro_run calls)
            last frame: {core.LastFrameWidth}x{core.LastFrameHeight}
            last frame hash (SHA-256): {core.LastFrameHash()}
            audio frames (stereo sample pairs): {core.AudioFrameCount}
            RESULT PASSED
            """);
        File.WriteAllText(Path.Combine(outDir, "spike-a.txt"), report);
        Console.Write(report);
        return 0;
    }

    private static int Fail(string outDir, string reason)
    {
        var report = $"Tallgrass Spike A (task 0.4) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}\nRESULT FAILED: {reason}\n";
        File.WriteAllText(Path.Combine(outDir, "spike-a.txt"), report);
        Console.Write(report);
        return 1;
    }

    private static byte[]? ExtractFirstGbRom(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var entry = zip.Entries.FirstOrDefault(e =>
            e.Name.EndsWith(".gb", StringComparison.OrdinalIgnoreCase) ||
            e.Name.EndsWith(".gbc", StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            return null;
        }

        using var s = entry.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private static string? FirstGbZip(string gamesDir)
    {
        if (!Directory.Exists(gamesDir))
        {
            return null;
        }

        return Directory.EnumerateFiles(gamesDir, "*.zip")
            .Order(StringComparer.Ordinal)
            .FirstOrDefault(f => RomInfo.Identify(f).System is GameSystem.GameBoy or GameSystem.GameBoyColor);
    }

    /// <summary>Task OPS-9: runs nobody is watching (a scripted --play, --golden-boot, --soak, the *-check verbs, the spikes).
    /// They must never put up a modal Windows error box, since the box blocks the lane until a person closes it.</summary>
    /// <summary>Task V200-25b check aid: --look-fail makes the first look texture count as failed, so the fallback to whole pixels runs.</summary>
    internal static bool LookFail(string[] args) => args.Contains("--look-fail");

    internal static bool IsUnattended(string[] args) =>
        args.Contains("--script")
        || (args.Length > 0
            && (args[0] is "--golden-boot" or "--soak" or "--startup-check" or "--debug-run" or "--debug-run-file" or "--live-compare" or PacingBenchArgs.Flag
                || args[0].EndsWith("-check", StringComparison.Ordinal)
                || args[0].StartsWith("--spike", StringComparison.Ordinal)));

    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        return null;
    }

    internal static string ReadAnsi(IntPtr ptr) => ptr == IntPtr.Zero ? "" : System.Runtime.InteropServices.Marshal.PtrToStringAnsi(ptr) ?? "";
}
