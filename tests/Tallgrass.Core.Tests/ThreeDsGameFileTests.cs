using System.IO.Compression;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V13-2: a 3DS game reaches the Azahar core as a file on disk; a zipped dump is unpacked once and
/// the cached copy is reused until the zip changes.</summary>
public sealed class ThreeDsGameFileTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "tallgrass-3dsfile-" + Guid.NewGuid().ToString("N"));

    public ThreeDsGameFileTests() => Directory.CreateDirectory(root);

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string MakeZip(string entryName, byte[] content)
    {
        var path = Path.Combine(root, "Pokemon Sun (USA).zip");
        File.Delete(path);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using var s = zip.CreateEntry(entryName).Open();
        s.Write(content);
        return path;
    }

    [Theory]
    [InlineData("Pokemon Sun (USA).3ds", true)]
    [InlineData("game.CCI", true)]
    [InlineData("game.cxi", true)]
    [InlineData("Platinum.nds", false)]
    [InlineData("Sun.zip", false)]
    public void KnowsTheGameFileNames(string name, bool expected) => Assert.Equal(expected, ThreeDsGameFile.IsGameName(name));

    [Fact]
    public void UnpacksAZippedGameOnceThenReusesIt()
    {
        var zip = MakeZip("Pokemon Sun (USA).3ds", [1, 2, 3, 4]);
        var cache = Path.Combine(root, "cache");

        var first = ThreeDsGameFile.Resolve(zip, cache, out var extractedFirst);
        var second = ThreeDsGameFile.Resolve(zip, cache, out var extractedSecond);

        Assert.Equal(Path.Combine(cache, "Pokemon Sun (USA).3ds"), first);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(first!));
        Assert.True(extractedFirst);
        Assert.Equal(first, second);
        Assert.False(extractedSecond);
        Assert.False(File.Exists(first + ".part"));
    }

    [Fact]
    public void ReplacedZipIsUnpackedAgain()
    {
        var cache = Path.Combine(root, "cache");
        var zip = MakeZip("Sun.3ds", [1, 2, 3, 4]);
        ThreeDsGameFile.Resolve(zip, cache, out _);

        zip = MakeZip("Sun.3ds", [9, 9, 9, 9]); // same size, different bytes (a new dump of the same game)
        File.SetLastWriteTimeUtc(zip, DateTime.UtcNow.AddMinutes(1));
        var path = ThreeDsGameFile.Resolve(zip, cache, out var extracted);

        Assert.True(extracted);
        Assert.Equal(new byte[] { 9, 9, 9, 9 }, File.ReadAllBytes(path!));
    }

    [Fact]
    public void BareGameFileIsUsedInPlace()
    {
        var game = Path.Combine(root, "Sun.3ds");
        File.WriteAllBytes(game, [7]);

        Assert.Equal(game, ThreeDsGameFile.Resolve(game, Path.Combine(root, "cache"), out var extracted));
        Assert.False(extracted);
        Assert.False(Directory.Exists(Path.Combine(root, "cache")));
    }

    [Fact]
    public void ZipWithoutA3dsGameGivesNull()
    {
        var zip = MakeZip("Platinum.nds", [1]);

        Assert.Null(ThreeDsGameFile.Resolve(zip, Path.Combine(root, "cache"), out _));
        Assert.Null(ThreeDsGameFile.Resolve(Path.Combine(root, "missing.zip"), Path.Combine(root, "cache"), out _));
    }
}
