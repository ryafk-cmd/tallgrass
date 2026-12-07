using System.Diagnostics;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V12-6: the randomizer launcher. No real randomizer jar is ever downloaded, so the runs here use a stand-in that
/// does what Universal Pokémon Randomizer ZX's command line does to the files (-i in, -o out, -l log).</summary>
public class RandomizerLauncherTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 16, 5, 0, TimeSpan.FromHours(10));
    private readonly string _work = Directory.CreateTempSubdirectory("tallgrass-randomizer-test-").FullName;
    private string Lib => Path.Combine(_work, "lib");
    private string Folder => Path.Combine(_work, "Randomizer");

    public void Dispose()
    {
        Directory.Delete(_work, recursive: true);
        GC.SuppressFinalize(this);
    }

    private LibraryEntry AddEmerald()
    {
        var rom = new byte[0x1000];
        Encoding.ASCII.GetBytes("POKEMON EMER").CopyTo(rom, 0xA0);
        Encoding.ASCII.GetBytes("BPEE").CopyTo(rom, 0xAC);
        rom[0xB2] = 0x96;
        Directory.CreateDirectory(Path.Combine(Lib, "GameBoyAdvance"));
        File.WriteAllBytes(Path.Combine(Lib, "GameBoyAdvance", "emerald.gba"), rom);
        var entry = new LibraryEntry(GameSystem.GameBoyAdvance, "Pokémon Emerald Version", "BPEE", "USA", 3, Path.Combine("GameBoyAdvance", "emerald.gba"),
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom)), DateTimeOffset.UtcNow, "emerald.gba");
        VersionedJson.Write(Path.Combine(Lib, "library.json"), new List<LibraryEntry> { entry });
        return entry;
    }

    private RandomizerSetup ReadySetup()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllBytes(Path.Combine(Folder, "PokeRandoZX.jar"), [0x50, 0x4B]);
        File.WriteAllBytes(Path.Combine(Folder, "Kaizo IronMon.rnqs"), [1]);
        File.WriteAllBytes(Path.Combine(Folder, "Random starters.rnqs"), [2]);
        return RandomizerLauncher.Locate(Folder, () => @"C:\Java\bin\java.exe");
    }

    private static string Arg(ProcessStartInfo psi, string flag) => psi.ArgumentList[psi.ArgumentList.IndexOf(flag) + 1];

    /// <summary>Stands in for the randomizer: writes the input ROM with one byte changed to -o, and a log beside it.</summary>
    private static (int, string) FakeRandomizer(ProcessStartInfo psi)
    {
        var rom = File.ReadAllBytes(Arg(psi, "-i"));
        rom[0x200] = 0x42;
        File.WriteAllBytes(Arg(psi, "-o"), rom);
        File.WriteAllText(Arg(psi, "-o") + ".log", "Randomization of Pokemon Emerald");
        return (0, "Randomized successfully!");
    }

    [Fact]
    public void AnEmptyFolderExplainsEverythingToSupplyAndNothingRuns()
    {
        var setup = RandomizerLauncher.Locate(Folder, () => null);

        Assert.False(setup.Ready);
        Assert.Contains("PokeRandoZX.jar", setup.WhatToSupply);
        Assert.Contains("never downloads", setup.WhatToSupply);
        Assert.Contains("Java", setup.WhatToSupply);
        Assert.Contains("Kaizo IronMon.rnqs", setup.WhatToSupply);
        Assert.Contains(Folder, setup.WhatToSupply);

        var result = RandomizerLauncher.Randomize(Lib, AddEmerald(), new RandomizerPreset("x", "x.rnqs"), setup,
            _ => throw new InvalidOperationException("must not run"));
        Assert.Equal(RandomizeStatus.NotReady, result.Status);
    }

    [Fact]
    public void WithOnlyTheJarAndJavaItAsksForPresetsOnly()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllBytes(Path.Combine(Folder, "PokeRandoZX-4.6.1.jar"), [0x50, 0x4B]);

        var setup = RandomizerLauncher.Locate(Folder, () => "java");

        Assert.EndsWith("PokeRandoZX-4.6.1.jar", setup.JarPath);
        Assert.DoesNotContain("PokeRandoZX.jar", setup.WhatToSupply);
        Assert.DoesNotContain("install Java", setup.WhatToSupply);
        Assert.Contains("Save Settings", setup.WhatToSupply);
    }

    [Fact]
    public void PresetsAreTheSavedSettingsFilesNamedAfterThemselves()
    {
        var setup = ReadySetup();

        Assert.True(setup.Ready);
        Assert.Null(setup.WhatToSupply);
        Assert.Equal(["Kaizo IronMon", "Random starters"], setup.Presets.Select(p => p.Name));
    }

    [Fact]
    public void ARunCallsTheRandomizersCommandLineAndShelvesTheResultAsAHackOfItsBaseWithTheLogBesideIt()
    {
        var emerald = AddEmerald();
        var setup = ReadySetup();
        ProcessStartInfo? seen = null;

        var result = RandomizerLauncher.Randomize(Lib, emerald, setup.Presets[0], setup, psi => { seen = psi; return FakeRandomizer(psi); }, () => Now);

        Assert.Equal(RandomizeStatus.Randomized, result.Status);
        Assert.Equal(@"C:\Java\bin\java.exe", seen!.FileName);
        Assert.Equal(["-jar", setup.JarPath!, "cli", "-s"], seen.ArgumentList.Take(4));
        Assert.StartsWith("preset", Path.GetFileName(seen.ArgumentList[4]));
        Assert.Equal("-l", seen.ArgumentList[^1]);
        var entry = result.Entry!;
        Assert.Equal("Pokémon Emerald · Kaizo IronMon · 30 Sep 16:05", entry.Title);
        Assert.True(entry.IsHack);
        Assert.Equal(emerald.Sha256, entry.BaseSha256);
        Assert.Equal("USA", entry.Region);
        Assert.Equal(3, entry.Generation);
        var rom = Path.Combine(Lib, entry.LibraryFileName);
        Assert.Equal(0x42, File.ReadAllBytes(rom)[0x200]);
        Assert.Equal("Randomization of Pokemon Emerald", File.ReadAllText(Path.ChangeExtension(rom, ".log")));
        Assert.Contains("Based on Pokémon Emerald", HackTileInfo.For(entry, new LibraryImporter(Lib).ReadManifest(), HackCatalogue.Empty)!.Lines);
    }

    [Fact]
    public void AFailedRunSaysWhyAndAddsNothing()
    {
        var emerald = AddEmerald();
        var setup = ReadySetup();

        var result = RandomizerLauncher.Randomize(Lib, emerald, setup.Presets[1], setup,
            _ => (1, "Loading ROM\nError: settings file is from a newer randomizer version\n"), () => Now);

        Assert.Equal(RandomizeStatus.Failed, result.Status);
        Assert.Contains("Random starters", result.Message);
        Assert.Contains("newer randomizer version", result.Message);
        Assert.Single(new LibraryImporter(Lib).ReadManifest());
    }

    [Fact]
    public void EveryPathJavaIsGivenIsPlainAsciiEvenForAnAccentedPresetName()
    {
        // V12-7 review M3: Java 8 on Windows reads its command line in the ANSI code page.
        var emerald = AddEmerald();
        Directory.CreateDirectory(Folder);
        File.WriteAllBytes(Path.Combine(Folder, "PokeRandoZX.jar"), [0x50, 0x4B]);
        File.WriteAllBytes(Path.Combine(Folder, "Kaizo \u26A1 Pok\u00E9.rnqs"), [1]);
        var setup = RandomizerLauncher.Locate(Folder, () => @"C:\Java\bin\java.exe");
        var seen = new List<string>();

        var result = RandomizerLauncher.Randomize(Lib, emerald, setup.Presets[0], setup, psi =>
        {
            seen.AddRange(new[] { Arg(psi, "-s"), Arg(psi, "-i"), Arg(psi, "-o") });
            Assert.Equal([1], File.ReadAllBytes(Arg(psi, "-s")));
            return FakeRandomizer(psi);
        }, () => Now);

        Assert.Equal(RandomizeStatus.Randomized, result.Status);
        Assert.All(seen, p => Assert.True(p.All(c => c < 128), p));
        Assert.Contains("Kaizo", result.Entry!.Title);
        Assert.True(File.Exists(Path.ChangeExtension(Path.Combine(Lib, result.Entry.LibraryFileName), ".log")));
    }

    [Fact]
    public void JavaThatCannotStartIsAPlainFailureNotACrash()
    {
        var emerald = AddEmerald();
        var setup = ReadySetup();

        var result = RandomizerLauncher.Randomize(Lib, emerald, setup.Presets[0], setup,
            _ => throw new System.ComponentModel.Win32Exception(216, "not a valid Win32 application"), () => Now);

        Assert.Equal(RandomizeStatus.Failed, result.Status);
        Assert.Contains("Java could not be started", result.Message);
        Assert.Single(new LibraryImporter(Lib).ReadManifest());
    }

    [Fact]
    public void HacksAndUnsupportedSystemsAreNotOffered()
    {
        var emerald = AddEmerald();
        Assert.True(RandomizerLauncher.CanRandomize(emerald));
        Assert.False(RandomizerLauncher.CanRandomize(emerald with { IsHack = true }));
        Assert.False(RandomizerLauncher.CanRandomize(emerald with { System = GameSystem.Nintendo3DS }));
        Assert.Equal(RandomizeStatus.NotSupported,
            RandomizerLauncher.Randomize(Lib, emerald with { IsHack = true }, ReadySetup().Presets[0], ReadySetup(), FakeRandomizer).Status);
    }

    /// <summary>The real process path, with a batch file standing in for java.exe: arguments reach it in order (paths with spaces
    /// intact), its exit code and output come back, and the file it writes is shelved.</summary>
    [Fact]
    public void TheRealProcessRunnerPassesTheArgumentsAndReadsTheResult()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var emerald = AddEmerald();
        var setup = ReadySetup();
        var fakeJava = Path.Combine(_work, "fake java.cmd");
        // %1=-jar %2=jar %3=cli %4=-s %5=settings %6=-i %7=input %8=-o %9=output
        File.WriteAllText(fakeJava, "@copy /y %7 %9 >nul\r\n@echo Randomized successfully!\r\n");

        var result = RandomizerLauncher.Randomize(Lib, emerald, setup.Presets[0], setup with { JavaPath = fakeJava }, clock: () => Now);

        Assert.Equal(RandomizeStatus.Randomized, result.Status);
        Assert.Equal(File.ReadAllBytes(Path.Combine(Lib, emerald.LibraryFileName)), File.ReadAllBytes(Path.Combine(Lib, result.Entry!.LibraryFileName)));
    }
}
