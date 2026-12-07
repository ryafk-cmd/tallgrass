using Xunit;

namespace Tallgrass.Core.Tests;

public sealed class CoreInfoTests
{
    [Fact]
    public void ReportsTheRealCoreNameAndVersionWhenTheCoreIsPresentAndNullForAFileThatIsNotACore()
    {
        var notACore = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-coreinfo-").FullName, "fake.dll");
        File.WriteAllBytes(notACore, [1, 2, 3, 4]);
        Assert.Null(CoreInfo.Describe(notACore));
        Assert.Null(CoreInfo.Describe(Path.Combine(Path.GetDirectoryName(notACore)!, "missing.dll")));

        // The pinned core lives in the repo's cores folder (a Windows dev checkout); skipped where it is absent.
        string? core = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && core is null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "cores", "mgba_libretro.dll");
            core = File.Exists(candidate) ? candidate : null;
        }

        if (core is null || !OperatingSystem.IsWindows())
        {
            return;
        }

        var text = CoreInfo.Describe(core);
        Assert.NotNull(text);
        Assert.Contains("mGBA", text, StringComparison.OrdinalIgnoreCase);
    }
}
