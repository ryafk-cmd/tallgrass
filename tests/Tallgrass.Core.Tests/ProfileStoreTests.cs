using System.Security.Cryptography;
using Xunit;

namespace Tallgrass.Core.Tests;

public class ProfileStoreTests : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("tallgrass-profiles-").FullName;
    private readonly string _profilesRoot;
    private readonly string _default;

    public ProfileStoreTests()
    {
        _profilesRoot = Path.Combine(_work, "appdata");
        _default = Path.Combine(_profilesRoot, "Library");
        Directory.CreateDirectory(Path.Combine(_default, "saves"));
        File.WriteAllText(Path.Combine(_default, "saves", "red.sav"), "red save bytes");
        File.WriteAllText(Path.Combine(_default, "notes.txt"), "keep me");
    }

    public void Dispose()
    {
        Directory.Delete(_work, recursive: true);
        GC.SuppressFinalize(this);
    }

    private ProfileStore Store() => new(_profilesRoot, _default);

    private static string HashTree(string root) =>
        string.Join("|", Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(f => Path.GetRelativePath(root, f) + "=" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))));

    [Fact]
    public void NoFileMeansOnlyTheDefaultProfileAtTheExistingLibraryRoot()
    {
        var store = Store();

        var list = store.List();

        var only = Assert.Single(list);
        Assert.True(only.IsDefault);
        Assert.True(only.IsActive);
        Assert.Equal(_default, only.LibraryRoot);
        Assert.Equal(_default, store.ActiveLibraryRoot);
        Assert.False(store.HasExtras);
        Assert.False(File.Exists(store.FilePath));
    }

    [Fact]
    public void CreateRenameSwitchAndList()
    {
        var store = Store();

        var made = store.Create("  Sam's Games  ");
        Assert.True(made.Ok, made.Message);
        Assert.Equal("Sam's Games", made.Profile!.Name);
        Assert.Equal("sam-s-games", made.Profile.Id);
        Assert.Equal(Path.Combine(_profilesRoot, "Profiles", "sam-s-games", "Library"), made.Profile.LibraryRoot);
        Assert.True(Directory.Exists(made.Profile.LibraryRoot));
        Assert.True(store.HasExtras);
        Assert.Equal("default", store.ActiveId);

        Assert.True(store.Rename("sam-s-games", "Sam").Ok);
        Assert.True(store.Rename("default", "Ryan").Ok);
        var switched = store.SetActive("sam-s-games");
        Assert.True(switched.Ok, switched.Message);
        Assert.Contains("Restart", switched.Message);

        var again = Store();
        var list = again.List();
        Assert.Equal(["Ryan", "Sam"], list.Select(p => p.Name));
        Assert.Equal([false, true], list.Select(p => p.IsActive));
        Assert.Equal(made.Profile.LibraryRoot, again.ActiveLibraryRoot);

        Assert.True(again.SetActive("default").Ok);
        Assert.Equal(_default, Store().ActiveLibraryRoot);
    }

    [Fact]
    public void IdsAreSafeAndUniqueAndNamesAreChecked()
    {
        var store = Store();

        var ids = new List<ProfileResult> { store.Create("Sam"), store.Create("sam"), store.Create("SAM!"), store.Create("Sam?") };
        Assert.True(ids[0].Ok);
        Assert.False(ids[1].Ok);
        Assert.Contains("already", ids[1].Message);
        Assert.True(ids[2].Ok);
        Assert.Equal("sam-2", ids[2].Profile!.Id);
        Assert.Equal("sam-3", ids[3].Profile!.Id);

        Assert.False(store.Create("Default").Ok);
        Assert.False(store.Create("   ").Ok);
        Assert.False(store.Create(new string('x', ProfileStore.MaxNameLength + 1)).Ok);
        Assert.False(store.Create("bad\tname").Ok);
        Assert.False(store.Rename("sam", "SAM!").Ok);
        Assert.True(store.Rename("sam", "sam").Ok);

        foreach (var name in new[] { "CON", "..", "a/b\\c", "Profile-deleted-x", "日本語", "default" })
        {
            var r = store.Create(name);
            if (!r.Ok)
            {
                continue;
            }

            Assert.Matches("^[a-z0-9-]+$", r.Profile!.Id);
            Assert.NotEqual("con", r.Profile.Id);
            Assert.NotEqual("default", r.Profile.Id);
            Assert.DoesNotContain("profile-deleted", r.Profile.Id.Replace("profile-profile-deleted", ""));
            Assert.StartsWith(Path.Combine(_profilesRoot, "Profiles") + Path.DirectorySeparatorChar, r.Profile.LibraryRoot);
        }
    }

    [Fact]
    public void ARemovedProfilesLeftoverFolderIsNeverReusedAsANewId()
    {
        var store = Store();
        Directory.CreateDirectory(Path.Combine(_profilesRoot, "Profiles", "sam", "Library"));

        Assert.Equal("sam-2", store.Create("Sam").Profile!.Id);
    }

    [Fact]
    public void EachProfileHasItsOwnPrefs()
    {
        var store = Store();
        var sam = store.Create("Sam").Profile!;

        new AppPrefsStore(_default).SetTvMode(true);

        Assert.True(new AppPrefsStore(_default).Read().TvMode);
        Assert.False(new AppPrefsStore(sam.LibraryRoot).Read().TvMode);
        new AppPrefsStore(sam.LibraryRoot).SetTvMode(false);
        Assert.True(new AppPrefsStore(_default).Read().TvMode);
    }

    [Fact]
    public void CreatingAndSwitchingNeverTouchesTheExistingLibrary()
    {
        var before = HashTree(_default);
        var store = Store();

        store.Create("Sam");
        store.SetActive("sam");
        store.Rename("default", "Ryan");
        store.SetActive("default");

        Assert.Equal(before, HashTree(_default));
        Assert.False(File.Exists(Path.Combine(_default, ProfileStore.FileName)));
    }

    [Fact]
    public void AnExistingLibraryWithDataIsStillTheDefaultAfterTheFileAppears()
    {
        var store = Store();
        store.Create("Sam");
        store.SetActive("sam");
        store.SetActive("default");

        var list = Store().List();

        Assert.Equal(_default, list[0].LibraryRoot);
        Assert.True(list[0].IsActive);
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(list[0].LibraryRoot, "notes.txt")));
        Assert.Equal("red save bytes", File.ReadAllText(Path.Combine(list[0].LibraryRoot, "saves", "red.sav")));
    }

    [Fact]
    public void DeleteBacksUpVerifiesThenRemoves()
    {
        var store = Store();
        var sam = store.Create("Sam").Profile!;
        Directory.CreateDirectory(Path.Combine(sam.LibraryRoot, "saves"));
        File.WriteAllText(Path.Combine(sam.LibraryRoot, "saves", "blue.sav"), "sam's blue save");
        File.WriteAllText(Path.Combine(sam.LibraryRoot, "Blue.gb"), "a game file");

        var result = store.Delete("sam");

        Assert.True(result.Ok, result.Message);
        Assert.Contains("verified backup", result.Message);
        Assert.False(Directory.Exists(Path.GetDirectoryName(sam.LibraryRoot)));
        Assert.Single(Store().List());
        var backups = WholeLibraryBackup.List(store.DeleteBackupTarget("sam"));
        var backup = Assert.Single(backups);
        Assert.True(backup.Complete);
        Assert.True(backup.RomsIncluded);
        Assert.True(WholeLibraryBackup.Verify(backup.Folder).Ok);
        Assert.Equal("sam's blue save", File.ReadAllText(Path.Combine(backup.Folder, "saves", "blue.sav")));
        Assert.Equal("a game file", File.ReadAllText(Path.Combine(backup.Folder, "Blue.gb")));
    }

    [Fact]
    public void DeleteRefusesTheProfileTheRunningAppStartedOnEvenAfterASwitch()
    {
        var store = Store();
        store.Create("Sam");
        store.SetActive("sam");
        var runningRoot = store.RootOf("sam"); // the app started on Sam ...
        store.SetActive("default"); // ... then the person switched back; the restart is still pending
        File.WriteAllText(Path.Combine(runningRoot, "live.sav"), "being used");

        var result = store.Delete("sam", runningRoot: runningRoot + Path.DirectorySeparatorChar);

        Assert.False(result.Ok);
        Assert.Contains("using this profile", result.Message);
        Assert.True(File.Exists(Path.Combine(runningRoot, "live.sav")));
        Assert.Equal(2, Store().List().Count);
        Assert.False(Directory.Exists(store.DeleteBackupTarget("sam"))); // refused before any backup

        Assert.True(store.Delete("sam", runningRoot: _default).Ok); // once the app runs elsewhere it can go
    }

    [Fact]
    public void DeleteRefusesTheDefaultTheActiveAndUnknownProfiles()
    {
        var store = Store();
        store.Create("Sam");
        store.SetActive("sam");
        var before = HashTree(_default);

        Assert.False(store.Delete("default").Ok);
        var active = store.Delete("sam");
        Assert.False(active.Ok);
        Assert.Contains("active", active.Message);
        Assert.False(store.Delete("nobody").Ok);

        Assert.Equal(2, Store().List().Count);
        Assert.True(Directory.Exists(store.RootOf("sam")));
        Assert.Equal(before, HashTree(_default));
    }

    [Fact]
    public void DeleteLeavesTheProfileWhenTheBackupFails()
    {
        var store = Store();
        var sam = store.Create("Sam").Profile!;
        File.WriteAllText(Path.Combine(sam.LibraryRoot, "keep.sav"), "precious");
        // a plain file where the backup folder must go makes Create fail
        Directory.CreateDirectory(Path.Combine(_profilesRoot, "Profiles"));
        File.WriteAllText(store.DeleteBackupTarget("sam"), "in the way");

        var result = store.Delete("sam");

        Assert.False(result.Ok);
        Assert.Contains("Not deleted", result.Message);
        Assert.Equal("precious", File.ReadAllText(Path.Combine(sam.LibraryRoot, "keep.sav")));
        Assert.Equal(2, Store().List().Count);
    }

    [Fact]
    public void DeleteRefusesWhileAGameIsRunning()
    {
        var store = Store();
        var sam = store.Create("Sam").Profile!;
        File.WriteAllText(Path.Combine(sam.LibraryRoot, "keep.sav"), "precious");

        var result = store.Delete("sam", () => true);

        Assert.False(result.Ok);
        Assert.True(File.Exists(Path.Combine(sam.LibraryRoot, "keep.sav")));
        Assert.Equal(2, Store().List().Count);
    }

    [Fact]
    public void DeleteRefusesABackupTargetUnderACloudFolder()
    {
        var cloudRoot = Path.Combine(_work, "OneDrive", "Tallgrass");
        var store = new ProfileStore(cloudRoot, Path.Combine(cloudRoot, "Library"));
        var sam = store.Create("Sam").Profile!;
        File.WriteAllText(Path.Combine(sam.LibraryRoot, "keep.sav"), "precious");

        var result = store.Delete("sam");

        Assert.False(result.Ok);
        Assert.Contains("cloud", result.Message);
        Assert.True(File.Exists(Path.Combine(sam.LibraryRoot, "keep.sav")));
    }

    [Fact]
    public void AnEmptyProfileDeletesWithoutABackup()
    {
        var store = Store();
        store.Create("Sam");

        var result = store.Delete("sam");

        Assert.True(result.Ok, result.Message);
        Assert.False(Directory.Exists(store.DeleteBackupTarget("sam")));
        Assert.Single(Store().List());
    }

    [Fact]
    public void ACorruptFileIsSetAsideAndReadsAsDefaultOnly()
    {
        var store = Store();
        store.Create("Sam");
        File.WriteAllText(store.FilePath, "{ this is not json");

        var damaged = Store();
        var list = damaged.List();
        Assert.Contains("damaged", damaged.Notice);
        _ = damaged.ActiveId; // a later read finds no file but the note stays (Home asks after start-up)
        Assert.Contains("damaged", damaged.Notice);
        var fresh = Store();
        _ = fresh.List();

        Assert.Single(list);
        Assert.True(File.Exists(store.FilePath + ".corrupt"));
        Assert.False(File.Exists(store.FilePath));
        Assert.True(Directory.Exists(store.RootOf("sam")));
        Assert.True(Store().Create("Sam").Ok);
    }

    [Fact]
    public void ANewerFileIsKeptAndRefusesChanges()
    {
        Directory.CreateDirectory(_profilesRoot);
        var text = "{\"schemaVersion\": 99, \"data\": {\"Active\": \"x\", \"DefaultName\": \"D\", \"Profiles\": []}}";
        File.WriteAllText(Path.Combine(_profilesRoot, ProfileStore.FileName), text);
        var store = Store();

        Assert.Single(store.List());
        Assert.Contains("newer", store.Notice);
        _ = store.List();
        Assert.Contains("newer", store.Notice);
        Assert.False(store.Create("Sam").Ok);
        Assert.False(store.SetActive("default").Ok);
        Assert.Equal(text, File.ReadAllText(store.FilePath));
    }

    [Fact]
    public void AnActiveIdThatIsNotListedFallsBackToTheDefault()
    {
        Directory.CreateDirectory(_profilesRoot);
        VersionedJson.Write(Path.Combine(_profilesRoot, ProfileStore.FileName), new ProfilesFile("ghost", "Default", []));

        var store = Store();

        Assert.Equal("default", store.ActiveId);
        Assert.Equal(_default, store.ActiveLibraryRoot);
    }

    [Fact]
    public void HandEditedBadEntriesAreIgnored()
    {
        Directory.CreateDirectory(_profilesRoot);
        var file = new ProfilesFile("default", " ", [new("../evil", "Evil", DateTimeOffset.UtcNow), new("ok", "Fine", DateTimeOffset.UtcNow), new("default", "Dup", DateTimeOffset.UtcNow)]);
        VersionedJson.Write(Path.Combine(_profilesRoot, ProfileStore.FileName), file);

        var list = Store().List();

        Assert.Equal(["Default", "Fine"], list.Select(p => p.Name));
        Assert.Equal(Path.Combine(_profilesRoot, "Profiles", "ok", "Library"), list[1].LibraryRoot);
    }
}
