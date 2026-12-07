using Avalonia.Controls;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task OPS-11: a script launch (TALLGRASS_BACKGROUND=1) opens the window off-screen without activating it; a normal
/// launch is unchanged.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowBackgroundLaunchTests : HeadlessTestBase
{
    [Fact]
    public async Task TheBackgroundFlagOpensTheWindowOffScreenWithoutActivating()
    {
        await Session.Dispatch(() =>
        {
            var old = Environment.GetEnvironmentVariable(BackgroundLaunch.EnvVar);
            try
            {
                Environment.SetEnvironmentVariable(BackgroundLaunch.EnvVar, null);
                var normal = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
                try
                {
                    BackgroundLaunch.Apply(normal);
                    Assert.True(normal.ShowActivated);
                    Assert.NotEqual(BackgroundLaunch.OffScreen, normal.Position);
                }
                finally
                {
                    normal.Close();
                }

                Environment.SetEnvironmentVariable(BackgroundLaunch.EnvVar, "1");
                var behind = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
                try
                {
                    BackgroundLaunch.Apply(behind);
                    Assert.False(behind.ShowActivated);
                    Assert.Equal(WindowStartupLocation.Manual, behind.WindowStartupLocation);
                    Assert.Equal(BackgroundLaunch.OffScreen, behind.Position);
                    Assert.Equal(OperatingSystem.IsWindows(), BackgroundLaunch.ActivationBlocked);
                }
                finally
                {
                    behind.Close();
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable(BackgroundLaunch.EnvVar, old);
            }
        }, CancellationToken.None);
    }
}
