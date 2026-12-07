using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task D1-2: each system goes to its own core (melonDS for DS, mGBA for Gen 1-3), melonDS gets its
/// FreeBIOS/touch options, and the core is found in the installed or the dev-checkout cores folder.</summary>
public class SystemCoresTests
{
    [Theory]
    [InlineData(GameSystem.GameBoy, "mgba_libretro.dll")]
    [InlineData(GameSystem.GameBoyColor, "mgba_libretro.dll")]
    [InlineData(GameSystem.GameBoyAdvance, "mgba_libretro.dll")]
    [InlineData(GameSystem.NintendoDS, "melondsds_libretro.dll")] // V200-27 B9.5: melonDS DS is the default
    [InlineData(GameSystem.Nintendo3DS, "azahar_libretro.dll")]
    public void EachPlayableSystemHasItsCore(GameSystem system, string expected) =>
        Assert.Equal(expected, SystemCores.CoreFileName(system));

    [Theory]
    [InlineData(GameSystem.Nintendo3DS, true)]
    [InlineData(GameSystem.NintendoDS, false)]
    [InlineData(GameSystem.GameBoyAdvance, false)]
    public void Only3dsNeedsGpuAndAGameFileOnDisk(GameSystem system, bool expected)
    {
        Assert.Equal(expected, SystemCores.UsesHardwareRender(system));
        Assert.Equal(expected, SystemCores.LoadsFromDisk(system));
    }

    [Theory]
    [InlineData(GameSystem.Unknown)]
    public void UnwiredSystemsHaveNoCore(GameSystem system)
    {
        Assert.Null(SystemCores.CoreFileName(system));
        Assert.Null(SystemCores.ResolveCorePath(system, Path.GetTempPath()));
    }

    [Fact]
    public void DsGetsMelonDsOptionsIncludingDirectBoot()
    {
        var options = SystemCores.CoreOptions(GameSystem.NintendoDS, SystemCores.MelonDsFileName);

        Assert.Same(MelonDsCoreOptions.Variables, options);
        Assert.Equal("enabled", options["melonds_boot_directly"]); // FreeBIOS: never real BIOS/firmware
    }

    /// <summary>V200-27 B9.5: the default DS core is melonDS DS (flipped with the golden re-baseline after the pass rule held);
    /// TALLGRASS_DS_CORE=legacy still picks the old core.</summary>
    [Fact]
    public void DsCoreDefaultIsMelonDsDsAfterFlip()
    {
        Assert.True(SystemCores.DsDefaultIsNew);
        Assert.Equal(SystemCores.MelonDsDsFileName, SystemCores.DsCoreFileName(null));
        Assert.Equal(SystemCores.MelonDsDsFileName, SystemCores.DsCoreFileName(""));
        Assert.Equal(SystemCores.MelonDsDsFileName, SystemCores.DsCoreFileName("something-else"));
        Assert.Same(MelonDsDsCoreOptions.Variables, SystemCores.CoreOptions(GameSystem.NintendoDS));
    }

    [Theory]
    [InlineData("legacy", "melonds_libretro.dll")]
    [InlineData(" Legacy ", "melonds_libretro.dll")]
    [InlineData("melondsds", "melondsds_libretro.dll")]
    [InlineData("MelonDSDS", "melondsds_libretro.dll")]
    public void DsCoreEnvPicksEitherCore(string choice, string expected) =>
        Assert.Equal(expected, SystemCores.DsCoreFileName(choice));

    [Theory]
    [InlineData(@"C:\x\cores\melonds_libretro.dll", true)]
    [InlineData(@"C:\x\cores\MELONDSDS_LIBRETRO.DLL", false)]
    [InlineData("melondsds_libretro.dll", false)]
    [InlineData("melonds_libretro.dll", true)]
    public void IsLegacyDsCoreByFileName(string corePath, bool legacy) =>
        Assert.Equal(legacy, SystemCores.IsLegacyDsCore(corePath));

    [Fact]
    public void DsOptionsFollowTheCoreFile()
    {
        Assert.Same(MelonDsCoreOptions.Variables, SystemCores.CoreOptions(GameSystem.NintendoDS, @"C:\x\melonds_libretro.dll"));
        Assert.Same(MelonDsDsCoreOptions.Variables, SystemCores.CoreOptions(GameSystem.NintendoDS, @"C:\x\melondsds_libretro.dll"));
        Assert.Empty(SystemCores.CoreOptions(GameSystem.GameBoyAdvance, @"C:\x\melondsds_libretro.dll"));
    }

    [Fact]
    public void GenOneToThreeKeepsMgbaDefaults() =>
        Assert.Empty(SystemCores.CoreOptions(GameSystem.GameBoyAdvance));

    [Theory]
    [InlineData("Pokemon - Platinum Version (USA).nds", true)]
    [InlineData("Red.GB", true)]
    [InlineData("Gold.gbc", true)]
    [InlineData("Emerald.gba", true)]
    [InlineData("Sun.3ds", false)]
    [InlineData("readme.txt", false)]
    public void PicksPlayableZipEntries(string name, bool expected) =>
        Assert.Equal(expected, SystemCores.IsPlayableRomName(name));

    [Fact]
    public void ResolvesTheFirstFolderThatHasTheCore()
    {
        var root = Path.Combine(Path.GetTempPath(), "tallgrass-systemcores-" + Guid.NewGuid().ToString("N"));
        var installed = Path.Combine(root, "installed");
        var dev = Path.Combine(root, "dev");
        Directory.CreateDirectory(installed);
        Directory.CreateDirectory(dev);
        try
        {
            File.WriteAllBytes(Path.Combine(dev, "melondsds_libretro.dll"), [0]);
            Assert.Equal(Path.Combine(dev, "melondsds_libretro.dll"), SystemCores.ResolveCorePath(GameSystem.NintendoDS, installed, dev));

            File.WriteAllBytes(Path.Combine(installed, "melondsds_libretro.dll"), [0]);
            Assert.Equal(Path.Combine(installed, "melondsds_libretro.dll"), SystemCores.ResolveCorePath(GameSystem.NintendoDS, installed, dev));

            Assert.Null(SystemCores.ResolveCorePath(GameSystem.GameBoy, installed, dev)); // no mGBA in either folder
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
