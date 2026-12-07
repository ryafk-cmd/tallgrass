using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V114-5: the portable-mode path resolver is a pure function of (base folder, env override, which files exist).</summary>
public sealed class AppDataRootTests
{
    private static Func<string, bool> Files(params string[] present) =>
        path => present.Any(p => string.Equals(Path.GetFullPath(p), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));

    private static string Throws() => throw new InvalidOperationException("the user-profile folder must not be asked for");

    private static readonly string Stick = Path.Combine(Path.GetTempPath(), "stick", "Tallgrass");

    [Fact]
    public void WithoutAMarkerTheDataGoesToTheUserFolder()
    {
        var current = Path.Combine(Stick, "current");
        var user = Path.Combine(Path.GetTempPath(), "user-appdata");

        var library = AppDataRoot.Resolve("Library", null, current, Files(Path.Combine(Stick, "Update.exe")), () => user);

        Assert.Equal(Path.Combine(user, "Tallgrass", "Library"), library);
    }

    [Fact]
    public void AMarkerBesideUpdateExeMovesEverythingIntoADataFolderNextToIt()
    {
        var current = Path.Combine(Stick, "current");
        var files = Files(Path.Combine(Stick, "Update.exe"), Path.Combine(Stick, AppDataRoot.MarkerName));

        Assert.Equal(Path.Combine(Stick, "data", "Library"), AppDataRoot.Resolve("Library", null, current, files, Throws));
        Assert.Equal(Path.Combine(Stick, "data", "logs"), AppDataRoot.Resolve("logs", null, current, files, Throws));
        Assert.Equal(Path.Combine(Stick, "data", "Randomizer"), AppDataRoot.Resolve("Randomizer", null, current, files, Throws));
        Assert.Equal(Path.Combine(Stick, "data", "play"), AppDataRoot.Resolve("play", null, current, files, Throws));
    }

    [Fact]
    public void AMarkerInsideCurrentIsIgnoredWhenAnUpdateExeSitsAbove()
    {
        // An update replaces current\ and would delete a marker placed there, so it must not be what turns portable mode on.
        var current = Path.Combine(Stick, "current");
        var files = Files(Path.Combine(Stick, "Update.exe"), Path.Combine(current, AppDataRoot.MarkerName));

        Assert.Null(AppDataRoot.PortableHome(current, files));
    }

    [Fact]
    public void WithNoUpdateExeTheMarkerBesideTheExeCounts()
    {
        var folder = Path.Combine(Path.GetTempPath(), "copied-build");
        var files = Files(Path.Combine(folder, AppDataRoot.MarkerName));

        Assert.Equal(Path.GetFullPath(folder), AppDataRoot.PortableHome(folder + Path.DirectorySeparatorChar, files));
        Assert.Equal(Path.Combine(folder, "data", "Library"), AppDataRoot.Resolve("Library", null, folder, files, Throws));
    }

    [Fact]
    public void AnEnvOverrideWinsOverTheMarkerAndTheUserFolder()
    {
        var files = Files(Path.Combine(Stick, "Update.exe"), Path.Combine(Stick, AppDataRoot.MarkerName));

        Assert.Equal("X:/custom", AppDataRoot.Resolve("Library", "X:/custom", Path.Combine(Stick, "current"), files, Throws));
        Assert.Equal(Path.Combine(Stick, "data", "Library"), AppDataRoot.Resolve("Library", "", Path.Combine(Stick, "current"), files, Throws));
    }

    [Fact]
    public void ThisTestRunIsNotPortable()
    {
        Assert.False(AppDataRoot.IsPortable);
    }
}
