using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V120-2: the Game page's "Notes and bookmarks" card and its dialog (plans/V120-1.md section 1).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowNotesTests : HeadlessTestBase
{
    private static StackPanel? NotesPanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "NotesPanel");

    [Fact]
    public async Task EveryPlayerGetsTheNotesCardWithAnEmptyLine()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            // V200-6: the Notes card is always on, for Classic too; opening the page still writes nothing until a note is added.
            Assert.NotNull(NotesPanel(classic));
            classic.Close();
            Assert.False(Directory.Exists(new GameNotesStore(library).FolderPath), "opening the page writes no notes");

            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var comfort = new MainWindow(library, _ => { });
            comfort.Show();
            comfort.SelectCard(0);
            var panel = NotesPanel(comfort)!;
            Assert.StartsWith("Nothing noted yet", Named<TextBlock>(panel, "NotesEmpty").Text);
            Assert.True(Named<Button>(panel, "AddNoteButton").IsEnabled);
            Assert.True(Named<Button>(panel, "AddBookmarkButton").IsEnabled);
            Assert.False(Named<TextBlock>(panel, "NotesLimit").IsVisible);
            comfort.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ASavedNoteAndBookmarkShowAsRowsAfterTheGamePageReopens()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);

            window.ApplyNoteEdit(romPath, NoteKind.Note, null, new NoteEdit("Catch a Ralts", null, false));
            window.ApplyNoteEdit(romPath, NoteKind.Bookmark, null, new NoteEdit("Before the Elite Four", "Slot 2", false));
            window.ApplyNoteEdit(romPath, NoteKind.Note, null, null); // Cancel changes nothing
            Assert.Equal(2, new GameNotesStore(library).Read(romPath).Count);

            window.SelectCard(0);
            var rows = NotesPanel(window)!.GetLogicalDescendants().OfType<Button>().Where(b => b.Name == "NoteRow").ToList();
            Assert.Equal(2, rows.Count);
            Assert.DoesNotContain(NotesPanel(window)!.GetLogicalDescendants().OfType<TextBlock>(), t => t.Name == "NotesEmpty");
            var lines = rows.SelectMany(r => r.GetLogicalDescendants().OfType<TextBlock>()).Select(t => t.Text ?? "").ToList();
            Assert.Contains("Catch a Ralts", lines);
            Assert.Contains(lines, l => l.StartsWith("Bookmark · save state 'Slot 2'", StringComparison.Ordinal));
            Assert.Contains("save state removed", lines); // no Slot 2 file exists in this test library
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ChangingAndDeletingAnEntryGoesThroughTheStore()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            var store = new GameNotesStore(library);
            var note = store.Add(romPath, NoteKind.Note, "old", null);

            window.ApplyNoteEdit(romPath, NoteKind.Note, note, new NoteEdit("new", null, false));
            Assert.Equal("new", store.Read(romPath).Single().Text);
            window.ApplyNoteEdit(romPath, NoteKind.Note, note, new NoteEdit("new", null, true));
            Assert.Empty(store.Read(romPath));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AFullGameDisablesBothAddButtonsAndSaysWhy()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var store = new GameNotesStore(library);
            for (var i = 0; i < GameNotesStore.MaxEntries; i++)
            {
                store.Add(romPath, NoteKind.Note, "n" + i, null);
            }

            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = NotesPanel(window)!;
            Assert.False(Named<Button>(panel, "AddNoteButton").IsEnabled);
            Assert.False(Named<Button>(panel, "AddBookmarkButton").IsEnabled);
            var limit = Named<TextBlock>(panel, "NotesLimit");
            Assert.True(limit.IsVisible);
            Assert.StartsWith("Note limit reached", limit.Text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheNoteDialogNeedsTextAndDeleteAsksOnce()
    {
        await Session.Dispatch(() =>
        {
            var empty = new NoteWindow(NoteKind.Note, null, []);
            empty.Show();
            Assert.False(empty.SaveButton.IsEnabled, "nothing typed, nothing to save");
            empty.TextBox.Text = "  go back for the Rare Candy ";
            Assert.True(empty.SaveButton.IsEnabled);
            Assert.Equal(new NoteEdit("go back for the Rare Candy", null, false), empty.Current);
            empty.TextBox.Text = new string('x', GameNotesStore.MaxNoteLength + 1);
            Assert.False(empty.SaveButton.IsEnabled);
            empty.Close();

            var existing = new GameNote { Id = Guid.NewGuid(), Kind = NoteKind.Bookmark, Text = "Gym 3", StateName = "Slot 1" };
            var edit = new NoteWindow(NoteKind.Bookmark, existing, ["Slot 1", "Slot 2"]);
            edit.Show();
            Assert.Equal("Slot 1", edit.Current.StateName);
            var delete = Named<Button>(edit, "NoteDelete");
            Click(delete);
            Assert.True(edit.IsVisible, "the first click only asks");
            Assert.Equal("Delete? Click again", delete.Content);
            Click(delete);
            Assert.False(edit.IsVisible, "the second click deletes and closes");

            var orphan = new GameNote { Id = Guid.NewGuid(), Kind = NoteKind.Bookmark, Text = "Gym 4", StateName = "Slot 3" };
            var kept = new NoteWindow(NoteKind.Bookmark, orphan, ["Slot 1"]);
            kept.Show();
            Assert.Equal("Slot 3", kept.Current.StateName);
            kept.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of MainWindowNotesTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowNotesSupport
{
    internal static T Named<T>(Control root, string name) where T : Control =>
        root.GetLogicalDescendants().OfType<T>().Single(c => c.Name == name);
}
