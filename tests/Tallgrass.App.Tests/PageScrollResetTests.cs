using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V159-4: a page opens at its top. The one page scroller kept its offset when the player moved from a scrolled Tools page to
/// Settings, or between Settings sections, so the section title was cut off.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class PageScrollResetTests : HeadlessTestBase
{
    [Fact]
    public async Task APageAndASettingsSectionOpenAtTheirTop()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 360 };
            window.Show();
            var scroll = window.FindControl<ScrollViewer>("PageScroll")!;

            window.SelectCard(0); // V200-14 step 2.7: the Tools page is gone; a game page is the tall page now
            window.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            scroll.Offset = new Avalonia.Vector(0, 100000);
            window.UpdateLayout();
            Assert.True(scroll.Offset.Y > 0, "a game page must be tall enough to scroll in a short window");

            window.GoTo(AppPage.Settings);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal(0, scroll.Offset.Y);

            window.OpenSettingsSectionForTest("library");
            window.UpdateLayout();
            scroll.Offset = new Avalonia.Vector(0, 100000);
            window.UpdateLayout();
            Assert.True(scroll.Offset.Y > 0, "a Settings section must be tall enough to scroll in a short window");

            window.OpenSettingsSectionForTest("display");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal(0, scroll.Offset.Y);

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheSettingsSectionMenuStaysInViewWhileTheSectionScrolls()
    {
        // V167-3 D1: the sidebar sat inside the page scroller and slid off the top of a scrolled Settings section.
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 360 };
            window.Show();
            var scroll = window.FindControl<ScrollViewer>("PageScroll")!;
            var sidebar = window.FindControl<Border>("SettingsSidebar")!;
            var column = (Control)sidebar.Parent!;

            void Settle()
            {
                for (var i = 0; i < 3; i++)
                {
                    window.UpdateLayout();
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }
            }

            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("library");
            Settle();
            Assert.Equal(0, window.SettingsSidebarShift);

            scroll.Offset = new Avalonia.Vector(0, 200);
            Settle();
            Assert.True(scroll.Offset.Y > 0, "a Settings section must be tall enough to scroll in a short window");
            var top = Avalonia.VisualExtensions.TranslatePoint(sidebar, default, scroll)!.Value.Y;
            Assert.Equal(sidebar.Margin.Top, top, 1); // the menu keeps its top gap below the bar, not cut off

            scroll.Offset = new Avalonia.Vector(0, 100000);
            Settle();
            var bottom = Avalonia.VisualExtensions.TranslatePoint(sidebar,new Avalonia.Point(0, sidebar.Bounds.Height), column)!.Value.Y;
            Assert.True(bottom <= column.Bounds.Height - sidebar.Margin.Bottom + 0.5, $"the menu must not pass the end of its column ({bottom} > {column.Bounds.Height})");
            Assert.True(window.SettingsSidebarShift > 0);

            window.GoTo(AppPage.Pokemon);
            Settle();
            Assert.Equal(0, window.SettingsSidebarShift);

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task APageComesBackWhereItWasLeftWhenItIsPlayOrAHubReachedByBack()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 300 };
            window.Show();
            var scroll = window.FindControl<ScrollViewer>("PageScroll")!;

            void Settle()
            {
                for (var i = 0; i < 3; i++)
                {
                    window.UpdateLayout(); // layout first, as in the app: the posted offset is clamped to the new page's extent
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }
            }

            // V159-RL (review minors 6, 7, 8): Back from a page under the Collection hub keeps the hub where it was scrolled.
            window.GoTo(AppPage.Pokemon);
            Settle();
            scroll.Offset = new Avalonia.Vector(0, 100000);
            Settle();
            var hubY = scroll.Offset.Y;
            Assert.True(hubY > 0, "the Collection hub must be tall enough to scroll in a short window");
            window.GoTo(AppPage.Vault);
            Settle();
            Assert.Equal(0, scroll.Offset.Y);
            window.GoTo(AppPage.Pokemon);
            Settle();
            Assert.Equal(hubY, scroll.Offset.Y);

            // A different hub's tab still opens at the top.
            window.GoTo(AppPage.Settings);
            Settle();
            Assert.Equal(0, scroll.Offset.Y);

            // An open game page keeps its place across Settings, and Play unchanged stays where it was.
            window.GoTo(AppPage.Home);
            Settle();
            window.SelectCard(0);
            Settle();
            scroll.Offset = new Avalonia.Vector(0, 150); // inside the part of the page that is built at once (party and cover load later and could clamp a larger one)
            Settle();
            var gameY = scroll.Offset.Y;
            Assert.Equal(150, gameY);
            window.GoTo(AppPage.Settings);
            Settle();
            Assert.Equal(0, scroll.Offset.Y);
            window.GoTo(AppPage.Home);
            Settle();
            Assert.Equal(gameY, scroll.Offset.Y);

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
