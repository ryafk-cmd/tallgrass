using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace Tallgrass.Platform.Windows.Tests;

/// <summary>V200-29b: HardwareInfo.Describe, the machine summary in test reports. Read-only: it only reads the registry and the runtime.</summary>
public sealed class HardwareInfoTests
{
    static string[] Lines(string text) => text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public void EveryLineIsALabelAndAValue()
    {
        var lines = Lines(HardwareInfo.Describe());
        Assert.NotEmpty(lines);
        Assert.All(lines, l => Assert.Matches(@"^[A-Z][A-Za-z ]*: \S", l));
    }

    [Fact]
    public void TheFirstFourLinesAreOsRuntimeCpusAndRamInThatOrder()
    {
        var lines = Lines(HardwareInfo.Describe());
        Assert.StartsWith("OS: ", lines[0], StringComparison.Ordinal);
        Assert.Equal($"Runtime: .NET {Environment.Version}", lines[1]);
        Assert.Equal($"Logical CPUs: {Environment.ProcessorCount}", lines[2]);
        Assert.Matches(@"^RAM: \d+\.\d GB$", lines[3]);
    }

    [Fact]
    public void RamIsAPositiveNumberOfGigabytes()
    {
        var ram = Lines(HardwareInfo.Describe()).Single(l => l.StartsWith("RAM: ", StringComparison.Ordinal));
        var gb = double.Parse(ram["RAM: ".Length..^" GB".Length], CultureInfo.InvariantCulture);
        Assert.True(gb > 0, ram);
    }

    [Fact]
    public void NumbersUseAPointWhateverTheCurrentCulture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var ram = Lines(HardwareInfo.Describe()).Single(l => l.StartsWith("RAM: ", StringComparison.Ordinal));
            Assert.Matches(@"^RAM: \d+\.\d GB$", ram);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void OnWindowsItAddsOneCpuLineAndOneWindowsLineAfterTheBasics()
    {
        Assert.True(OperatingSystem.IsWindows(), "Tallgrass.Platform.Windows tests run on Windows");
        var lines = Lines(HardwareInfo.Describe());
        Assert.StartsWith("CPU: ", lines[4], StringComparison.Ordinal);
        Assert.Single(lines, l => l.StartsWith("CPU: ", StringComparison.Ordinal));
        Assert.Matches(@"^Windows: .+ build \S+$", lines[5]);
        Assert.Single(lines, l => l.StartsWith("Windows: ", StringComparison.Ordinal));
        // Anything after them is a display adapter.
        Assert.All(lines.Skip(6), l => Assert.Matches(@"^GPU: .+ \(driver .*\)$", l));
    }

    [Fact]
    public void TwoCallsDescribeTheSameMachine()
    {
        Assert.Equal(HardwareInfo.Describe(), HardwareInfo.Describe());
    }

    [Fact]
    public void TheTextEndsWithOneNewLine()
    {
        var text = HardwareInfo.Describe();
        Assert.EndsWith(Environment.NewLine, text, StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex(Regex.Escape(Environment.NewLine) + "{2}"), text);
    }
}
