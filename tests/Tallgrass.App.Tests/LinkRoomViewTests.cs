using Avalonia.Controls;
using Avalonia.Headless;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.LinkRoomViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V16-3: the Link Room page against the Avalonia headless platform, on the Vault tests' scratch library (Red and Blue
/// with PKHeX-built Gen 1 saves) and a fake link player that "trades" by rewriting both saves. The real two-game window is the V16-3
/// real check (tools/win/v16-3-check.ps1). Runs on the shared headless session because Avalonia's headless session is one per process.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class LinkRoomViewTests : HeadlessTestBase
{
    [Fact]
    public async Task CouchModeIsOffByDefaultPersistsAndShowsTheAssignmentForTheControllersConnected()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var store = new AppPrefsStore(library);
            // V200-6: the window migrates prefs on open; with no window here, mark the file migrated (couch mode is an Extra, off).
            store.SetExtra("couch-mode", false);
            var pads = 0;
            var games = new LibraryImporter(library).ReadManifest().Select(e => e with { Generation = 1 }).ToList();
            LinkRoomView NewView() => new(library, games, (_, _, _) => throw new InvalidOperationException("must not start"),
                _ => false, null, null, null, Gen1, () => store.Read().CouchMode, on => store.Update(p => p with { CouchMode = on }), () => pads);

            var view = NewView();
            Assert.False(view.CouchOn);
            Assert.Equal("", view.CouchText);

            view.SetCouchOn(true);
            Assert.True(store.Read().CouchMode);
            Assert.Contains("needs two controllers", view.CouchText);

            pads = 2;
            view.RefreshNow();
            Assert.Contains("Player 1 uses the first controller", view.CouchText);
            pads = 1;
            view.RefreshNow();
            Assert.Contains("presses a button first", view.CouchText);
            Assert.Contains("game window", view.CouchText);

            Assert.True(NewView().CouchOn);
            view.SetCouchOn(false);
            Assert.False(store.Read().CouchMode);
            Assert.Equal("", view.CouchText);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CouchModeWithNoPairPickedDoesNotClaimTheGamesCannotLink()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var games = new LibraryImporter(library).ReadManifest().Select(e => e with { Generation = 1 }).ToList();
            var view = new LinkRoomView(library, games, (_, _, _) => throw new InvalidOperationException("must not start"),
                _ => false, null, null, null, Gen1, () => true, _ => { }, () => 2);

            view.PickAnother();
            view.RefreshNow();
            Assert.Contains("Pick two games", view.CouchText);
            Assert.Contains("game window", view.CouchText);
            Assert.DoesNotContain("cannot link", view.CouchText);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CouchModeShowsSeatBadgesWithPadNamesAndAPlugInEmptyStateWhenPadsAreMissing()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var pads = new List<string>();
            var games = new LibraryImporter(library).ReadManifest().Select(e => e with { Generation = 1 }).ToList();
            var view = new LinkRoomView(library, games, (_, _, _) => throw new InvalidOperationException("must not start"),
                _ => false, null, null, null, Gen1, () => true, _ => { }, () => pads.Count, padNames: () => pads);

            // No pad connected: the empty state names what to plug in.
            view.RefreshNow();
            Assert.Equal("Plug in a controller", view.CouchEmptyTitle);
            Assert.Contains("P1", view.SeatsText);

            pads.Add("Xbox Controller");
            view.RefreshNow();
            Assert.Equal("", view.CouchEmptyTitle); // one pad plus the keyboard is enough: whoever presses first is P1
            Assert.Contains("P1 Xbox Controller or keyboard", view.SeatsText);

            pads.Add("");
            view.RefreshNow();
            Assert.Equal("", view.CouchEmptyTitle);
            Assert.Contains("P1 Xbox Controller", view.SeatsText);
            Assert.Contains("P2 Controller 2", view.SeatsText); // an unnamed pad falls back to its position
        }, CancellationToken.None);
    }

    /// <summary>Task V116-3 pictures: the Link Room with couch mode on at 0, 1 and 2 pads, 1100 and 1500 wide, into artifacts/v116/3.
    /// Runs only when TALLGRASS_V116_3_SHOTS is set (the pictures are a check by eye, not a baseline).</summary>
    [Fact]
    public async Task CouchModePicturesAreWrittenWhenAsked()
    {
        if (Environment.GetEnvironmentVariable("TALLGRASS_V116_3_SHOTS") is null)
        {
            return;
        }

        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var games = new LibraryImporter(library).ReadManifest().Select(e => e with { Generation = 1 }).ToList();
            var outDir = Path.Combine(Path.GetDirectoryName(QaOutDir())!, "..", "artifacts", "v116", "3");
            Directory.CreateDirectory(outDir);
            string[][] padSets = [[], ["Xbox Controller"], ["Xbox Controller", "DualSense Wireless Controller"]];
            foreach (var width in (int[])[1100, 1500])
            {
                foreach (var pads in padSets)
                {
                    var view = new LinkRoomView(library, games, (_, _, _) => throw new InvalidOperationException("must not start"),
                        _ => false, null, null, null, Gen1, () => true, _ => { }, () => pads.Length, padNames: () => pads);
                    view.RefreshNow();
                    var window = new Window { Width = width, Height = 800, Content = new ScrollViewer { Content = new Border { Padding = new Avalonia.Thickness(24), Child = view } } };
                    window.Show();
                    SaveQaFrame(window, Path.Combine(outDir, $"couch-{pads.Length}pads-{width}.png"));
                    window.Close();
                }
            }
        }, CancellationToken.None);
    }

    [Fact]
    public void CouchModeAddsTheCouchFlagToThePlayerArguments()
    {
        Assert.Equal(["--show-errors"], LinkRoomView.PlayerExtraArgs(false));
        Assert.Equal(["--show-errors", "--couch"], LinkRoomView.PlayerExtraArgs(true));
    }

    [Fact]
    public async Task TheLinkRoomOffersBothGamesAndStartsOnlyForAPairThatCanLink()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            var view = NewLinkView(library, (_, _, _) => throw new InvalidOperationException("must not start"));

            Assert.Equal(2, view.GameNames.Count);
            Assert.True(view.CanStart);
            Assert.Contains("Ready", view.NoteText);

            view.PickGames(0, 0);
            Assert.False(view.CanStart);
            Assert.Contains("two different games", view.NoteText);

            view.PickGames(0, 1);
            Assert.True(view.CanStart);

            File.Delete(LibrarySavePaths.BatterySavePath(blue));
            view.PickGames(1, 0);
            Assert.False(view.CanStart);
            Assert.Contains("has no save yet", view.NoteText);

            File.Copy(LibrarySavePaths.BatterySavePath(red), LibrarySavePaths.BatterySavePath(blue));
            var open = NewLinkView(library, (_, _, _) => throw new InvalidOperationException("must not start"), running: rom => rom == red);
            Assert.False(open.CanStart);
            Assert.Contains("is open in a game window", open.NoteText);

            var syncing = NewLinkView(library, (_, _, _) => throw new InvalidOperationException("must not start"), syncing: () => true);
            Assert.False(syncing.CanStart);
            Assert.Contains("Save sync is running", syncing.NoteText);

            var moving = NewLinkView(library, (_, _, _) => throw new InvalidOperationException("must not start"), vaultMoving: () => true);
            Assert.False(moving.CanStart);
            Assert.Contains("Vault move is in progress", moving.NoteText);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AFinishedLinkShowsWhatMovedAndBothBackups()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, blue) = Scratch();
            var view = NewLinkView(library, (_, _, _) => new FakeLinkProcess(red, blue));
            view.PickGames(
                view.GameNames.ToList().FindIndex(n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)),
                view.GameNames.ToList().FindIndex(n => n.Contains("BLUE", StringComparison.OrdinalIgnoreCase)));

            await view.StartAsync();

            Assert.False(view.Running);
            var lines = view.ResultLines;
            Assert.Equal("The link session ended normally; both games saved.", lines[0]);
            Assert.Contains(lines, l => l.Contains("RED", StringComparison.OrdinalIgnoreCase) && l.Contains("sent Pidgey Lv8; received Squirtle Lv5") && l.Contains("Backup: "));
            Assert.Contains(lines, l => l.Contains("BLUE", StringComparison.OrdinalIgnoreCase) && l.Contains("sent Squirtle Lv5; received Pidgey Lv8") && l.Contains("Backup: "));
            // Both saves were backed up into their save history before the session.
            Assert.NotEmpty(Directory.EnumerateFiles(LibrarySavePaths.HistoryFolder(red)));
            Assert.NotEmpty(Directory.EnumerateFiles(LibrarySavePaths.HistoryFolder(blue)));
            Assert.True(view.CanStart);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ASaveThatMakesThePkhexLoaderThrowNeverCrashesOrSticksThePage()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, blue) = Scratch();
            var view = new LinkRoomView(library, [.. new LibraryImporter(library).ReadManifest().Select(e => e with { Generation = 1 })],
                (_, _, _) => new FakeLinkProcess(red, blue), _ => false, null, null, null, _ => throw new InvalidCastException("corrupt save"));
            view.PickGames(0, 1);

            await view.StartAsync();

            Assert.False(view.Running);
            Assert.True(view.CanStart);
            Assert.NotEmpty(view.ResultLines);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ABattleSessionStartsLikeATradeAndSaysNoPokemonChangedHands()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, blue) = Scratch();
            var view = NewLinkView(library, (_, _, _) => new FakeBattleProcess());
            view.PickGames(
                view.GameNames.ToList().FindIndex(n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)),
                view.GameNames.ToList().FindIndex(n => n.Contains("BLUE", StringComparison.OrdinalIgnoreCase)));
            view.PickMode(LinkMode.Battle);

            Assert.True(view.CanStart);
            Assert.Contains("Colosseum", view.NoteText);
            var before = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red));

            await view.StartAsync();

            Assert.Contains(view.ResultLines, l => l.Contains("RED", StringComparison.OrdinalIgnoreCase) && l.Contains("no Pokémon changed hands") && l.Contains("Backup: "));
            Assert.Contains(view.ResultLines, l => l.Contains("BLUE", StringComparison.OrdinalIgnoreCase) && l.Contains("no Pokémon changed hands"));
            Assert.Equal(before, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red)));
            Assert.NotEmpty(Directory.EnumerateFiles(LibrarySavePaths.HistoryFolder(red)));
            Assert.NotEmpty(Directory.EnumerateFiles(LibrarySavePaths.HistoryFolder(blue)));
            Assert.False(view.Running);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ACrashedLinkIsReportedAndTheSavesStayReadable()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, blue) = Scratch();
            var view = NewLinkView(library, (_, _, _) => new FakeLinkProcess(red, blue, exitCode: 3));

            await view.StartAsync();

            Assert.Contains("stopped unexpectedly (exit code 3)", view.ResultLines[0]);
            // V122-8: PKHeX auto-detection does not recognise these small scratch saves; read them with the Gen 1 loader the view itself uses.
            Assert.True(LinkSession.IsReadableSave(LibrarySavePaths.BatterySavePath(red), Gen1));
            Assert.True(LinkSession.IsReadableSave(LibrarySavePaths.BatterySavePath(blue), Gen1));
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ALinkThatCannotStartShowsItsReasonAndKeepsTheSaves()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            var before = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red));
            var view = NewLinkView(library, (_, _, _) => throw new InvalidOperationException("no player"));

            await view.StartAsync();

            Assert.Contains("The link player could not start: no player", view.ResultLines[0]);
            Assert.Equal(before, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red)));
            Assert.False(view.Running);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>A link player that runs until it is asked to close (then it writes nothing and exits 0).</summary>
    private sealed class HoldingLinkProcess : ILinkProcess
    {
        public bool HasExited { get; private set; }

        public int ExitCode => 0;

        public bool CloseRequested { get; private set; }

        public bool WaitForExit(TimeSpan timeout) => HasExited;

        public bool RequestClose()
        {
            CloseRequested = true;
            HasExited = true;
            return true;
        }

        public void Kill() => HasExited = true;

        public void Dispose()
        {
        }
    }

    [Fact]
    public async Task EndingARunningSessionStopsItAndShowsItsSummary()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var process = new HoldingLinkProcess();
            var view = NewLinkView(library, (_, _, _) => process);
            view.PickGames(0, 1);

            var running = view.StartAsync();
            await WaitUntil(() => process.HasExited || view.Running);
            Assert.True(view.Running);

            await view.EndSessionAsync().WaitAsync(TimeSpan.FromSeconds(30));
            await running;

            Assert.True(process.CloseRequested);
            Assert.False(view.Running);
            Assert.NotEmpty(view.ResultLines);
            Assert.True(view.EndSessionAsync().IsCompleted); // nothing running: completes at once
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>LF2-10 (ESC-7 item 3): the ENABLED Start state is drawn too (artifacts/LF2-10/linkroom-start-enabled-1100.png).</summary>
    [Fact]
    public async Task TheEnabledStartButtonIsDrawnAtRestAt1100()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var view = NewLinkView(library, (_, _, _) => throw new InvalidOperationException("must not start"));
            view.PickGames(0, 1);
            var window = new Avalonia.Controls.Window { Width = 1100, Height = 720, Content = view };
            window.Show();
            Assert.True(view.CanStart);
            var dir = Path.Combine(QaBaseline.RepoRoot(), "artifacts", "LF2-10");
            Directory.CreateDirectory(dir);
            var size = SaveQaFrame(window, Path.Combine(dir, "linkroom-start-enabled-1100.png"));
            window.Close();
            Assert.Equal(1100, size.Width);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClosingTheMainWindowDuringALinkSessionEndsTheSessionFirst()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var process = new HoldingLinkProcess();
            var view = NewLinkView(library, (_, _, _) => process);
            view.PickGames(0, 1);
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.AttachLinkRoomForTest(view);
            var closed = false;
            window.Closed += (_, _) => closed = true;

            var running = view.StartAsync();
            Assert.True(view.Running);

            window.Close(); // cancelled: the session is still there to be ended
            Assert.False(closed);
            await running.WaitAsync(TimeSpan.FromSeconds(30));
            await WaitUntil(() => closed);

            Assert.True(process.CloseRequested); // the player was asked to close, not abandoned
            Assert.True(closed);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLinkRoomPageLooksAgainWhenAGameCloses()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            var open = true;
            var view = NewLinkView(library, (_, _, _) => throw new InvalidOperationException("must not start"), running: rom => open && rom == red);
            view.PickGames(0, 1);
            Assert.False(view.CanStart);
            Assert.Contains("is open in a game window", view.NoteText, StringComparison.Ordinal);

            open = false; // the game window was closed while the page sat there
            view.RefreshNow();

            Assert.True(view.CanStart);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnOpenLinkPageCountsAsAGameBeingOpenForTheVaultAndSync()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var process = new HoldingLinkProcess();
            var view = NewLinkView(library, (_, _, _) => process);
            view.PickGames(0, 1);
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.AttachLinkRoomForTest(view);
            window._gameRunningOverride = () => false;
            Assert.False(window.GameOpenForTest());

            var running = view.StartAsync();
            Assert.True(window.GameOpenForTest()); // the link player has no claim on its games yet, the page does

            await view.EndSessionAsync().WaitAsync(TimeSpan.FromSeconds(30));
            await running;
            Assert.False(window.GameOpenForTest());
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLinkRoomPageReplacesTheShelvesAndYieldsToTheOtherPages()
    {
        await Session.Dispatch(() =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-linkroom-window-").FullName;
            var window = new MainWindow(Path.Combine(dir, "library"), _ => { });
            window.Show();
            Assert.Null(window.LinkRoomPage);

            window.ToggleLinkRoom();
            Assert.NotNull(window.LinkRoomPage);
            Assert.Equal(AppPage.LinkRoom, window.CurrentPage);
            Assert.False(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);
            Assert.Contains("needs two", window.LinkRoomPage!.NoteText);

            window.ToggleVault(); // opening the Vault closes the Link Room first
            Assert.False(window.FindControl<StackPanel>("LinkRoomPanel")!.IsVisible);
            window.ToggleLinkRoom(); // and opening the Link Room closes the Vault
            Assert.Null(window.VaultPage);
            Assert.True(window.FindControl<StackPanel>("LinkRoomPanel")!.IsVisible);
            window.ToggleLinkRoom();
            Assert.Equal(AppPage.Home, window.CurrentPage); // V200-14 step 2.7: closing it lands on Home (the Tools page is gone)
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLinkRoomReopensOnTheLastPairAndPickAnotherEmptiesBothPickers()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var all = new LibraryImporter(library).ReadManifest().Select(e => e with { Generation = 1 }).ToList();
            var games = LinkRoom.Candidates(all); // the order the pickers use
            var remembered = new LinkPairMemory(games[1].LibraryFileName, games[0].LibraryFileName, true);
            LinkRoomView NewView(LinkPairMemory? memory) => new(library, all, (_, _, _) => throw new InvalidOperationException("must not start"),
                _ => false, null, null, null, Gen1, recall: () => memory, remember: (_, _, _) => { });

            var fresh = NewView(null);
            Assert.Equal("", fresh.LastTimeText);
            Assert.False(fresh.PickAnotherVisible);

            var view = NewView(remembered);
            Assert.Equal((1, 0), (view.FirstIndex, view.SecondIndex));
            Assert.Equal($"Last time: {games[1].Title} and {games[0].Title}.", view.LastTimeText);
            Assert.True(view.PickAnotherVisible);
            Assert.True(view.CanStart);

            // Choosing another game by hand ends "Last time" (V116-5 S3).
            view.SecondIndex = games.Count > 2 ? 2 : -1;
            Assert.False(view.PickAnotherVisible);
            Assert.Equal("", view.LastTimeText);

            view = NewView(remembered);
            Assert.True(view.PickAnotherVisible);
            view.PickAnother();
            Assert.Equal((-1, -1), (view.FirstIndex, view.SecondIndex));
            Assert.False(view.CanStart);
            Assert.False(view.PickAnotherVisible);
            Assert.Equal("", view.LastTimeText);

            // A remembered game that left the library falls back to the page's first-time pair without a crash.
            var gone = NewView(new LinkPairMemory("Gone.gb", games[0].LibraryFileName, false));
            Assert.Equal("", gone.LastTimeText);
            Assert.Equal(LinkRoom.DefaultPair(games, library), (gone.FirstIndex, gone.SecondIndex));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task StartingTheLinkRemembersTheFileNamesAndTheBattleFlag()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, blue) = Scratch();
            var all = new LibraryImporter(library).ReadManifest().Select(e => e with { Generation = 1 }).ToList();
            var games = LinkRoom.Candidates(all); // the order the pickers use
            var saved = new List<(string A, string B, bool Battle)>();
            var view = new LinkRoomView(library, all, (_, _, _) => new FakeLinkProcess(red, blue), _ => false, null, null, null, Gen1,
                recall: () => null, remember: (a, b, battle) => saved.Add((a, b, battle)));
            view.PickGames(1, 0);

            await view.StartAsync();

            var (a, b, battle) = Assert.Single(saved);
            Assert.Equal((games[1].LibraryFileName, games[0].LibraryFileName), (a, b));
            Assert.False(battle);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>Task V118-4: DS games join the pickers only with the DS trade switch on; a DS pair trades but never battles.</summary>
    [Fact]
    public async Task DsGamesAreListedOnlyWithTheSwitchOnAndTradeButNeverBattle()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            LibraryEntry Ds(string title, int generation)
            {
                var file = title.Replace(' ', '_') + ".nds";
                File.WriteAllBytes(Path.Combine(library, file), [0]);
                File.WriteAllBytes(LibrarySavePaths.BatterySavePath(Path.Combine(library, file)), [0]);
                return new(GameSystem.NintendoDS, title, "", "USA", generation, file, "", DateTimeOffset.UnixEpoch, file);
            }

            var games = new[] { Ds("PLATINUM A", 4), Ds("PLATINUM B", 4), Ds("WHITE", 5) };
            LinkRoomView NewView(bool on) => new(library, games, (_, _, _) => throw new InvalidOperationException("must not start"),
                _ => false, null, null, null, Gen1, dsOn: () => on);

            Assert.Empty(NewView(false).GameNames);
            var view = NewView(true);
            Assert.Equal(["PLATINUM A", "PLATINUM B", "WHITE"], view.GameNames);

            view.PickGames(0, 1);
            Assert.True(view.CanStart);
            Assert.Contains("Union Room", view.NoteText);
            Assert.Contains(view.VisibleStepLines, l => l.Contains("Two windows open"));
            Assert.DoesNotContain(view.VisibleStepLines, l => l.Contains("Cable Club"));

            view.PickMode(LinkMode.Battle);
            Assert.False(view.CanStart);
            Assert.Equal(LinkRoom.DsBattleRefusal, view.NoteText);

            view.PickMode(LinkMode.Trade);
            view.PickGames(0, 2);
            Assert.False(view.CanStart);
            Assert.Equal(LinkRoute.DsGenerationRefusal, view.NoteText);

            // Couch mode does not seat anyone for a DS pair, and the page says so instead of staying silent.
            var couch = new LinkRoomView(library, games, (_, _, _) => throw new InvalidOperationException("must not start"),
                _ => false, null, null, null, Gen1, () => true, _ => { }, () => 2, dsOn: () => true);
            couch.PickGames(0, 1);
            Assert.Contains("does not apply to DS trades", couch.CouchText);
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of LinkRoomViewTests that other test classes also use (imported with using static).</summary>
internal static class LinkRoomViewSupport
{
    /// <summary>The fake link player: when asked, or when waited on, it swaps Red's Pidgey for Blue's Squirtle and ends.</summary>
    internal sealed class FakeLinkProcess(string redRom, string blueRom, int exitCode = 0) : ILinkProcess
    {
        public bool HasExited { get; private set; }

        public int ExitCode => exitCode;

        public bool WaitForExit(TimeSpan timeout)
        {
            if (!HasExited)
            {
                var red = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 17088 };
                red.SetPartySlotAtIndex(Mon(red, 4, 12, 10, 45), 0);
                red.SetPartySlotAtIndex(Gift(red, 7, 5, "BLUE", 4242), 1);
                red.SetBoxSlotAtIndex(Mon(red, 25, 7, 84, 45), 0, 0);
                File.WriteAllBytes(LibrarySavePaths.BatterySavePath(redRom), red.Write().ToArray());
                var blue = new SAV1(LanguageID.English, GameVersion.RD) { OT = "BLUE", TID16 = 4242 };
                blue.SetPartySlotAtIndex(Gift(blue, 16, 8, "RED", 17088), 0);
                File.WriteAllBytes(LibrarySavePaths.BatterySavePath(blueRom), blue.Write().ToArray());
                HasExited = true;
            }

            return true;
        }

        public bool RequestClose() => WaitForExit(TimeSpan.Zero);

        public void Kill() => HasExited = true;

        public void Dispose()
        {
        }
    }

    internal static PKM Gift(SaveFile sav, ushort species, byte level, string ot, int tid)
    {
        var pk = Mon(sav, species, level, 33);
        pk.OriginalTrainerName = ot;
        pk.TID16 = (ushort)tid;
        return pk;
    }

    internal static LinkRoomView NewLinkView(string library, Func<LinkGame, LinkGame, LinkPlan, ILinkProcess> start,
        Func<string, bool>? running = null, Func<bool>? syncing = null, Func<bool>? vaultMoving = null) =>
        new(library, [.. new LibraryImporter(library).ReadManifest().Select(e => e with { Generation = 1 })], start, running ?? (_ => false), syncing, vaultMoving, null, Gen1);

    /// <summary>A link player that ends at once without touching either save (a battle).</summary>
    internal sealed class FakeBattleProcess : ILinkProcess
    {
        public bool HasExited => true;

        public int ExitCode => 0;

        public bool WaitForExit(TimeSpan timeout) => true;

        public bool RequestClose() => true;

        public void Kill()
        {
        }

        public void Dispose()
        {
        }
    }

    internal static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(100);
        }
    }
}
