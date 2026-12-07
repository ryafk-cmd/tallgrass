using Xunit;
using Tallgrass.Core;

namespace Tallgrass.Core.Tests;

public class AudioFallbackTests
{
    [Fact]
    public void FailedOpenGivesNullAndOneWarning()
    {
        var warnings = new List<string>();

        var result = AudioFallback.TryOpen<object>(() => throw new InvalidOperationException("no device"), warnings.Add);

        Assert.Null(result);
        var warning = Assert.Single(warnings);
        Assert.Contains("playing silent", warning);
        Assert.Contains("no device", warning);
    }

    [Fact]
    public void SuccessfulOpenReturnsTheOutputAndWarnsNothing()
    {
        var warnings = new List<string>();
        var output = new object();

        Assert.Same(output, AudioFallback.TryOpen(() => output, warnings.Add));
        Assert.Empty(warnings);
    }

    [Fact]
    public void UnrelatedFailuresStillThrow()
    {
        Assert.Throws<ArgumentException>(() => AudioFallback.TryOpen<object>(() => throw new ArgumentException("bug"), _ => { }));
    }
}
