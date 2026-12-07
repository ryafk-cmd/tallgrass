using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V120-2: the Game page's "Notes and bookmarks" card (plans/V120-1.md section 1). A Comfort feature: with Classic play style
/// (ComfortFeatures off) the card is not built and nothing is read from game-notes/. Notes and bookmarks live in game-notes/&lt;game id&gt;.json
/// in the library root and travel with the library backup.</summary>
public partial class MainWindow
{
    internal static bool IsNotesIoError(Exception ex) => ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException;

    internal void AddNotesCard(LibraryEntry entry, string romPath)
    {
        var stateFolder = LibrarySavePaths.StatesFolderFor(romPath, entry.System, ContinueCard.PrinterOn(_libraryRoot));
        var rows = new StackPanel { Spacing = 4, Name = "NotesRows" };
        var addNote = new Button { Content = "Add note", Name = "AddNoteButton" };
        addNote.Classes.Add("primary");
        var addBookmark = new Button { Content = "Add bookmark", Name = "AddBookmarkButton" };
        addBookmark.Classes.Add("ghost");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { addNote, addBookmark } };
        var limit = Ui.Hint("");
        limit.Name = "NotesLimit";
        limit.IsVisible = false;

        void Refresh()
        {
            rows.Children.Clear();
            IReadOnlyList<GameNote> notes = [];
            string? full = null;
            try
            {
                var store = new GameNotesStore(_libraryRoot);
                notes = store.Read(romPath, message => AppDiagnostics.Log.Error("game notes were damaged: " + message, null));
                full = store.LimitProblem(romPath);
            }
            catch (Exception ex) when (IsNotesIoError(ex))
            {
                AppDiagnostics.Log.Error("game notes could not be read", ex);
            }

            var labels = SaveStateLabels(stateFolder);
            if (notes.Count == 0)
            {
                var empty = Ui.Hint("Nothing noted yet. Add a note, or bookmark a place with a save state.");
                empty.Name = "NotesEmpty";
                empty.TextWrapping = TextWrapping.Wrap;
                rows.Children.Add(empty);
            }

            foreach (var note in notes)
            {
                rows.Children.Add(NoteRow(note, labels, () => _ = EditNoteAsync(entry, romPath, stateFolder, note.Kind, note, Refresh)));
            }

            addNote.IsEnabled = addBookmark.IsEnabled = full is null;
            limit.Text = full ?? "";
            limit.IsVisible = full is not null;
        }

        addNote.Click += (_, _) => _ = EditNoteAsync(entry, romPath, stateFolder, NoteKind.Note, null, Refresh);
        addBookmark.Click += (_, _) => _ = EditNoteAsync(entry, romPath, stateFolder, NoteKind.Bookmark, null, Refresh);
        var subtitle = Ui.Hint("Only on this PC. Saved with your library backup.");
        Refresh();
        GameHub._gameLower!.Children.Add(Ui.Section("Notes and bookmarks", "NotesPanel", subtitle, rows, buttons, limit));
    }

    /// <summary>The save-state labels this game has now ("Slot 2", "Quick save", "Auto-save"), for the bookmark drop-down and the "removed" check.</summary>
    private static List<string> SaveStateLabels(string stateFolder)
    {
        var now = DateTimeOffset.Now;
        var labels = GameSlots.Numbered(stateFolder, now).Select(s => s.Label).ToList();
        if (GameSlots.Auto(stateFolder, now) is { } auto)
        {
            labels.Add(auto.Label);
        }

        return labels;
    }

    private static Button NoteRow(GameNote note, IReadOnlyList<string> stateLabels, Action open)
    {
        var text = Ui.Text(note.Text);
        text.TextWrapping = TextWrapping.Wrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.MaxLines = 2;
        var when = GameSlots.When(DateTimeOffset.UtcNow - note.CreatedUtc);
        var meta = note.Kind == NoteKind.Note ? $"Note · {when}" : $"Bookmark · {(note.StateName is { } s ? $"save state '{s}'" : "no save state")} · {when}";
        var info = Ui.Tiny(meta);
        info.Classes.Add("muted");
        var stack = new StackPanel { Spacing = 4, Children = { text, info } };
        if (note.Kind == NoteKind.Bookmark && note.StateName is { } name && !stateLabels.Contains(name))
        {
            stack.Children.Add(Ui.Tiny("save state removed"));
            ((TextBlock)stack.Children[^1]).Classes.Add("muted");
        }

        var row = new Button
        {
            Name = "NoteRow",
            Content = stack,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 8),
            Margin = new Thickness(-12, 0), // the text lines up with the card heading; the hover and focus ring reach 12 px past it
            [Avalonia.Automation.AutomationProperties.NameProperty] = (note.Kind == NoteKind.Note ? "Note: " : "Bookmark: ") + note.Text,
        };
        row.Classes.Add("ghost");
        row.Click += (_, _) => open();
        return row;
    }

    private async Task EditNoteAsync(LibraryEntry entry, string romPath, string stateFolder, NoteKind kind, GameNote? existing, Action refresh)
    {
        try
        {
            var dialog = new NoteWindow(kind, existing, SaveStateLabels(stateFolder));
            AttachDialogPad(dialog);
            var edit = await dialog.ShowDialog<NoteEdit?>(this);
            ApplyNoteEdit(romPath, kind, existing, edit);
        }
        catch (Exception ex)
        {
            // fire-and-forget caller: an uncaught error here would vanish and leave the list stale
            AppDiagnostics.Log.Error("note dialog failed", ex);
        }

        refresh();
    }

    /// <summary>Saves a dialog result: add, change or delete. A failed save leaves the file as it was and says so.</summary>
    internal void ApplyNoteEdit(string romPath, NoteKind kind, GameNote? existing, NoteEdit? edit)
    {
        if (edit is null)
        {
            return;
        }

        try
        {
            var store = new GameNotesStore(_libraryRoot);
            Action<string> damaged = message => AppDiagnostics.Log.Error("game notes were damaged: " + message, null);
            if (existing is null)
            {
                store.Add(romPath, kind, edit.Text, edit.StateName, null, damaged);
            }
            else if (edit.Delete)
            {
                store.Remove(romPath, existing.Id, damaged);
            }
            else if (!store.Update(romPath, existing.Id, edit.Text, edit.StateName, damaged))
            {
                ShowStatus("That note was already gone, so nothing was changed.");
            }
        }
        catch (Exception ex) when (IsNotesIoError(ex) || ex is ArgumentException)
        {
            AppDiagnostics.Log.Error("note could not be saved", ex);
            ShowStatus(ex is ArgumentException ? ex.Message : "Could not save the note. See Settings > About > Copy diagnostics.");
        }
    }
}
