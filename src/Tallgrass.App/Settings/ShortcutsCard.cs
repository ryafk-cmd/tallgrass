using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>
/// Task V200-23a: Settings > Controls > Player shortcuts. One row per <see cref="HotkeyAction"/>: what it does, its key in a
/// chip, Change (waits for one key; Esc cancels) and Reset; Reset all under the list. A refused key names why (a game key, a
/// fixed key, or the action that has it). Saved to player-settings.json; the Player reads it when a game starts (V200-23b).
/// </summary>
internal sealed class ShortcutsCard
{
    private readonly MainWindow _w;
    private HotkeyMap _map = new();
    private HotkeyAction? _waiting;

    internal ShortcutsCard(MainWindow window)
    {
        _w = window;
        _w.ShortcutsResetAllButton.Click += (_, _) =>
        {
            _waiting = null;
            _map.ResetAll();
            Save();
            ShowNote(null);
            Rebuild();
        };

        // Tunnel, so Tab (the fast-forward key) is captured before focus moves.
        _w.PlayerShortcutsRow.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>The action waiting for its new key, if any (tests).</summary>
    internal HotkeyAction? Waiting => _waiting;

    private PlayerSettingsStore Store => new(_w._libraryRoot);

    internal void Load()
    {
        _waiting = null;
        _map = Store.ReadHotkeys(HotkeyMap.GameKeys());
        ShowNote(null);
        Rebuild();
    }

    private void Rebuild()
    {
        _w.ShortcutsList.Children.Clear();
        foreach (var action in HotkeyMap.Actions)
        {
            var label = HotkeyMap.Label(action);
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"), Name = "ShortcutRow_" + action };
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = Avalonia.Media.TextWrapping.Wrap });

            var chip = new Border
            {
                Classes = { "chip" },
                Margin = new Avalonia.Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Name = "ShortcutKey_" + action, Text = _waiting == action ? "Press a key" : _map.KeyName(action) },
            };
            Grid.SetColumn(chip, 1);
            row.Children.Add(chip);

            var change = new Button { Name = "ShortcutChange_" + action, Content = "Change", Margin = new Avalonia.Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(change, "Change the key for " + label);
            change.Click += (_, _) => StartWaiting(action);
            Grid.SetColumn(change, 2);
            row.Children.Add(change);

            var reset = new Button { Name = "ShortcutReset_" + action, Content = "Reset", Margin = new Avalonia.Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsEnabled = !_map.IsDefault(action) };
            AutomationProperties.SetName(reset, "Reset the key for " + label);
            reset.Click += (_, _) =>
            {
                _waiting = null;
                _map.Reset(action);
                Save();
                ShowNote(null);
                Rebuild();
                FocusChange(action);
            };
            Grid.SetColumn(reset, 3);
            row.Children.Add(reset);
            _w.ShortcutsList.Children.Add(row);
        }

        _w.ShortcutsResetAllButton.IsEnabled = HotkeyMap.Actions.Any(a => !_map.IsDefault(a));
    }

    /// <summary>V200-23b: the pad's B while a Change waits cancels it (and the page does not go back); false when nothing waited.</summary>
    internal bool CancelWaiting()
    {
        if (_waiting is not { } action)
        {
            return false;
        }

        _waiting = null;
        ShowNote(null);
        Rebuild();
        FocusChange(action);
        return true;
    }

    private void StartWaiting(HotkeyAction action)
    {
        _waiting = action;
        ShowNote($"Press the new key for \"{HotkeyMap.Label(action)}\". Esc or B cancels.");
        Rebuild();
        FocusChange(action);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_waiting is not { } action)
        {
            return;
        }

        e.Handled = true;
        _waiting = null;
        // V200-23b: a pad's d-pad arrives as a key with no physical key; it cancels like Esc (no "can't be used" note).
        if (e.Key == Key.Escape || e.PhysicalKey is PhysicalKey.Escape or PhysicalKey.None)
        {
            ShowNote(null);
        }
        else if (HotkeyKeys.FromCode(e.PhysicalKey.ToString()) is not { } scancode)
        {
            ShowNote("That key can't be used for a shortcut. Try another.");
        }
        else
        {
            var result = _map.Remap(action, scancode, HotkeyMap.GameKeys());
            var key = HotkeyKeys.Name(scancode);
            ShowNote(result.Outcome switch
            {
                RemapOutcome.Done => null,
                RemapOutcome.TakenBy => $"{key} is already the key for \"{HotkeyMap.Label(result.Holder!.Value)}\". Change that one first.",
                RemapOutcome.GameKey => $"{key} is a game button in one of the keyboard layouts. Pick another key.",
                _ => $"{key} stays as it is (Esc, Enter, the arrows, [ ] and the save-slot keys never move).",
            });
            if (result.Outcome == RemapOutcome.Done)
            {
                Save();
            }
        }

        Rebuild();
        FocusChange(action);
    }

    private void Save()
    {
        if (!_w._settingsLoading)
        {
            Store.SaveHotkeys(_map);
        }
    }

    private void ShowNote(string? text)
    {
        _w.ShortcutsNote.Text = text ?? "";
        _w.ShortcutsNote.IsVisible = text is not null;
    }

    private void FocusChange(HotkeyAction action) =>
        _w.ShortcutsList.Children.OfType<Grid>().SelectMany(g => g.Children).OfType<Button>()
            .FirstOrDefault(b => b.Name == "ShortcutChange_" + action)?.Focus(NavigationMethod.Tab);
}
