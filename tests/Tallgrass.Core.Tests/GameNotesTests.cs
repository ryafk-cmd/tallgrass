using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V120-2: notes and bookmarks per game (GameNotesStore).</summary>
public class GameNotesTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-notes-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string Rom(string name)
    {
        var path = Path.Combine(root, name + ".gba");
        File.WriteAllBytes(path, [1, 2, 3, name.Length == 0 ? (byte)0 : (byte)name[0]]);
        return path;
    }

    [Fact]
    public void NotesRoundTripNewestFirstAndBookmarksKeepTheirState()
    {
        var store = new GameNotesStore(root);
        var rom = Rom("a");
        var t = DateTimeOffset.UtcNow;
        store.Add(rom, NoteKind.Note, "  catch a Ralts ", null, t);
        var mark = store.Add(rom, NoteKind.Bookmark, "Before the Elite Four", "Slot 2", t.AddMinutes(5));
        var read = store.Read(rom);
        Assert.Equal(["Before the Elite Four", "catch a Ralts"], read.Select(n => n.Text));
        Assert.Equal("Slot 2", read[0].StateName);
        Assert.Null(read[1].StateName);
        Assert.True(store.Update(rom, mark.Id, "Before the League", null));
        Assert.Equal("Before the League", store.Read(rom)[0].Text);
        Assert.True(store.Remove(rom, mark.Id));
        Assert.Single(store.Read(rom));
        Assert.False(store.Remove(rom, mark.Id));
    }

    [Fact]
    public void LimitsAreEnforced()
    {
        var store = new GameNotesStore(root);
        var rom = Rom("b");
        Assert.Throws<ArgumentException>(() => store.Add(rom, NoteKind.Note, "   ", null));
        Assert.Throws<ArgumentException>(() => store.Add(rom, NoteKind.Note, new string('x', GameNotesStore.MaxNoteLength + 1), null));
        Assert.Throws<ArgumentException>(() => store.Add(rom, NoteKind.Bookmark, new string('x', GameNotesStore.MaxLabelLength + 1), null));
        for (var i = 0; i < GameNotesStore.MaxEntries; i++)
        {
            store.Add(rom, NoteKind.Note, "n" + i, null);
        }

        Assert.Contains("200", store.LimitProblem(rom));
        Assert.Throws<ArgumentException>(() => store.Add(rom, NoteKind.Note, "one more", null));
        Assert.Equal(GameNotesStore.MaxEntries, store.Read(rom).Count);
    }

    [Fact]
    public void ACorruptFileIsMovedAsideAndReadsAsEmpty()
    {
        var store = new GameNotesStore(root);
        var rom = Rom("c");
        Directory.CreateDirectory(store.FolderPath);
        File.WriteAllText(store.PathFor(rom), "{ not json");
        string? said = null;
        Assert.Empty(store.Read(rom, m => said = m));
        Assert.NotNull(said);
        Assert.True(File.Exists(store.PathFor(rom) + ".corrupt"));
        store.Add(rom, NoteKind.Note, "fresh start", null);
        Assert.Single(store.Read(rom));
    }

    [Fact]
    public void WritesOnACorruptFileSayWhereItWentAndAGoneNoteIsReportedAsFalse()
    {
        var store = new GameNotesStore(root);
        var rom = Rom("d");
        Directory.CreateDirectory(store.FolderPath);
        File.WriteAllText(store.PathFor(rom), "{ not json");
        string? said = null;
        store.Add(rom, NoteKind.Note, "after the damage", null, null, m => said = m);
        Assert.NotNull(said);
        Assert.Single(store.Read(rom));

        Assert.False(store.Update(rom, Guid.NewGuid(), "nobody", null));
        Assert.False(store.Remove(rom, Guid.NewGuid()));
    }

    [Fact]
    public void TwoGamesNeverShareAFileAndTheFolderIsInTheLibraryBackup()
    {
        var store = new GameNotesStore(root);
        var a = Rom("alpha");
        var b = Rom("beta");
        Assert.NotEqual(store.PathFor(a), store.PathFor(b));
        store.Add(a, NoteKind.Note, "only a", null);
        Assert.Empty(store.Read(b));
        Assert.Contains(GameNotesStore.FolderName, LibraryBackup.TallgrassDataFolders);
    }

    [Fact]
    public void NotesAreAComfortFeatureOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("game-notes");
        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.False(feature.OnForClassic);
    }
}
