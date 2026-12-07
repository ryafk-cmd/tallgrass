using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V164-3 (look and feel round 42): a search on a 1100 x 800 window drew every match under the What's new card, off-screen.
/// Now a search whose first result ends below the window scrolls the library so its controls row sits at the top; a search whose results
/// are already in view leaves the page where it is.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class RevealResultsTests : HeadlessTestBase
{
    [Fact]
    public async Task ASearchBringsItsFirstResultIntoViewAndLeavesResultsAlreadyInViewAlone()
    {
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark })
            {
                var library = QaSampleLibrary(theme);
                var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 480 }; // V200-13: the one-row All games controls brought a first match at 800 into view
                window.UseVersionForTest("1.24.0");
                window.Show();
                window.GoTo(AppPage.Settings);
                window.OpenSettingsSectionForTest("about");
                window.FindControl<Button>("ShowWhatsNewButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(AppPage.Home, window.CurrentPage);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                var scroll = window.FindControl<ScrollViewer>("PageScroll")!;
                var host = window.FindControl<StackPanel>("PageHost")!;
                var controls = window.FindControl<StackPanel>("PlayControls")!;
                var grid = window.GetVisualDescendants().OfType<CoverGridView>().First();
                double Bottom(Control c) => Avalonia.VisualExtensions.TranslatePoint(c, new Avalonia.Point(0, c.Bounds.Height), host)!.Value.Y;
                scroll.Offset = default;
                window.UpdateLayout();
                Assert.True(Bottom(grid.FirstView!) > scroll.Viewport.Height, $"{theme}: the What's new card must push the first cover below the window");

                window.FindControl<TextBox>("SearchBox")!.Text = "Emerald";
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var top = Avalonia.VisualExtensions.TranslatePoint(controls, default, host)!.Value.Y;
                Assert.Equal(Math.Min(top, scroll.Extent.Height - scroll.Viewport.Height), scroll.Offset.Y, 1);
                Assert.True(scroll.Offset.Y > 0, $"{theme}: the page must scroll");
                Assert.True(Bottom(grid.FirstView!) <= scroll.Offset.Y + scroll.Viewport.Height, $"{theme}: the first match must be in view");

                // V164-RL (review minor 8): results already in view stay put. Nudge the page 5 px above the controls row (still in view): a
                // reveal that always scrolled to the row would move it; and from the very top (results out of view) a second search must scroll.
                scroll.Offset = new Avalonia.Vector(0, top - 5);
                window.UpdateLayout();
                var nudged = scroll.Offset.Y;
                window.FindControl<TextBox>("SearchBox")!.Text = "Red";
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Assert.Equal(nudged, scroll.Offset.Y, 1);

                scroll.Offset = default;
                window.UpdateLayout();
                window.FindControl<TextBox>("SearchBox")!.Text = "Crystal";
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Assert.True(scroll.Offset.Y > 0, $"{theme}: a second search from the top must scroll its results into view");

                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AConsolePillAndAFilterChipBringTheirResultsIntoViewToo()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 480 }; // V200-13: the one-row All games controls brought a first match at 800 into view
            window.UseVersionForTest("1.24.0");
            window.Show();
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("about");
            window.FindControl<Button>("ShowWhatsNewButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var scroll = window.FindControl<ScrollViewer>("PageScroll")!;
            var host = window.FindControl<StackPanel>("PageHost")!;
            var controls = window.FindControl<StackPanel>("PlayControls")!;
            var grid = window.GetVisualDescendants().OfType<CoverGridView>().First();
            double Bottom(Control c) => Avalonia.VisualExtensions.TranslatePoint(c, new Avalonia.Point(0, c.Bounds.Height), host)!.Value.Y;

            void Click(ToggleButton button)
            {
                scroll.Offset = default;
                window.UpdateLayout();
                Assert.True(Bottom(grid.FirstView!) > scroll.Viewport.Height, "the What's new card must push the first cover below the window");
                button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var top = Avalonia.VisualExtensions.TranslatePoint(controls, default, host)!.Value.Y;
                Assert.Equal(Math.Min(top, scroll.Extent.Height - scroll.Viewport.Height), scroll.Offset.Y, 1);
                Assert.True(scroll.Offset.Y > 0, "the page must scroll");
                Assert.True(Bottom(grid.FirstView!) <= scroll.Offset.Y + scroll.Viewport.Height, "the first result must be in view");
            }

            Click(window.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == "CoverPillGBC"));
            window.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == "CoverPillAll").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Click(window.GetLogicalDescendants().OfType<ToggleButton>().Single(b => b.Content as string == "ROM hacks"));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
