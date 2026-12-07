using System.Globalization;
using System.IO.Compression;
using Tallgrass.Core;
using Tallgrass.Player.Libretro;

namespace Tallgrass.Player;

/// <summary>Golden boot suite (task V1-5 / 1.2, DS added in D1-8): boots each v1 test game (Red, Gold, Emerald) in the real mGBA core for a
/// fixed number of frames and compares the last frame's hash and the audio frame count against a checked-in baseline
/// (tools/golden-baseline.txt). A missing core, a game that will not load, an unchanged-from-black picture, no audio,
/// or a hash that moved makes the suite FAIL, so a deliberately broken core path fails tools\win\run-selftest.cmd.
/// Games are matched by file name in the games folder; a game that is not supplied is reported as SKIPPED, not passed.</summary>
internal static class GoldenBoot
{
    public const int Frames = 600;

    private static readonly (string Key, string NameContains)[] Games =
    [
        ("red", "- Red Version"),
        ("gold", "- Gold Version"),
        ("emerald", "- Emerald Version"),
    ];

    public static int Run(string gamesDir, string outDir, string corePath, string baselinePath, bool updateBaseline)
    {
        Directory.CreateDirectory(outDir);
        var lines = new List<string> { $"Tallgrass golden boot suite (V1-5) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}", $"core: {corePath}", $"frames per game: {Frames}" };
        var baseline = ReadBaseline(baselinePath);
        var fresh = new List<string>();
        var failed = 0;
        var ran = 0;

        if (!File.Exists(corePath))
        {
            lines.Add($"FAIL core not found: {corePath}");
            return Finish(lines, outDir, 1);
        }

        foreach (var (key, nameContains) in Games)
        {
            var file = Directory.Exists(gamesDir)
                ? Directory.EnumerateFiles(gamesDir, "*.zip").Order(StringComparer.Ordinal)
                    .FirstOrDefault(f => Path.GetFileName(f).Contains(nameContains, StringComparison.Ordinal))
                : null;
            if (file is null)
            {
                lines.Add($"SKIP {key}: no game with '{nameContains}' in {gamesDir}");
                continue;
            }

            var rom = ReadRom(file);
            if (rom is null)
            {
                lines.Add($"FAIL {key}: no .gb/.gbc/.gba inside {Path.GetFileName(file)}");
                failed++;
                continue;
            }

            ran++;
            try
            {
                var (hash, audio, w, h) = Boot(corePath, rom);
                var problem = Check(key, hash, audio, baseline);
                fresh.Add($"{key}|{Frames}|{hash}|{audio}");
                if (problem is null)
                {
                    lines.Add($"PASS {key}: {w}x{h} hash {hash[..16]}.. audio frames {audio}{(baseline.ContainsKey(key) ? "" : " (no baseline yet)")}");
                }
                else
                {
                    lines.Add($"FAIL {key}: {problem}");
                    failed++;
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or DllNotFoundException or BadImageFormatException)
            {
                lines.Add($"FAIL {key}: core would not run: {ex.Message}");
                failed++;
            }
        }

        // Task DS-CLK: the DS entries run with the core's RTC pinned (tools/docker/melonds/tallgrass-rtc-pin.patch reads this
        // variable with the Win32 call), so Platinum's time of day no longer depends on when the suite runs. Unset afterwards:
        // the shipped player always follows the PC clock.
        // V200-27 (B7): melonDS DS takes the same instant as absolute core options (DsGolden) instead.
        var pinClockVariable = SystemCores.IsLegacyDsCore(SystemCores.DsCoreFileName());
        if (pinClockVariable)
        {
            Environment.SetEnvironmentVariable(DsClockVariable, DsClockPinned);
        }

        try
        {
            ran += RunDs(gamesDir, corePath, outDir, baseline, lines, fresh, ref failed);
            RunDsContinue(gamesDir, corePath, outDir, baseline, lines, fresh, ref failed);
        }
        finally
        {
            Environment.SetEnvironmentVariable(DsClockVariable, null);
        }

        if (ran == 0)
        {
            lines.Add("FAIL no golden game was found to boot");
            failed++;
        }

        if (updateBaseline && failed == 0)
        {
            File.WriteAllLines(baselinePath, ["# key|frames|last-frame SHA-256|audio frames  (tools/golden-baseline.txt; regenerate with --golden-boot ... --update-baseline)", .. fresh]);
            lines.Add($"baseline written: {baselinePath}");
        }

        return Finish(lines, outDir, failed == 0 ? 0 : 1);
    }

    // Task D1-8: DS boot + touch probe. Platinum (USA) runs under melonDS FreeBIOS through the new-game intro to the
    // "touch a button on the Touch Screen" prompt (hash "platinum"), then a stylus press on YES must change the picture
    // (hash "platinum-touch"), so a regression in DsScreens/stylus mapping fails the suite. Skipped when Platinum or the
    // melonDS core is not supplied next to the mGBA one (the packaged smoke test requires both).
    private const string DsPromptScript =
        "wait:1500,press:Start:6,wait:600,press:A:6,wait:120," +
        "press:A:6,wait:90,press:A:6,wait:90,press:A:6,wait:90,press:A:6,wait:90,press:A:6,wait:90," +
        "press:A:6,wait:90,press:A:6,wait:90,press:A:6,wait:90,press:A:6,wait:90,press:A:6,wait:90," +
        "press:A:6,wait:90,press:A:6,wait:90,press:A:6,wait:90,press:A:6,wait:90,press:A:6,wait:90," +
        "press:Down:6,wait:20,press:Down:6,wait:20,press:A:6,wait:90,press:A:6,wait:90,press:A:6,wait:90," +
        "press:A:6,wait:90,press:A:6,wait:90,press:A:6,wait:90," +
        // DS-FW (1 Oct): the script above ends on the "active buttons" explanation, not the prompt (the old probe's touch
        // only advanced that text; with the patched core's working Wi-Fi the timing there shifted and it stopped doing so).
        // Two more beats reach the real YES/NO prompt, whose frame equals the pre-DS-FW post-touch baseline (1a7e1afa..).
        "press:A:6,wait:90,press:A:6,wait:210";

    // Task D1-10: the click goes through a real 512x768 window (default stacked, 2x): the touch screen starts at window y 384, so
    // window (241,549) is touch-screen pixel (120,82) via Place -> StylusMapping -> FramePointer. Its hash must still match the
    // baseline first recorded with the direct touch:120:82 verb, so the window path is proven equal to the direct one.
    private const string DsTouchScript = "wtouch:512:768:241:549:8,wait:120";

    private static int RunDs(string gamesDir, string mgbaCorePath, string outDir, Dictionary<string, (string Hash, long Audio)> baseline, List<string> lines, List<string> fresh, ref int failed)
    {
        var file = Directory.Exists(gamesDir)
            ? Directory.EnumerateFiles(gamesDir, "*.zip").Order(StringComparer.Ordinal)
                .FirstOrDefault(f => Path.GetFileName(f).Contains("Platinum", StringComparison.Ordinal))
            : null;
        if (file is null)
        {
            lines.Add($"SKIP platinum: no game with 'Platinum' in {gamesDir}");
            return 0;
        }

        var dsCore = Path.Combine(Path.GetDirectoryName(mgbaCorePath) ?? ".", SystemCores.DsCoreFileName());
        if (!File.Exists(dsCore))
        {
            lines.Add($"FAIL platinum: melonDS core not found: {dsCore}");
            failed++;
            return 1;
        }

        var rom = RomFile.Read(file);
        if (rom is null)
        {
            lines.Add($"FAIL platinum: no .nds inside {Path.GetFileName(file)}");
            failed++;
            return 1;
        }

        var scratch = TempScratch.ForRun("golden-boot-ds"); // V200 S0: this run's own folder (instance and pid), the only one it deletes
        if (Directory.Exists(scratch))
        {
            Directory.Delete(scratch, recursive: true);
        }

        Directory.CreateDirectory(scratch);
        try
        {
            using var core = new LibretroCore();
            RomFile.ApplyCoreOptions(core, GameSystem.NintendoDS, dsCore);
            DsGoldenClock(core, dsCore);
            core.Load(dsCore, scratch);
            if (!RomFile.LoadInto(core, GameSystem.NintendoDS, file, rom))
            {
                throw new InvalidOperationException("retro_load_game failed");
            }

            DsGoldenSave(core, dsCore, null); // a new game, as a player with no save gets it (0xFF cart)
            // V200-27 (B9): platinum.png and platinum-touch.png land beside golden-boot.txt (a snap runs no frame), so a
            // core A/B can compare the pictures as well as the hashes.
            var quiet = outDir;
            Directory.CreateDirectory(quiet);
            var stdout = Console.Out;
            Console.SetOut(TextWriter.Null);
            try
            {
                Program.DriveScript(core, DsPromptScript + ",snap:platinum", quiet);
            }
            finally
            {
                Console.SetOut(stdout);
            }

            var promptHash = core.LastFrameHash();
            var promptAudio = core.AudioFrameCount;
            var promptProblem = Check("platinum", promptHash, promptAudio, baseline);
            fresh.Add($"platinum|{DsFrames(DsPromptScript)}|{promptHash}|{promptAudio}");
            lines.Add(promptProblem is null
                ? $"PASS platinum: {core.LastFrameWidth}x{core.LastFrameHeight} hash {promptHash[..16]}.. audio frames {promptAudio}{(baseline.ContainsKey("platinum") ? "" : " (no baseline yet)")}"
                : $"FAIL platinum: {promptProblem}");
            failed += promptProblem is null ? 0 : 1;

            Console.SetOut(TextWriter.Null);
            try
            {
                Program.DriveScript(core, DsTouchScript + ",snap:platinum-touch", quiet);
            }
            finally
            {
                Console.SetOut(stdout);
            }

            var touchHash = core.LastFrameHash();
            var touchAudio = core.AudioFrameCount;
            var touchProblem = touchHash == promptHash ? "stylus press on YES did not change the picture (touch mapping broken)" : Check("platinum-touch", touchHash, touchAudio, baseline);
            fresh.Add($"platinum-touch|{DsFrames(DsPromptScript) + DsFrames(DsTouchScript)}|{touchHash}|{touchAudio}");
            lines.Add(touchProblem is null
                ? $"PASS platinum-touch: hash {touchHash[..16]}.. audio frames {touchAudio}{(baseline.ContainsKey("platinum-touch") ? "" : " (no baseline yet)")}"
                : $"FAIL platinum-touch: {touchProblem}");
            failed += touchProblem is null ? 0 : 1;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or DllNotFoundException or BadImageFormatException)
        {
            lines.Add($"FAIL platinum: core would not run: {ex.Message}");
            failed++;
        }
        finally
        {
            try
            {
                Directory.Delete(scratch, recursive: true);
            }
            catch (IOException)
            {
            }
        }

        return 1;
    }

    // Task DS-CONT: real Platinum boots from a copy of the D1-4 in-game save through title -> CONTINUE -> the bedroom overworld.
    // A core rebuild without Wi-Fi calibration shows "A communication error has occurred" and a white screen there (DS-FW),
    // so the last frame's hash catches it. The save is a git-ignored fixture: <games folder>\fixtures\platinum-d1-4.sav.
    private const string DsClockVariable = "TALLGRASS_DS_RTC";

    /// <summary>2026-01-15 12:00:00 UTC (noon, so Platinum shows daytime) as unix seconds.</summary>
    private const string DsClockPinned = "1768478400";

    private const string DsContinueScript =
        "wait:1500,press:Start:6,wait:900,press:A:6,wait:300,press:A:6,wait:300,press:A:6,wait:600,snap:platinum-continue";

    private static void RunDsContinue(string gamesDir, string mgbaCorePath, string outDir, Dictionary<string, (string Hash, long Audio)> baseline, List<string> lines, List<string> fresh, ref int failed)
    {
        var save = Path.Combine(gamesDir, "fixtures", "platinum-d1-4.sav");
        var file = Directory.Exists(gamesDir)
            ? Directory.EnumerateFiles(gamesDir, "*.zip").Order(StringComparer.Ordinal)
                .FirstOrDefault(f => Path.GetFileName(f).Contains("Platinum", StringComparison.Ordinal))
            : null;
        var dsCore = Path.Combine(Path.GetDirectoryName(mgbaCorePath) ?? ".", SystemCores.DsCoreFileName());
        if (file is null || !File.Exists(save) || !File.Exists(dsCore))
        {
            lines.Add($"SKIP platinum-continue: needs Platinum, the melonDS core and {save}");
            return;
        }

        var rom = RomFile.Read(file);
        if (rom is null)
        {
            lines.Add($"FAIL platinum-continue: no .nds inside {Path.GetFileName(file)}");
            failed++;
            return;
        }

        var scratch = TempScratch.ForRun("golden-boot-ds-continue"); // V200 S0: this run's own folder
        if (Directory.Exists(scratch))
        {
            Directory.Delete(scratch, recursive: true);
        }

        Directory.CreateDirectory(scratch);
        try
        {
            // melonDS names its save after the path's file name inside the save directory (the scratch folder).
            // V200-27: melonDS DS reads no save file; the fixture goes in through SAVE_RAM as the Player does it (DsSaveRam).
            if (SystemCores.IsLegacyDsCore(dsCore))
            {
                File.Copy(save, Path.Combine(scratch, Path.GetFileNameWithoutExtension(file) + ".sav"));
            }

            using var core = new LibretroCore();
            RomFile.ApplyCoreOptions(core, GameSystem.NintendoDS, dsCore);
            DsGoldenClock(core, dsCore);
            core.Load(dsCore, scratch);
            if (!RomFile.LoadInto(core, GameSystem.NintendoDS, file, rom))
            {
                throw new InvalidOperationException("retro_load_game failed");
            }

            DsGoldenSave(core, dsCore, File.ReadAllBytes(save));

            var quiet = outDir; // the snapshot (platinum-continue.png) lands beside golden-boot.txt for a human look
            Directory.CreateDirectory(quiet);
            var stdout = Console.Out;
            Console.SetOut(TextWriter.Null);
            try
            {
                Program.DriveScript(core, DsContinueScript, quiet);
            }
            finally
            {
                Console.SetOut(stdout);
            }

            var hash = core.LastFrameHash();
            var audio = core.AudioFrameCount;
            var problem = Check("platinum-continue", hash, audio, baseline);
            fresh.Add($"platinum-continue|{DsFrames(DsContinueScript)}|{hash}|{audio}");
            // V14-8 (1 Oct) had to WARN here because Platinum's overworld followed the host clock; DS-CLK pinned the core's RTC
            // (see Run), so a changed frame is a real failure again.
            lines.Add(problem is null
                ? $"PASS platinum-continue: {core.LastFrameWidth}x{core.LastFrameHeight} hash {hash[..16]}.. audio frames {audio}{(baseline.ContainsKey("platinum-continue") ? "" : " (no baseline yet)")}"
                : $"FAIL platinum-continue: {problem}");
            failed += problem is null ? 0 : 1;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or DllNotFoundException or BadImageFormatException)
        {
            lines.Add($"FAIL platinum-continue: core would not run: {ex.Message}");
            failed++;
        }
        finally
        {
            try
            {
                Directory.Delete(scratch, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>Frames a DriveScript string runs (wait/touch/press steps), for the baseline file's frames column.</summary>
    /// <summary>V200-27 (B7): melonDS DS gets the golden instant (2026-01-15 12:00:00) as core options; the legacy core reads
    /// TALLGRASS_DS_RTC instead.</summary>
    private static void DsGoldenClock(LibretroCore core, string dsCore)
    {
        if (!SystemCores.IsLegacyDsCore(dsCore))
        {
            foreach (var (key, value) in MelonDsDsCoreOptions.GoldenClock)
            {
                core.Variables[key] = value;
            }
        }
    }

    /// <summary>V200-27 (B5): on melonDS DS the save goes in through SAVE_RAM before the first frame (DsSaveRam.Buffer: the
    /// fixture, or all 0xFF for a new game), and must read back equal.</summary>
    private static void DsGoldenSave(LibretroCore core, string dsCore, byte[]? save)
    {
        if (SystemCores.IsLegacyDsCore(dsCore))
        {
            return;
        }

        var size = core.GetSaveRam().Length;
        if (size == 0)
        {
            throw new InvalidOperationException("melonDS DS reports no save RAM");
        }

        var buffer = DsSaveRam.Buffer(save, size);
        core.SetSaveRam(buffer);
        if (!core.GetSaveRam().AsSpan().SequenceEqual(buffer))
        {
            throw new InvalidOperationException("melonDS DS did not take the save");
        }
    }

    private static int DsFrames(string script)
    {
        var total = 0;
        foreach (var step in script.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = step.Split(':');
            total += p[0] switch
            {
                "wait" => int.Parse(p[1], CultureInfo.InvariantCulture),
                "press" => int.Parse(p[2], CultureInfo.InvariantCulture) + 1,
                "touch" => int.Parse(p[3], CultureInfo.InvariantCulture) + 1,
                "wtouch" => int.Parse(p[5], CultureInfo.InvariantCulture) + 1,
                _ => 0,
            };
        }

        return total;
    }

    private static string? Check(string key, string hash, long audio, Dictionary<string, (string Hash, long Audio)> baseline)
    {
        if (audio <= 0)
        {
            return "core produced no audio";
        }

        if (baseline.TryGetValue(key, out var expected))
        {
            if (!string.Equals(expected.Hash, hash, StringComparison.OrdinalIgnoreCase))
            {
                return $"frame hash changed: expected {expected.Hash[..16]}.., got {hash[..16]}.. (audio frames {audio})";
            }

            if (expected.Audio != audio)
            {
                return $"audio frame count changed: expected {expected.Audio}, got {audio}";
            }
        }

        return null;
    }

    private static (string Hash, long Audio, int W, int H) Boot(string corePath, byte[] rom)
    {
        var scratch = TempScratch.Shared("golden-boot");
        Directory.CreateDirectory(scratch);
        using var core = new LibretroCore();
        core.Load(corePath, scratch);
        if (!core.LoadGame(null, rom))
        {
            throw new InvalidOperationException("retro_load_game failed");
        }

        for (var i = 0; i < Frames; i++)
        {
            core.Run();
        }

        return (core.LastFrameHash(), core.AudioFrameCount, (int)core.LastFrameWidth, (int)core.LastFrameHeight);
    }

    private static Dictionary<string, (string Hash, long Audio)> ReadBaseline(string path)
    {
        var map = new Dictionary<string, (string, long)>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return map;
        }

        foreach (var line in File.ReadLines(path).Where(l => l.Length > 0 && l[0] != '#'))
        {
            var p = line.Split('|');
            if (p.Length == 4 && long.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var audio))
            {
                map[p[0]] = (p[2], audio);
            }
        }

        return map;
    }

    private static byte[]? ReadRom(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var entry = zip.Entries.FirstOrDefault(e =>
            e.Name.EndsWith(".gb", StringComparison.OrdinalIgnoreCase) ||
            e.Name.EndsWith(".gbc", StringComparison.OrdinalIgnoreCase) ||
            e.Name.EndsWith(".gba", StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            return null;
        }

        using var ms = new MemoryStream();
        using (var s = entry.Open())
        {
            s.CopyTo(ms);
        }

        return ms.ToArray();
    }

    private static int Finish(List<string> lines, string outDir, int rc)
    {
        lines.Add(rc == 0 ? "RESULT PASSED" : "RESULT FAILED");
        var text = string.Join('\n', lines) + "\n";
        File.WriteAllText(Path.Combine(outDir, "golden-boot.txt"), text);
        Console.Write(text);
        return rc;
    }
}
