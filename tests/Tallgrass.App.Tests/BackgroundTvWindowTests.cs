using Avalonia.Controls;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V200-1: the TV screen goes full screen on a normal launch, but a script launch (TALLGRASS_BACKGROUND=1) keeps
/// its off-screen window as it is, so real-window TV pictures never cover Ryan's monitor.</summary>
public sealed class BackgroundTvWindowTests
{
    [Fact]
    public void ANormalLaunchOpensTheTvScreenFullScreen()
    {
        Assert.Equal(WindowState.FullScreen, BackgroundLaunch.TvWindowState(background: false, WindowState.Normal));
        Assert.Equal(WindowState.FullScreen, BackgroundLaunch.TvWindowState(background: false, WindowState.Maximized));
    }

    [Fact]
    public void AScriptLaunchKeepsTheWindowStateItHas()
    {
        Assert.Equal(WindowState.Normal, BackgroundLaunch.TvWindowState(background: true, WindowState.Normal));
        Assert.Equal(WindowState.Maximized, BackgroundLaunch.TvWindowState(background: true, WindowState.Maximized));
    }
}
