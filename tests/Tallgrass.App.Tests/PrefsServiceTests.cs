using Tallgrass.Core;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>V200-13 step 1.2: <see cref="PrefsService"/> reads app-prefs.json once while the file is unchanged, sees a write made by
/// anyone else (the Player, a second window), writes once per Update and raises Changed once per change. No window.</summary>
public sealed class PrefsServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tallgrass-prefs-service-" + Guid.NewGuid().ToString("N"));

    public PrefsServiceTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private PrefsService NewService() => new(new AppPrefsStore(_root));

    /// <summary>Makes the file look written a minute ago, so it is past the racy window and may be cached.</summary>
    private static void Age(PrefsService prefs) => File.SetLastWriteTimeUtc(prefs.Store.Path, DateTime.UtcNow.AddMinutes(-1));

    [Fact]
    public void AnUpdateRunsItsChangeOnceWritesTheFileOnceAndRaisesChangedOnce()
    {
        var prefs = NewService();
        prefs.Store.Save(AppPrefs.For(PlayStyle.Classic, "1.0.0") with { SwitchDiet = 1 });
        File.SetLastWriteTimeUtc(prefs.Store.Path, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var changes = 0;
        var raised = new List<AppPrefs>();
        prefs.Changed += raised.Add;

        var written = prefs.Update(p => { changes++; return p with { ReduceMotion = true }; });

        Assert.Equal(1, changes);
        Assert.Single(raised);
        Assert.Same(written, raised[0]);
        Assert.True(File.GetLastWriteTimeUtc(prefs.Store.Path).Year > 2000);
        Assert.True(new AppPrefsStore(_root).ReadRaw().ReduceMotion);
        Assert.Empty(Directory.GetFiles(_root, "*.tmp*")); // the one atomic write left no temp file behind
    }

    [Fact]
    public void TheCacheEqualsTheFileAndAnUnchangedFileIsReadOnce()
    {
        var prefs = NewService();
        prefs.Store.Save(AppPrefs.For(PlayStyle.Comfortable, "1.2.0") with { SwitchDiet = 1, Theme = ThemeChoice.Light, PkhexPath = "C:/pk.exe" });
        Age(prefs);

        var first = prefs.Current;
        var second = prefs.Current;
        var third = prefs.Current;

        Assert.Equal(1, prefs.DiskReads);
        Assert.Same(first, second);
        Assert.Same(first, third);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(new AppPrefsStore(_root).Read()), System.Text.Json.JsonSerializer.Serialize(first));
        Assert.Equal(ThemeChoice.Light, first.Theme);
    }

    [Fact]
    public void AWriteFromOutsideIsSeenOnTheNextRead()
    {
        var prefs = NewService();
        prefs.Store.Save(AppPrefs.For(PlayStyle.Classic, "1.0.0") with { SwitchDiet = 1, ScreensaverMinutes = 5 });
        Age(prefs);
        Assert.Equal(5, prefs.Current.ScreensaverMinutes);

        // The Player or a second window writes the same-length file through its own store.
        new AppPrefsStore(_root).Update(p => p with { ScreensaverMinutes = 9 });

        Assert.Equal(9, prefs.Current.ScreensaverMinutes);
        Assert.Equal(2, prefs.DiskReads);
    }

    [Fact]
    public void AFileWrittenJustNowIsNotCachedSoASecondWriteInTheSameTickIsSeen()
    {
        var prefs = NewService();
        prefs.Store.Save(AppPrefs.For(PlayStyle.Classic, "1.0.0") with { SwitchDiet = 1, ScreensaverMinutes = 5 });
        var stamp = File.GetLastWriteTimeUtc(prefs.Store.Path);
        Assert.Equal(5, prefs.Current.ScreensaverMinutes);

        // An outside write of the same size that lands on the very same file time (one clock tick): only the racy window catches it.
        new AppPrefsStore(_root).Save(new AppPrefsStore(_root).ReadRaw() with { ScreensaverMinutes = 9 });
        File.SetLastWriteTimeUtc(prefs.Store.Path, stamp);

        Assert.Equal(9, prefs.Current.ScreensaverMinutes);
    }

    [Fact]
    public void ChangedFiresOncePerChangeAndNeverForReadsOrOutsideWrites()
    {
        var prefs = NewService();
        var raised = 0;
        prefs.Changed += _ => raised++;

        prefs.Update(p => p with { UiSounds = true });
        Assert.Equal(1, raised);
        prefs.Apply(s => s.MarkSeen("2.0.0"));
        Assert.Equal(2, raised);

        _ = prefs.Current;
        new AppPrefsStore(_root).Update(p => p with { UiRumble = true });
        _ = prefs.Current;
        Assert.Equal(2, raised);
        Assert.True(prefs.Current.UiRumble);
        Assert.Equal("2.0.0", prefs.Current.LastSeenVersion);
    }
}
