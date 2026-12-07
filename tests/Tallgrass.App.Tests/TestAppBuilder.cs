using Avalonia;
using Avalonia.Headless;

namespace Tallgrass.App.Tests;

internal static class TestAppBuilder
{
    // Real Skia drawing (no window), so the journey card test gets pixels and a real PNG rather than a stub.
    public static AppBuilder BuildAvaloniaApp() =>
        ConfigureForTests();

    private static AppBuilder ConfigureForTests()
    {
        Tallgrass.App.PageFade.Enabled = false;
        // V200-24 (A5): test windows keep automatic backup Off unless a test picks an interval (MainWindowAutoBackupTests turns it back on).
        Tallgrass.App.MainWindow.AutoBackupDefaultOn = false;
        return AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }
}
