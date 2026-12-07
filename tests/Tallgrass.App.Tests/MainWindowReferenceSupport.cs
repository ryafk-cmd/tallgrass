using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowNotesSupport;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowReferenceSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;
using static Tallgrass.App.Tests.MainWindowBreedingSupport;

namespace Tallgrass.App.Tests;

/// <summary>Helpers of MainWindowReferenceTests that other test classes (or several of its split-out classes) also use (imported with using static).</summary>
internal static class MainWindowReferenceSupport
{
    internal static StackPanel? ReferencePanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "ReferencePanel");

    internal static string Summary(TextBlock summary) => summary.Text ?? "";

    /// <summary>A reference-card button's text: the string content, or the automation name when a Gen 3 game in the library gave it an icon (V157-1).</summary>
    internal static string ButtonLabel(Button b) => b.Content as string ?? Avalonia.Automation.AutomationProperties.GetName(b) ?? "";
}
