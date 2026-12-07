using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.LinkRoomViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-7: the settings page (split out of MainWindowStructureTests). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class SettingsPageTests : HeadlessTestBase
{
    [Fact]
    public async Task SettingsPageSearchesAndKeepsGlobalAndPerGameSettingsApart()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Settings);
            var all = window.VisibleSettingIds;
            Assert.True(window.FindControl<Border>("SettingsSidebar")!.IsVisible);
            Assert.True(window.FindControl<ToggleButton>("SettingsSectionPlay")!.IsChecked); // opens on the Play style section
            Assert.Equal("Play style", window.FindControl<TextBlock>("SettingsSectionTitle")!.Text);
            // V200-6: the play-style and helper rows are replaced by the Extras list.
            Assert.Contains("extras", all);
            Assert.DoesNotContain("play-style", all);
            Assert.DoesNotContain("helper-tools", all);
            Assert.Contains("game-clock", all);
            Assert.DoesNotContain("controller-setup", all); // another section
            Assert.True(window.FindControl<TextBlock>("SettingsAllGamesHeading")!.IsVisible);
            Assert.True(window.FindControl<TextBlock>("SettingsOneGameHeading")!.IsVisible);

            Assert.DoesNotContain("couch-mode", all); // V200-6: the couch row shows only while its Extra is on
            window.OpenSettingsSectionForTest("library");
            Assert.Contains("library-care", window.VisibleSettingIds);
            Assert.Contains("profiles", window.VisibleSettingIds);
            window.OpenSettingsSectionForTest("play");

            window.OpenSettingsSectionForTest("controls");
            Assert.Contains("controller-setup", window.VisibleSettingIds);
            Assert.DoesNotContain("controller-setup-ds", window.VisibleSettingIds); // no DS game in this library
            Assert.DoesNotContain("play-style", window.VisibleSettingIds);
            Assert.False(window.FindControl<TextBlock>("SettingsOneGameHeading")!.IsVisible);
            Assert.False(window.FindControl<ToggleButton>("SettingsSectionPlay")!.IsChecked);
            window.OpenSettingsSectionForTest("play");

            window.FindControl<TextBox>("SettingsSearchBox")!.Text = "gamepad"; // a match from another section
            Assert.Equal(["controller-setup"], window.VisibleSettingIds);
            Assert.Equal("Search results", window.FindControl<TextBlock>("SettingsSectionTitle")!.Text);
            Assert.False(window.FindControl<ToggleButton>("SettingsSectionPlay")!.IsChecked);

            window.FindControl<TextBox>("SettingsSearchBox")!.Text = "clock";
            Assert.Equal(["game-clock"], window.VisibleSettingIds);
            Assert.False(window.FindControl<TextBlock>("SettingsAllGamesHeading")!.IsVisible);
            Assert.True(window.FindControl<TextBlock>("SettingsOneGameHeading")!.IsVisible);

            window.FindControl<TextBox>("SettingsSearchBox")!.Text = "zzzz";
            Assert.Empty(window.VisibleSettingIds);
            Assert.True(window.FindControl<TextBlock>("SettingsEmptyText")!.IsVisible);

            window.FindControl<TextBox>("SettingsSearchBox")!.Text = "";
            Assert.Equal(all, window.VisibleSettingIds); // back to the open section
            Assert.False(window.FindControl<TextBlock>("SettingsEmptyText")!.IsVisible);
            Assert.True(window.FindControl<ToggleButton>("SettingsSectionPlay")!.IsChecked);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SettingsAppearanceChangesTheThemeAndIsSaved()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var store = new AppPrefsStore(library);
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Settings);
            Assert.True(window.FindControl<RadioButton>("ThemeDarkRadio")!.IsChecked);

            window.FindControl<RadioButton>("ThemeLightRadio")!.IsChecked = true;
            Assert.Equal(ThemeChoice.Light, store.Read().Theme);
            window.FindControl<RadioButton>("ThemeDarkRadio")!.IsChecked = true;
            Assert.Equal(ThemeChoice.Dark, store.Read().Theme);
            Assert.Equal(Avalonia.Styling.ThemeVariant.Dark, MainWindow.RequestedTheme);

            window.FindControl<RadioButton>("ThemeLightRadio")!.IsChecked = true;
            Assert.Equal(Avalonia.Styling.ThemeVariant.Light, MainWindow.RequestedTheme);

            window.FindControl<RadioButton>("ThemeSystemRadio")!.IsChecked = true;
            Assert.Equal(Avalonia.Styling.ThemeVariant.Default, MainWindow.RequestedTheme);
            Assert.Equal(ThemeChoice.System, store.Read().Theme);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SettingsDisplayCombosShowTheClassicLookAndAreSaved()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var store = new AppPrefsStore(library);
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("display");
            Assert.Contains("display-filter", window.VisibleSettingIds);
            Assert.Contains("display-smoothing", window.VisibleSettingIds);
            Assert.Contains("display-palette", window.VisibleSettingIds);

            var gba = window.FindControl<ComboBox>("FilterGbaCombo")!;
            var ds = window.FindControl<ComboBox>("SmoothDsCombo")!;
            Assert.Equal(0, gba.SelectedIndex);
            Assert.Equal(0, ds.SelectedIndex);

            gba.SelectedIndex = (int)HandheldFilter.Crt;
            ds.SelectedIndex = (int)ScreenSmoothing.Smooth;
            Assert.Equal(HandheldFilter.Crt, store.Read().Display.GameBoyAdvance);
            Assert.Equal(ScreenSmoothing.Smooth, store.Read().Display.NintendoDS);
            Assert.Equal(HandheldFilter.None, store.Read().Display.GameBoy);

            var gbPalette = window.FindControl<ComboBox>("PaletteGbCombo")!;
            Assert.Equal(0, gbPalette.SelectedIndex);
            Assert.Null(store.Read().Display.PaletteGameBoy);
            gbPalette.SelectedIndex = 1;
            Assert.Equal(GbPalettes.All[0].Name, store.Read().Display.PaletteGameBoy);
            Assert.Null(store.Read().Display.PaletteGameBoyColor);
            gbPalette.SelectedIndex = 0;
            Assert.Null(store.Read().Display.PaletteGameBoy);

            var dsBorder = window.FindControl<ComboBox>("BorderDsCombo")!;
            Assert.Equal(0, dsBorder.SelectedIndex);
            Assert.Null(store.Read().Display.BorderNintendoDS);
            dsBorder.SelectedIndex = 2;
            Assert.Equal(ScreenBorders.All[1].Name, store.Read().Display.BorderNintendoDS);
            Assert.Null(store.Read().Display.BorderGameBoy);
            dsBorder.SelectedIndex = 0;
            Assert.Null(store.Read().Display.BorderNintendoDS);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SettingsExtrasSwitchesTurnAllOnAndHideAllAreSavedAndShown()
    {
        // V200-6: the play-style cards, helper switch and Reset to classic rows are gone; Settings > Play > Extras replaces them:
        // one switch per Extra (all off for a new player), "Turn all on" and "Hide all extras".
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var store = new AppPrefsStore(library);
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("play");
            Assert.DoesNotContain("play-style", window.VisibleSettingIds);
            Assert.DoesNotContain("helper-tools", window.VisibleSettingIds);
            Assert.DoesNotContain("reset-classic", window.VisibleSettingIds);
            Assert.Contains("extras", window.VisibleSettingIds);
            var switches = window.ExtrasSwitches;
            Assert.Equal(Extras.All.Count, switches.Count);
            Assert.All(switches.Values, t => Assert.False(t.IsChecked));
            Assert.Empty(store.Read().ExtrasOn);

            switches["nuzlocke"].IsChecked = true;
            Assert.Equal(["nuzlocke"], store.Read().ExtrasOn);
            Assert.True(Extras.IsOn(store.Read(), "nuzlocke"));

            Click(window.FindControl<Button>("ExtrasAllOnButton")!);
            Assert.All(Extras.All, e => Assert.True(Extras.IsOn(store.Read(), e.Id), e.Id));
            Assert.All(window.ExtrasSwitches.Values, t => Assert.True(t.IsChecked));

            Click(window.FindControl<Button>("ExtrasHideAllButton")!);
            Assert.All(Extras.All, e => Assert.False(Extras.IsOn(store.Read(), e.Id), e.Id));
            Assert.All(window.ExtrasSwitches.Values, t => Assert.False(t.IsChecked));
            window.Close();

            var again = new MainWindow(library, _ => { });
            again.Show();
            again.GoTo(AppPage.Settings);
            again.OpenSettingsSectionForTest("play");
            Assert.All(again.ExtrasSwitches.Values, t => Assert.False(t.IsChecked));
            again.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
