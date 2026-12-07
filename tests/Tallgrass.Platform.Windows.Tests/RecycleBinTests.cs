using Xunit;

namespace Tallgrass.Platform.Windows.Tests;

/// <summary>V200-29b: RecycleBin.Send. Safe on a real PC: every test works in a fresh folder it creates under the test's own TEMP
/// (TestTempRedirect points it at artifacts/test-tmp inside the repo), touches only files it made there, and never lists or
/// empties the real Recycle Bin. One test sends its own small temp file to the bin (where it stays, as any delete in the app would).</summary>
public sealed class RecycleBinTests : IDisposable
{
    readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("tg-recyclebin-");

    public void Dispose()
    {
        try { _dir.Delete(recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void AMissingFileIsNotSentAndNothingIsCreated()
    {
        var path = Path.Combine(_dir.FullName, "missing.txt");
        Assert.False(RecycleBin.Send(path));
        Assert.False(File.Exists(path));
        Assert.Empty(_dir.EnumerateFileSystemInfos());
    }

    [Fact]
    public void AnEmptyPathIsNotSent()
    {
        Assert.False(RecycleBin.Send(""));
    }

    [Fact]
    public void AFolderIsNotSentAndStaysWithItsFile()
    {
        var sub = Directory.CreateDirectory(Path.Combine(_dir.FullName, "folder"));
        var inner = Path.Combine(sub.FullName, "keep.txt");
        File.WriteAllText(inner, "keep");
        Assert.False(RecycleBin.Send(sub.FullName));
        Assert.True(File.Exists(inner));
    }

    [Fact]
    public void AFileHeldOpenWithoutSharingStaysAndSendSaysFalse()
    {
        var path = Path.Combine(_dir.FullName, "locked.txt");
        File.WriteAllText(path, "locked");
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(RecycleBin.Send(path));
            Assert.True(File.Exists(path));
        }
        Assert.Equal("locked", File.ReadAllText(path));
    }

    [Fact]
    public void ItsOwnTempFileGoesToTheBinAndLeavesTheFolder()
    {
        // A drive without a bin (USB, network) would ask before deleting for good; this test only runs its send on a fixed drive.
        Assert.Equal(DriveType.Fixed, new DriveInfo(Path.GetPathRoot(_dir.FullName)!).DriveType);
        var path = Path.Combine(_dir.FullName, $"tallgrass-v200-29b-test-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "Tallgrass RecycleBinTests: safe to delete");
        var other = Path.Combine(_dir.FullName, "other.txt");
        File.WriteAllText(other, "stays");

        Assert.True(RecycleBin.Send(path, confirmPermanent: false));

        Assert.False(File.Exists(path));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void ARelativePathIsResolvedLikeAnyOtherPathOfAMissingFile()
    {
        Assert.False(RecycleBin.Send($"tallgrass-v200-29b-missing-{Guid.NewGuid():N}.txt"));
    }
}
