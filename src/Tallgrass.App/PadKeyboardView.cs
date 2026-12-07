using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace Tallgrass.App;

/// <summary>Task V133-2: the on-screen keyboard plate (plans/V133-1.md). Ten columns of keys for a controller: the window sends it the pad's
/// moves, and it types into the target <see cref="TextBox"/> through the same events a physical key raises, so caret, selection and MaxLength
/// behave as they do for a real keyboard. It owns no pad polling and no prefs; <see cref="Release"/> gives the box back its own settings.</summary>
internal sealed class PadKeyboardView : Border
{
    private const int Columns = 10;

    private static readonly string[] LetterRows = ["1234567890", "qwertyuiop", "asdfghjkl'", "zxcvbnm,.-"];

    // A Border subclass is styled by the Border selectors only when it says so.
    protected override Type StyleKeyOverride => typeof(Border);

    private readonly record struct PadKey(Button Button, double CenterX, string Value);

    private readonly TextBox _target;
    private readonly Action<Avalonia.Input.KeyEventArgs> _raiseKey;
    private readonly Action _done;
    private readonly List<List<PadKey>> _rows = [];
    private readonly bool _keptSelection;
    private readonly bool _imeOn;
    private bool _shift;
    private int _row = 1;
    private int _col;

    /// <param name="target">The box to type into.</param>
    /// <param name="raiseKey">Raises a key on the box the way the pad does (so the window's own key cue ignores it).</param>
    /// <param name="done">Asked when the player presses Done; the window closes the plate.</param>
    internal PadKeyboardView(TextBox target, Action<Avalonia.Input.KeyEventArgs> raiseKey, Action done)
    {
        _target = target;
        _raiseKey = raiseKey;
        _done = done;
        Classes.Add("padkeyboard");
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Bottom;
        Margin = new Avalonia.Thickness(24);
        AutomationProperties.SetName(this, "On-screen keyboard");

        // A selected word stays selected while a key holds focus, so the first key replaces it; the system text panel stays shut.
        _keptSelection = target.ClearSelectionOnLostFocus;
        target.ClearSelectionOnLostFocus = false;
        _imeOn = InputMethod.GetIsInputMethodEnabled(target);
        InputMethod.SetIsInputMethodEnabled(target, false);

        var grid = new Grid { RowSpacing = 4, ColumnSpacing = 4 };
        for (var c = 0; c < Columns; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        }

        for (var r = 0; r < LetterRows.Length + 1; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        }

        for (var r = 0; r < LetterRows.Length; r++)
        {
            var row = new List<PadKey>();
            for (var c = 0; c < Columns; c++)
            {
                row.Add(AddKey(grid, r, c, 1, LetterRows[r][c].ToString(), LetterRows[r][c].ToString()));
            }

            _rows.Add(row);
        }

        _rows.Add(
        [
            AddKey(grid, LetterRows.Length, 0, 2, "Shift", "shift"),
            AddKey(grid, LetterRows.Length, 2, 4, "Space", "space"),
            AddKey(grid, LetterRows.Length, 6, 2, "Delete", "back"),
            AddKey(grid, LetterRows.Length, 8, 2, "Done", "done"),
        ]);

        var hint = Ui.Text("D-pad choose · A type · Y delete · L R shift · B close", "caption", "muted");
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        Child = new StackPanel { Spacing = 12, Children = { grid, hint } };
        ShiftFromCaret();
    }

    /// <summary>Whether letters are showing as capitals now.</summary>
    internal bool Shifted => _shift;

    /// <summary>The key the cursor is on (its value: a character, or shift, space, back, done).</summary>
    internal string CurrentValue => _rows[_row][_col].Value;

    /// <summary>Every key's value, row by row (test aid).</summary>
    internal IReadOnlyList<IReadOnlyList<string>> Layout => _rows.Select(r => (IReadOnlyList<string>)r.Select(k => k.Value).ToList()).ToList();

    private PadKey AddKey(Grid grid, int row, int column, int span, string label, string value)
    {
        var button = new Button
        {
            Content = label,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        button.Classes.Add("padkey");
        Grid.SetRow(button, row);
        Grid.SetColumn(button, column);
        Grid.SetColumnSpan(button, span);
        grid.Children.Add(button);
        AutomationProperties.SetName(button, value.Length == 1 ? label : label + " key");
        var key = new PadKey(button, column + span / 2.0, value);
        button.Click += (_, _) =>
        {
            Place(button);
            PressCurrent();
        };
        return key;
    }

    private void Place(Button button)
    {
        for (var r = 0; r < _rows.Count; r++)
        {
            var c = _rows[r].FindIndex(k => k.Button == button);
            if (c >= 0)
            {
                _row = r;
                _col = c;
                return;
            }
        }
    }

    /// <summary>Puts the cursor (and keyboard focus) on the first letter row.</summary>
    internal void FocusFirstKey()
    {
        _row = 1;
        _col = 0;
        _rows[_row][_col].Button.Focus(NavigationMethod.Directional);
    }

    /// <summary>D-pad: a step left or right wraps along the row; up or down lands on the key nearest across.</summary>
    internal void Step(int rowBy, int colBy)
    {
        if (rowBy != 0)
        {
            var from = _rows[_row][_col].CenterX;
            _row = (_row + rowBy + _rows.Count) % _rows.Count;
            _col = Enumerable.Range(0, _rows[_row].Count).MinBy(i => Math.Abs(_rows[_row][i].CenterX - from));
        }

        if (colBy != 0)
        {
            _col = (_col + colBy + _rows[_row].Count) % _rows[_row].Count;
        }

        _rows[_row][_col].Button.Focus(NavigationMethod.Directional);
    }

    /// <summary>A on the chosen key.</summary>
    internal void PressCurrent()
    {
        switch (CurrentValue)
        {
            case "shift":
                ToggleShift();
                break;
            case "space":
                Type(" ");
                break;
            case "back":
                Backspace();
                break;
            case "done":
                _done();
                break;
            default:
                var ch = CurrentValue;
                Type(_shift ? ch.ToUpperInvariant() : ch);
                break;
        }
    }

    internal void Backspace()
    {
        _raiseKey(new Avalonia.Input.KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Back, Source = _target });
        ShiftFromCaret();
    }

    internal void ToggleShift()
    {
        _shift = !_shift;
        ShowCase();
    }

    private void Type(string text)
    {
        _target.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text, Source = _target });
        ShiftFromCaret();
    }

    /// <summary>Capitals at the start of the box and after a space, like a phone; Shift flips it for the next letter.</summary>
    private void ShiftFromCaret()
    {
        var text = _target.Text ?? "";
        var caret = Math.Clamp(_target.CaretIndex, 0, text.Length);
        _shift = caret == 0 || text[caret - 1] == ' ';
        ShowCase();
    }

    private void ShowCase()
    {
        foreach (var key in _rows.SelectMany(r => r).Where(k => k.Value.Length == 1 && char.IsLetter(k.Value[0])))
        {
            key.Button.Content = _shift ? key.Value.ToUpperInvariant() : key.Value;
        }

        _rows[^1][0].Button.Classes.Set("on", _shift);
    }

    /// <summary>Gives the box back its own selection and input-method settings; the window then returns focus to it.</summary>
    internal void Release()
    {
        _target.ClearSelectionOnLostFocus = _keptSelection;
        InputMethod.SetIsInputMethodEnabled(_target, _imeOn);
    }
}
