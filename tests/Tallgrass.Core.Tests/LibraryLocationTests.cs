using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-15: where the library is (pointer, existing Roaming folder, new-install default) and moving it (copy, check,
/// pointer, remove the old copy; a failure leaves the old library intact). Scratch temp folders only.</summary>
public sealed class LibraryLocationTests : IDisposable
{
    private readonly string _scratch = Directory.CreateTempSubdirectory("tallgrass-v200-15-loc-").FullName;

    private string AppHome => Path.Combine(_scratch, "AppData", "Tallgrass");

    private string UserProfile => Path.Combine(_scratch, "user");

    public void Dispose()
    {
        Directory.Delete(_scratch, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static long? Plenty(string _) => long.MaxValue / 2;

    /// <summary>A small library: manifest, a game, its save, a states folder with a file and an empty folder.</summary>
    private static string MakeLibrary(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "GameBoy", "red.states"));
        Directory.CreateDirectory(Path.Combine(root, "Covers"));
        File.WriteAllText(Path.Combine(root, "library.json"), "[]");
        File.WriteAllBytes(Path.Combine(root, "GameBoy", "red.gb"), [.. Enumerable.Range(0, 0x8000).Select(i => (byte)i)]);
        File.WriteAllBytes(Path.Combine(root, "GameBoy", "red.sav"), new byte[0x2000]);
        File.WriteAllBytes(Path.Combine(root, "GameBoy", "red.states", "1.state"), new byte[0x100]);
        return root;
    }

    private static string[] Listing(string root) =>
        [.. Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(root, p)).Order(StringComparer.Ordinal)];

    [Fact]
    public void ANewInstallUsesTheUserProfileAnExistingOneKeepsRoamingAndAPointerWins()
    {
        Assert.Equal(Path.Combine(UserProfile, "Tallgrass", "Library"), LibraryLocation.Resolve(AppHome, UserProfile, Directory.Exists));
        Assert.Equal(Path.Combine(UserProfile, "Tallgrass"), LibraryLocation.ProfilesRoot(AppHome, UserProfile, Directory.Exists, File.Exists));

        Directory.CreateDirectory(Path.Combine(AppHome, "Library"));
        Assert.Equal(Path.Combine(AppHome, "Library"), LibraryLocation.Resolve(AppHome, UserProfile, Directory.Exists));
        Assert.Equal(AppHome, LibraryLocation.ProfilesRoot(AppHome, UserProfile, Directory.Exists, File.Exists));

        var moved = Path.Combine(_scratch, "D", "Games");
        LibraryLocation.WritePointer(AppHome, moved);
        Assert.Equal(moved, LibraryLocation.Resolve(AppHome, UserProfile, Directory.Exists));
        File.WriteAllText(Path.Combine(AppHome, LibraryLocation.PointerFileName), "not a full path");
        Assert.Equal(Path.Combine(AppHome, "Library"), LibraryLocation.Resolve(AppHome, UserProfile, Directory.Exists));
    }

    [Fact]
    public void AMoveCopiesChecksWritesThePointerAndRemovesTheOldCopy()
    {
        var from = MakeLibrary(Path.Combine(AppHome, "Library"));
        var before = Listing(from);
        var to = Path.Combine(_scratch, "D", "Tallgrass Library");
        var stages = new List<string>();

        var result = LibraryMove.Move(from, to, AppHome, new SyncProgress(p => stages.Add(p.Stage)), freeBytes: Plenty);

        Assert.True(result.Moved, result.Message);
        Assert.False(result.OldLeftBehind);
        Assert.False(Directory.Exists(from));
        Assert.Equal(before, Listing(to)); // the empty folder came along too
        Assert.True(File.ReadAllBytes(Path.Combine(to, "GameBoy", "red.gb")).SequenceEqual(Enumerable.Range(0, 0x8000).Select(i => (byte)i)));
        Assert.Equal(to, LibraryLocation.ReadPointer(AppHome));
        Assert.Equal(to, LibraryLocation.Resolve(AppHome, UserProfile, Directory.Exists));
        Assert.Contains("Copying", stages);
        Assert.Contains("Checking", stages);
    }

    [Fact]
    public void AMoveIsRefusedIntoTheLibraryIntoAFolderWithFilesOrWithoutRoom()
    {
        var from = MakeLibrary(Path.Combine(_scratch, "lib"));
        var busy = Path.Combine(_scratch, "busy");
        Directory.CreateDirectory(busy);
        File.WriteAllText(Path.Combine(busy, "other.txt"), "someone else's");

        Assert.Equal("That folder is inside the library. Pick a folder outside it.", LibraryMove.Refusal(from, Path.Combine(from, "sub"), Plenty));
        Assert.Equal("That is already the library folder.", LibraryMove.Refusal(from, from + Path.DirectorySeparatorChar, Plenty));
        Assert.Equal("That folder already has files in it. Pick an empty folder or make a new one.", LibraryMove.Refusal(from, busy, Plenty));
        Assert.StartsWith("The library needs ", LibraryMove.Refusal(from, Path.Combine(_scratch, "new"), _ => 1024), StringComparison.Ordinal);
        Assert.Null(LibraryMove.Refusal(from, Path.Combine(_scratch, "new"), Plenty));

        var refused = LibraryMove.Move(from, busy, AppHome, freeBytes: Plenty);
        Assert.False(refused.Moved);
        Assert.Equal(["other.txt"], Listing(busy));
        Assert.Null(LibraryLocation.ReadPointer(AppHome));
    }

    [Fact]
    public void AFailedCopyRemovesThePartialCopyAndLeavesTheOldLibraryWorking()
    {
        var from = MakeLibrary(Path.Combine(_scratch, "lib"));
        var before = Listing(from);
        var emptyTarget = Path.Combine(_scratch, "empty target");
        Directory.CreateDirectory(emptyTarget);

        // A file the copy cannot read (held open with no sharing) fails the copy part way.
        using (new FileStream(Path.Combine(from, "GameBoy", "red.sav"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = LibraryMove.Move(from, emptyTarget, AppHome, freeBytes: Plenty);
            Assert.False(result.Moved);
            Assert.Contains("still in", result.Message, StringComparison.Ordinal);
        }

        Assert.Equal(before, Listing(from));
        Assert.Empty(Listing(emptyTarget)); // the folder the player picked stays, empty
        Assert.Null(LibraryLocation.ReadPointer(AppHome));

        // Stop part way: the same, and a target that did not exist is removed again.
        using var stop = new CancellationTokenSource();
        var newTarget = Path.Combine(_scratch, "new target");
        var stopped = LibraryMove.Move(from, newTarget, AppHome, new SyncProgress(_ => stop.Cancel()), Plenty, stop.Token);
        Assert.False(stopped.Moved);
        Assert.Contains("you stopped it", stopped.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(newTarget));
        Assert.Equal(before, Listing(from));
        Assert.Null(LibraryLocation.ReadPointer(AppHome));
    }

    [Fact]
    public void AGameDroppedInDuringTheMoveIsCopiedToo()
    {
        var from = MakeLibrary(Path.Combine(_scratch, "lib"));
        var to = Path.Combine(_scratch, "D", "lib");
        var added = false;

        var result = LibraryMove.Move(from, to, AppHome, new SyncProgress(p =>
        {
            if (!added && p.Stage == "Checking")
            {
                added = true; // after the file list was taken and copied
                Directory.CreateDirectory(Path.Combine(from, "GameBoyColor"));
                File.WriteAllBytes(Path.Combine(from, "GameBoyColor", "crystal.gbc"), new byte[0x4000]);
            }
        }), Plenty);

        Assert.True(result.Moved, result.Message);
        Assert.False(result.OldLeftBehind, result.Message);
        Assert.Equal(0x4000, new FileInfo(Path.Combine(to, "GameBoyColor", "crystal.gbc")).Length);
        Assert.False(Directory.Exists(from));
    }

    [Fact]
    public void AFileChangedDuringTheMoveIsCopiedAgainSoTheNewLibraryHasTheNewestVersion()
    {
        var from = MakeLibrary(Path.Combine(_scratch, "lib"));
        var to = Path.Combine(_scratch, "D", "lib");
        var checks = 0;

        var result = LibraryMove.Move(from, to, AppHome, new SyncProgress(p =>
        {
            if (p.Stage == "Checking" && ++checks == 2)
            {
                File.WriteAllText(Path.Combine(from, "library.json"), "[{\"settings\":\"written mid-move\"}]"); // a settings write
            }
        }), Plenty);

        Assert.True(result.Moved, result.Message);
        Assert.Equal("[{\"settings\":\"written mid-move\"}]", File.ReadAllText(Path.Combine(to, "library.json")));
        Assert.False(Directory.Exists(from));
    }

    [Fact]
    public void AFileAddedAfterTheLastCheckIsNeverDeletedFromTheOldFolder()
    {
        var from = MakeLibrary(Path.Combine(_scratch, "lib"));
        var to = Path.Combine(_scratch, "D", "lib");
        var late = Path.Combine(from, "GameBoy", "late.gb");

        var result = LibraryMove.Move(from, to, AppHome, new SyncProgress(p =>
        {
            if (p.Stage == "Finishing")
            {
                File.WriteAllBytes(late, new byte[0x4000]); // between the pointer write and the clean-up
            }
        }), Plenty);

        Assert.True(result.Moved, result.Message);
        Assert.True(result.OldLeftBehind);
        Assert.Contains("1 file(s) changed at the last moment", result.Message, StringComparison.Ordinal);
        Assert.Equal(0x4000, new FileInfo(late).Length);
        Assert.Equal(["GameBoy", Path.Combine("GameBoy", "late.gb")], Listing(from)); // everything checked was removed
    }

    [Fact]
    public void AFileOpenForWritingWhenTheOldCopyIsRemovedIsKeptNotDeletedUnderTheWriter()
    {
        // V200-19 I3: the clean-up checks a file and then deletes it; a writer that opens it in between must never lose its write.
        var from = MakeLibrary(Path.Combine(_scratch, "lib"));
        var to = Path.Combine(_scratch, "D", "lib");
        var sav = Path.Combine(from, "GameBoy", "red.sav");
        FileStream? writer = null;
        try
        {
            var result = LibraryMove.Move(from, to, AppHome, new SyncProgress(p =>
            {
                if (p.Stage == "Finishing")
                {
                    writer = new FileStream(sav, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete); // not written yet
                }
            }), Plenty);

            Assert.True(result.Moved, result.Message);
            Assert.True(result.OldLeftBehind);
            Assert.True(File.Exists(sav)); // still there for the writer, not deleted under it
        }
        finally
        {
            writer?.Dispose();
        }
    }

    [Fact]
    public void ALibraryThatKeepsChangingIsNotMoved()
    {
        var from = MakeLibrary(Path.Combine(_scratch, "lib"));
        var before = Listing(from);
        var to = Path.Combine(_scratch, "D", "lib");
        var n = 0;

        var result = LibraryMove.Move(from, to, AppHome, new SyncProgress(p =>
        {
            if (p.Stage == "Checking")
            {
                File.WriteAllBytes(Path.Combine(from, $"busy-{++n}.tmp"), [1, 2, 3]); // something keeps writing new files
            }
        }), Plenty);

        Assert.False(result.Moved);
        Assert.Contains("kept changing", result.Message, StringComparison.Ordinal);
        Assert.All(before, rel => Assert.True(Path.Exists(Path.Combine(from, rel)), rel));
        Assert.False(Directory.Exists(to));
        Assert.Null(LibraryLocation.ReadPointer(AppHome));
    }

    [Fact]
    public void ATargetThatFailsPartWayLeavesTheOldLibraryUntouched()
    {
        var from = MakeLibrary(Path.Combine(_scratch, "lib"));
        var before = Listing(from);
        var bytes = File.ReadAllBytes(Path.Combine(from, "GameBoy", "red.gb"));
        var to = Path.Combine(_scratch, "D", "lib");
        var copies = 0;

        var result = LibraryMove.Move(from, to, AppHome, new SyncProgress(p =>
        {
            if (p.Stage == "Copying" && ++copies == 2)
            {
                // The target stops taking files part way (as a full or unplugged drive would): every file not yet copied fails.
                foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
                {
                    var copy = Path.Combine(to, Path.GetRelativePath(from, file));
                    if (!File.Exists(copy))
                    {
                        Directory.CreateDirectory(copy);
                    }
                }
            }
        }), Plenty);

        Assert.False(result.Moved);
        Assert.Contains("still in", result.Message, StringComparison.Ordinal);
        Assert.Equal(before, Listing(from));
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(from, "GameBoy", "red.gb")));
        Assert.False(Directory.Exists(to));
        Assert.Null(LibraryLocation.ReadPointer(AppHome));
    }

    [Fact]
    public void AMovedLibraryWhoseFolderIsGoneIsReportedMissingNotTreatedAsANewInstall()
    {
        var moved = Path.Combine(_scratch, "D", "Games");
        Assert.Null(LibraryLocation.MissingMoved(AppHome, Directory.Exists)); // no pointer: nothing moved, nothing missing

        LibraryLocation.WritePointer(AppHome, moved);
        Assert.Equal(new MissingLibraryInfo(moved, MissingLibraryKind.Gone), LibraryLocation.MissingMoved(AppHome, Directory.Exists));
        Assert.Equal(moved, LibraryLocation.Resolve(AppHome, UserProfile, Directory.Exists)); // still points there, never elsewhere
        Assert.False(Directory.Exists(moved)); // and nothing was created

        MakeLibrary(moved); // the drive is back
        Assert.Null(LibraryLocation.MissingMoved(AppHome, Directory.Exists));
    }

    [Fact]
    public void AnUnreadableOrInvalidPointerStopsTheStartInsteadOfOpeningANewLibrary()
    {
        Directory.CreateDirectory(AppHome);
        var pointer = Path.Combine(AppHome, LibraryLocation.PointerFileName);
        var unreadable = new MissingLibraryInfo(pointer, MissingLibraryKind.PointerUnreadable);
        foreach (var bad in new[] { "", "   ", @"E:Tallgrass\Library", "relative\\Library" })
        {
            File.WriteAllText(pointer, bad);
            Assert.Equal(unreadable, LibraryLocation.MissingMoved(AppHome, Directory.Exists));
        }

        var moved = MakeLibrary(Path.Combine(_scratch, "D", "Games"));
        LibraryLocation.WritePointer(AppHome, moved);
        using (new FileStream(pointer, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) // another program holds the file
        {
            Assert.Equal(unreadable, LibraryLocation.MissingMoved(AppHome, Directory.Exists));
        }

        Assert.Null(LibraryLocation.MissingMoved(AppHome, Directory.Exists));
    }

    [Fact]
    public void AFolderAtThePointerPathThatHoldsNoLibraryIsNotOpened()
    {
        var moved = Directory.CreateDirectory(Path.Combine(_scratch, "D", "Games")).FullName;
        LibraryLocation.WritePointer(AppHome, moved);
        Assert.Equal(new MissingLibraryInfo(moved, MissingLibraryKind.NotALibrary), LibraryLocation.MissingMoved(AppHome, Directory.Exists)); // empty
        File.WriteAllText(Path.Combine(moved, "photo.jpg"), "someone else's disk");
        Assert.Equal(MissingLibraryKind.NotALibrary, LibraryLocation.MissingMoved(AppHome, Directory.Exists)!.Kind);

        File.WriteAllText(Path.Combine(moved, AppPrefsStore.FileName), "{}"); // a library that never had a game: its settings are there
        Assert.Null(LibraryLocation.MissingMoved(AppHome, Directory.Exists));
    }

    [Fact]
    public void AFolderCheckThatHangsGivesUpAndCountsAsMissing()
    {
        var moved = Path.Combine(_scratch, "net", "Library");
        LibraryLocation.WritePointer(AppHome, moved);
        using var never = new ManualResetEventSlim();
        var slow = LibraryLocation.Bounded(_ => never.Wait(TimeSpan.FromSeconds(30)), TimeSpan.FromMilliseconds(200));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var missing = LibraryLocation.MissingMoved(AppHome, slow);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"took {clock.Elapsed}");
        Assert.Equal(new MissingLibraryInfo(moved, MissingLibraryKind.Gone), missing);
        never.Set();
        Assert.True(LibraryLocation.Bounded(_ => true, TimeSpan.FromSeconds(5))("x"));
    }

    [Fact]
    public void AMoveLeavesALibraryMarkerAndANewPointerKeepsTheOldOne()
    {
        var from = Path.Combine(_scratch, "lib");
        Directory.CreateDirectory(Path.Combine(from, "Covers"));
        File.WriteAllBytes(Path.Combine(from, "Covers", "a.png"), [1, 2, 3]); // a library that never wrote library.json or its settings
        var first = Path.Combine(_scratch, "D", "Lib");

        Assert.True(LibraryMove.Move(from, first, AppHome, freeBytes: Plenty).Moved);
        Assert.True(LibraryLocation.IsLibrary(first));
        Assert.Null(LibraryLocation.MissingMoved(AppHome, Directory.Exists)); // the next start opens it
        Assert.False(File.Exists(Path.Combine(AppHome, LibraryLocation.PreviousPointerFileName))); // no pointer before: nothing to keep

        var second = Path.Combine(_scratch, "E", "Lib");
        Assert.True(LibraryMove.Move(first, second, AppHome, freeBytes: Plenty).Moved);
        Assert.Equal(first, File.ReadAllText(Path.Combine(AppHome, LibraryLocation.PreviousPointerFileName)).Trim());
    }

    [Fact]
    public void ProfilesStayWhereTheyWereFirstWrittenWhateverTheLibraryMoveDoes()
    {
        var home = Path.Combine(UserProfile, "Tallgrass");
        var roaming = Directory.CreateDirectory(Path.Combine(AppHome, "Library")).FullName;
        Assert.Equal(AppHome, LibraryLocation.ProfilesRoot(AppHome, UserProfile, Directory.Exists, File.Exists));

        // The move removes the old Roaming library and nothing else is in app data: no profiles yet, so nothing can be lost.
        Directory.Delete(roaming);
        LibraryLocation.WritePointer(AppHome, Path.Combine(_scratch, "D", "Lib"));
        Assert.Equal(home, LibraryLocation.ProfilesRoot(AppHome, UserProfile, Directory.Exists, File.Exists));

        // A profile made now lands in the user-profile folder, and stays found there even when the library comes back to Roaming.
        Directory.CreateDirectory(home);
        File.WriteAllText(Path.Combine(home, ProfileStore.FileName), "{}");
        Directory.CreateDirectory(roaming);
        Assert.Equal(home, LibraryLocation.ProfilesRoot(AppHome, UserProfile, Directory.Exists, File.Exists));

        // Profiles already in app data keep winning (every existing install).
        File.WriteAllText(Path.Combine(AppHome, ProfileStore.FileName), "{}");
        Assert.Equal(AppHome, LibraryLocation.ProfilesRoot(AppHome, UserProfile, Directory.Exists, File.Exists));
    }

    [Fact]
    public void AMoveThatHitsANonIoErrorPartWayLeavesTheOldLibraryWorking()
    {
        var from = MakeLibrary(Path.Combine(_scratch, "lib"));
        var before = Listing(from);
        var to = Path.Combine(_scratch, "D", "Lib");
        var thrown = false;
        var progress = new SyncProgress(p =>
        {
            if (p.Stage == "Checking" && !thrown)
            {
                thrown = true;
                throw new NotSupportedException("a path the drive cannot hold");
            }
        });

        var result = LibraryMove.Move(from, to, AppHome, progress, Plenty);

        Assert.True(thrown);
        Assert.False(result.Moved);
        Assert.Contains("a path the drive cannot hold", result.Message, StringComparison.Ordinal);
        Assert.Equal(before, Listing(from));
        Assert.False(Directory.Exists(to));
        Assert.Null(LibraryLocation.ReadPointer(AppHome));
    }

    [Fact]
    public void AChosenFolderMustBeALibraryOrEmpty()
    {
        var library = MakeLibrary(Path.Combine(_scratch, "found"));
        var empty = Directory.CreateDirectory(Path.Combine(_scratch, "empty")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(_scratch, "other")).FullName;
        File.WriteAllText(Path.Combine(other, "notes.txt"), "not a library");

        Assert.Null(LibraryLocation.ChosenFolderProblem(library));
        Assert.Null(LibraryLocation.ChosenFolderProblem(empty));
        Assert.StartsWith("That folder is not a Tallgrass library", LibraryLocation.ChosenFolderProblem(other), StringComparison.Ordinal);
        Assert.StartsWith("That folder cannot be opened", LibraryLocation.ChosenFolderProblem(Path.Combine(_scratch, "nowhere")), StringComparison.Ordinal);
        Assert.StartsWith("That folder cannot be opened", LibraryLocation.ChosenFolderProblem("relative"), StringComparison.Ordinal);
    }

    [Fact]
    public void APathWindowsCannotUseIsARefusalNotACrash()
    {
        var from = MakeLibrary(Path.Combine(_scratch, "lib"));
        var bad = Path.Combine(_scratch, "bad\0name");

        Assert.StartsWith("That folder cannot be used (", LibraryMove.Refusal(from, bad, Plenty), StringComparison.Ordinal);
        var result = LibraryMove.Move(from, bad, AppHome, freeBytes: Plenty);
        Assert.False(result.Moved);
        Assert.True(File.Exists(Path.Combine(from, "library.json")));
        Assert.Null(LibraryLocation.ReadPointer(AppHome));
    }

    [Fact]
    public void DiskUsePerGameCountsTheGameFileAndWhatSitsBesideItUnderItsName()
    {
        var root = MakeLibrary(Path.Combine(_scratch, "lib"));
        File.WriteAllBytes(Path.Combine(root, "GameBoy", "red version 2.gb"), new byte[0x4000]); // another game: not counted
        File.WriteAllBytes(Path.Combine(root, "GameBoy", "red.gbc"), new byte[0x4000]); // another game with the same name: not counted
        Directory.CreateDirectory(Path.Combine(root, "red.history"));
        File.WriteAllBytes(Path.Combine(root, "red.history", "a.sav"), new byte[0x400]);
        var entry = new LibraryEntry(GameSystem.GameBoy, "Red", "", "", 1, Path.Combine("GameBoy", "red.gb"), "", DateTimeOffset.UtcNow, "red.gb");

        var use = GameStorage.Measure(root, entry);

        Assert.Equal(0x8000, use.GameBytes);
        Assert.Equal(0x2000 + 0x100 + 0x400, use.SavesBytes);
        Assert.Equal("41 KB on this PC: the game 32 KB, its saves and save states 9 KB.", use.Describe());
    }

    private sealed class SyncProgress(Action<LibraryMoveProgress> on) : IProgress<LibraryMoveProgress>
    {
        public void Report(LibraryMoveProgress value) => on(value);
    }
}
