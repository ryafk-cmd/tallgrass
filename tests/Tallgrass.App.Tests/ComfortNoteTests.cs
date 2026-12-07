using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V146-6a (editor audit TGU-10): Settings notes name the Play style section instead of saying "Comfort above"
/// (Settings is a flow of columns and Memory watch sits in Advanced, so no card is reliably above). Source scan, no app.</summary>
public sealed class ComfortNoteTests
{
    [Fact]
    public void NoSettingsNotePointsAboveForComfort()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln"))) dir = dir.Parent;
        var axaml = File.ReadAllText(Path.Combine(dir!.FullName, "src", "Tallgrass.App", "MainWindow.axaml"));

        Assert.DoesNotContain("Comfort above", axaml, StringComparison.Ordinal);
        Assert.True(axaml.Split("Choose Comfort in Play style to use").Length - 1 >= 12);
    }
}
