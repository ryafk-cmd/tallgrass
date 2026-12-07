using Avalonia.Controls;
using Avalonia.Layout;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>What the note dialog hands back: the text, the bookmark's save-state label (or null), or a request to delete the entry.</summary>
internal sealed record NoteEdit(string Text, string? StateName, bool Delete);

/// <summary>Task V120-2 (plans/V120-1.md section 1): the Add note / Add bookmark / edit dialog. A note is one text box; a bookmark is a short
/// label plus a drop-down of this game's save states ("No save state" is allowed). Closes with a <see cref="NoteEdit"/>, or null on Cancel.</summary>
internal sealed class NoteWindow : Window
{
    private const string DeleteAsk = "Delete? Click again";
    private const string NoState = "No save state";

    private readonly NoteKind _kind;
    private readonly TextBox _text;
    private readonly ComboBox _state = new() { Name = "NoteState", MinWidth = 280, [Avalonia.Automation.AutomationProperties.NameProperty] = "Save state" };
    private readonly TextBlock _problem = Ui.Hint("");
    private readonly Button _save;

    internal NoteWindow(NoteKind kind, GameNote? editing, IReadOnlyList<string> stateLabels)
    {
        _kind = kind;
        var isNote = kind == NoteKind.Note;
        var title = editing is null ? (isNote ? "Add note" : "Add bookmark") : (isNote ? "Edit note" : "Edit bookmark");
        Title = title;
        SizeToContent = SizeToContent.Height;
        DialogShell.Style(this, 520);

        _text = new TextBox
        {
            Name = "NoteText",
            Text = editing?.Text ?? "",
            MaxLength = isNote ? GameNotesStore.MaxNoteLength : GameNotesStore.MaxLabelLength,
            PlaceholderText = isNote ? "What do you want to remember?" : "Label, e.g. Before the Elite Four",
            [Avalonia.Automation.AutomationProperties.NameProperty] = isNote ? "Note" : "Bookmark label",
        };
        if (isNote)
        {
            _text.AcceptsReturn = true;
            _text.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            _text.MinHeight = 128;
        }

        _save = DialogShell.Primary(isNote ? "Save note" : "Save bookmark");
        _save.Name = "NoteSave";
        _save.IsDefault = !isNote; // Enter in a multi-line box adds a line, so only a bookmark saves on Enter
        _save.Click += (_, _) => Close(Result(delete: false));
        var cancel = DialogShell.Ghost("Cancel");
        cancel.Click += (_, _) => Close(null);
        var buttons = new List<Button> { _save, cancel };
        if (editing is not null)
        {
            var delete = DialogShell.Ghost("Delete", isCancel: false);
            delete.Name = "NoteDelete";
            delete.Click += (_, _) =>
            {
                if (delete.Content as string == DeleteAsk)
                {
                    Close(Result(delete: true));
                    return;
                }

                delete.Content = DeleteAsk; // the first click only asks
            };
            buttons.Add(delete);
        }

        var body = new StackPanel { Spacing = 12 };
        body.Children.Add(_text);
        if (!isNote)
        {
            var labels = new List<string> { NoState };
            labels.AddRange(stateLabels);
            if (editing?.StateName is { } kept && !labels.Contains(kept))
            {
                labels.Add(kept + " (removed)");
            }

            _state.ItemsSource = labels;
            _state.SelectedIndex = editing?.StateName is { } name ? Math.Max(0, labels.FindIndex(l => l == name || l == name + " (removed)")) : 0;
            body.Children.Add(Ui.FormRow("Save state", _state, fill: true));
        }

        body.Children.Add(_problem);
        _text.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Update(); };
        Content = DialogShell.Build("Notebook", title, body, buttons);
        Update();
    }

    // A "(removed)" row stands for the label the bookmark already had: saving other edits keeps that link (pick "No save state" to drop it).
    private string? StateName => _kind == NoteKind.Bookmark && _state.SelectedItem is string s && s != NoState
        ? (s.EndsWith(" (removed)", StringComparison.Ordinal) ? s[..^" (removed)".Length] : s)
        : null;

    private NoteEdit Result(bool delete) => new((_text.Text ?? "").Trim(), StateName, delete);

    private void Update()
    {
        var problem = GameNotesStore.TextProblem(_kind, _text.Text);
        // an empty box is not an error yet: Save is simply off until something is typed
        _problem.Text = string.IsNullOrWhiteSpace(_text.Text) ? "" : problem ?? "";
        _problem.IsVisible = _problem.Text.Length > 0;
        _save.IsEnabled = problem is null;
    }

    internal TextBox TextBox => _text;

    internal Button SaveButton => _save;

    internal NoteEdit Current => Result(delete: false);
}
