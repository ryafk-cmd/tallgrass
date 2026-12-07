using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowWeekdayEventsSupport;
using static Tallgrass.App.Tests.MainWindowNotesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V140-5: the Game page's "Missing TMs and key items" card (Comfort card behind its Settings > Play switch, not for Classic
/// players, nothing for hacks or games without a table).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowMissingItemsTests : HeadlessTestBase
{
    private static StackPanel? MissingItemsPanel(MainWindow window) =>
        window.GameDetailBlocks.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SingleOrDefault(p => p.Name == "MissingItemsPanel");

    // Puts a placeholder .sav beside the library game and returns a loader that turns it into a Crystal save whose bag holds the first three
    // TMs and the first HM of the table, so the card shows a real count, "not in bag" TMs and a missing HM or key item.
    private static Func<byte[], PKHeX.Core.SaveFile?> CrystalBagLoader(string library, out int have, out int total)
    {
        var entry = new LibraryImporter(library).ReadManifest().Single();
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(library, entry), [1, 2, 3, 4, 5]);
        var table = MissingItems.Table(PKHeX.Core.GameVersion.C);
        var ids = table.Where(t => t.Kind == "TM").Take(3).Concat(table.Where(t => t.Kind == "HM").Take(1)).Select(t => t.Ids[0]).ToArray();
        var sav = PKHeX.Core.BlankSaveFile.Get(PKHeX.Core.GameVersion.C, "TALL");
        var bag = sav.Inventory;
        var pouch = bag.Pouches.First(p => p.Type == PKHeX.Core.InventoryType.Items);
        for (var i = 0; i < ids.Length; i++)
        {
            pouch.Items[i].Index = ids[i];
            pouch.Items[i].Count = 1;
        }

        bag.CopyTo(sav);
        have = ids.Length;
        total = table.Count;
        return _ => sav;
    }

    [Fact]
    public async Task TheMissingItemsIsAlwaysOnForEveryPlayerAndItsSwitchRowIsHidden()
    {
        // V200-6: the card is always on (plan V200-5 rule 6), for Classic too; its own Settings > Play row is hidden, nothing greys it out.
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var store = new AppPrefsStore(library);
            foreach (var style in new[] { PlayStyle.Classic, PlayStyle.Comfortable })
            {
                store.Choose(style, "");
                var window = new MainWindow(library, _ => { });
                window.Show();
                window.GoTo(AppPage.Settings);
                window.OpenSettingsSectionForTest("play");
                Assert.True(store.Read().MissingItemsCardOn);
                Assert.False(window.SettingRowOffered("missing-items"));
                Assert.True(window.FindControl<ToggleSwitch>("MissingItemsCheck")!.IsEnabled);
                Assert.False(window.FindControl<TextBlock>("MissingItemsNote")!.IsVisible);
                window.Close();
                Assert.True(store.Read().MissingItemsCardOn);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheMissingItemsCardShowsForEveryPlayerAndForAGameWithATable()
    {
        await Session.Dispatch(() =>
        {
            var library = NewCrystalLibrary();
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            var off = new MainWindow(library, _ => { });
            off.Show();
            off.SelectCard(0);
            Assert.NotNull(MissingItemsPanel(off)); // V200-6: always on, no switch needed
            off.Close();

            prefs.Choose(PlayStyle.Classic, "");
            prefs.Update(p => p with { MissingItemsCard = true });
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.SelectCard(0);
            Assert.NotNull(MissingItemsPanel(classic)); // V200-6: Classic players get the card too
            classic.Close();

            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { MissingItemsCard = true });
            var on = new MainWindow(library, _ => { });
            on.Show();
            on.SelectCard(0);
            // The sample game has no battery save, so the card says so in one plain sentence instead of a count.
            Assert.Contains("no save yet", Named<TextBlock>(MissingItemsPanel(on)!, "MissingItemsNote").Text);
            on.Close();

            var loader = CrystalBagLoader(library, out var have, out var total);
            var withSave = new MainWindow(library, _ => { }) { MissingItemsSaveLoaderForTest = loader };
            withSave.Show();
            withSave.SelectCard(0);
            var counted = MissingItemsPanel(withSave)!;
            Assert.Equal($"{have} of {total} in your bag", Named<TextBlock>(counted, "MissingItemsHeadline").Text);
            Assert.Equal(total, Named<StackPanel>(counted, "MissingItemsList").Children.Count);
            withSave.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheMissingItemsCardIsAbsentForAHack()
    {
        await Session.Dispatch(() =>
        {
            var library = NewCrystalLibrary(hack: true);
            var prefs = new AppPrefsStore(library);
            prefs.Choose(PlayStyle.Comfortable, "");
            prefs.Update(p => p with { MissingItemsCard = true });
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.SelectCard(0);
            Assert.Null(MissingItemsPanel(window));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public void TheMissingItemsRowsCountTickTheLinesAndSayNotInBagForATmAndMissingForAnHm()
    {
        var list = new MissingItemList("Pokemon Crystal Version",
        [
            new MissingItem("TM01 DynamicPunch", "TM", MissingItemStatus.Have, null),
            new MissingItem("TM02 Headbutt", "TM", MissingItemStatus.NotInBag, "Ilex Forest, only once."),
            new MissingItem("HM01 Cut", "HM", MissingItemStatus.Missing, null),
            new MissingItem("Bicycle", "Key item", MissingItemStatus.Missing, null),
        ]);
        var rows = MainWindow.MissingItemsRows(new MissingItemsResult(list, "")).ToList();
        Assert.Equal("1 of 4 in your bag", Assert.IsType<TextBlock>(rows[0]).Text);
        Assert.Equal("2 HM or key items missing · 1 TM not in bag",Assert.IsType<TextBlock>(rows[1]).Text);
        var lines = Assert.IsType<StackPanel>(rows[2]).Children.OfType<Grid>()
            .Select(g => (Mark: g.Children.OfType<TextBlock>().Single().Text, Text: g.Children.OfType<StackPanel>().Single().Children.OfType<TextBlock>().Select(t => t.Text).ToList())).ToList();
        Assert.Equal("✓", lines[0].Mark);
        Assert.Equal(["TM01 DynamicPunch"], lines[0].Text);
        Assert.Equal("○", lines[1].Mark);
        Assert.Equal(["TM02 Headbutt · not in bag · can be missed", "Ilex Forest, only once."], lines[1].Text);
        Assert.Equal("✕", lines[2].Mark);
        Assert.Equal(["HM01 Cut · missing", "Bicycle · Key item · missing"], lines[2].Text.Concat(lines[3].Text).ToList());
        // V140-6: the TMs start folded behind a button that sits between the list and the note.
        var toggle = Assert.IsType<Button>(rows[3]);
        Assert.Equal("Show the 2 TMs", toggle.Content);
        Assert.Equal([false, false, true, true], ((StackPanel)rows[2]).Children.Select(c => c.IsVisible).ToList());
        toggle.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("Hide the TMs", toggle.Content);
        Assert.All(((StackPanel)rows[2]).Children, c => Assert.True(c.IsVisible));
        toggle.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("Show the 2 TMs", toggle.Content);
        Assert.Contains("used up", Assert.IsType<TextBlock>(rows[4]).Text);

        var none = MainWindow.MissingItemsRows(new MissingItemsResult(null, "No save.")).ToList();
        Assert.Equal("No save.", Assert.IsType<TextBlock>(Assert.Single(none)).Text);
    }

    /// <summary>V140-5 pictures for the design check; runs only when TALLGRASS_V140_5_PICS names the output folder. A placeholder .sav and a Crystal
    /// bag loader (three TMs and one HM held) give the card a real count.</summary>
    [Fact]
    public async Task MissingItemsPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V140_5_PICS");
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
                var library = NewCrystalLibrary();
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme, MissingItemsCard = true });
                var loader = CrystalBagLoader(library, out _, out _);
                foreach (var (width, height) in new[] { (1100, 3000), (1500, 3000) })
                {
                    void Shot(string name, Action<MainWindow> open)
                    {
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = height, MissingItemsSaveLoaderForTest = loader };
                        window.UseVersionForTest("1.7.0");
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        open(window);
                        SaveQaFrame(window, Path.Combine(outDir, $"{name}-{width}-{tag}.png"));
                        window.Close();
                    }

                    Shot("settings-play", w => { w.GoTo(AppPage.Settings); w.OpenSettingsSectionForTest("play"); });
                    Shot("card", w => w.SelectCard(0));
                }
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
