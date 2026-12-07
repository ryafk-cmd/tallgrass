using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-24 (A1): the core stamp kept beside each save state.</summary>
public class StateStampTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-statestamp-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static readonly StateStamp Current = new(StateStamp.CurrentFormat, "mgba_libretro.dll", "7a12d6d4b9ac", "2.0.0");

    [Fact]
    public void StampRoundTrips()
    {
        Current.WriteFile(StateStamp.PathFor(_root, 2));

        Assert.Equal(Current, StateStamp.Read(_root, 2));
        Assert.True(File.Exists(Path.Combine(_root, "slot2.stamp")));
        Assert.False(StateStamp.IsOlder(StateStamp.Read(_root, 2), Current));
    }

    [Fact]
    public void AStateWithoutAStampIsOld()
    {
        Assert.Null(StateStamp.Read(_root, 0));
        Assert.True(StateStamp.IsOlder(null, Current));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"Format\":1,\"CoreFile\":\"mgba_libretro.dll\"}")]
    [InlineData("[1,2]")]
    public void ABrokenStampIsOld(string text)
    {
        File.WriteAllText(StateStamp.PathFor(_root, SaveStateManager.QuickSlot), text);

        var read = StateStamp.Read(_root, SaveStateManager.QuickSlot);

        Assert.Null(read);
        Assert.True(StateStamp.IsOlder(read, Current));
    }

    [Fact]
    public void ADifferentPinnedCommitIsOld()
    {
        Assert.True(StateStamp.IsOlder(Current with { CoreId = "0123456789ab" }, Current));
        Assert.True(StateStamp.IsOlder(Current with { CoreFile = "gpsp_libretro.dll" }, Current));
        Assert.False(StateStamp.IsOlder(Current with { CoreFile = "MGBA_LIBRETRO.DLL" }, Current));
    }

    [Fact]
    public void SameCoreNewerAppIsNotOld()
    {
        Assert.False(StateStamp.IsOlder(Current with { AppVersion = "1.9.0" }, Current));
        Assert.False(StateStamp.IsOlder(Current with { AppVersion = "" }, Current));
    }

    [Fact]
    public void ForCoreUsesThePinCommitElseTheReportedVersion()
    {
        var cores = Directory.CreateDirectory(Path.Combine(_root, "cores")).FullName;
        File.WriteAllText(Path.Combine(cores, CorePins.FileName),
            "{\"cores\":[{\"name\":\"mGBA\",\"file\":\"mgba_libretro.dll\",\"commit\":\"7a12d6d4b9acb14c0ae62c9166b6a2f3d08007f6\"}]}");

        var pinned = StateStamp.ForCore(cores, Path.Combine(cores, "mgba_libretro.dll"), "mGBA 0.11-212-7a12d6d", "2.0.0");
        var reported = StateStamp.ForCore(cores, "gpsp_libretro.dll", " gpSP v1.0 ", "2.0.0");
        var unknown = StateStamp.ForCore(cores, "gpsp_libretro.dll", null, "2.0.0");

        Assert.Equal(new StateStamp(StateStamp.CurrentFormat, "mgba_libretro.dll", "7a12d6d4b9ac", "2.0.0"), pinned);
        Assert.Equal("gpSP v1.0", reported.CoreId);
        Assert.Equal("unknown", unknown.CoreId);
        Assert.Equal("gpsp_libretro.dll", unknown.CoreFile);
    }

    [Fact]
    public void ForSystemFindsThePinnedCoreAboveTheStartFolder()
    {
        var cores = Directory.CreateDirectory(Path.Combine(_root, "cores")).FullName;
        File.WriteAllText(Path.Combine(cores, CorePins.FileName),
            "{\"cores\":[{\"name\":\"mGBA\",\"file\":\"mgba_libretro.dll\",\"commit\":\"7a12d6d4b9acb14c0ae62c9166b6a2f3d08007f6\"}]}");
        File.WriteAllBytes(Path.Combine(cores, "mgba_libretro.dll"), [0]);
        File.WriteAllBytes(Path.Combine(cores, SystemCores.DsCoreFileName()), [0]); // V200-27 B9.5: the default DS core file
        var app = Directory.CreateDirectory(Path.Combine(_root, "artifacts", "bin")).FullName;

        Assert.Equal(new StateStamp(StateStamp.CurrentFormat, "mgba_libretro.dll", "7a12d6d4b9ac", "2.0.0"), StateStamp.ForSystem(app, GameSystem.GameBoyAdvance, "2.0.0"));
        Assert.Null(StateStamp.ForSystem(app, GameSystem.NintendoDS, "2.0.0")); // the first cores\ holding it has no pin for it
    }

    [Fact]
    public void AnUnpinnedCoreBadgesOnlyMissingStamps()
    {
        Assert.Equal(StateStamp.OlderBadge, StateStamp.BadgeFor(null, null));
        Assert.Null(StateStamp.BadgeFor(Current with { CoreId = "melonDS 1.1" }, null));

        Assert.Equal(StateStamp.OlderBadge, StateStamp.BadgeFor(null, Current));
        Assert.Null(StateStamp.BadgeFor(Current, Current));
        Assert.Null(StateStamp.BadgeFor(Current with { AppVersion = "1.9.0" }, Current)); // same core: not old
        Assert.Equal(StateStamp.OlderBadge, StateStamp.BadgeFor(Current with { CoreId = "0123456789ab", AppVersion = "1.9.0" }, Current));
        Assert.Equal(StateStamp.DifferentBadge, StateStamp.BadgeFor(Current with { CoreId = "0123456789ab", AppVersion = "2.1.0" }, Current));
    }
}
