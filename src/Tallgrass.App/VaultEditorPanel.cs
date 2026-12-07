using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V121-7: the Vault editor panel (mock-3 in plans/V121-2.md). Form on the left (nickname, held item, four moves, ribbons),
/// PKHeX's legality on the right, re-checked after every change. It always edits a COPY: "Save as a new copy" makes a new Vault entry and
/// the original stays as it is. A flagged copy may still be saved (the Vault's "flagged but kept" rule). Never touches a save.</summary>
internal sealed class VaultEditorPanel : StackPanel
{
    private const int RibbonsShown = 4;

    private readonly string _libraryRoot;
    private readonly VaultEditForm _form;
    private readonly Func<DateTimeOffset> _now;
    private readonly Action<string> _log;
    private readonly TextBox _nickname = new() { Name = "EditNickname", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _item = new() { Name = "EditItem", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox[] _moves = new ComboBox[4];
    private readonly Dictionary<string, Control> _ribbonControls = new(StringComparer.Ordinal);
    private readonly StackPanel _legality = new() { Spacing = 4 };
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 20 };
    private readonly Button _save = new() { Content = "Save as a new copy", Name = "EditSave" };
    private readonly Button _cancel = new() { Content = "Cancel", Name = "EditCancel" };
    private bool _building = true;
    private bool _confirmDiscard;
    private LegalityReport _report;

    public VaultEditorPanel(string libraryRoot, VaultEditForm form, Func<DateTimeOffset>? now = null, Action<string>? log = null, IEnumerable<LibraryEntry>? games = null)
    {
        _libraryRoot = libraryRoot;
        _form = form;
        _now = now ?? (() => DateTimeOffset.Now);
        _log = log ?? (_ => { });
        _report = form.Legality;
        Spacing = 12;

        var title = new StackPanel { Spacing = 4 };
        title.Children.Add(Ui.H3($"Edit a copy of {form.SpeciesName}"));
        title.Children.Add(Ui.Text($"Lv{form.Entry.Level} from {(form.Entry.FromGame.Length == 0 ? "the Vault" : VaultService.FromGameTitle(form.Entry.FromGame, games ?? []))}. Original stays as it is.", "tiny", "muted"));
        Children.Add(title);

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("57*,24,43*") };
        var fields = BuildFields();
        var side = BuildSide();
        Grid.SetColumn(side, 2);
        columns.Children.Add(fields);
        columns.Children.Add(side);
        Children.Add(columns);

        _save.Classes.Add("cta");
        _save.HorizontalContentAlignment = HorizontalAlignment.Center;
        _save.Click += (_, _) => CrashNet.SafeAsync(SaveCopy);
        _cancel.HorizontalContentAlignment = HorizontalAlignment.Center;
        _cancel.Click += (_, _) => Cancel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        buttons.Children.Add(_save);
        buttons.Children.Add(_cancel);
        Children.Add(buttons);
        Children.Add(_message);
        Children.Add(Ui.Text("Only the nickname, held item, moves and ribbons can change here. Species, level, trainer, stats and shininess stay as they are.", "tiny", "muted"));

        _building = false;
        _save.IsEnabled = false; // an unchanged copy would only duplicate the entry
        ShowReport(_report);
    }

    /// <summary>Raised after "Save as a new copy" worked; carries the Vault's result line and the new entry.</summary>
    public event Action<VaultMoveResult>? Saved;

    /// <summary>Raised when the editor should close without saving.</summary>
    public event Action? Closed;

    private Grid BuildFields()
    {
        // Two columns like the V121-2 mock: nickname and item, then the moves in pairs, so Save stays near the top.
        var fields = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowSpacing = 12, ColumnSpacing = 12 };
        for (var r = 0; r < 4; r++)
        {
            fields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        }

        void Place(Control c, int row, int column, int span = 1)
        {
            Grid.SetRow(c, row);
            Grid.SetColumn(c, column);
            Grid.SetColumnSpan(c, span);
            fields.Children.Add(c);
        }


