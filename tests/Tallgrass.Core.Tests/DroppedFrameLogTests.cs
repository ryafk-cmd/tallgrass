using Xunit;

namespace Tallgrass.Core.Tests;

public class DroppedFrameLogTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-droppedframes-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void RecordCreatesTheFileAndItsDirectory()
    {
        var path = Path.Combine(_root, "nested", "dropped-frames.log");
        var log = new DroppedFrameLog(path);

        log.Record(1000, 3, new DateTimeOffset(2026, 9, 26, 1, 2, 3, TimeSpan.Zero));

        Assert.True(File.Exists(path));
        var line = File.ReadAllText(path);
        Assert.Contains("frame 1000", line, StringComparison.Ordinal);
        Assert.Contains("dropped 3", line, StringComparison.Ordinal);
    }

    [Fact]
    public void RecordAppendsRatherThanOverwriting()
    {
        var path = Path.Combine(_root, "dropped-frames.log");
        var log = new DroppedFrameLog(path);

        log.Record(1, 1, DateTimeOffset.UtcNow);
        log.Record(2, 2, DateTimeOffset.UtcNow);

        var lines = File.ReadAllLines(path);
        Assert.Equal(2, lines.Length);
        Assert.Contains("frame 1", lines[0], StringComparison.Ordinal);
        Assert.Contains("frame 2", lines[1], StringComparison.Ordinal);
    }
}
