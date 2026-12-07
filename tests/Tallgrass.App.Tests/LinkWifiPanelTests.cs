using System.Net;
using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.TvViewSupport;
using static Tallgrass.App.Tests.LinkWifiPanelSupport;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.LinkRoomViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V122-6: the Link Room over home Wi-Fi (comfort, experimental), against a fake Player that prints the
/// <c>wire: ...</c> status lines the real one does. No socket is opened: the handshake runs in the Player.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class LinkWifiPanelTests : HeadlessTestBase
{
    [Fact]
    public async Task HostingShowsTheCodeAndAddressThenLinksThenEndsWithTheSaveLine()
    {
        await Session.Dispatch(() =>
        {
            var (library, games) = WifiScratch();
            var process = new FakeWireProcess();
            var starts = new List<IReadOnlyList<string>>();
            var panel = NewWifiPanel(library, games, process, starts);
            Assert.True(panel.HostEnabled);

            panel.Host();

            var args = Assert.Single(starts);
            Assert.Equal("--wire-host", args[0]);
            Assert.Equal("192.168.1.5", args[args.ToList().IndexOf("--bind") + 1]);
            Assert.Equal(["ABCDEFGH"], process.Codes); // on stdin, never on the command line
            Assert.DoesNotContain("ABCDEFGH", args);
            Assert.Equal("ABCD-EFGH", panel.CodeText);
            Assert.True(panel.CancelShown);
            Assert.False(panel.HostEnabled);

            process.Print("wire: waiting 192.168.1.5 7071");
            Assert.Equal("192.168.1.5:7071", panel.AddressText);
            Assert.StartsWith("Waiting for the other PC", panel.StatusText, StringComparison.Ordinal);

            process.Print("wire: connected 192.168.1.7");
            Assert.Equal("", panel.CodeText); // the code plate goes once a PC joined
            Assert.False(panel.CancelShown);
            Assert.True(panel.EndShown);
            Assert.Contains("Linked with 192.168.1.7", panel.StatusText, StringComparison.Ordinal);

            process.Print("wire: lost The other PC stopped answering.");
            Assert.True(panel.LostShown);
            Assert.True(panel.EndShown);
            Assert.Equal("", panel.StatusText);

            process.Exit(0);
            Assert.Equal(LinkWireState.Ended, panel.State);
            Assert.False(panel.LostShown);
            Assert.False(panel.EndShown);
            Assert.Contains("saved", panel.StatusText, StringComparison.Ordinal);
            Assert.True(panel.HostEnabled);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task JoinRefusesABadAddressAPublicAddressAndABadCodeBeforeAnythingStarts()
    {
        await Session.Dispatch(() =>
        {
            var (library, games) = WifiScratch();
            var process = new FakeWireProcess();
            var starts = new List<IReadOnlyList<string>>();
            var panel = NewWifiPanel(library, games, process, starts);
            panel.ShowJoin(true);
            Assert.False(panel.JoinEnabled); // nothing typed yet

            panel.SetJoin("my friend's PC", "ABCD-EFGH");
            panel.Join();
            Assert.Contains("address and port", panel.ProblemText, StringComparison.Ordinal);

            panel.SetJoin("8.8.8.8:7071", "ABCD-EFGH");
            panel.Join();
            Assert.Contains("home-network address", panel.ProblemText, StringComparison.Ordinal);

            panel.SetJoin("192.168.1.5:7071", "ABCD");
            Assert.False(panel.JoinEnabled);
            panel.Join();
            Assert.Contains("8 letters and digits", panel.ProblemText, StringComparison.Ordinal);
            Assert.Empty(starts);

            panel.SetJoin(" 192.168.1.5:7071 ", "abcd efgh");
            Assert.True(panel.JoinEnabled);
            panel.Join();
            var args = Assert.Single(starts).ToList();
            Assert.Equal("--wire-join", args[0]);
            Assert.Equal("192.168.1.5", args[args.IndexOf("--host") + 1]);
            Assert.Equal("7071", args[args.IndexOf("--port") + 1]);
            Assert.Equal(["ABCDEFGH"], process.Codes);
            Assert.Equal("", panel.ProblemText);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ARefusedHandshakeShowsThePlayersLineAndAllowsAnotherTry()
    {
        await Session.Dispatch(() =>
        {
            var (library, games) = WifiScratch();
            var process = new FakeWireProcess();
            var panel = NewWifiPanel(library, games, process);
            panel.Host();

            process.Print("wire: refused BadCode The other PC typed a different code.");
            process.Exit(2);

            Assert.Equal(LinkWireState.Refused, panel.State);
            Assert.Equal("The other PC typed a different code.", panel.ProblemText);
            Assert.False(panel.Active);
            Assert.True(panel.HostEnabled);
            Assert.False(panel.EndShown);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task APcWithNoHomeNetworkCannotHostAndOnlyGameBoyAdvanceGamesAreOffered()
    {
        await Session.Dispatch(() =>
        {
            var (library, games) = WifiScratch();
            var starts = new List<IReadOnlyList<string>>();
            var offline = NewWifiPanel(library, games, new FakeWireProcess(), starts, onLan: false);
            offline.Host();
            Assert.Contains("not on a home network", offline.ProblemText, StringComparison.Ordinal);
            Assert.Empty(starts);

            var (gbOnly, gb) = WifiScratch(withGba: false);
            var none = NewWifiPanel(gbOnly, gb, new FakeWireProcess(), starts);
            Assert.False(none.HostEnabled); // a Game Boy game cannot link over Wi-Fi yet
            none.Host();
            Assert.Empty(starts);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheWifiSwitchIsComfortOnlyAndSwapsTheCablePageForThePanel()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = WifiScratch();
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.ToggleLinkRoom();
            Assert.False(classic.LinkRoomPage!.WifiOffered);
            classic.Close();

            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var comfort = new MainWindow(library, _ => { });
            comfort.Show();
            comfort.ToggleLinkRoom();
            var view = comfort.LinkRoomPage!;
            Assert.True(view.WifiOffered);
            Assert.False(view.WifiShown);

            view.ShowWifi(true);
            Assert.True(view.WifiShown);
            view.ShowWifi(false);
            Assert.False(view.WifiShown);
            comfort.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClosingTheMainWindowDuringAWifiSessionClosesTheGameWindowFirst()
    {
        await Session.Dispatch(async () =>
        {
            var (library, games) = WifiScratch();
            var process = new FakeWireProcess();
            var panel = NewWifiPanel(library, games, process, sync: false); // the end runs off the UI thread: post for real
            var view = new LinkRoomView(library, games, (_, _, _) => throw new InvalidOperationException("no cable session"), _ => false,
                null, null, null, Gen1, wifi: panel);
            view.ShowWifi(true);
            panel.Host();
            process.Print("wire: connected 192.168.1.7");
            Assert.True(view.Running);

            var window = new MainWindow(library, _ => { });
            window.Show();
            window.AttachLinkRoomForTest(view);
            var closed = false;
            window.Closed += (_, _) => closed = true;

            window.Close(); // cancelled: the game window must close and save first
            Assert.False(closed);
            await WaitUntil(() => closed);

            Assert.True(process.Closed); // asked to close, not killed
            Assert.False(view.Running);
            return 0; // a value makes this Dispatch<Task<int>>: awaited (a plain async lambda binds to Dispatch(Action))
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of LinkWifiPanelTests that other test classes also use (imported with using static).</summary>
internal static class LinkWifiPanelSupport
{
    internal sealed class FakeWireProcess : ILinkWireProcess
    {
        public event Action<string>? Line;

        public event Action? Exited;

        public bool HasExited { get; private set; }

        public int ExitCode { get; private set; }

        public List<string> Codes { get; } = [];

        public bool Closed { get; private set; }

        public void SendCode(string code) => Codes.Add(code);

        public bool RequestClose()
        {
            Closed = true;
            Exit(0);
            return true;
        }

        public void Kill() => Exit(-1);

        public void Print(string line) => Line?.Invoke(line);

        public void Exit(int code)
        {
            HasExited = true;
            ExitCode = code;
            Exited?.Invoke();
        }

        public void Dispose()
        {
        }
    }

    /// <summary>A library holding one Game Boy Advance game with a save (and a Game Boy one the Wi-Fi panel must not list).</summary>
    internal static (string Library, IReadOnlyList<LibraryEntry> Games) WifiScratch(bool withGba = true)
    {
        var library = Directory.CreateTempSubdirectory("tallgrass-wifi-").FullName;
        var games = new List<LibraryEntry> { TvGame(GameSystem.GameBoy, "Pokemon Red") };
        if (withGba)
        {
            games.Add(TvGame(GameSystem.GameBoyAdvance, "Pokemon Emerald"));
        }

        foreach (var game in games)
        {
            var rom = Path.Combine(library, game.LibraryFileName);
            File.WriteAllText(rom, "ROM");
            File.WriteAllText(LibrarySavePaths.BatterySavePath(rom), "SAVE");
        }

        return (library, games);
    }

    internal static LinkWifiPanel NewWifiPanel(string library, IReadOnlyList<LibraryEntry> games, FakeWireProcess process,
        List<IReadOnlyList<string>>? starts = null, bool onLan = true, bool sync = true) =>
        new(library, games, args =>
            {
                starts?.Add(args);
                return process;
            }, _ => false, () => onLan ? IPAddress.Parse("192.168.1.5") : null, () => "ABCDEFGH", sync ? a => a() : null);
}
