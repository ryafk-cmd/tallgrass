using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowSettingsLibraryPicturesTests : HeadlessTestBase
{
    private static readonly string[] LibraryRowsWithHeadings = ["ResetClassicRow", "ControllerSetupRow", "ControllerSetupDsRow", "SaveSyncRow", "AutoBackupRow", "LibraryCareRow", "ProfilesRow", "CouchModeRow"];

    /// <summary>V146-1 item 3:Settings > Library rows lead with a heading, not a button that looks like a chip.</summary>
    [Fact]
    public async Task SettingsLibraryRowsLeadWithAHeadingNotAButton()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var window = new MainWindow(library, _ => { });
            window.Show();
            foreach (var row in LibraryRowsWithHeadings)
            {
                var stack = Assert.IsType<Avalonia.Controls.StackPanel>(window.FindControl<Avalonia.Controls.Border>(row)!.Child);
                var first = stack.Children[0] is Avalonia.Controls.StackPanel inner ? inner.Children[0] : stack.Children[0];
                var head = Assert.IsType<Avalonia.Controls.TextBlock>(first);
                Assert.True(head.Classes.Contains("rowhead"), row);
            }

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V146-1 pictures (when TALLGRASS_PICS names a folder): Settings > Library and saves, Dark and Light at 1100 and 1500.</summary>
    [Fact]
    public async Task SettingsLibraryPicturesAreSavedForTheReview()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                foreach (var (width, height) in new[] { (1100, 800), (1500, 900) })
                {
                    new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.45.0") with { Theme = theme });
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.Settings);
                    window.OpenSettingsSectionForTest("library");
                    window.UpdateLayout();
                    SaveQaFrame(window, Path.Combine(folder, $"settings-library-{theme.ToString().ToLowerInvariant()}-{width}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
