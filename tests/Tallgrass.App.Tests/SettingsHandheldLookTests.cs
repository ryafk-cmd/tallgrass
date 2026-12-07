using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V200-25a: Settings > Display > Handheld look (shown since 25b, when the Player reads the look).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class SettingsHandheldLookTests : HeadlessTestBase
{
    private static readonly string[] Combos = ["LookBlendGbCombo", "LookBlendGbcCombo", "LookBlendGbaCombo", "LookScaleGbCombo", "LookScaleGbcCombo", "LookScaleGbaCombo"];

    private static readonly string[] TextSizes = ["TextNormalRadio", "TextLargerRadio"];
    private static readonly int[] MotionFrames = [0, 50, 100, 300];

    private static MainWindow OpenDisplay(string library, bool shown = true)
    {
        var window = new MainWindow(library, _ => { });
        window.Show();
        window.GoTo(AppPage.Settings);
        window.OpenSettingsSectionForTest("display");
        window.SettingsPage.LookShownForTests = shown;
        return window;
    }

    private static T Named<T>(MainWindow window, string name) where T : Control =>
        window.GetLogicalDescendants().OfType<T>().Single(c => c.Name == name);

    [Fact]
    public async Task ShownNowThePlayerReadsLook()
    {
        await Session.Dispatch(() =>
        {
            Assert.True(HandheldLook.PlayerReadsLook);
            var window = OpenDisplay(NewLibraryWithOneRedGame(), shown: false); // no test hook: the card is on for everyone
            Assert.Contains("display-filter", window.VisibleSettingIds);
            Assert.Contains("handheld-look", window.VisibleSettingIds);
            Assert.True(window.SettingRowOffered("handheld-look"));
            Assert.True(window.FindControl<Border>("HandheldLookRow")!.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task QuickJumpLeavesOutHiddenSettingsRows()
    {
        // V200-25a review must-fix 1: Ctrl+K listed a hidden card, and picking it landed on "no match". V200-25b: the look card is
        // shown, so the hidden row is now an Extra's card while that Extra is off (the screensaver, off by default).
        await Session.Dispatch(() =>
        {
            var window = OpenDisplay(NewLibraryWithOneRedGame(), shown: false);
            Assert.False(window.SettingRowOffered("screensaver"));
            window.KeyPressQwerty(PhysicalKey.K, RawInputModifiers.Control);
            var view = window.QuickJump!;
            view.Query = "slideshow";
            Assert.DoesNotContain(view.Hits, h => h.Item.Key == "screensaver");
            view.Query = "colours";
            Assert.Contains(view.Hits, h => h.Item.Key == "appearance"); // offered rows still listed
            view.Query = "blending";
            Assert.Contains(view.Hits, h => h.Item.Key == "handheld-look");
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SearchFindsTheLookCard()
    {
        await Session.Dispatch(() =>
        {
            var window = OpenDisplay(NewLibraryWithOneRedGame(), shown: false);
            window.FindControl<TextBox>("SettingsSearchBox")!.Text = "ghosting";
            Assert.Equal(["handheld-look"], window.VisibleSettingIds);
            Assert.False(window.FindControl<TextBlock>("SettingsEmptyText")!.IsVisible);
            Assert.True(window.FindControl<Border>("HandheldLookRow")!.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AHandWrittenMixShowsMix()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Update(p => p with
            {
                Display = p.Display
                    .WithLook(GameSystem.GameBoyAdvance, HandheldLookChoice.Default with { Blending = FrameBlending.Simple })
                    .WithLook(GameSystem.GameBoyColor, HandheldLookChoice.Default with { Blending = FrameBlending.LcdGhostingFast }),
            });

            var window = OpenDisplay(library);
            var gba = Named<ComboBox>(window, "LookBlendGbaCombo");
            Assert.Equal(["Off", "Smart", "LCD ghosting", "Mix"], gba.ItemsSource!.Cast<string>());
            Assert.Equal(3, gba.SelectedIndex);
            var gbc = Named<ComboBox>(window, "LookBlendGbcCombo");
            Assert.Equal(["Off", "Smart", "LCD ghosting", "LCD ghosting (fast)"], gbc.ItemsSource!.Cast<string>());
            Assert.Equal(3, gbc.SelectedIndex);
            var gb = Named<ComboBox>(window, "LookBlendGbCombo");
            Assert.Equal(["Off", "Smart", "LCD ghosting"], gb.ItemsSource!.Cast<string>());
            Assert.Equal(0, gb.SelectedIndex);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AHandWrittenValueKeptUntilChanged()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var store = new AppPrefsStore(library);
            store.Update(p => p with { Display = p.Display.WithLook(GameSystem.GameBoyAdvance, HandheldLookChoice.Default with { Blending = FrameBlending.Simple }) });

            var window = OpenDisplay(library);
            Named<ComboBox>(window, "LookScaleGbaCombo").SelectedIndex = 1;
            Named<ToggleSwitch>(window, "LookColourGbaSwitch").IsChecked = true;
            Named<ComboBox>(window, "LookBlendGbCombo").SelectedIndex = 1;
            Assert.Equal(new HandheldLookChoice(ColourCorrection.On, FrameBlending.Simple, ScaleMode.Fit), store.Read().Display.LookFor(GameSystem.GameBoyAdvance));
            Assert.Equal(3, Named<ComboBox>(window, "LookBlendGbaCombo").SelectedIndex);

            Named<ComboBox>(window, "LookBlendGbaCombo").SelectedIndex = 1;
            Assert.Equal(FrameBlending.Smart, store.Read().Display.LookFor(GameSystem.GameBoyAdvance).Blending);
            Named<ComboBox>(window, "LookBlendGbaCombo").SelectedIndex = 3; // back to Mix while the window still offers it
            Assert.Equal(FrameBlending.Simple, store.Read().Display.LookFor(GameSystem.GameBoyAdvance).Blending);
            Named<ComboBox>(window, "LookBlendGbaCombo").SelectedIndex = 0;
            window.Close();

            // Changed away: the next window offers the card's three again.
            var again = OpenDisplay(library);
            Assert.Equal(["Off", "Smart", "LCD ghosting"], Named<ComboBox>(again, "LookBlendGbaCombo").ItemsSource!.Cast<string>());
            Assert.Equal(0, Named<ComboBox>(again, "LookBlendGbaCombo").SelectedIndex);
            again.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ChoicesSave()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = OpenDisplay(library);
            Assert.Equal(["Off", "Smart", "LCD ghosting"], Named<ComboBox>(window, "LookBlendGbaCombo").ItemsSource!.Cast<string>());
            Assert.Equal(["Whole pixels", "Fill", "Sharp fill"], Named<ComboBox>(window, "LookScaleGbaCombo").ItemsSource!.Cast<string>());
            Named<ComboBox>(window, "LookBlendGbaCombo").SelectedIndex = 1;
            Named<ComboBox>(window, "LookScaleGbaCombo").SelectedIndex = 2;
            Named<ToggleSwitch>(window, "LookColourGbaSwitch").IsChecked = true;
            Named<ComboBox>(window, "LookBlendGbcCombo").SelectedIndex = 2;

            var display = new AppPrefsStore(library).Read().Display;
            Assert.Equal(new HandheldLookChoice(ColourCorrection.On, FrameBlending.Smart, ScaleMode.SharpBilinear), display.LookFor(GameSystem.GameBoyAdvance));
            Assert.Equal(HandheldLookChoice.Default with { Blending = FrameBlending.LcdGhosting }, display.LookFor(GameSystem.GameBoyColor));
            Assert.Equal(HandheldLookChoice.Default, display.LookFor(GameSystem.GameBoy));
            window.Close();

            // A new window shows what was saved.
            var again = OpenDisplay(library);
            Assert.Equal(1, Named<ComboBox>(again, "LookBlendGbaCombo").SelectedIndex);
            Assert.Equal(2, Named<ComboBox>(again, "LookScaleGbaCombo").SelectedIndex);
            Assert.True(Named<ToggleSwitch>(again, "LookColourGbaSwitch").IsChecked);
            Assert.Equal(2, Named<ComboBox>(again, "LookBlendGbcCombo").SelectedIndex);
            Assert.False(Named<ToggleSwitch>(again, "LookColourGbcSwitch").IsChecked);

            // Back to Off: the field is written no more.
            Named<ComboBox>(again, "LookBlendGbcCombo").SelectedIndex = 0;
            Named<ComboBox>(again, "LookBlendGbaCombo").SelectedIndex = 0;
            Named<ComboBox>(again, "LookScaleGbaCombo").SelectedIndex = 0;
            Named<ToggleSwitch>(again, "LookColourGbaSwitch").IsChecked = false;
            Assert.DoesNotContain("HandheldLooks", File.ReadAllText(new AppPrefsStore(library).Path), StringComparison.Ordinal);
            again.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task GbHasNoColourToggle()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = OpenDisplay(library);
            var row = window.FindControl<Border>("HandheldLookRow")!;
            var switches = row.GetLogicalDescendants().OfType<ToggleSwitch>().Select(s => s.Name).ToList();
            Assert.Equal(["LookColourGbcSwitch", "LookColourGbaSwitch"], switches);
            Assert.Equal(6, row.GetLogicalDescendants().OfType<ComboBox>().Count());

            Named<ToggleSwitch>(window, "LookColourGbcSwitch").IsChecked = true;
            var display = new AppPrefsStore(library).Read().Display;
            Assert.Equal(ColourCorrection.On, display.LookFor(GameSystem.GameBoyColor).Colour);
            Assert.Equal(ColourCorrection.Off, display.LookFor(GameSystem.GameBoy).Colour);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task OldPrefsShowDefaults()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var store = new AppPrefsStore(library);
            store.Update(p => p with { Display = p.Display.WithFilter(GameSystem.GameBoyAdvance, HandheldFilter.Lcd) });
            Assert.DoesNotContain("HandheldLooks", File.ReadAllText(store.Path), StringComparison.Ordinal);

            var window = OpenDisplay(library);
            foreach (var name in Combos)
            {
                Assert.Equal(0, Named<ComboBox>(window, name).SelectedIndex);
            }

            Assert.False(Named<ToggleSwitch>(window, "LookColourGbcSwitch").IsChecked);
            Assert.False(Named<ToggleSwitch>(window, "LookColourGbaSwitch").IsChecked);
            Assert.Equal((int)HandheldFilter.Lcd, Named<ComboBox>(window, "FilterGbaCombo").SelectedIndex);
            Assert.DoesNotContain("HandheldLooks", File.ReadAllText(store.Path), StringComparison.Ordinal); // loading writes nothing
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EveryBoxFitsTheCardOnTheTwoColumnPage()
    {
        // V200-25b S7: at 1500 the Display page has two columns and the blending and scale boxes side by side ran past the card.
        await Session.Dispatch(() =>
        {
            foreach (var (width, height) in new[] { (1100, 720), (1500, 900), (1920, 1080) })
            {
                var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { }) { Width = width, Height = height };
                window.Show();
                window.GoTo(AppPage.Settings);
                window.OpenSettingsSectionForTest("display");
                window.UpdateLayout();
                var row = window.FindControl<Border>("HandheldLookRow")!;
                Assert.True(row.Bounds.Width > 0, $"{width}: the card has no width");
                foreach (var control in row.GetLogicalDescendants().OfType<Control>().Where(c => c is ComboBox or ToggleSwitch))
                {
                    var at = control.TranslatePoint(new Point(0, 0), row);
                    Assert.True(at.HasValue, $"{width}: {control.Name} is not inside the card");
                    var right = at!.Value.X + control.Bounds.Width;
                    Assert.True(at.Value.X >= 0 && right <= row.Bounds.Width - row.Padding.Right + 0.5,
                        $"{width}: {control.Name} spans {at.Value.X:F0}..{right:F0} in a card {row.Bounds.Width:F0} wide (padding {row.Padding.Right:F0})");
                }

                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>The card's blocks top to bottom (head, hint, subheads, one panel per label-and-control row), in card coordinates.</summary>
    private static List<(string What, double Top, double Bottom)> Blocks(Border row)
    {
        var blocks = new List<(string What, double Top, double Bottom)>();
        foreach (var c in row.GetLogicalDescendants().OfType<Control>())
        {
            var what = c switch
            {
                TextBlock t when t.Classes.Contains("rowhead") || t.Classes.Contains("hint") || t.Classes.Contains("subhead") => "text:" + t.Text,
                StackPanel { Orientation: Avalonia.Layout.Orientation.Horizontal } p => "row:" + p.Children.OfType<TextBlock>().FirstOrDefault()?.Text,
                _ => null,
            };
            if (what is not null && c.IsEffectivelyVisible && c.TranslatePoint(new Point(0, 0), row) is { } at)
            {
                blocks.Add((what, at.Y, at.Y + c.Bounds.Height));
            }
        }

        return blocks.OrderBy(b => b.Top).ToList();
    }

    [Fact]
    public async Task SubheadsAndRowsHaveAir()
    {
        // 25b review: "Blending" and "Scale" were plain hint text 4 px under the paragraph, and at the larger text size the
        // two-line labels left about 5 px between rows.
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { }) { Width = 1100, Height = 720 };
            window.Show();
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("display");
            try
            {
                foreach (var size in TextSizes)
                {
                    window.FindControl<RadioButton>(size)!.IsChecked = true;
                    window.UpdateLayout();
                    var row = window.FindControl<Border>("HandheldLookRow")!;
                    var heads = row.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("subhead")).ToList();
                    Assert.Equal(["Blending", "Scale", "Colour correction"], heads.Select(t => t.Text));
                    Assert.All(heads, h => Assert.Equal(Avalonia.Media.FontWeight.SemiBold, h.FontWeight));
                    var blocks = Blocks(row);
                    for (var i = 1; i < blocks.Count; i++)
                    {
                        var gap = blocks[i].Top - blocks[i - 1].Bottom;
                        if (blocks[i].What.StartsWith("text:", StringComparison.Ordinal) && heads.Any(h => "text:" + h.Text == blocks[i].What))
                        {
                            Assert.True(gap >= 12, $"{size}: {gap:F0} px above '{blocks[i].What}' (12 at least)");
                            var below = blocks[i + 1].Top - blocks[i].Bottom;
                            Assert.True(below >= 4 && below < gap, $"{size}: '{blocks[i].What}' has {gap:F0} px above, {below:F0} below (closer to its rows)");
                        }
                        else if (blocks[i].What.StartsWith("row:", StringComparison.Ordinal) && blocks[i - 1].What.StartsWith("row:", StringComparison.Ordinal))
                        {
                            Assert.True(gap >= 8, $"{size}: {gap:F0} px between '{blocks[i - 1].What}' and '{blocks[i].What}' (8 at least)");
                        }
                    }
                }
            }
            finally
            {
                window.FindControl<RadioButton>("TextNormalRadio")!.IsChecked = true;
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ColourSwitchesAreLabelLeftControlRight()
    {
        // 25b review: the two colour toggles put the label above the switch; every other row is label left, control right.
        await Session.Dispatch(() =>
        {
            var window = OpenDisplay(NewLibraryWithOneRedGame());
            window.UpdateLayout();
            var row = window.FindControl<Border>("HandheldLookRow")!;
            var column = Named<ComboBox>(window, "LookBlendGbCombo").TranslatePoint(new Point(0, 0), row)!.Value.X;
            foreach (var (name, label) in new[] { ("LookColourGbcSwitch", "Game Boy Color"), ("LookColourGbaSwitch", "Game Boy Advance") })
            {
                var toggle = Named<ToggleSwitch>(window, name);
                Assert.Null(toggle.Content);
                Assert.Contains("Colour correction", Avalonia.Automation.AutomationProperties.GetName(toggle), StringComparison.Ordinal);
                var panel = Assert.IsType<StackPanel>(toggle.Parent);
                Assert.Equal(Avalonia.Layout.Orientation.Horizontal, panel.Orientation);
                Assert.Equal(label, Assert.IsType<TextBlock>(panel.Children[0]).Text);
                Assert.Equal(column, toggle.TranslatePoint(new Point(0, 0), row)!.Value.X, 0.5);
            }

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>25b review (C5, C6): when TALLGRASS_PICS names a folder, the card at 1100 in Dark and Light with key focus on a
    /// box and on a switch, the pointer over a box and over an on switch, and the switch turning on (frames 0, 50, 100 and 300 ms
    /// after the click; the knob's own transition). Pictures only; the review reads them.</summary>
    [Fact]
    public async Task CardStatePicturesAreSavedForTheReview()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        await Session.Dispatch(() =>
        {
            foreach (var (variant, theme) in new[] { (Avalonia.Styling.ThemeVariant.Dark, "dark"), (Avalonia.Styling.ThemeVariant.Light, "light") })
            {
                var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { }) { Width = 1100, Height = 900, RequestedThemeVariant = variant };
                window.Show();
                window.GoTo(AppPage.Settings);
                window.OpenSettingsSectionForTest("display");
                MainWindowQaPicturesSupport.CaptureQaFrame(window).Dispose(); // the page laid out once, so the scroll below holds
                Named<ToggleSwitch>(window, "LookColourGbaSwitch").BringIntoView(); // the card's last row, then its first box
                window.UpdateLayout();
                Named<ComboBox>(window, "LookBlendGbCombo").BringIntoView();
                window.UpdateLayout();
                void Save(string state) => MainWindowQaPicturesSupport.SaveQaFrame(window, Path.Combine(folder, $"card-{state}-{theme}-1100.png"));
                Point Centre(Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), window)!.Value;

                Named<ComboBox>(window, "LookScaleGbaCombo").Focus(NavigationMethod.Tab);
                Save("focus-box");
                var gbc = Named<ToggleSwitch>(window, "LookColourGbcSwitch");
                gbc.Focus(NavigationMethod.Tab);
                Save("focus-switch");
                window.Focus(); // no key focus in the hover pictures
                window.MouseMove(Centre(Named<ComboBox>(window, "LookBlendGbcCombo")));
                Save("hover-box");
                var gba = Named<ToggleSwitch>(window, "LookColourGbaSwitch");
                gba.IsChecked = true;
                window.MouseMove(Centre(gba));
                Save("hover-switch-on");
                window.MouseMove(new Point(4, 4));
                gbc.IsChecked = true;
                var start = Environment.TickCount64;
                foreach (var ms in MotionFrames)
                {
                    while (Environment.TickCount64 - start < ms)
                    {
                        Thread.Sleep(5);
                    }

                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                    using var frame = window.CaptureRenderedFrame()!;
                    using var file = File.Create(Path.Combine(folder, $"card-motion-{ms:000}ms-{theme}-1100.png"));
                    frame.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                }

                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ReachableByTab()
    {
        await Session.Dispatch(() =>
        {
            var window = OpenDisplay(NewLibraryWithOneRedGame());
            var blend = Named<ComboBox>(window, "LookBlendGbCombo");
            Assert.True(blend.Focusable && blend.IsTabStop && blend.IsEffectivelyEnabled);
            blend.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Assert.Equal("LookBlendGbcCombo", (window.FocusManager!.GetFocusedElement() as Control)?.Name); // S7: one choice per row
            var lastBlend = Named<ComboBox>(window, "LookBlendGbaCombo");
            lastBlend.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Assert.Equal("LookScaleGbCombo", (window.FocusManager!.GetFocusedElement() as Control)?.Name);

            var colour = Named<ToggleSwitch>(window, "LookColourGbcSwitch");
            colour.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Assert.Equal("LookColourGbaSwitch", (window.FocusManager!.GetFocusedElement() as Control)?.Name);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
