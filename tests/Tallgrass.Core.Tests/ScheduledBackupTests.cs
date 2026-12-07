using System.Text.Json;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V135-1: due-date logic, pruning that never touches a non-backup, and the scheduled run end to end on a small library.</summary>
public class ScheduledBackupTests : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("tallgrass-sched-").FullName;
    private readonly string _library;
    private readonly string _folder;

    public ScheduledBackupTests()
    {
        _library = Path.Combine(_work, "Library");
        _folder = Path.Combine(_work, "Automatic backups");
        Directory.CreateDirectory(Path.Combine(_library, "Saves"));
        File.WriteAllBytes(Path.Combine(_library, "Saves", "red.sav"), [1, 2, 3, 4]);
        File.WriteAllText(Path.Combine(_library, "app-prefs.json"), "{}");
    }

    public void Dispose()
    {
        Directory.Delete(_work, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static readonly DateTimeOffset Noon = new(2026, 10, 12, 12, 0, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 10, 12, 12, 0, 0)));

    private static AppPrefs On(int days, int keep = 3) => new() { AutoBackupDays = days, AutoBackupKeep = keep };

    /// <summary>A finished backup folder with a chosen creation time (no files in it; List and Prune only read the manifest and the marker).</summary>
    private string Fake(string name, DateTimeOffset created, bool complete = true)
    {
        var dir = Path.Combine(_folder, name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, WholeLibraryBackup.ManifestName), JsonSerializer.Serialize(new WholeBackupManifest(1, created, "1.0.0", "Library", false, [])));
        if (complete)
        {
            File.WriteAllText(Path.Combine(dir, ".complete"), "x");
        }

        return dir;
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, 1, true)]
    [InlineData(3, 2, false)]
    [InlineData(3, 3, true)]
    [InlineData(7, 6, false)]
    [InlineData(7, 30, true)]
    public void IsDueCountsCalendarDays(int days, int daysAgo, bool due) =>
        Assert.Equal(due, ScheduledBackup.IsDue(Noon.AddDays(-daysAgo).AddHours(-3), days, Noon));

    [Fact]
    public void IsDueIsFalseWhenOffAndTrueWhenNeverBackedUp()
    {
        Assert.False(ScheduledBackup.IsDue(null, 0, Noon));
        Assert.True(ScheduledBackup.IsDue(null, 1, Noon));
    }

    [Fact]
    public void ChoicesAreNormalised()
    {
        Assert.Equal(0, ScheduledBackup.NormaliseDays(2));
        Assert.Equal(7, ScheduledBackup.NormaliseDays(7));
        Assert.Equal(ScheduledBackup.DefaultKeep, ScheduledBackup.NormaliseKeep(0));
        Assert.Equal(10, ScheduledBackup.NormaliseKeep(10));
        Assert.Equal("Off", ScheduledBackup.DayLabel(0));
        Assert.Equal("Every 3 days", ScheduledBackup.DayLabel(3));
    }

    [Fact]
    public void DefaultFolderIsBesideTheLibraryAndAcceptedAsATarget()
    {
        var folder = ScheduledBackup.DefaultFolder(_library);
        Assert.Equal(_folder, folder);
        Assert.Null(WholeLibraryBackup.Refusal(_library, folder));
        Assert.Equal(folder, ScheduledBackup.FolderFor(new AppPrefs(), _library));
        Assert.Equal("D:\\mine", ScheduledBackup.FolderFor(new AppPrefs { AutoBackupFolder = "D:\\mine" }, _library));
    }

    [Fact]
    public void PruneKeepsTheNewestAndNeverDeletesANonBackup()
    {
        for (var i = 0; i < 5; i++)
        {
            Fake($"Tallgrass auto backup 2026-10-0{i + 1} 1200", Noon.AddDays(-10 + i));
        }

        var unfinished = Fake("Tallgrass auto backup 2020-01-01 0000", Noon.AddDays(-2000), complete: false);
        var photos = Path.Combine(_folder, "My photos");
        Directory.CreateDirectory(photos);
        File.WriteAllText(Path.Combine(photos, "a.png"), "x");
        var notes = Path.Combine(_folder, "notes.txt");
        File.WriteAllText(notes, "keep me");
        var lookalike = Path.Combine(_folder, "Tallgrass backup notes.txt");
        File.WriteAllText(lookalike, "keep me too");

        Assert.Equal(3, ScheduledBackup.Prune(_folder, 2));

        var left = WholeLibraryBackup.List(_folder).Where(i => i.Complete).Select(i => i.Name).ToList();
        Assert.Equal(["Tallgrass auto backup 2026-10-05 1200", "Tallgrass auto backup 2026-10-04 1200"], left);
        Assert.True(Directory.Exists(unfinished));
        Assert.True(File.Exists(Path.Combine(photos, "a.png")));
        Assert.True(File.Exists(notes));
        Assert.True(File.Exists(lookalike));
    }

    [Fact]
    public void PruneNeverRemovesABackupMadeByHandInTheSameFolder()
    {
        var manual = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            manual.Add(Fake($"Tallgrass backup 2026-09-0{i + 1} 1200", Noon.AddDays(-40 + i)));
        }

        for (var i = 0; i < 3; i++)
        {
            Fake($"Tallgrass auto backup 2026-10-0{i + 1} 1200", Noon.AddDays(-10 + i));
        }

        Assert.Equal(2, ScheduledBackup.Prune(_folder, 1));
        Assert.All(manual, m => Assert.True(Directory.Exists(m)));
        Assert.Equal(["Tallgrass auto backup 2026-10-03 1200"], WholeLibraryBackup.List(_folder).Select(i => i.Name).Where(n => n.Contains("auto")));
    }

    [Fact]
    public void ABackupWithTheOlderPrefixIsStillListedAndCountsAsTheLastOne()
    {
        Fake("Tallgrass backup 2026-10-12 0900", Noon.AddHours(-3));
        Assert.Single(WholeLibraryBackup.List(_folder));
        Assert.Contains("(today)", ScheduledBackup.LastLine(_folder, Noon));
    }

    [Fact]
    public void PruneWithFewerBackupsThanKeepRemovesNothing()
    {
        Fake("Tallgrass backup 2026-10-01 1200", Noon.AddDays(-1));
        Assert.Equal(0, ScheduledBackup.Prune(_folder, 3));
        Assert.Equal(0, ScheduledBackup.Prune(Path.Combine(_work, "missing"), 3));
    }

    [Fact]
    public void RunIfDueDoesNothingWhenOff()
    {
        var r = ScheduledBackup.RunIfDue(_library, On(0), Noon); // V200-24: Off said outright (new AppPrefs() is now on)
        Assert.False(r.Ran);
        Assert.False(Directory.Exists(_folder));
    }

    [Fact]
    public void RunIfDueBacksUpOnceThenWaitsThenPrunes()
    {
        var first = ScheduledBackup.RunIfDue(_library, On(1, keep: 2), DateTimeOffset.Now);
        Assert.True(first.Ran && first.Ok, first.Message);
        var made = WholeLibraryBackup.List(_folder);
        Assert.Single(made);
        Assert.StartsWith(WholeLibraryBackup.AutoFolderPrefix, made[0].Name);
        Assert.True(WholeLibraryBackup.Verify(made[0].Folder).Ok);
        Assert.True(File.Exists(Path.Combine(made[0].Folder, "Saves", "red.sav")));

        var again = ScheduledBackup.RunIfDue(_library, On(1, keep: 2), DateTimeOffset.Now);
        Assert.False(again.Ran);
        Assert.Single(WholeLibraryBackup.List(_folder));

        // Two days later (and two older backups already there): a new one is made and the oldest goes, leaving 2.
        Fake("Tallgrass auto backup 2020-01-01 1200", DateTimeOffset.Now.AddYears(-5));
        Fake("Tallgrass auto backup 2020-01-02 1200", DateTimeOffset.Now.AddYears(-5).AddDays(1));
        var later = ScheduledBackup.RunIfDue(_library, On(1, keep: 2), DateTimeOffset.Now.AddDays(2));
        Assert.True(later.Ran && later.Ok, later.Message);
        Assert.Equal(2, later.Pruned);
        Assert.Equal(2, WholeLibraryBackup.List(_folder).Count);
    }

    [Fact]
    public void RunIfDueWaitsWhileAGameRuns()
    {
        var r = ScheduledBackup.RunIfDue(_library, On(1), DateTimeOffset.Now, () => true);
        Assert.False(r.Ran);
        Assert.False(Directory.Exists(_folder));
    }

    [Fact]
    public void RunIfDueRefusesACloudOrLibraryFolder()
    {
        var cloud = ScheduledBackup.RunIfDue(_library, On(1) with { AutoBackupFolder = Path.Combine(_work, "OneDrive", "Backups") }, DateTimeOffset.Now);
        Assert.False(cloud.Ran);
        Assert.False(cloud.Ok);
        Assert.Contains("cloud", cloud.Message);

        var inside = ScheduledBackup.RunIfDue(_library, On(1) with { AutoBackupFolder = Path.Combine(_library, "x") }, DateTimeOffset.Now);
        Assert.False(inside.Ran);
        Assert.False(inside.Ok);
        Assert.False(Directory.Exists(Path.Combine(_library, "x")));
    }

    [Fact]
    public void LastLineNamesTheNewestFinishedBackup()
    {
        Assert.Equal("No automatic backup yet.", ScheduledBackup.LastLine(_folder, Noon));
        Fake("Tallgrass backup 2026-10-10 1200", Noon.AddDays(-2));
        Fake("Tallgrass backup 2026-10-12 0900", Noon.AddHours(-3));
        Fake("Tallgrass backup 2026-10-12 1100", Noon.AddHours(-1), complete: false);
        Assert.Contains("(today)", ScheduledBackup.LastLine(_folder, Noon));
    }

    /// <summary>V200-24 (A5) replaces PrefsDefaultOff: on by default, every 3 days, keep 3; the setters still normalise and save.</summary>
    [Fact]
    public void PrefsDefaultEveryThreeDaysKeepThree()
    {
        var store = new AppPrefsStore(_library);
        var fresh = store.Read();
        Assert.Equal((3, 3, false, ""), (fresh.AutoBackupDays, fresh.AutoBackupKeep, fresh.AutoBackupChosen, fresh.AutoBackupFolder));
        Assert.Equal((3, 3), (AppPrefs.For(PlayStyle.Classic, "").AutoBackupDays, AppPrefs.For(PlayStyle.Helper, "").AutoBackupKeep));
        Assert.True(ScheduledBackup.IsDue(null, ScheduledBackup.NormaliseDays(fresh.AutoBackupDays), DateTimeOffset.Now));

        store.SetAutoBackupDays(1);
        store.SetAutoBackupKeep(5);
        store.SetAutoBackupFolder("  D:\\Backups  ");
        var p = store.Read();
        Assert.Equal((1, 5, "D:\\Backups", true), (p.AutoBackupDays, p.AutoBackupKeep, p.AutoBackupFolder, p.AutoBackupChosen));
        store.SetAutoBackupDays(2);
        Assert.Equal(0, store.Read().AutoBackupDays);
    }

    [Fact]
    public void AnOldFileWithZeroAndNoChoiceIsTurnedOnOnce()
    {
        var store = new AppPrefsStore(_library);
        File.Delete(store.Path);
        Assert.Equal(3, store.UpgradeAutoBackupDefault().AutoBackupDays); // no file: the default, nothing written
        Assert.False(File.Exists(store.Path));

        // A 1.x prefs file is written in full, so it holds an explicit 0 and no choice field.
        File.WriteAllText(store.Path, "{\"AutoBackupDays\":0,\"AutoBackupKeep\":5}");
        Assert.Equal(0, store.Read().AutoBackupDays);

        var upgraded = store.UpgradeAutoBackupDefault();

        Assert.Equal((3, 5, false), (upgraded.AutoBackupDays, upgraded.AutoBackupKeep, upgraded.AutoBackupChosen));
        Assert.Equal(3, store.Read().AutoBackupDays);
        store.SetAutoBackupDays(7);
        Assert.Equal(7, store.UpgradeAutoBackupDefault().AutoBackupDays);
    }

    [Fact]
    public void AChosenOffStaysOff()
    {
        var store = new AppPrefsStore(_library);
        store.SetAutoBackupDays(0);

        Assert.Equal(0, store.UpgradeAutoBackupDefault().AutoBackupDays);
        Assert.Equal(0, store.UpgradeAutoBackupDefault().AutoBackupDays);
        Assert.Equal((0, true), (store.Read().AutoBackupDays, store.Read().AutoBackupChosen));
        Assert.Equal(0, store.Choose(PlayStyle.Comfortable, "2.0.0").AutoBackupDays);
        Assert.Equal(0, store.ResetToClassic().AutoBackupDays);
        Assert.Equal(0, store.UpgradeAutoBackupDefault().AutoBackupDays);
    }

    [Fact]
    public void ResetToClassicKeepsTheBackup()
    {
        var store = new AppPrefsStore(_library);
        store.SetAutoBackupDays(7);
        store.SetAutoBackupKeep(5);
        store.SetAutoBackupFolder("D:\\Backups");

        var comfortable = store.Choose(PlayStyle.Comfortable, "1.35.0");
        var reset = store.ResetToClassic();
        var classic = store.Choose(PlayStyle.Classic, "1.35.0");

        foreach (var p in new[] { comfortable, reset, classic })
        {
            Assert.Equal((7, 5, "D:\\Backups", true), (p.AutoBackupDays, p.AutoBackupKeep, p.AutoBackupFolder, p.AutoBackupChosen));
        }

        var untouched = new AppPrefsStore(Directory.CreateDirectory(Path.Combine(_work, "other")).FullName);
        Assert.Equal(3, untouched.ResetToClassic().AutoBackupDays);
    }
}
