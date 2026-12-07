using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V136-3: the Game page's "Memory watch" card (Advanced switch, not for Classic players).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowMemoryWatchTests : HeadlessTestBase
{
    private static StackPanel? WatchPanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "MemoryWatchPanel");

    [Fact]
    public async Task TheMemoryWatchCardIsAbsentWhenOffOrClassicAndShowsAnEmptyLineWhenOn()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            var off = new MainWindow(library, _ => { });
            off.Show();
            off.SelectCard(0);
            Assert.Null(WatchPanel(off));
            off.Close();

            prefs.Update(p => p with { MemoryWatch = true });
            prefs.Choose(PlayStyle.Classic, "");
            prefs.Update(p => p with { MemoryWatch = true });
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.Null(WatchPanel(classic));
            classic.Close();
            Assert.False(Directory.Exists(new MemoryWatchStore(library).FolderPath), "a Classic player's page reads and writes nothing");

            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { MemoryWatch = true });
            var on = new MainWindow(library, _ => { });
            on.Show();
            on.SelectCard(0);
            var panel = WatchPanel(on)!;
            Assert.StartsWith("Nothing watched yet", Named<TextBlock>(panel, "MemoryWatchEmpty").Text);
            Assert.True(Named<Button>(panel, "MemoryWatchAddButton").IsEnabled);
            Assert.False(Named<TextBlock>(panel, "MemoryWatchMessage").IsVisible);
            on.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AddRenameRemoveAndABadAddressGoThroughTheStore()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { MemoryWatch = true });
            var store = new MemoryWatchStore(library);
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = WatchPanel(window)!;

            // a bad address: one plain line, nothing saved
            Named<TextBox>(panel, "MemoryWatchNameBox").Text = "Money";
            Named<TextBox>(panel, "MemoryWatchAddressBox").Text = "zzz";
            Click(Named<Button>(panel, "MemoryWatchAddButton"));
            var message = Named<TextBlock>(panel, "MemoryWatchMessage");
            Assert.True(message.IsVisible);
            Assert.StartsWith("Type the address in hex", message.Text);
            Assert.Empty(store.Read(romPath));

            // outside the memory the game exposes: the store's own line
            Named<TextBox>(panel, "MemoryWatchAddressBox").Text = "0x10";
            Click(Named<Button>(panel, "MemoryWatchAddButton"));
            Assert.Contains("outside the memory", message.Text);
            Assert.Empty(store.Read(romPath));

            // a good one
            Named<TextBox>(panel, "MemoryWatchAddressBox").Text = "0x02024000";
            Click(Named<Button>(panel, "MemoryWatchAddButton"));
            var saved = Assert.Single(store.Read(romPath));
            Assert.Equal("Money", saved.Label);
            Assert.Equal(0x02024000u, saved.Address);
            Assert.False(message.IsVisible);
            Assert.DoesNotContain(panel.GetLogicalDescendants().OfType<TextBlock>(), t => t.Name == "MemoryWatchEmpty");

            // rename by editing the row's box and pressing Enter
            var rowName = Named<TextBox>(panel, "MemoryWatchRowName");
            rowName.Text = "Lead HP";
            rowName.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Assert.Equal("Lead HP", Assert.Single(store.Read(romPath)).Label);

            // an empty name is refused and the box goes back
            rowName.Text = "  ";
            rowName.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Assert.Equal("Lead HP", store.Read(romPath)[0].Label);
            Assert.Equal("Lead HP", rowName.Text);
            Assert.Equal("Give the value a name.", message.Text);

            // remove brings the empty line back
            Click(Named<Button>(panel, "MemoryWatchRemoveButton"));
            Assert.Empty(store.Read(romPath));
            Assert.NotNull(Named<TextBlock>(panel, "MemoryWatchEmpty"));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AFullListDisablesAddAndSaysWhy()
    {
        await Session.Dispatch(() =>
        {
            var (library, romPath) = NewLibraryWithEmerald(hack: false);
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { MemoryWatch = true });
            var store = new MemoryWatchStore(library);
            for (var i = 0; i < MemoryWatchStore.MaxEntries; i++)
            {
                store.Add(romPath, GameSystem.GameBoyAdvance, "Value " + i, 0x02024000 + (uint)i, 1, WatchFormat.Number);
            }

            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            var panel = WatchPanel(window)!;
            Assert.Equal(MemoryWatchStore.MaxEntries, panel.GetLogicalDescendants().OfType<TextBox>().Count(t => t.Name == "MemoryWatchRowName"));
            Assert.False(Named<Button>(panel, "MemoryWatchAddButton").IsEnabled);
            Assert.Contains("up to 8", Named<TextBlock>(panel, "MemoryWatchMessage").Text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V136-3 pictures for the design check (Settings > Advanced row; game-page card empty, filled, full); runs only when TALLGRASS_V136_3_PICS names the output folder.</summary>
    [Fact]
    public async Task MemoryWatchPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V136_3_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var tag = theme.ToString().ToLowerInvariant();
                var (library, romPath) = NewLibraryWithEmerald(hack: false);
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme, MemoryWatch = true });
                var store = new MemoryWatchStore(library);
                foreach (var (width, height) in new[] { (1100, 2200), (1500, 2200) })
                {
                    void Shot(string name, Action<MainWindow> open)
                    {
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                        window.UseVersionForTest("1.7.0");
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        open(window);
                        SaveQaFrame(window, Path.Combine(outDir, $"{name}-{width}-{tag}.png"));
                        window.Close();
                    }

                    Shot("settings-advanced", w => { w.GoTo(AppPage.Settings); w.OpenSettingsSectionForTest("advanced"); });
                    Shot("card-empty", w => w.SelectCard(0));
                    store.Add(romPath, GameSystem.GameBoyAdvance, "Lead HP", 0x02024000, 2, WatchFormat.Number);
                    store.Add(romPath, GameSystem.GameBoyAdvance, "Money", 0x02025000, 4, WatchFormat.Hex);
                    Shot("card-filled", w => w.SelectCard(0));
                    for (var i = 2; i < MemoryWatchStore.MaxEntries; i++)
                    {
                        store.Add(romPath, GameSystem.GameBoyAdvance, "A longer watched value name " + i, 0x02026000 + (uint)i, 1, WatchFormat.PlusMinus);
                    }

                    Shot("card-full", w => w.SelectCard(0));
                    foreach (var e in store.Read(romPath))
                    {
                        store.Remove(romPath, e.Id);
                    }
                }
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
