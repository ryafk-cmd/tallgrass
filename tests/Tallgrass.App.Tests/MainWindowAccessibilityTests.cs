using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V17-5a: text size, readable status lines and a name on every control a screen reader or the keyboard lands on.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowAccessibilityTests : HeadlessTestBase
{
    [Fact]
    public async Task SettingsTextSizeScalesTheTypeScaleAndIsSaved()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var store = new AppPrefsStore(library);
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Settings);
            Assert.True(window.FindControl<RadioButton>("TextNormalRadio")!.IsChecked);

            var heading = Ui.H1("Probe");
            var body = new TextBlock { Text = "Body" };
            var panel = window.FindControl<Panel>("SettingsPanel")!;
            panel.Children.Add(heading);
            panel.Children.Add(body);
            try
            {
                var normalHeading = heading.FontSize;
                var normalBody = body.FontSize;
                var normalButton = window.FindControl<Button>("BackButton")!.FontSize;

                window.FindControl<RadioButton>("TextLargerRadio")!.IsChecked = true;
                Assert.Equal(TextSizeChoice.Larger, store.Read().TextSize);
                Assert.Equal(normalHeading * 1.3, heading.FontSize, 3);
                Assert.Equal(normalBody * 1.3, body.FontSize, 3);
                Assert.Equal(normalButton * 1.3, window.FindControl<Button>("BackButton")!.FontSize, 3);
            }
            finally
            {
                window.FindControl<RadioButton>("TextNormalRadio")!.IsChecked = true;
            }

            Assert.Equal(TextSizeChoice.Normal, store.Read().TextSize);
            Assert.Equal(28, heading.FontSize, 3);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-23b review: at the Larger text size the Settings sidebar clipped "About and updates" to "updat" (fixed 208 px).
    /// Every section label shows whole at every text size, and the sidebar stays 208 px at Normal (no baseline moves).</summary>
    private static readonly string[] TextSizeRadios = ["TextNormalRadio", "TextLargeRadio", "TextLargerRadio"];

    [Fact]
    public async Task SettingsSidebarLabelsShowWholeAtEveryTextSize()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
            window.Show();
            window.GoTo(AppPage.Settings);
            var sidebar = window.FindControl<Border>("SettingsSidebar")!;
            try
            {
                foreach (var size in TextSizeRadios)
                {
                    window.FindControl<RadioButton>(size)!.IsChecked = true;
                    window.UpdateLayout();
                    if (size == "TextNormalRadio")
                    {
                        Assert.Equal(208, sidebar.Bounds.Width, 1);
                    }

                    foreach (var nav in sidebar.GetVisualDescendants().OfType<ToggleButton>().Where(b => b.Classes.Contains("nav")))
                    {
                        var shown = nav.GetVisualDescendants().OfType<TextBlock>().First();
                        var whole = new TextBlock { Text = shown.Text, FontSize = shown.FontSize, FontWeight = shown.FontWeight, FontFamily = shown.FontFamily };
                        whole.Measure(Avalonia.Size.Infinity);
                        Assert.True(whole.DesiredSize.Width <= shown.Bounds.Width + 0.5, $"{size}: '{shown.Text}' needs {whole.DesiredSize.Width:F1} px, shown in {shown.Bounds.Width:F1}");
                    }
                }
            }
            finally
            {
                window.FindControl<RadioButton>("TextNormalRadio")!.IsChecked = true;
            }

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EveryControlOnEveryPageHasAnAutomationName()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            var unnamed = new List<string>();
            foreach (var page in new[] { AppPage.Home, AppPage.Pokemon, AppPage.Settings, AppPage.Vault, AppPage.LivingDex, AppPage.TrainerCard, AppPage.TeamBuilder, AppPage.EventGallery, AppPage.Transfer, AppPage.LinkRoom, AppPage.Prints, AppPage.SoulLink, AppPage.Pokewalker, AppPage.LibraryCare, AppPage.Profiles })
            {
                window.GoTo(page);
                foreach (var control in window.GetVisualDescendants().OfType<Control>().Where(IsInteractive))
                {
                    if (!control.IsEffectivelyVisible)
                    {
                        continue;
                    }

                    var name = ControlAutomationPeer.CreatePeerForElement(control).GetName();
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        unnamed.Add($"{page}: {control.GetType().Name} {control.Name}");
                    }
                }
            }

            window.Close();
            Assert.True(unnamed.Count == 0, "Controls with no automation name: " + string.Join("; ", unnamed));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    private static readonly string[] DisplayCardNames = ["DisplayFilterRow", "DisplayPaletteRow", "DisplayBorderRow", "DisplaySmoothingRow", "Quality3dsRow"];

    [Fact]
    public async Task DisplaySettingsRowLabelsWrapAtLargerTextSize()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            try
            {
                foreach (var cardName in DisplayCardNames)
                {
                    var card = window.FindControl<Border>(cardName);
                    Assert.NotNull(card);
                    var labels = card!.GetVisualDescendants().OfType<TextBlock>().Where(t => Math.Abs(t.Width - 144) < 0.1).ToList();
                    Assert.NotEmpty(labels);
                    Assert.All(labels, t => Assert.Equal(Avalonia.Media.TextWrapping.Wrap, t.TextWrapping));
                }
            }
            finally
            {
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task DialogShellStyleDisablesMinimizeAndMaximizeButtons()
    {
        await Session.Dispatch(() =>
        {
            var dialog = new Window();
            DialogShell.Style(dialog, 420);
            Assert.False(dialog.CanResize);
            Assert.False(dialog.CanMinimize);
            Assert.False(dialog.CanMaximize);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    private static bool IsInteractive(Control c) =>
        c is Button or ToggleButton or CheckBox or RadioButton or TextBox or ComboBox or ListBox or Slider or TabControl;
}
