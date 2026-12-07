using Avalonia.Controls;
using Avalonia.LogicalTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.LinkRoomViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V122-4: the Link Table strip on the Link Room page (comfort feature, off for Classic), against the same fake link player as the
/// Link Room tests. The cross is driven by <see cref="LinkTableStrip.Advance"/> so no test waits on a clock.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class LinkTableStripTests : HeadlessTestBase
{
    private static LinkRoomView NewTableView(string library, Func<LinkGame, LinkGame, LinkPlan, ILinkProcess> start, bool tableOn) =>
        new(library, [.. new LibraryImporter(library).ReadManifest().Select(e => e with { Generation = 1 })], start, _ => false, null, null, null, Gen1,
            tableOn: () => tableOn);

    private static void PickRedAndBlue(LinkRoomView view) =>
        view.PickGames(
            view.GameNames.ToList().FindIndex(n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)),
            view.GameNames.ToList().FindIndex(n => n.Contains("BLUE", StringComparison.OrdinalIgnoreCase)));

    [Fact]
    public async Task TheLinkTableIsAbsentForClassicAndWaitingWithTheTwoGameNamesWhenOn()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            Assert.Null(NewTableView(library, (_, _, _) => throw new InvalidOperationException(), tableOn: false).Table);

            var view = NewTableView(library, (_, _, _) => throw new InvalidOperationException(), tableOn: true);
            var table = Assert.IsType<LinkTableStrip>(view.Table);
            Assert.Equal(LinkTableState.Waiting, table.Model.State);
            Assert.False(table.PillsVisible);
            Assert.False(table.LaneVisible);
            PickRedAndBlue(view);
            Assert.Equal("GB", table.LeftHeading); // V130-2: console and generation, not the game name the picker below already shows
            Assert.Equal("Generation 1", table.LeftDetail);
            Assert.Equal(LinkTableState.Waiting, table.Model.State);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V130-2 (1.28 review Major): one chain icon on the page, and no button or label that repeats the heading of its own section.</summary>
    [Fact]
    public async Task TheLinkRoomHasOneChainIconAndNoLabelThatRepeatsItsSectionHeading()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            Func<LinkGame, LinkGame, LinkPlan, ILinkProcess> none = (_, _, _) => throw new InvalidOperationException();
            var entries = new LibraryImporter(library).ReadManifest().Select(e => e with { Generation = 1 }).ToList();
            foreach (var tableOn in (bool[])[true, false])
            {
                var view = new LinkRoomView(library, entries, none, tableOn: () => tableOn, openTournament: () => { });
                PickRedAndBlue(view);
                var chains = view.GetLogicalDescendants().OfType<Avalonia.Controls.PathIcon>().Count(i => i.Width == 32);
                Assert.Equal(1, chains);
                var headings = view.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("h3")).Select(t => t.Text).ToList();
                var labels = view.GetLogicalDescendants().OfType<Button>().Select(b => b.Content as string).Where(c => c is not null);
                Assert.DoesNotContain(labels, l => headings.Contains(l));
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V146-1 (1.45 review): the chain icon sat ~7 px above the cartridges' centre line; its centre now matches theirs.</summary>
    [Fact]
    public async Task TheLinkTableIconSitsOnTheCartridgesCentreLine()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var view = NewTableView(library, (_, _, _) => throw new InvalidOperationException(), tableOn: true);
            PickRedAndBlue(view);
            var table = Assert.IsType<LinkTableStrip>(view.Table);
            var window = new Window { Width = 1100, Height = 800, Content = new ScrollViewer { Content = view } };
            window.Show();
            window.UpdateLayout();
            try
            {
                var icon = table.GetLogicalDescendants().OfType<Control>().Single(c => c.Name == "LinkTableIcon");
                var cart = table.GetLogicalDescendants().OfType<Border>().First(b => b.Classes.Contains("cartridge"));
                var iconMid = Avalonia.VisualExtensions.TranslatePoint(icon, new Avalonia.Point(0, icon.Bounds.Height / 2), table)!.Value.Y;
                var cartMid = Avalonia.VisualExtensions.TranslatePoint(cart, new Avalonia.Point(0, cart.Bounds.Height / 2), table)!.Value.Y;
                Assert.InRange(iconMid - cartMid, -1.5, 1.5);
            }
            finally { window.Close(); }
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AFinishedTradeCrossesTheCableThenShowsDone()
    {
        await Session.Dispatch(async () =>
        {
            var before = PageFade.Enabled;
            PageFade.Enabled = true;
            PageFade.ReduceMotion = false;
            try
            {
                var (library, red, blue) = Scratch();
                var view = NewTableView(library, (_, _, _) => new FakeLinkProcess(red, blue), tableOn: true);
                PickRedAndBlue(view);
                var table = view.Table!;

                await view.StartAsync();

                Assert.Equal(LinkTableState.Trading, table.Model.State);
                Assert.True(table.PillsVisible);
                Assert.True(table.LaneVisible);
                Assert.Equal("Pidgey", table.PillText(left: true));
                Assert.Equal("Squirtle", table.PillText(left: false));
                table.Advance(TimeSpan.FromMilliseconds(600));
                Assert.Equal(LinkTableState.Trading, table.Model.State);
                Assert.InRange(table.Model.Progress, 0.1, 0.99);
                table.Advance(LinkTableModel.CrossLength);
                Assert.Equal(LinkTableState.Done, table.Model.State);
                Assert.Equal(1, table.Model.Progress);

                // A different pair puts the table back to Waiting.
                view.PickGames(-1, -1);
                Assert.Equal(LinkTableState.Waiting, table.Model.State);
            }
            finally
            {
                PageFade.Enabled = before;
            }
            return 0; // awaited, see above
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ReduceMotionShowsDoneAtOnceWithNoTravelAndABattleMovesNothing()
    {
        await Session.Dispatch(async () =>
        {
            var before = PageFade.Enabled;
            PageFade.Enabled = true;
            PageFade.ReduceMotion = true;
            try
            {
                var (library, red, blue) = Scratch();
                var view = NewTableView(library, (_, _, _) => new FakeLinkProcess(red, blue), tableOn: true);
                PickRedAndBlue(view);
                await view.StartAsync();
                Assert.Equal(LinkTableState.Done, view.Table!.Model.State);
                Assert.Equal(1, view.Table.Model.Progress);

                var (library2, _, _) = Scratch();
                var battle = NewTableView(library2, (_, _, _) => new FakeBattleProcess(), tableOn: true);
                PickRedAndBlue(battle);
                battle.PickMode(LinkMode.Battle);
                await battle.StartAsync();
                Assert.Equal(LinkTableState.Done, battle.Table!.Model.State);
                Assert.False(battle.Table.PillsVisible);
            }
            finally
            {
                PageFade.ReduceMotion = false;
                PageFade.Enabled = before;
            }
            return 0; // awaited, see above
        }, CancellationToken.None);
    }
}

public sealed partial class LinkTableStripTests
{
    /// <summary>Task V122-4 pictures: the Link Table Waiting, mid-cross and Done, 1100 and 1500 wide, Dark and Light, into artifacts/V122-4/after.
    /// Runs only when TALLGRASS_V122_4_SHOTS is set (a check by eye, not a baseline).</summary>
    [Fact]
    public async Task LinkTablePicturesAreWrittenWhenAsked()
    {
        if (Environment.GetEnvironmentVariable("TALLGRASS_V122_4_SHOTS") is null)
        {
            return;
        }

        await Session.Dispatch(async () =>
        {
            var before = PageFade.Enabled;
            PageFade.Enabled = true;
            PageFade.ReduceMotion = false;
            try
            {
                var outDir = Path.Combine(Path.GetDirectoryName(QaOutDir())!, "..", "artifacts", "V122-4", "after");
                Directory.CreateDirectory(outDir);
                foreach (var look in (string[])["dark", "light"])
                {
                    foreach (var width in (int[])[1100, 1500])
                    {
                        foreach (var state in (string[])["waiting", "trading", "done"])
                        {
                            var (library, red, blue) = Scratch();
                            var view = NewTableView(library, (_, _, _) => new FakeLinkProcess(red, blue), tableOn: true);
                            PickRedAndBlue(view);
                            var window = new Window
                            {
                                Width = width,
                                Height = 800,
                                RequestedThemeVariant = look == "dark" ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light,
                                Content = new ScrollViewer { Content = new Border { Padding = new Avalonia.Thickness(24), Child = view } },
                            };
                            window.Show();
                            if (state != "waiting")
                            {
                                await view.StartAsync();
                                view.Table!.Advance(state == "trading" ? TimeSpan.FromMilliseconds(700) : LinkTableModel.CrossLength);
                            }

                            SaveQaFrame(window, Path.Combine(outDir, $"link-table-{state}-{width}-{look}.png"));
                            window.Close();
                        }
                    }
                }
            }
            finally
            {
                PageFade.Enabled = before;
            }
            return 0; // a value makes this Dispatch<Task<int>>: awaited (a plain async lambda binds to Dispatch(Action))
        }, CancellationToken.None);
    }
}
