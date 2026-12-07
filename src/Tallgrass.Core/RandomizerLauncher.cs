using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Tallgrass.Core;

/// <summary>One randomizer preset: a settings file saved from Universal Pokémon Randomizer ZX (".rnqs"), named after the file.</summary>
public sealed record RandomizerPreset(string Name, string SettingsPath);

/// <summary>What the randomizer folder holds. <see cref="Ready"/> only with the jar, Java and at least one preset.</summary>
public sealed record RandomizerSetup(string Folder, string? JarPath, string? JavaPath, IReadOnlyList<RandomizerPreset> Presets)
{
    public bool Ready => JarPath is not null && JavaPath is not null && Presets.Count > 0;

    /// <summary>The plain explanation of what is missing (null when <see cref="Ready"/>).</summary>
    public string? WhatToSupply
    {
        get
        {
            if (Ready)
            {
                return null;
            }

            var steps = new List<string>();
            if (JarPath is null)
            {
                steps.Add($"put Universal Pokémon Randomizer ZX (the file PokeRandoZX.jar from its official GitHub release) in {Folder}; Tallgrass never downloads it");
            }

            if (JavaPath is null)
            {
                steps.Add("install Java 8 or newer, which the randomizer runs on");
            }

            if (Presets.Count == 0)
            {
                steps.Add($"open the randomizer, choose your settings and use \"Save Settings\" to save them into {Folder}, one file per preset, "
                    + "named after it (for example \"Kaizo IronMon.rnqs\", \"Trade evolutions fixed.rnqs\", \"Random starters.rnqs\")");
            }

            return "To randomize a game: " + string.Join("; ", steps) + ".";
        }
    }
}

public enum RandomizeStatus
{
    Randomized,
    NotReady,
    NotSupported,
    Failed,
}

public sealed record RandomizeResult(RandomizeStatus Status, LibraryEntry? Entry, string Message);

/// <summary>Task V12-6: runs a user-supplied Universal Pokémon Randomizer ZX on a game from the library with one of the user's
/// saved presets (its command line: <c>java -jar PokeRandoZX.jar cli -s &lt;settings&gt; -i &lt;rom&gt; -o &lt;new rom&gt; -l</c>)
/// and shelves the result as a hack of that game, with the randomizer's log beside it. The settings files are the randomizer's
/// own (tied to its version), so Tallgrass never writes them; it only lists the ones the user saved.</summary>
public static class RandomizerLauncher
{
    public const string SettingsExtension = ".rnqs";

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    private static readonly GameSystem[] Supported =
        [GameSystem.GameBoy, GameSystem.GameBoyColor, GameSystem.GameBoyAdvance, GameSystem.NintendoDS];

    /// <summary>%AppData%\Tallgrass\Randomizer (beside the library), unless TALLGRASS_RANDOMIZER names another folder.</summary>
    public static string DefaultFolder => AppDataRoot.ForThisRun("Randomizer", Environment.GetEnvironmentVariable("TALLGRASS_RANDOMIZER"));

    public static bool CanRandomize(LibraryEntry entry) => !entry.IsHack && Supported.Contains(entry.System);

    /// <summary>Looks in <paramref name="folder"/> for the jar and the presets, and for Java in JAVA_HOME, then PATH.</summary>
    public static RandomizerSetup Locate(string folder, Func<string?>? findJava = null)
    {
        string? jar = null;
        var presets = new List<RandomizerPreset>();
        if (Directory.Exists(folder))
        {
            var jars = Directory.EnumerateFiles(folder, "*.jar").Order(StringComparer.OrdinalIgnoreCase).ToList();
            jar = jars.FirstOrDefault(j => Path.GetFileName(j).StartsWith("PokeRandoZX", StringComparison.OrdinalIgnoreCase))
                ?? (jars.Count == 1 ? jars[0] : null);
            presets.AddRange(Directory.EnumerateFiles(folder, "*" + SettingsExtension)
                .Order(StringComparer.OrdinalIgnoreCase)
                .Select(p => new RandomizerPreset(Path.GetFileNameWithoutExtension(p), p)));
        }

        return new RandomizerSetup(folder, jar, (findJava ?? FindJava)(), presets);
    }

