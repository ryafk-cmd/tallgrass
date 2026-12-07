using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V1201-5: the Game page's "Cheat codes" card and its dialog (plans/V1201-2.md section 3).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowCheatsTests : HeadlessTestBase
{
    private static StackPanel? CheatsPanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "CheatsPanel");

    [Fact]
    public async Task ClassicPlayersGetNoCheatsCardAndComfortPlayersGetOneWithAnEmptyLine()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.Null(CheatsPanel(classic));
            classic.Close();
            Assert.False(Directory.Exists(new GameCheatsStore(library).FolderPath), "a Classic player's page reads and writes nothing");

            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var comfort = new MainWindow(library, _ => { });
            comfort.Show();
            comfort.SelectCard(0);
            var panel = CheatsPanel(comfort)!;
            Assert.StartsWith("No codes yet.", Named<TextBlock>(panel, "CheatsEmpty").Text);
            Assert.True(Named<Button>(panel, "AddCheatButton").IsEnabled);
            Assert.False(Named<Button>(panel, "CheatsAllOffButton").IsEnabled, "nothing is on");
            Assert.False(Named<TextBlock>(panel, "CheatsWarning").IsVisible);
            Assert.StartsWith("Cheats are off for good", Named<TextBlock>(panel, "CheatsRule").Text);
            comfort.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ASavedCodeShowsAsARowAndTheSwitchFeedsTheWarningAndTurnAllOff()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);

            window.ApplyCheatEdit(GameSystem.GameBoyAdvance, romPath, null, new CheatEdit("Infinite money", "02001000 000000FF", null, false));
            window.ApplyCheatEdit(GameSystem.GameBoyAdvance, romPath, null, null); // Cancel changes nothing
            var store = new GameCheatsStore(library);
            var cheat = store.Read(romPath).Single();
            Assert.False(cheat.Enabled, "a new code starts off");

            window.SelectCard(0);
            var panel = CheatsPanel(window)!;
            Assert.Single(panel.GetLogicalDescendants().OfType<Button>(), b => b.Name == "CheatRow");
            var lines = panel.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
            Assert.Contains("Infinite money", lines);
            Assert.Contains(lines, l => l.StartsWith("GameShark · 02001000 000…", StringComparison.Ordinal));

            Named<ToggleSwitch>(panel, "CheatSwitch").IsChecked = true;
            Assert.True(store.Read(romPath).Single().Enabled);
            panel = CheatsPanel(window)!;
            var warning = Named<TextBlock>(panel, "CheatsWarning");
            Assert.True(warning.IsVisible);
            Assert.Equal("1 cheat is on. " + CheatRules.PausedNote, warning.Text);
            Assert.True(Named<Button>(panel, "CheatsAllOffButton").IsEnabled);

            window.TurnAllCheatsOff(romPath);
            Assert.False(store.Read(romPath).Single().Enabled);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ChangingAndDeletingACodeGoesThroughTheStoreAndABadCodeIsRefused()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            var store = new GameCheatsStore(library);
            var cheat = store.Add(romPath, GameSystem.GameBoyAdvance, "old", "02001000 000000FF");

            window.ApplyCheatEdit(GameSystem.GameBoyAdvance, romPath, cheat, new CheatEdit("new", "02001000 000000FF", null, false));
            Assert.Equal("new", store.Read(romPath).Single().Name);
            window.ApplyCheatEdit(GameSystem.GameBoyAdvance, romPath, null, new CheatEdit("bad", "not a code", null, false));
            Assert.Single(store.Read(romPath));
            window.ApplyCheatEdit(GameSystem.GameBoyAdvance, romPath, cheat, new CheatEdit("new", "", null, true));
            Assert.Empty(store.Read(romPath));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AFullGameDisablesTheAddButtonAndSaysWhy()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var store = new GameCheatsStore(library);
            for (var i = 0; i < GameCheatsStore.MaxCodes; i++)
            {
                store.Add(romPath, GameSystem.GameBoyAdvance, "c" + i, "02001000 000000FF");
            }

            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = CheatsPanel(window)!;
            Assert.False(Named<Button>(panel, "AddCheatButton").IsEnabled);
            var limit = Named<TextBlock>(panel, "CheatsLimit");
            Assert.True(limit.IsVisible);
            Assert.StartsWith("Code limit reached", limit.Text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCheatDialogNeedsAValidCodeShowsTheLiveLineAndDeleteAsksOnce()
    {
        await Session.Dispatch(() =>
        {
            var empty = new CheatWindow(GameSystem.GameBoyAdvance, null);
            empty.Show();
            Assert.False(empty.SaveButton.IsEnabled, "nothing typed, nothing to save");
            Assert.False(empty.Line.IsVisible);
            empty.NameBox.Text = "Money";
            empty.CodeBox.Text = "02001000 000000FF";
            Assert.True(empty.SaveButton.IsEnabled);
            Assert.StartsWith("Looks like a", empty.Line.Text);
            Assert.Equal(new CheatEdit("Money", "02001000 000000FF", null, false), empty.Current);
            empty.CodeBox.Text = "02001000 000000FF\nZZZZ";
            Assert.False(empty.SaveButton.IsEnabled);
            Assert.Contains("Line 2", empty.Line.Text);
            empty.CodeBox.Text = "02001000 000000FF";
            empty.NameBox.Text = "  ";
            Assert.False(empty.SaveButton.IsEnabled, "a code needs a name");
            empty.Close();

            var existing = new GameCheat { Id = Guid.NewGuid(), Name = "Money", Type = CheatType.ActionReplay, Lines = ["02001000 000000FF"] };
            var edit = new CheatWindow(GameSystem.GameBoyAdvance, existing);
            edit.Show();
            Assert.Equal("Money", edit.Current.Name);
            var delete = Named<Button>(edit, "CheatDelete");
            Click(delete);
            Assert.True(edit.IsVisible, "the first click only asks");
            Assert.Equal("Delete? Click again", delete.Content);
            Click(delete);
            Assert.False(edit.IsVisible, "the second click deletes and closes");
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
