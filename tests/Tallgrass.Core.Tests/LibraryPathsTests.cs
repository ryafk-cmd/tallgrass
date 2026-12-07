using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V114-7: DefaultRoot follows the active profile, and is exactly today's library when there is no profile store.</summary>
public sealed class LibraryPathsTests
{
    [Fact]
    public void DefaultRootIsTheHomeLibraryWithoutAProfileStoreAndTheActiveProfileWithOne()
    {
        if (LibraryPaths.Profiles is { } store)
        {
            Assert.Equal(store.ActiveLibraryRoot, LibraryPaths.DefaultRoot);
            Assert.Equal(store.DefaultLibraryRoot, LibraryPaths.HomeRoot);
        }
        else
        {
            Assert.Equal(LibraryPaths.HomeRoot, LibraryPaths.DefaultRoot);
        }
    }

    [Fact]
    public void ProfilesAreOffWhenTheLibraryFolderIsSetByHand()
    {
        var env = Environment.GetEnvironmentVariable("TALLGRASS_LIBRARY");
        if (string.IsNullOrEmpty(env))
        {
            return;
        }

        Assert.Null(LibraryPaths.Profiles);
        Assert.Equal(LibraryPaths.HomeRoot, LibraryPaths.DefaultRoot);
    }

    /// <summary>V200-19 LF C3: TALLGRASS_TEST_APP_HOME stands in for %AppData%\Tallgrass only under TALLGRASS_INSTANCE and only as a
    /// full path, so a bare launch never follows it; a pointer written there to a gone folder gives the missing-library notice.</summary>
    [Fact]
    public void TheTestAppHomeIsHonouredOnlyUnderAnInstanceAndOnlyAsAFullPath()
    {
        var scratch = Directory.CreateTempSubdirectory("tallgrass-lf-c3-").FullName;
        try
        {
            Assert.Equal(scratch, LibraryPaths.TestAppHome("v200-19-final", scratch));
            Assert.Null(LibraryPaths.TestAppHome(null, scratch));
            Assert.Null(LibraryPaths.TestAppHome("", scratch));
            Assert.Null(LibraryPaths.TestAppHome("  ", scratch));
            Assert.Null(LibraryPaths.TestAppHome("v200-19-final", null));
            Assert.Null(LibraryPaths.TestAppHome("v200-19-final", ""));
            Assert.Null(LibraryPaths.TestAppHome("v200-19-final", @"relative\home"));

            var gone = Path.Combine(scratch, "unplugged", "Library");
            File.WriteAllText(Path.Combine(scratch, LibraryLocation.PointerFileName), gone);
            var missing = LibraryLocation.MissingMoved(LibraryPaths.TestAppHome("v200-19-final", scratch)!, Directory.Exists);
            Assert.Equal(new MissingLibraryInfo(gone, MissingLibraryKind.Gone), missing);
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }
}
