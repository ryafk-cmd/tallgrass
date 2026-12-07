using Avalonia.Controls;
using Avalonia.Layout;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>What the cheat dialog hands back: the name, the code text, the chosen type (null = find it from the text), or a request to delete.</summary>
internal sealed record CheatEdit(string Name, string Code, CheatType? Type, bool Delete);

/// <summary>Task V1201-5 (plans/V1201-2.md section 3): the Add a code / edit dialog. Name, a code box (one or more lines), a type list that
/// defaults to "Find it for me", and one live line under the boxes: what the code looks like, or the exact problem. Save stays off until
/// every line parses. Closes with a <see cref="CheatEdit"/>, or null on Cancel.</summary>
internal sealed class CheatWindow : Window
{
    private const string DeleteAsk = "Delete? Click again";
    private const string FindIt = "Find it for me";

    private readonly GameSystem _system;
    private readonly TextBox _name;
    private readonly TextBox _code;
    private readonly ComboBox _type = new() { Name = "CheatType", MinWidth = 280, [Avalonia.Automation.AutomationProperties.NameProperty] = "Code type" };
    private readonly TextBlock _line = Ui.Hint("");
    private readonly Button _save;

    internal CheatWindow(GameSystem system, GameCheat? editing)
    {
        _system = system;
        var title = editing is null ? "Add a code" : "Edit code";
        Title = title;
        SizeToContent = SizeToContent.Height;
        DialogShell.Style(this, 520);

        _name = new TextBox
        {
            Name = "CheatName",
            Text = editing?.Name ?? "",
            MaxLength = GameCheatsStore.MaxNameLength,
            PlaceholderText = "Name, e.g. Infinite money",
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Code name",
        };
        _code = new TextBox
        {
            Name = "CheatCode",
            Text = editing is null ? "" : string.Join('\n', editing.Lines),
            AcceptsReturn = true,
            TextWrapping = Avalonia.Media.TextWrapping.NoWrap,
            MinHeight = 112,
            VerticalContentAlignment = VerticalAlignment.Top,
            PlaceholderText = "One code per line",
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Code",
        };
        var types = new List<string> { FindIt };
        types.AddRange(Enum.GetValues<CheatType>().Select(CheatParse.TypeName));
        _type.ItemsSource = types;
        _type.SelectedIndex = editing is null ? 0 : 1 + (int)editing.Type;

        _save = DialogShell.Primary("Save code", isDefault: false); // Enter in the multi-line code box adds a line
        _save.Name = "CheatSave";
        _save.Click += (_, _) => Close(Result(delete: false));
        var cancel = DialogShell.Ghost("Cancel");
        cancel.Click += (_, _) => Close(null);
        var buttons = new List<Button> { _save, cancel };
        if (editing is not null)
        {
            var delete = DialogShell.Ghost("Delete", isCancel: false);
            delete.Name = "CheatDelete";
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
        body.Children.Add(Ui.FormRow("Name", _name, fill: true));
        var codeRow = Ui.FormRow("Code", _code, fill: true);
        codeRow.Children[0].VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
        codeRow.Children[0].Margin = new Avalonia.Thickness(0, 8, 0, 0);
        body.Children.Add(codeRow);
        body.Children.Add(Ui.FormRow("Type", _type, fill: true));
        body.Children.Add(_line);
        _name.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Update(); };
        _code.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Update(); };
        _type.SelectionChanged += (_, _) => Update();
        Content = DialogShell.Build("GameController", title, body, buttons);
        Update();
    }

    private CheatType? Chosen => _type.SelectedIndex > 0 ? (CheatType)(_type.SelectedIndex - 1) : null;

    private CheatEdit Result(bool delete) => new((_name.Text ?? "").Trim(), _code.Text ?? "", Chosen, delete);

    private void Update()
    {
        var parsed = CheatParser.Parse(_system, _code.Text, Chosen);
        var nameProblem = GameCheatsStore.NameProblem(_name.Text);
        // an empty box is not an error yet: Save is simply off until something is typed
        var started = !string.IsNullOrWhiteSpace(_code.Text);
        _line.Text = started ? parsed.Describe(_system) : "";
        _line.IsVisible = started;
        _save.IsEnabled = parsed.Ok && nameProblem is null;
    }

    internal TextBox NameBox => _name;

    internal TextBox CodeBox => _code;

    internal Button SaveButton => _save;

    internal TextBlock Line => _line;

    internal CheatEdit Current => Result(delete: false);
}