    /// <summary>Runs one randomization. <paramref name="run"/> starts the process and returns its exit code and output (a test
    /// seam; the default runs it for real with a 5-minute limit).</summary>
    public static RandomizeResult Randomize(
        string libraryRoot,
        LibraryEntry baseGame,
        RandomizerPreset preset,
        RandomizerSetup setup,
        Func<ProcessStartInfo, (int ExitCode, string Output)>? run = null,
        Func<DateTimeOffset>? clock = null)
    {
        ArgumentNullException.ThrowIfNull(libraryRoot);
        ArgumentNullException.ThrowIfNull(baseGame);
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(setup);
        if (!setup.Ready)
        {
            return new RandomizeResult(RandomizeStatus.NotReady, null, setup.WhatToSupply!);
        }

        if (!CanRandomize(baseGame))
        {
            return new RandomizeResult(RandomizeStatus.NotSupported, null,
                $"{baseGame.Title} cannot be randomized here: pick an original Game Boy, Game Boy Advance or DS game.");
        }

        if (RomInfo.ReadRom(Path.Combine(libraryRoot, baseGame.LibraryFileName)) is not { } rom)
        {
            return new RandomizeResult(RandomizeStatus.Failed, null, $"The game file for {baseGame.Title} could not be read.");
        }

        var now = (clock ?? (() => DateTimeOffset.Now))();
        var game = HackCatalogue.FriendlyGameName(baseGame.Title);
        var title = $"{game} · {preset.Name} · {now.ToString("d MMM HH:mm", CultureInfo.InvariantCulture)}";
        var stem = SafeName($"{game} {preset.Name} {now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture)}");
        var ext = Path.GetExtension(rom.Name);
        var scratch = Directory.CreateTempSubdirectory("tallgrass-randomizer-").FullName;
        try
        {
            // Java 8 on Windows reads its command line in the ANSI code page, so every path it is given is plain ASCII:
            // the preset is copied in under a fixed name and the result is renamed to the nice stem afterwards.
            var input = Path.Combine(scratch, "original" + ext);
            var output = Path.Combine(scratch, "randomized" + ext);
            var presetCopy = Path.Combine(scratch, "preset" + Path.GetExtension(preset.SettingsPath));
            File.WriteAllBytes(input, rom.Bytes);
            File.Copy(preset.SettingsPath, presetCopy, overwrite: true);
            var psi = new ProcessStartInfo(setup.JavaPath!)
            {
                WorkingDirectory = scratch,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var arg in new[] { "-jar", setup.JarPath!, "cli", "-s", presetCopy, "-i", input, "-o", output, "-l" })
            {
                psi.ArgumentList.Add(arg);
            }

            int code;
            string text;
            try
            {
                (code, text) = (run ?? RunProcess)(psi);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
            {
                return new RandomizeResult(RandomizeStatus.Failed, null,
                    $"Java could not be started for {baseGame.Title} ({ex.Message}). Check the Java installation, then try again.");
            }

            if (code != 0 || !File.Exists(output))
            {
                var last = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "";
                return new RandomizeResult(RandomizeStatus.Failed, null,
                    $"The randomizer could not randomize {baseGame.Title} with \"{preset.Name}\"" + (last.Length > 0 ? $": {last}" : "."));
            }

            var named = Path.Combine(scratch, stem + ext);
            File.Move(output, named);
            if (File.Exists(output + ".log"))
            {
                File.Move(output + ".log", named + ".log");
            }

            output = named;
            var imported = new LibraryImporter(libraryRoot).Import(output, _ => false, skipIfAlreadyImported: true, hack: new HackContext(title, baseGame));
            if (imported.Status is not (ImportStatus.Imported or ImportStatus.AlreadyInLibrary))
            {
                return new RandomizeResult(RandomizeStatus.Failed, null, "The randomized game could not be added to the library.");
            }

            var entry = imported.Entry!;
            var log = output + ".log";
            if (File.Exists(log))
            {
                File.Copy(log, Path.ChangeExtension(Path.Combine(libraryRoot, entry.LibraryFileName), ".log"), overwrite: true);
            }

            return new RandomizeResult(RandomizeStatus.Randomized, entry, $"Added {entry.Title}, randomized from {baseGame.Title}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RandomizeResult(RandomizeStatus.Failed, null, $"Could not randomize {baseGame.Title}: {ex.Message}");
        }
        finally
        {
            TryDelete(scratch);
        }
    }

    // The scratch folder is the child's working directory; if Java is still letting go of it, leaving it in %TEMP% is harmless.
    private static void TryDelete(string dir)
    {
        try
        {
            Directory.Delete(dir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static (int ExitCode, string Output) RunProcess(ProcessStartInfo psi)
    {
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Java did not start.");
        var output = new StringBuilder();
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) { lock (output) { output.AppendLine(e.Data); } } };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) { lock (output) { output.AppendLine(e.Data); } } };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(Timeout))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
            return (-1, "it ran for more than 5 minutes and was stopped");
        }

        process.WaitForExit();
        lock (output)
        {
            return (process.ExitCode, output.ToString());
        }
    }

    private static string? FindJava()
    {
        var exe = OperatingSystem.IsWindows() ? "java.exe" : "java";
        if (Environment.GetEnvironmentVariable("JAVA_HOME") is { Length: > 0 } home && File.Exists(Path.Combine(home, "bin", exe)))
        {
            return Path.Combine(home, "bin", exe);
        }

        return (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(dir => Path.Combine(dir.Trim('"'), exe))
            .FirstOrDefault(File.Exists);
    }

    private static string SafeName(string text)
    {
        var bad = Path.GetInvalidFileNameChars();
        return new string(text.Replace('é', 'e').Select(c => bad.Contains(c) ? '_' : c).ToArray());
    }
}
