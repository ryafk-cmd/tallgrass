using Avalonia;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V135-4: the play-time limit row in Settings > Play. Off by default and for Classic players; the length and the
/// "each time / each day" choice are saved; the mode list is greyed while the limit is Off; Reset to classic clears both.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowPlayLimitTests : HeadlessTestBase
{
    [Fact]
    public async Task PlayLimitIsOffByDefaultAndTheChoicesAreSavedAndReset()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var store = new AppPrefsStore(library);
            store.Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.GoTo(AppPage.Settings);
            classic.OpenSettingsSectionForTest("play");
            Assert.Equal(0, store.Read().PlayLimitMinutes);
            Assert.Equal(0, classic.FindControl<ComboBox>("PlayLimitCombo")!.SelectedIndex);
            classic.Close();

            store.Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("play");
            Assert.Contains("play-limit", window.VisibleSettingIds);
            var length = window.FindControl<ComboBox>("PlayLimitCombo")!;
            var mode = window.FindControl<ComboBox>("PlayLimitModeCombo")!;
            Assert.Equal(["Off", "30 min", "45 min", "1 hour", "1 hour 30 min", "2 hours", "3 hours"], length.Items.Cast<string>().ToList());
            Assert.Equal(["Each time I play", "Each day"], mode.Items.Cast<string>().ToList());
            Assert.Equal(0, length.SelectedIndex);
            Assert.False(mode.IsEnabled);

            length.SelectedIndex = 3;
            mode.SelectedIndex = 1;
            Assert.True(mode.IsEnabled);
            Assert.Equal(60, store.Read().PlayLimitMinutes);
            Assert.True(store.Read().PlayLimitDaily);

            window.Close();
            var again = new MainWindow(library, _ => { }); // a new window reads the saved choice back
            again.Show();
            again.GoTo(AppPage.Settings);
            again.OpenSettingsSectionForTest("play");
            Assert.Equal(3, again.FindControl<ComboBox>("PlayLimitCombo")!.SelectedIndex);
            Assert.Equal(1, again.FindControl<ComboBox>("PlayLimitModeCombo")!.SelectedIndex);

            Click(again.FindControl<Button>("ResetClassicButton")!);
            Assert.Equal(0, store.Read().PlayLimitMinutes);
            Assert.False(store.Read().PlayLimitDaily);
            Assert.Equal(0, again.FindControl<ComboBox>("PlayLimitCombo")!.SelectedIndex);
            again.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

public sealed partial class MainWindowPlayLimitTests
{
    /// <summary>V135-4 pictures (when TALLGRASS_PICS names a folder): the play-time limit row in Settings > Play, Off and set to 60 minutes each day, Dark and Light at 1100 and 1500.</summary>
    [Fact]
    public async Task PlayLimitPicturesAreSavedForTheReview()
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
                    foreach (var (name, minutes, daily) in new[] { ("1-off", 0, false), ("2-60-daily", 60, true) })
                    {
                        var store = new AppPrefsStore(library);
                        store.Save(AppPrefs.For(PlayStyle.Comfortable, "1.35.0") with { Theme = theme });
                        store.SetPlayLimitMinutes(minutes);
                        store.Update(p => p with { PlayLimitDaily = daily });
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(AppPage.Settings);
                        window.OpenSettingsSectionForTest("play");
                        window.UpdateLayout();
                        var scroll = window.FindControl<ScrollViewer>("PageScroll")!;
                        var top = window.FindControl<Border>("PlayLimitRow")!.TranslatePoint(new Avalonia.Point(0, 0), scroll.Content as Avalonia.Visual ?? scroll);
                        scroll.Offset = new Avalonia.Vector(0, Math.Max(0, (top?.Y ?? 0) - 80));
                        window.UpdateLayout();
                        SaveQaFrame(window, Path.Combine(folder, $"settings-play-limit-{name}-{theme.ToString().ToLowerInvariant()}-{width}.png"));
                        window.Close();
                    }
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
