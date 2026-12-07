using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowGamepadSupport;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V200-23a: Settings > Controls > Player shortcuts (shown since V200-23b, when the Player reads the map).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class SettingsShortcutsTests : HeadlessTestBase
{
    private const int KeyY = 28;

    private static (MainWindow Window, string Library) OpenControls(bool shown = true)
    {
        var library = NewLibraryWithOneRedGame();
        var window = new MainWindow(library, _ => { });
        window.Show();
        window.GoTo(AppPage.Settings);
        window.OpenSettingsSectionForTest("controls");
        window.SettingsPage.ShortcutsShownForTests = shown;
        return (window, library);
    }

    private static T Named<T>(MainWindow window, string name) where T : Control =>
        window.GetLogicalDescendants().OfType<T>().Single(c => c.Name == name);

    private static string KeyText(MainWindow window, HotkeyAction action) => Named<TextBlock>(window, "ShortcutKey_" + action).Text!;

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Change(MainWindow window, HotkeyAction action, PhysicalKey key)
    {
        Click(Named<Button>(window, "ShortcutChange_" + action));
        Assert.Equal(action, window.SettingsPage.Shortcuts.Waiting);
        window.KeyPressQwerty(key, RawInputModifiers.None);
    }

    private static string Note(MainWindow window) => window.FindControl<TextBlock>("ShortcutsNote")!.Text ?? "";

    [Fact]
    public async Task ShownNowThePlayerReadsMap()
    {
        await Session.Dispatch(() =>
        {
            Assert.True(HotkeyMap.PlayerReadsMap); // V200-23b: the Player reads the map, so the card is on
            var (window, _) = OpenControls(shown: false);
            Assert.Contains("controller-setup", window.VisibleSettingIds);
            Assert.Contains("player-shortcuts", window.VisibleSettingIds);
            Assert.True(window.SettingRowOffered("player-shortcuts"));
            Assert.True(window.FindControl<Border>("PlayerShortcutsRow")!.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SearchFindsShortcuts()
    {
        await Session.Dispatch(() =>
        {
            var (window, _) = OpenControls(shown: false);
            window.FindControl<TextBox>("SettingsSearchBox")!.Text = "hotkeys";
            Assert.Equal(["player-shortcuts"], window.VisibleSettingIds);
            Assert.False(window.FindControl<TextBlock>("SettingsEmptyText")!.IsVisible);
            Assert.True(window.FindControl<TextBlock>("SettingsAllGamesHeading")!.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task QuickJumpFindsShortcuts()
    {
        await Session.Dispatch(() =>
        {
            var (window, _) = OpenControls(shown: false);
            window.KeyPressQwerty(PhysicalKey.K, RawInputModifiers.Control);
            var view = window.QuickJump!;
            view.Query = "hotkeys";
            Assert.Contains(view.Hits, h => h.Item.Key == "player-shortcuts");
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PadBackCancelsWaiting()
    {
        await Session.Dispatch(() =>
        {
            var (window, _) = OpenControls();
            var pad = new FakePad();
            window.StartGamepad(pad);
            var ms = 0;
            Click(Named<Button>(window, "ShortcutChange_Rewind"));
            Assert.Equal(HotkeyAction.Rewind, window.SettingsPage.Shortcuts.Waiting);
            Tap(window, pad, GamepadButton.East, ref ms);
            Assert.Null(window.SettingsPage.Shortcuts.Waiting);
            Assert.Equal("R", KeyText(window, HotkeyAction.Rewind));
            Assert.False(window.FindControl<TextBlock>("ShortcutsNote")!.IsVisible);
            Assert.Equal(AppPage.Settings, window.CurrentPage); // B cancelled the wait; the page did not go back
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PadArrowWhileWaitingKeepsKey()
    {
        await Session.Dispatch(() =>
        {
            var (window, library) = OpenControls();
            var pad = new FakePad();
            window.StartGamepad(pad);
            var ms = 0;
            Click(Named<Button>(window, "ShortcutChange_Rewind"));
            Tap(window, pad, GamepadButton.DpadDown, ref ms);
            Assert.Null(window.SettingsPage.Shortcuts.Waiting);
            Assert.Equal("R", KeyText(window, HotkeyAction.Rewind));
            Assert.False(window.FindControl<TextBlock>("ShortcutsNote")!.IsVisible); // no "can't be used" for a pad arrow
            Assert.True(new PlayerSettingsStore(library).ReadHotkeys(HotkeyMap.GameKeys()).IsDefault(HotkeyAction.Rewind));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GameRumbleToggleSaves()
    {
        await Session.Dispatch(() =>
        {
            var (window, library) = OpenControls();
            var check = window.FindControl<ToggleSwitch>("GameRumbleCheck")!;
            Assert.True(check.IsChecked); // on by default
            check.IsChecked = false;
            Assert.False(new PlayerSettingsStore(library).ReadGameRumble());
            check.IsChecked = true;
            Assert.True(new PlayerSettingsStore(library).ReadGameRumble());
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ListsEveryActionWithKey()
    {
        await Session.Dispatch(() =>
        {
            var (window, _) = OpenControls();
            Assert.Equal(HotkeyMap.Actions.Count, window.FindControl<StackPanel>("ShortcutsList")!.Children.Count);
            Assert.Equal("None", KeyText(window, HotkeyAction.Menu));
            Assert.Equal("Tab", KeyText(window, HotkeyAction.FastForward));
            Assert.Equal("\\", KeyText(window, HotkeyAction.Macro));
            Assert.Equal("F5", KeyText(window, HotkeyAction.QuickSave));
            Assert.False(Named<Button>(window, "ShortcutReset_Rewind").IsEnabled); // on its default
            Assert.False(window.FindControl<Button>("ShortcutsResetAllButton")!.IsEnabled);

            // Every key code the map saves is an Avalonia PhysicalKey name, so a pressed key always finds its scancode.
            Assert.All(HotkeyKeys.Codes, code => Assert.True(Enum.TryParse<PhysicalKey>(code, out _), code));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task RemapSaves()
    {
        await Session.Dispatch(() =>
        {
            var (window, library) = OpenControls();
            Change(window, HotkeyAction.Rewind, PhysicalKey.Y);
            Assert.Null(window.SettingsPage.Shortcuts.Waiting);
            Assert.Equal("Y", KeyText(window, HotkeyAction.Rewind));
            Assert.True(Named<Button>(window, "ShortcutReset_Rewind").IsEnabled);
            Assert.False(window.FindControl<TextBlock>("ShortcutsNote")!.IsVisible);
            Assert.True(new PlayerSettingsStore(library).ReadHotkeys(HotkeyMap.GameKeys()).Is(HotkeyAction.Rewind, KeyY));

            Click(Named<Button>(window, "ShortcutReset_Rewind"));
            Assert.Equal("R", KeyText(window, HotkeyAction.Rewind));
            Assert.True(new PlayerSettingsStore(library).ReadHotkeys(HotkeyMap.GameKeys()).IsDefault(HotkeyAction.Rewind));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClashNamesHolder()
    {
        await Session.Dispatch(() =>
        {
            var (window, library) = OpenControls();
            Change(window, HotkeyAction.Rewind, PhysicalKey.P);
            Assert.Contains(HotkeyMap.Label(HotkeyAction.HudRail), Note(window), StringComparison.Ordinal);
            Assert.Equal("R", KeyText(window, HotkeyAction.Rewind));

            Change(window, HotkeyAction.Rewind, PhysicalKey.Z);
            Assert.Contains("game button", Note(window), StringComparison.Ordinal);
            Change(window, HotkeyAction.Rewind, PhysicalKey.F1);
            Assert.Contains("save-slot keys", Note(window), StringComparison.Ordinal);
            Assert.Equal("R", KeyText(window, HotkeyAction.Rewind));
            Assert.True(new PlayerSettingsStore(library).ReadHotkeys(HotkeyMap.GameKeys()).IsDefault(HotkeyAction.Rewind));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EscCancels()
    {
        await Session.Dispatch(() =>
        {
            var (window, _) = OpenControls();
            Click(Named<Button>(window, "ShortcutChange_Fullscreen"));
            Assert.Equal("Press a key", KeyText(window, HotkeyAction.Fullscreen));
            Assert.True(window.FindControl<TextBlock>("ShortcutsNote")!.IsVisible);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.Null(window.SettingsPage.Shortcuts.Waiting);
            Assert.Equal("F11", KeyText(window, HotkeyAction.Fullscreen));
            Assert.False(window.FindControl<TextBlock>("ShortcutsNote")!.IsVisible);
            Assert.Equal(AppPage.Settings, window.CurrentPage); // the card took Esc; the page did not go back
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ResetAllRestores()
    {
        await Session.Dispatch(() =>
        {
            var (window, library) = OpenControls();
            Change(window, HotkeyAction.Rewind, PhysicalKey.Y);
            Change(window, HotkeyAction.Menu, PhysicalKey.Home);
            Assert.Equal("Home", KeyText(window, HotkeyAction.Menu));
            var resetAll = window.FindControl<Button>("ShortcutsResetAllButton")!;
            Assert.True(resetAll.IsEnabled);
            Click(resetAll);
            Assert.Equal("R", KeyText(window, HotkeyAction.Rewind));
            Assert.Equal("None", KeyText(window, HotkeyAction.Menu));
            Assert.False(resetAll.IsEnabled);
            var saved = new PlayerSettingsStore(library).ReadHotkeys(HotkeyMap.GameKeys());
            Assert.All(HotkeyMap.Actions, a => Assert.True(saved.IsDefault(a)));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ReachableByTabAndPad()
    {
        await Session.Dispatch(() =>
        {
            var (window, _) = OpenControls();
            var change = Named<Button>(window, "ShortcutChange_Rewind");
            Assert.True(change.Focusable && change.IsTabStop && change.IsEffectivelyEnabled);

            // Tab moves on to the next shortcut button.
            change.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            var next = window.FocusManager!.GetFocusedElement() as Button;
            Assert.NotNull(next);
            Assert.NotSame(change, next);
            Assert.StartsWith("Shortcut", next!.Name, StringComparison.Ordinal);

            // While waiting, Tab is the new key (it is fast-forward's own key, so that one takes it back), not a focus move.
            Click(Named<Button>(window, "ShortcutChange_FastForward"));
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Assert.Null(window.SettingsPage.Shortcuts.Waiting);
            Assert.Equal("Tab", KeyText(window, HotkeyAction.FastForward));
            Assert.Equal("ShortcutChange_FastForward", (window.FocusManager!.GetFocusedElement() as Button)?.Name);

            // The pad: A on a focused Change starts waiting; the d-pad moves between the card's buttons.
            var pad = new FakePad();
            window.StartGamepad(pad);
            var ms = 0;
            Named<Button>(window, "ShortcutChange_Rewind").Focus(NavigationMethod.Directional);
            Tap(window, pad, GamepadButton.South, ref ms);
            Assert.Equal(HotkeyAction.Rewind, window.SettingsPage.Shortcuts.Waiting);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.Null(window.SettingsPage.Shortcuts.Waiting);
            Tap(window, pad, GamepadButton.DpadDown, ref ms);
            var moved = window.FocusManager!.GetFocusedElement() as Button;
            Assert.NotNull(moved);
            Assert.StartsWith("Shortcut", moved!.Name, StringComparison.Ordinal);
            Assert.NotEqual("ShortcutChange_Rewind", moved.Name);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
