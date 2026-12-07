using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

public class SaveHistoryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-savehist-").FullName;
    private readonly string _liveSavePath;
    private readonly string _historyFolder;

    public SaveHistoryTests()
    {
        _liveSavePath = Path.Combine(_root, "live", "red.sav");
        _historyFolder = Path.Combine(_root, "history");
        Directory.CreateDirectory(Path.GetDirectoryName(_liveSavePath)!);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private void WriteLiveSave(string content) => File.WriteAllText(_liveSavePath, content);

    [Fact]
    public void SnapshotAtSessionEndKeepsAVersionedCopy()
    {
        WriteLiveSave("save-v1");
        var history = new SaveHistory(_historyFolder);

        var version = history.SnapshotSaveEnd(_liveSavePath);

        Assert.NotNull(version);
        Assert.True(File.Exists(Path.Combine(_historyFolder, version!.FileName)));
        Assert.Single(history.ListVersions());
    }

    [Fact]
    public void SnapshotWithNoLiveSaveReturnsNull()
    {
        var history = new SaveHistory(_historyFolder);
        Assert.Null(history.SnapshotSaveEnd(_liveSavePath));
        Assert.Empty(history.ListVersions());
    }

    [Fact]
    public void EverySessionEndAddsANewVersion()
    {
        var history = new SaveHistory(_historyFolder);
        WriteLiveSave("save-v1");
        history.SnapshotSaveEnd(_liveSavePath);
        WriteLiveSave("save-v2");
        history.SnapshotSaveEnd(_liveSavePath);

        Assert.Equal(2, history.ListVersions().Count);
    }

    [Fact]
    public void RestoreBacksUpTheCurrentSaveBeforeOverwriting()
    {
        var history = new SaveHistory(_historyFolder);
        WriteLiveSave("save-v1");
        var v1 = history.SnapshotSaveEnd(_liveSavePath)!;
        WriteLiveSave("save-v2 (unsaved to history yet)");

        history.Restore(_liveSavePath, v1);

        Assert.Equal("save-v1", File.ReadAllText(_liveSavePath));
        // the pre-restore live content (v2) must exist somewhere in history now, never just discarded
        var versions = history.ListVersions();
        Assert.Equal(2, versions.Count);
        Assert.Contains(versions, v => File.ReadAllText(Path.Combine(_historyFolder, v.FileName)) == "save-v2 (unsaved to history yet)");
    }

    [Fact]
    public void RestoringTheOldestOfAFullHistoryWorksAndKeepsTheCurrentSave()
    {
        var history = new SaveHistory(_historyFolder);
        for (var i = 0; i < SaveHistory.MaxVersions; i++)
        {
            WriteLiveSave($"save-{i}");
            history.SnapshotSaveEnd(_liveSavePath);
            Thread.Sleep(3);
        }

        var oldest = history.ListVersions()[^1];
        WriteLiveSave("save-current (not in history yet)");

        history.Restore(_liveSavePath, oldest);

        Assert.Equal("save-0", File.ReadAllText(_liveSavePath));
        var versions = history.ListVersions();
        Assert.Equal(SaveHistory.MaxVersions, versions.Count);
        Assert.Contains(versions, v => File.ReadAllText(Path.Combine(_historyFolder, v.FileName)) == "save-current (not in history yet)");
    }

    [Fact]
    public void RestoreWithNoCurrentLiveSaveJustWritesTheVersion()
    {
        var history = new SaveHistory(_historyFolder);
        WriteLiveSave("save-v1");
        var v1 = history.SnapshotSaveEnd(_liveSavePath)!;
        File.Delete(_liveSavePath);

        history.Restore(_liveSavePath, v1);

        Assert.Equal("save-v1", File.ReadAllText(_liveSavePath));
        Assert.Single(history.ListVersions()); // nothing to back up, so no extra version was created
    }

    [Fact]
    public void RestoringAnUnknownVersionThrows()
    {
        var history = new SaveHistory(_historyFolder);
        var bogus = new SaveVersion("does-not-exist.sav", DateTimeOffset.UtcNow, "deadbeef", 0);
        Assert.Throws<FileNotFoundException>(() => history.Restore(_liveSavePath, bogus));
    }

    [Fact]
    public void ListVersionsIsNewestFirst()
    {
        var history = new SaveHistory(_historyFolder);
        WriteLiveSave("save-v1");
        var v1 = history.SnapshotSaveEnd(_liveSavePath)!;
        WriteLiveSave("save-v2");
        var v2 = history.SnapshotSaveEnd(_liveSavePath)!;

        var versions = history.ListVersions();
        Assert.Equal(v2.FileName, versions[0].FileName);
        Assert.Equal(v1.FileName, versions[1].FileName);
    }
}
