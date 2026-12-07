using Avalonia;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-11a: the toast replaces the status line (D-20, D-30). It shows over the page at the bottom centre, wraps long text,
/// dismisses, and the restore choice keeps it up.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowToastTests : HeadlessTestBase
{
    [Fact]
    public async Task ToastShowsStatusDismissesAndKeepsTheRestoreChoice()
    {
        var outDir = QaOutDir();
        await Session.Dispatch(() =>
        {
            foreach (var (width, height) in QaSizes)
            {
                var window = new MainWindow(QaSampleLibrary(ThemeChoice.Dark), _ => { }) { Width = width, Height = height };
                window.UseVersionForTest("1.7.0");
                window.Show();
                var toast = window.FindControl<Border>("ToastHost")!;
                Assert.False(toast.IsVisible);

                window.ShowToastForTest("Could not restore the backup (the file is in use). Your current game list was not changed; close other programs that use the Tallgrass folder and try again.");
                Assert.True(toast.IsVisible);
                Assert.Contains("Could not restore", window.StatusMessage);
                var frame = SaveQaFrame(window, Path.Combine(outDir, $"toast-{width}-dark.png"));
                Assert.Equal(new Avalonia.PixelSize(width, height), frame);

                // Bottom centre, never wider than the max width, fully inside the window.
                var box = toast.TranslatePoint(new Avalonia.Point(0, 0), window)!.Value;
                Assert.True(toast.Bounds.Width <= 560.5);
                Assert.True(Math.Abs(box.X + toast.Bounds.Width / 2 - width / 2.0) <= 1);
                Assert.True(box.Y + toast.Bounds.Height <= height);

                window.FindControl<Button>("ToastDismissButton")!.RaiseEvent(
                    new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Assert.False(toast.IsVisible);
                Assert.Equal("", window.StatusMessage);

                window.FindControl<Button>("RestoreBackupButton")!.IsVisible = true;
                window.ShowToastForTest("x");
                window.FindControl<Button>("ToastDismissButton")!.RaiseEvent(
                    new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Assert.True(toast.IsVisible, "the restore choice keeps the toast up");
                window.Close();
            }
        }, CancellationToken.None);
    }
}
