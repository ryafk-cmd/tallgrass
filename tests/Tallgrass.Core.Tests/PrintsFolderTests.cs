using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V18-2: the Prints folder listing and its guarded delete.</summary>
public class PrintsFolderTests : IDisposable
{
    private readonly string library = Directory.CreateTempSubdirectory("tallgrass-prints-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(library, true);
        }
        catch (IOException)
        {
        }

        GC.SuppressFinalize(this);
    }

    private string Make(string name, DateTime when, string? folder = null)
    {
        var dir = folder ?? PrintsFolder.Path(library);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, [1, 2, 3]);
        File.SetLastWriteTimeUtc(path, when);
        return path;
    }

    [Fact]
    public void AMissingFolderIsAnEmptyList() => Assert.Empty(PrintsFolder.List(library));

    [Fact]
    public void ListIsNewestFirstAndOnlyPngs()
    {
        var old = Make("print-old.png", new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc));
        var recent = Make("print-new.png", new DateTime(2026, 10, 2, 0, 0, 0, DateTimeKind.Utc));
        Make("notes.txt", new DateTime(2026, 10, 3, 0, 0, 0, DateTimeKind.Utc));

        Assert.Equal([recent, old], PrintsFolder.List(library));
    }

    [Fact]
    public void DeleteRemovesAPrintAndNothingElse()
    {
        var print = Make("print-a.png", DateTime.UtcNow);
        var text = Make("notes.txt", DateTime.UtcNow);
        var outside = Make("outside.png", DateTime.UtcNow, Path.Combine(library, "Elsewhere"));
        var nested = Make("nested.png", DateTime.UtcNow, Path.Combine(PrintsFolder.Path(library), "sub"));

        Assert.False(PrintsFolder.Delete(library, text));
        Assert.False(PrintsFolder.Delete(library, outside));
        Assert.False(PrintsFolder.Delete(library, nested));
        Assert.False(PrintsFolder.Delete(library, Path.Combine(PrintsFolder.Path(library), "..", "Elsewhere", "outside.png")));
        Assert.False(PrintsFolder.Delete(library, Path.Combine(PrintsFolder.Path(library), "missing.png")));
        Assert.True(File.Exists(text) && File.Exists(outside) && File.Exists(nested));

        Assert.True(PrintsFolder.Delete(library, print));
        Assert.False(File.Exists(print));
    }
}