        _nickname.Text = _form.Nickname;
        _nickname.MaxLength = _form.NicknameMax;
        _nickname.PlaceholderText = _form.SpeciesName;
        _nickname.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) { Changed(); } }; // TextChanged is raised later than a test reads
        Avalonia.Automation.AutomationProperties.SetName(_nickname, "Nickname");
        Place(Labelled("Nickname", _nickname), 0, 0);

        if (_form.CanHoldItem)
        {
            _item.ItemsSource = _form.Items.Select(i => i.Name).ToList();
            _item.SelectedIndex = IndexOf(_form.Items, _form.HeldItem);
            _item.SelectionChanged += (_, _) => Changed();
            Avalonia.Automation.AutomationProperties.SetName(_item, "Held item");
            Place(Labelled("Held item", _item), 0, 1);
        }
        else
        {
            Place(Labelled("Held item", Ui.Text("Pokémon in this game cannot hold an item.", "small", "muted")), 0, 1);
        }

        var none = new VaultEditChoice(0, "(none)");
        var moveChoices = new[] { none }.Concat(_form.MoveChoices).ToList();
        for (var i = 0; i < 4; i++)
        {
            var box = new ComboBox { Name = $"EditMove{i + 1}", HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = moveChoices.Select(c => c.Name).ToList() };
            box.SelectedIndex = IndexOf(moveChoices, i < _form.Moves.Count ? _form.Moves[i] : 0);
            box.SelectionChanged += (_, _) => Changed();
            Avalonia.Automation.AutomationProperties.SetName(box, $"Move {i + 1}");
            _moves[i] = box;
            Place(Labelled($"Move {i + 1}", box), 1 + i / 2, i % 2);
        }

        _moveChoices = moveChoices;
        if (_form.Ribbons.Count > 0)
        {
            var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
            var more = new WrapPanel { Orientation = Orientation.Horizontal };
            for (var i = 0; i < _form.Ribbons.Count; i++)
            {
                var chip = RibbonChip(_form.Ribbons[i]);
                (i < RibbonsShown ? wrap : more).Children.Add(chip);
            }

            var ribbons = new StackPanel { Spacing = 8 };
            ribbons.Children.Add(wrap);
            if (more.Children.Count > 0)
            {
                ribbons.Children.Add(Ui.Fold($"{more.Children.Count} more ribbons", more));
            }

            Place(Labelled("Ribbons", ribbons), 3, 0, 2);
        }
        else
        {
            Place(Labelled("Ribbons", Ui.Text("This Pokémon cannot earn a ribbon in its games.", "small", "muted")), 3, 0, 2);
        }

        return fields;
    }

    private List<VaultEditChoice> _moveChoices = [];

    private Control RibbonChip(VaultRibbonChoice ribbon)
    {
        Control control;
        if (ribbon.Max <= 1)
        {
            var chip = new ToggleButton { Content = ribbon.Label, IsChecked = ribbon.Value > 0, Margin = new Thickness(0, 0, 8, 8), Height = 40, Padding = new Thickness(16, 0) };
            chip.Classes.Add("dexchip");
            chip.HorizontalContentAlignment = HorizontalAlignment.Center;
            chip.VerticalContentAlignment = VerticalAlignment.Center;
            chip.IsCheckedChanged += (_, _) => Changed();
            control = chip;
        }
        else
        {
            // A Gen 3 contest ribbon has a rank, 0 (none) to Max.
            var rank = new ComboBox { Width = 96, ItemsSource = Enumerable.Range(0, ribbon.Max + 1).Select(n => n == 0 ? "None" : n.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList(), SelectedIndex = ribbon.Value };
            rank.SelectionChanged += (_, _) => Changed();
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 8, 8) };
            row.Children.Add(Ui.Text(ribbon.Label, "small"));
            row.Children.Add(rank);
            control = row;
            _ribbonRanks[ribbon.Name] = rank;
        }

        Avalonia.Automation.AutomationProperties.SetName(control, ribbon.Label);
        _ribbonControls[ribbon.Name] = control;
        return control;
    }

    private readonly Dictionary<string, ComboBox> _ribbonRanks = new(StringComparer.Ordinal);

    private Border BuildSide()
    {
        var card = new Border { VerticalAlignment = VerticalAlignment.Top, Child = _legality, Name = "EditLegalityCard" };
        card.Classes.Add("card");
        return card;
    }

    private static StackPanel Labelled(string label, Control control)
    {
        var row = new StackPanel { Spacing = 4 };
        row.Children.Add(Ui.Text(label, "small", "muted"));
        row.Children.Add(control);
        return row;
    }

    private static int IndexOf(IReadOnlyList<VaultEditChoice> choices, int id)
    {
        for (var i = 0; i < choices.Count; i++)
        {
            if (choices[i].Id == id)
            {
                return i;
            }
        }

        return choices.Count > 0 ? 0 : -1;
    }

    // ---- request ----

    private int ItemId => _form.CanHoldItem && _item.SelectedIndex >= 0 ? _form.Items[_item.SelectedIndex].Id : _form.HeldItem;

    private int[] MoveIds => [.. _moves.Select(m => m.SelectedIndex >= 0 ? _moveChoices[m.SelectedIndex].Id : 0)];

    private int RibbonValue(VaultRibbonChoice ribbon) =>
        _ribbonRanks.TryGetValue(ribbon.Name, out var rank) ? Math.Max(rank.SelectedIndex, 0)
        : _ribbonControls[ribbon.Name] is ToggleButton { IsChecked: true } ? 1 : 0;

    /// <summary>What the player has changed so far; fields left as they were are not sent.</summary>
    private VaultEditRequest Request()
    {
        var ribbons = _form.Ribbons.Where(r => RibbonValue(r) != r.Value).ToDictionary(r => r.Name, RibbonValue, StringComparer.Ordinal);
        var moves = MoveIds;
        return new VaultEditRequest(
            (_nickname.Text ?? "").Trim() != _form.Nickname ? _nickname.Text ?? "" : null,
            _form.CanHoldItem && ItemId != _form.HeldItem ? ItemId : null,
            moves.SequenceEqual(_form.Moves.Concat(new int[4]).Take(4)) ? null : moves,
            ribbons.Count > 0 ? ribbons : null);
    }

    /// <summary>True when any field differs from the Pokemon in the Vault.</summary>
    internal bool IsDirty
    {
        get
        {
            var r = Request();
            return r.Nickname is not null || r.HeldItem is not null || r.Moves is not null || r.Ribbons is not null;
        }
    }

    private void Changed()
    {
        if (_building)
        {
            return;
        }

        _confirmDiscard = false;
        _cancel.Content = "Cancel";
        _message.Text = "";
        var request = Request();
        var result = VaultEditor.Preview(_libraryRoot, _form.Entry.Id, request, _log);
        if (result is { Ok: true, Legality: { } report })
        {
            _report = report;
            _save.IsEnabled = IsDirty;
            ShowReport(report);
        }
        else
        {
            _save.IsEnabled = false;
            ShowRefusal(result.Message);
        }
    }

    // ---- legality card ----

    private void ShowReport(LegalityReport report)
    {
        _legality.Children.Clear();
        if (report.Legal)
        {
            _legality.Children.Add(Ui.H3("Legal"));
            _legality.Children.Add(Ui.Text("PKHeX finds nothing wrong with this Pokémon as it will be saved.", "small", "muted"));
        }
        else
        {
            _legality.Children.Add(Ui.H3($"Flagged by PKHeX ({report.Problems.Count})"));
            foreach (var problem in report.Problems)
            {
                var line = Ui.Text(problem, "small", "warn");
                line.TextWrapping = TextWrapping.Wrap;
                _legality.Children.Add(line);
            }

            var note = Ui.Text("You can still save it. The copy keeps this flag, as any flagged Pokémon in the Vault does.", "tiny", "muted");
            note.TextWrapping = TextWrapping.Wrap;
            _legality.Children.Add(note);
        }
    }

    private void ShowRefusal(string message)
    {
        _legality.Children.Clear();
        _legality.Children.Add(Ui.H3("Cannot save this"));
        var line = Ui.Text(message, "small", "warn");
        line.TextWrapping = TextWrapping.Wrap;
        _legality.Children.Add(line);
    }

    // ---- buttons ----

    /// <summary>Off the UI thread: the write waits for the library lock (up to 20 s while a save sync runs). Review v1.21 #1.</summary>
    private async Task SaveCopy()
    {
        _save.IsEnabled = false;
        _message.Text = "Saving the copy...";
        var id = _form.Entry.Id;
        var request = Request();
        var when = _now();
        var result = await Task.Run(() => VaultEditor.SaveCopy(_libraryRoot, id, request, when, _log));
        _message.Text = "";
        if (result.Ok)
        {
            Saved?.Invoke(result);
        }
        else
        {
            _save.IsEnabled = IsDirty;
            _message.Text = result.Message;
        }
    }

    /// <summary>Closes at once when nothing changed; with changes the first press asks, the second discards (B on a pad does the same).</summary>
    private void Cancel()
    {
        if (!IsDirty || _confirmDiscard)
        {
            Closed?.Invoke();
            return;
        }

        _confirmDiscard = true;
        _cancel.Content = "Discard changes? Click again";
    }

    // ---- test seams ----

    internal IReadOnlyList<string> Texts => this.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    internal IReadOnlyList<string> LegalityTexts => _legality.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    internal bool SaveEnabled => _save.IsEnabled;

    internal string CancelText => _cancel.Content as string ?? "";

    internal string Message => _message.Text ?? "";

    internal IReadOnlyList<string> RibbonNames => [.. _ribbonControls.Keys];

    internal void SetNickname(string text) => _nickname.Text = text;

    internal void SetItem(int id) => _item.SelectedIndex = IndexOf(_form.Items, id);

    internal void SetMove(int slot, int id) => _moves[slot].SelectedIndex = IndexOf(_moveChoices, id);

    internal void SetRibbon(string name, bool on)
    {
        if (_ribbonControls[name] is ToggleButton chip)
        {
            chip.IsChecked = on;
        }
    }

    internal Task PressSave() => SaveCopy();

    internal void PressCancel() => Cancel();
}
