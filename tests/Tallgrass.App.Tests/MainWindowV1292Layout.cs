using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowOverridesSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;

namespace Tallgrass.App.Tests;

[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowV1292LayoutTests : HeadlessTestBase
{
    /// <summary>V129-2: the Macro box is as wide as the choices beside it (it ran 280 px past the card column), and every hint in the
    /// controls card has room below it so it reads as the end of its group.</summary>
    [Fact]
    public async Task TheMacroBoxFitsTheValueColumnAndHintsHaveRoomBelow()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "1.29.0");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = OverridesPanel(window)!;
            var box = Named<TextBox>(panel, "OverrideMacroBox");
            var combo = Named<ComboBox>(panel, "OverrideOneHandedCombo");
            Assert.Equal(combo.Width, box.Width);
            Assert.Equal(new Thickness(0, 0, 0, 8), Named<TextBlock>(panel, "OverrideMacroHint").Margin);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
