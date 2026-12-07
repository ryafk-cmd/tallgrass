using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V118-3: the DS local wireless route (two game windows, one melonDS core each with Tallgrass's loopback slot), the
/// Gen 4 / Gen 5 refusal, the pair process the session sees, and the trade summary on Gen 4 saves.</summary>
public class DsLinkTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-ds-link-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>A fake game window: runs until closed or killed.</summary>
    private sealed class FakeWindow : ILinkProcess
    {
        public bool HasExited { get; private set; }

        public int ExitCode { get; private set; }

        public bool NoWindow { get; init; }

        public int CloseRequests { get; private set; }

        public bool Killed { get; private set; }

        public bool Disposed { get; private set; }

        public void Exit(int code)
        {
            HasExited = true;
            ExitCode = code;
        }

        public bool WaitForExit(TimeSpan timeout) => HasExited;

        public bool RequestClose()
        {
            CloseRequests++;
            if (NoWindow)
            {
                return false;
            }

            Exit(0);
            return true;
        }

        public void Kill()
        {
            Killed = true;
            Exit(-1);
        }

        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void TwoDsGamesRouteToLocalWirelessOnMelonDs()
    {
        var plan = LinkRoute.For(GameSystem.NintendoDS, GameSystem.NintendoDS);

        Assert.Equal(LinkKind.DsLocalWireless, plan.Kind);
        Assert.Equal(SystemCores.MelonDsFileName, plan.CoreFileName); // V200-27 review fix 2: links stay legacy until the Manager's yes
        Assert.Null(plan.Refusal);
        Assert.False(CouchAssignment.Supports(LinkKind.DsLocalWireless)); // two windows, each on its own input
    }

    [Theory]
    [InlineData(GameSystem.Nintendo3DS, GameSystem.Nintendo3DS)]
    [InlineData(GameSystem.NintendoDS, GameSystem.Nintendo3DS)]
    [InlineData(GameSystem.NintendoDS, GameSystem.GameBoyAdvance)]
    [InlineData(GameSystem.GameBoy, GameSystem.NintendoDS)]
    public void A3dsGameOrAMixedPairIsStillRefused(GameSystem a, GameSystem b)
    {
        var plan = LinkRoute.For(a, b);

        Assert.Equal(LinkKind.None, plan.Kind);
        Assert.NotNull(plan.Refusal);
    }

    [Theory]
    [InlineData(4, 4, true)]
    [InlineData(5, 5, true)]
    [InlineData(4, 5, false)]
    [InlineData(5, 4, false)]
    [InlineData(0, 5, true)] // an unknown generation is not refused here; the game itself says no
    public void AGen4AndAGen5DsGameAreRefusedTogether(int genA, int genB, bool links)
    {
        var plan = LinkRoute.For(new LinkGame("a.nds", GameSystem.NintendoDS, genA), new LinkGame("b.nds", GameSystem.NintendoDS, genB));

        Assert.Equal(links ? LinkKind.DsLocalWireless : LinkKind.None, plan.Kind);
        Assert.Equal(links ? null : LinkRoute.DsGenerationRefusal, plan.Refusal);
    }

    [Fact]
    public void EachSideGetsItsRelayRoleAndOnlySideOneASecondMac()
    {
        // V200-27 (B8): on melonDS DS side A hosts the pipe as client 0, side B joins as client 1 with a second fixed MAC
        Assert.Empty(LinkRoute.DsRelaySideOptions(0));
        Assert.Equal(new Dictionary<string, string> { ["melonds_mac_address_mode"] = "00:09:BF:11:22:34" }, LinkRoute.DsRelaySideOptions(1));
        Assert.NotEqual(MelonDsDsCoreOptions.Variables["melonds_mac_address_mode"], LinkRoute.DsRelaySideOptions(1)["melonds_mac_address_mode"]);
        Assert.Throws<ArgumentOutOfRangeException>(() => LinkRoute.DsRelaySideOptions(2));
        var pipe = DsLinkRelay.PipeName("tests", Guid.Empty);
        var game = new LinkGame(@"C:\lib\Platinum.zip", GameSystem.NintendoDS, 4);
        Assert.Equal(["--play", game.RomPath, "--ds-core", "melondsds", "--ds-link", "a", "--ds-link-pipe", pipe, "--script", "s-a.txt"],
            LinkSession.DsPlayerArguments(game, 0, ["--script", "s-{side}.txt"], pipe));
        Assert.Equal(["--play", game.RomPath, "--ds-core", "melondsds", "--core-option", "melonds_mac_address_mode=00:09:BF:11:22:34", "--ds-link", "b", "--ds-link-pipe", pipe],
            LinkSession.DsPlayerArguments(game, 1, null, pipe));
    }

    [Fact]
    public void FallbackUsesLegacyCoreAndSlotOptions()
    {
        // challenge blocker 1 and review fix 2: the trade passed (logs/V200-27-B8-trade-try2.txt) but B9's startup memory and
        // pacing stop rules tripped, so links stay on the legacy core until the Manager says yes; the relay stays reachable
        // (TALLGRASS_DS_LINK=relay, checks only)
        Assert.False(LinkRoute.DsLinkOnNewCore);
        Assert.False(LinkRoute.DsLinkUsesRelay(null));
        Assert.True(LinkRoute.DsLinkUsesRelay("relay"));
        Assert.False(LinkRoute.DsLinkUsesRelay("legacy"));
        Assert.Equal(SystemCores.MelonDsFileName, LinkRoute.DsLinkCoreFileName(false));
        Assert.Equal(SystemCores.MelonDsDsFileName, LinkRoute.DsLinkCoreFileName(true));
        var game = new LinkGame(@"C:\lib\Platinum.zip", GameSystem.NintendoDS, 4);
        Assert.Equal(["--play", game.RomPath, "--ds-core", "legacy", "--core-option", "melonds_tallgrass_mp_slot=0"], LinkSession.DsPlayerArguments(game, 0));
        Assert.DoesNotContain("--ds-link", LinkSession.DsPlayerArguments(game, 1));
        Assert.Equal(new Dictionary<string, string> { ["melonds_tallgrass_mp_slot"] = "0" }, LinkRoute.DsSideOptions(0));
        Assert.Equal(new Dictionary<string, string> { ["melonds_tallgrass_mp_slot"] = "1", ["melonds_randomize_mac_address"] = "enabled" }, LinkRoute.DsSideOptions(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => LinkRoute.DsSideOptions(2));
    }

    [Fact]
    public void EachWindowPlaysItsGameWithItsSideOptionsAndFillsTheSideToken()
    {
        var a = new LinkGame(@"C:\lib\Platinum.zip", GameSystem.NintendoDS, 4);
        var b = new LinkGame(@"C:\lib\Pearl.nds", GameSystem.NintendoDS, 4);
        string[] extra = ["--script", "tools/v118-3-{side}.txt", "--show-errors"];

        Assert.Equal(["--play", a.RomPath, "--ds-core", "legacy", "--core-option", "melonds_tallgrass_mp_slot=0", "--script", "tools/v118-3-a.txt", "--show-errors"],
            LinkSession.DsPlayerArguments(a, 0, extra));
        Assert.Equal(["--play", b.RomPath, "--ds-core", "legacy", "--core-option", "melonds_tallgrass_mp_slot=1", "--core-option", "melonds_randomize_mac_address=enabled",
            "--script", "tools/v118-3-b.txt", "--show-errors"], LinkSession.DsPlayerArguments(b, 1, extra));
    }

    [Fact]
    public void SideBStartsInALaterSecondThanSideA()
    {
        // melonDS seeds rand with time(NULL): same-second windows never saw each other (V118-3 runs 1-2)
        Assert.True(LinkSession.DsSecondWindowDelay > TimeSpan.FromSeconds(2));
        Assert.True(LinkSession.DsSecondWindowDelay < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void ThePairHasExitedOnlyWhenBothWindowsHave()
    {
        var (a, b) = (new FakeWindow(), new FakeWindow());
        using var pair = new DsPairProcess(a, b);

        Assert.False(pair.WaitForExit(TimeSpan.Zero));
        a.Exit(0);
        Assert.False(pair.HasExited);
        Assert.False(pair.WaitForExit(TimeSpan.FromMilliseconds(50)));
        Assert.Equal(0, b.CloseRequests); // a normal close of one window leaves the other playing
        b.Exit(0);
        Assert.True(pair.WaitForExit(TimeSpan.Zero));
        Assert.Equal(0, pair.ExitCode);
    }

    [Fact]
    public void AWindowThatStopsOnAnErrorClosesItsPartnerAndGivesTheExitCode()
    {
        var (a, b) = (new FakeWindow(), new FakeWindow());
        using var pair = new DsPairProcess(a, b);

        b.Exit(3);
        Assert.True(pair.WaitForExit(TimeSpan.FromSeconds(1)));
        Assert.Equal(1, a.CloseRequests);
        Assert.False(a.Killed);
        Assert.Equal(3, pair.ExitCode);
    }

    [Fact]
    public void APartnerWithNoWindowIsKilledAndCloseKillAndDisposeReachBoth()
    {
        var (a, b) = (new FakeWindow { NoWindow = true }, new FakeWindow());
        var pair = new DsPairProcess(a, b);

        Assert.False(pair.RequestClose()); // A could not be asked: the session kills both
        Assert.True(b.HasExited);
        pair.Kill();
        pair.Dispose();
        Assert.True(a.Killed && a.Disposed && b.Disposed);

        var (c, d) = (new FakeWindow { NoWindow = true }, new FakeWindow());
        using var orphaned = new DsPairProcess(c, d);
        d.Exit(1);
        Assert.True(orphaned.WaitForExit(TimeSpan.FromSeconds(1)));
        Assert.True(c.Killed);
    }

    [Fact]
    public void ADsSessionBacksUpBothSavesAndStartsOnePairProcess()
    {
        var a = new LinkGame(VaultTests.Import(root, "DS PLATINUM"), GameSystem.NintendoDS, 4);
        var b = new LinkGame(VaultTests.Import(root, "DS PEARL"), GameSystem.NintendoDS, 4);
        File.WriteAllText(a.SavePath, "SAVE a");
        File.WriteAllText(b.SavePath, "SAVE b");
        var (wa, wb) = (new FakeWindow(), new FakeWindow());
        LinkPlan? started = null;
        var session = new LinkSession(a, b, (x, y, plan) =>
        {
            foreach (var g in new[] { x, y })
            {
                Assert.Single(new SaveHistory(LibrarySavePaths.HistoryFolder(g.RomPath)).ListVersions());
            }

            started = plan;
            return new DsPairProcess(wa, wb);
        }, isRunning: _ => false, saveReadable: p => File.Exists(p) && File.ReadAllText(p).StartsWith("SAVE", StringComparison.Ordinal));

        Assert.Null(session.Start());
        Assert.Equal(LinkKind.DsLocalWireless, started!.Kind);
        var result = session.Stop(TimeSpan.FromSeconds(1));
        Assert.Equal(LinkOutcome.Finished, result.Outcome);
        Assert.Equal(1, wa.CloseRequests);
        Assert.Equal(1, wb.CloseRequests);
        Assert.All(result.Saves, s => Assert.NotNull(s.BackupFileName));
    }

    [Fact]
    public void AGen4AndGen5SessionIsRefusedBeforeAnythingIsWritten()
    {
        var a = new LinkGame(VaultTests.Import(root, "DS PLATINUM"), GameSystem.NintendoDS, 4);
        var b = new LinkGame(VaultTests.Import(root, "DS WHITE"), GameSystem.NintendoDS, 5);
        var session = new LinkSession(a, b, (_, _, _) => throw new InvalidOperationException("must not start"), isRunning: _ => false);

        var result = session.Start();

        Assert.Equal(LinkOutcome.Refused, result!.Outcome);
        Assert.Equal(LinkRoute.DsGenerationRefusal, result.Message);
        Assert.False(Directory.Exists(LibrarySavePaths.HistoryFolder(a.RomPath)));
    }

    private static PK4 Mon(ushort species, string trainer, ushort id)
    {
        var pk = new PK4 { Species = species, CurrentLevel = 20, PID = 0x1234ABCD, Version = GameVersion.Pt, OriginalTrainerName = trainer, TID16 = id, Language = (int)LanguageID.English };
        pk.SetMoves([33]);
        pk.ClearNickname();
        pk.ResetPartyStats();
        return pk;
    }

    private static void WriteSave(string rom, PK4 held)
    {
        // A full 512 KB image: the parameterless SAV4Pt() buffer is too short for Write()'s checksum pass.
        var sav = new SAV4Pt(new byte[0x80000]);
        sav.SetBoxSlotAtIndex(held, 0, 0);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), sav.Write().ToArray());
    }

    [Fact]
    public void TheTradeSummaryReadsTwoGen4SavesWithLegality()
    {
        static SaveFile? Gen4(byte[] bytes) => new SAV4Pt(bytes);
        var platinum = VaultTests.Import(root, "DS PLATINUM");
        var pearl = VaultTests.Import(root, "DS PEARL");
        var (starly, shinx) = (Mon(396, "ALICE", 1111), Mon(403, "BOB", 2222));
        WriteSave(platinum, starly);
        WriteSave(pearl, shinx);
        var before = new[] { LinkRoom.Snapshot(platinum, Gen4), LinkRoom.Snapshot(pearl, Gen4) };

        // The trade: Alice's Starly goes to Pearl, Bob's Shinx comes to Platinum.
        WriteSave(platinum, shinx);
        WriteSave(pearl, starly);
        var result = new LinkSessionResult(LinkOutcome.Finished, "The link session ended normally; both games saved.",
            [new LinkSaveReport(platinum, "platinum-backup.sav", false, "intact"), new LinkSaveReport(pearl, "pearl-backup.sav", false, "intact")]);
        var trades = LinkRoom.Summarise(result, before, Gen4);
        var lines = LinkRoom.Lines(result, trades);

        Assert.Equal(["Starly Lv20"], trades[0].Sent.Select(m => m.Text));
        Assert.Equal(["Shinx Lv20"], trades[0].Received.Select(m => m.Text));
        Assert.Equal(["Shinx Lv20"], trades[1].Sent.Select(m => m.Text));
        Assert.Equal(["Starly Lv20"], trades[1].Received.Select(m => m.Text));
        Assert.Equal(["Shinx Lv20"], trades[0].Legality!.Select(l => l.Text));
        Assert.Empty(trades[0].Evolutions!);
        Assert.StartsWith("DS_PLATINUM: sent Starly Lv20; received Shinx Lv20. Backup: platinum-backup.sav.", lines[1]);
        Assert.Contains("Legality: Shinx Lv20", lines[1]);
    }
}
