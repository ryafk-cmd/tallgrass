using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.LinkRoomViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Helpers of MainWindowStructureTests that other test classes (or several of its split-out classes) also use (imported with using static).</summary>
internal static class MainWindowStructureSupport
{
    internal static string EmptyLibrary() => Directory.CreateTempSubdirectory("tallgrass-app-empty-").FullName;

    internal static void Click(Button button) => button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
}
