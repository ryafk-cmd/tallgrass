using Xunit;

namespace Tallgrass.Core.Tests;

public class WindowsShellTests
{
    [Fact]
    public void SetWindowTitleRefusesANullHandle() => Assert.False(WindowsShell.SetWindowTitle(0, "Tallgrass"));
}
