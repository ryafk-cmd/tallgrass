using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V1-10: the pieces behind "Add games" and launching (import batch, launch guard, one-player-per-game marker,
/// blank-save detection).</summary>
public sealed class AddGamesTests : IDisposable
{
    private readonly string _sourceDir = Directory.CreateTempSubdirectory("tallgrass-add-src-").FullName;
    private readonly string _libraryDir = Directory.CreateTempSubdirectory("tallgrass-add-lib-").FullName;

    public void Dispose()
    {
        Directory.Delete(_sourceDir, recursive: true);
        Directory.Delete(_libraryDir, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string WriteGbRom(string fileName, string title)
    {
        var h = new byte[0x8000];
        Encoding.ASCII.GetBytes(title).CopyTo(h, 0x134);
        h[0x104] = 0xCE; h[0x105] = 0xED; h[0x106] = 0x66; h[0x107] = 0x66;
        var path = Path.Combine(_sourceDir, fileName);
        File.WriteAllBytes(path, h);
        return path;
    }

    private string WriteNdsRom(string fileName)
    {
        var h = new byte[0x8000];
        Encoding.ASCII.GetBytes("POKEMON D").CopyTo(h, 0x00);
        Encoding.ASCII.GetBytes("ADAE").CopyTo(h, 0x0C);
        h[0x15C] = 0x56; h[0x15D] = 0xCF;
        var path = Path.Combine(_sourceDir, fileName);
        File.WriteAllBytes(path, h);
        return path;
    }

    private static LibraryEntry Entry(string name) =>
        new(GameSystem.GameBoy, name, "", "", 1, name + ".gb", "", DateTimeOffset.UtcNow, name + ".gb");

    [Fact]
    public void BatchSummarisesImportedAlreadyThereAndUnsupported()
    {
        var red = WriteGbRom("red.gb", "POKEMON RED");
        var text = Path.Combine(_sourceDir, "notes.txt");
        File.WriteAllText(text, "not a game");
        var nds = WriteNdsRom("diamond.nds");

        var first = LibraryImportBatch.Run(_libraryDir, [red, text, nds]);
        Assert.Equal(2, first.Imported.Count);
        Assert.Equal(1, first.NotSupported);
        Assert.Equal(0, first.AlreadyThere);
        Assert.Contains(new LibraryImporter(_libraryDir).ReadManifest(), e => e.System == GameSystem.NintendoDS);

        // Same file again, plus a copy under another name: both are "already there", nothing is duplicated.
        var copy = Path.Combine(_sourceDir, "red copy.gb");
        File.Copy(red, copy);
        var second = LibraryImportBatch.Run(_libraryDir, [red, copy]);
        Assert.Empty(second.Imported);
        Assert.Equal(2, second.AlreadyThere);
        Assert.Equal(2, new LibraryImporter(_libraryDir).ReadManifest().Count);
        Assert.True(File.Exists(red)); // originals are never removed
        Assert.Contains("already in your library", second.Describe());
        Assert.Contains("Added", first.Describe());
        Assert.Contains("not a supported game", first.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void BatchCountsAnUnreadableFileAsFailedInsteadOfThrowing()
    {
        var red = WriteGbRom("red.gb", "POKEMON RED");
        var errors = new List<string>();
        using var locked = new FileStream(red, FileMode.Open, FileAccess.Read, FileShare.None);

        var summary = LibraryImportBatch.Run(_libraryDir, [red], errors.Add);

        Assert.Equal(1, summary.Failed);
        Assert.Single(errors);
        Assert.Contains("could not be copied", summary.Describe());
    }

    [Fact]
    public void LauncherIgnoresKeyRepeatAndDoubleClickButAllowsALaterLaunch()
    {
        var clock = new DateTimeOffset(2026, 9, 28, 12, 0, 0, TimeSpan.Zero);
        var starts = 0;
        var alive = true;
        var launcher = new GameLauncher(_ => { starts++; return () => alive; }, now: () => clock, debounce: TimeSpan.FromSeconds(1.5));
        var red = Entry("red");

        Assert.Equal(LaunchOutcome.Started, launcher.Launch(red).Outcome);
        clock += TimeSpan.FromMilliseconds(50); // Enter key-repeat
        Assert.Equal(LaunchOutcome.TooSoon, launcher.Launch(red).Outcome);
        clock += TimeSpan.FromSeconds(3); // deliberate second press while the game is open
        Assert.Equal(LaunchOutcome.AlreadyRunning, launcher.Launch(red).Outcome);
        Assert.Equal(1, starts);

        alive = false; // the player window was closed
        clock += TimeSpan.FromSeconds(3);
        Assert.Equal(LaunchOutcome.Started, launcher.Launch(red).Outcome);
        Assert.Equal(2, starts);
    }

    [Fact]
    public void LauncherReportsAStartFailureAndAnotherCopyRunningTheGame()
    {
        var clock = DateTimeOffset.UtcNow;
        var launcher = new GameLauncher(_ => throw new FileNotFoundException("player missing"), e => e.Title == "busy", () => clock, TimeSpan.Zero);

        var failed = launcher.Launch(Entry("red"));
        Assert.Equal(LaunchOutcome.Failed, failed.Outcome);
        Assert.Equal("player missing", failed.Error);
        Assert.Equal(LaunchOutcome.AlreadyRunning, launcher.Launch(Entry("busy")).Outcome);
    }

    [Fact]
    public void OnlyOnePlayerCanClaimAGameAtATime()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var rom = Path.Combine(_libraryDir, "GameBoy", "claim-test.gb");
        Assert.False(PlayerInstance.IsRunning(rom));
        using (var claim = PlayerInstance.TryClaim(rom))
        {
            Assert.NotNull(claim);
            Assert.True(PlayerInstance.IsRunning(rom));
            Assert.Null(PlayerInstance.TryClaim(rom));
        }

        Assert.False(PlayerInstance.IsRunning(rom));
    }

    [Fact]
    public void BlankSaveIsNotProgress()
    {
        Assert.False(SaveFileState.HasProgress(new byte[32 * 1024]));
        Assert.False(SaveFileState.HasProgress(Enumerable.Repeat((byte)0xFF, 32 * 1024).ToArray()));
        Assert.False(SaveFileState.HasProgress(ReadOnlySpan<byte>.Empty));
        var real = Enumerable.Repeat((byte)0xFF, 32 * 1024).ToArray();
        real[1234] = 0x07;
        Assert.True(SaveFileState.HasProgress(real));
        Assert.True(SaveFileState.HasProgress([1, 2, 3]));

        var path = Path.Combine(_libraryDir, "blank.sav");
        File.WriteAllBytes(path, new byte[4096]);
        Assert.False(SaveFileState.HasProgress(path));
        Assert.False(SaveFileState.HasProgress(Path.Combine(_libraryDir, "missing.sav")));
        File.WriteAllBytes(path, real);
        Assert.True(SaveFileState.HasProgress(path));
    }
}
