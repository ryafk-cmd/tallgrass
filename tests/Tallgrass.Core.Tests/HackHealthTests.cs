using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V126-1: the hack health check reads the header, save type, clock chip and base game, and the boot check judges a
/// Player run. Sample games are built in memory; the real-hack tests skip when the owner's hacks are not on this machine.</summary>
public class HackHealthTests
{
    private static byte[] Gba(string code = "BPEE", int size = 0x100000, string? marker = "FLASH1M_V103", bool rtc = false)
    {
        var rom = new byte[size];
        rom[3] = 0xEA;
        Encoding.ASCII.GetBytes("POKEMON EMER").CopyTo(rom, 0xA0);
        Encoding.ASCII.GetBytes(code).CopyTo(rom, 0xAC);
        rom[0xB2] = 0x96;
        FixGba(rom);
        var at = 0x2000;
        if (marker is not null)
        {
            Encoding.ASCII.GetBytes(marker).CopyTo(rom, at);
            at += 0x100;
        }

        if (rtc)
        {
            Encoding.ASCII.GetBytes("SIIRTC_V001").CopyTo(rom, at);
        }

        return rom;
    }

    private static void FixGba(byte[] rom)
    {
        var sum = 0x19;
        for (var i = 0xA0; i <= 0xBC; i++)
        {
            sum += rom[i];
        }

        rom[0xBD] = (byte)(-sum & 0xFF);
    }

    private static byte[] Gb(byte type = 0x10, byte sizeCode = 0, byte ramCode = 3, string title = "POKEMON_GLDAAUE")
    {
        var rom = new byte[32 * 1024 << sizeCode];
        new byte[] { 0xCE, 0xED, 0x66, 0x66 }.CopyTo(rom, 0x104);
        Encoding.ASCII.GetBytes(title).CopyTo(rom, 0x134);
        rom[0x143] = 0x80;
        rom[0x147] = type;
        rom[0x148] = sizeCode;
        rom[0x149] = ramCode;
        FixGb(rom);
        return rom;
    }

    private static void FixGb(byte[] rom)
    {
        var x = 0;
        for (var i = 0x134; i <= 0x14C; i++)
        {
            x = x - rom[i] - 1;
        }

        rom[0x14D] = (byte)x;
    }

    private static HackHealthReport Check(byte[] rom, string name, long? save = null) => HackHealth.Check(rom, name, HackCatalogue.Empty, save);

    private static HealthFinding Of(HackHealthReport r, string check) => r.Findings.First(f => f.Check == check);

    [Fact]
    public void AGoodGbaHackLooksFine()
    {
        var r = Check(Gba(), "hack.gba");
        Assert.Equal(HealthLevel.Ok, Of(r, "Header").Level);
        Assert.Equal(HealthLevel.Ok, Of(r, "Save").Level);
        Assert.Contains("128 KB flash", Of(r, "Save").Text);
        Assert.Equal(HealthLevel.Ok, Of(r, "Clock").Level);
        Assert.Equal(HealthLevel.Note, Of(r, "Base").Level);
        Assert.Contains("Emerald", Of(r, "Base").Text);
        Assert.Equal(HealthLevel.Note, r.Worst);
        Assert.Equal("Looks fine, with notes", r.Verdict);
    }

    [Fact]
    public void GbaHeaderProblemsAreNamed()
    {
        var bad = Gba();
        bad[0xBD] ^= 0xFF;
        Assert.Contains("should be", Of(Check(bad, "h.gba"), "Header").Text);
        Assert.Equal(HealthLevel.Warning, Of(Check(bad, "h.gba"), "Header").Level);

        var odd = Gba(size: 0x180000);
        Assert.Contains("power of two", Of(Check(odd, "h.gba"), "Header").Text);

        var huge = Gba(size: 33 * 1024 * 1024);
        Assert.Equal(HealthLevel.Problem, Of(Check(huge, "h.gba"), "Header").Level);
        Assert.Equal(HealthLevel.Problem, Check(huge, "h.gba").Worst);
    }

    [Theory]
    [InlineData("SRAM_V113", "32 KB")]
    [InlineData("SRAM_F_V102", "32 KB")]
    [InlineData("FLASH_V126", "64 KB flash")]
    [InlineData("FLASH512_V131", "64 KB flash")]
    [InlineData("FLASH1M_V103", "128 KB flash")]
    [InlineData("EEPROM_V124", "EEPROM")]
    public void GbaSaveTypeComesFromTheSaveLibraryString(string marker, string expected)
    {
        Assert.Contains(expected, Of(Check(Gba(marker: marker), "h.gba"), "Save").Text);
    }

    [Fact]
    public void GbaWithNoSaveMarkerOrTwoKindsIsWarned()
    {
        Assert.Equal(HealthLevel.Warning, Of(Check(Gba(marker: null), "h.gba"), "Save").Level);
        var two = Gba(marker: "SRAM_V113");
        Encoding.ASCII.GetBytes("FLASH1M_V103").CopyTo(two, 0x5000);
        Assert.Contains("more than one", Of(Check(two, "h.gba"), "Save").Text);
    }

    [Fact]
    public void AnExistingSaveOfTheWrongSizeIsFlagged()
    {
        var rom = Gba(marker: "FLASH1M_V103");
        Assert.DoesNotContain(Check(rom, "h.gba", 131072).Findings, f => f.Level == HealthLevel.Warning);
        Assert.Contains(Check(rom, "h.gba", 32768).Findings, f => f.Check == "Save" && f.Level == HealthLevel.Warning);
    }

    [Fact]
    public void GbaClockChipIsNoted()
    {
        var r = Check(Gba(rtc: true), "h.gba");
        Assert.Equal(HealthLevel.Note, Of(r, "Clock").Level);
        Assert.Contains("clock", Of(r, "Clock").Text);
    }

    [Fact]
    public void GoodGbcHackWithClockLooksFine()
    {
        var r = Check(Gb(), "hack.gbc", 32768);
        Assert.Equal(HealthLevel.Ok, Of(r, "Header").Level);
        Assert.Contains("32 KB", Of(r, "Save").Text);
        Assert.Equal(HealthLevel.Note, Of(r, "Clock").Level);
        Assert.Contains("Gold", Of(r, "Base").Text);
        Assert.DoesNotContain(r.Findings, f => f.Level >= HealthLevel.Warning);
    }

    [Fact]
    public void GbSaveAndClockRulesFollowTheCartridgeType()
    {
        // battery but no memory
        Assert.Equal(HealthLevel.Warning, Of(Check(Gb(type: 0x03, ramCode: 0), "h.gbc"), "Save").Level);
        // memory but no battery
        Assert.Contains("lost when you quit", Of(Check(Gb(type: 0x02, ramCode: 3), "h.gbc"), "Save").Text);
        // no clock for a plain MBC5 battery cartridge
        Assert.Equal(HealthLevel.Ok, Of(Check(Gb(type: 0x1B), "h.gbc"), "Clock").Level);
        // wrong size of existing save
        Assert.Contains(Check(Gb(type: 0x1B), "h.gbc", 1000).Findings, f => f.Check == "Save" && f.Level == HealthLevel.Warning);
    }

    [Fact]
    public void GbHeaderChecksumAndSizeAreChecked()
    {
        var bad = Gb();
        bad[0x14D] ^= 0xFF;
        Assert.Contains("should be", Of(Check(bad, "h.gbc"), "Header").Text);

        var cut = Gb(sizeCode: 1);
        Array.Resize(ref cut, 32 * 1024);
        var r = Check(cut, "h.gbc");
        Assert.Equal(HealthLevel.Problem, Of(r, "Header").Level);
        Assert.Contains("missing", Of(r, "Header").Text);

        var padded = Gb(sizeCode: 0);
        Array.Resize(ref padded, 64 * 1024);
        Assert.Equal(HealthLevel.Note, Of(Check(padded, "h.gbc"), "Header").Level);
    }

    [Fact]
    public void UnknownAndDsFilesAreNeverCalledFine()
    {
        var junk = Check(new byte[0x400], "x.gba");
        Assert.Equal(HealthLevel.Problem, junk.Worst);

        var nds = new byte[0x200];
        nds[0x15C] = 0x56;
        nds[0x15D] = 0xCF;
        var r = Check(nds, "x.nds");
        Assert.Equal(GameSystem.NintendoDS, r.System);
        Assert.Contains("not checked", Of(r, "Header").Text);
    }

    [Fact]
    public void BaseGameUsesTheCatalogueByFinishedHackChecksum()
    {
        var rom = Gba();
        var sha1 = RomHashes.Sha1Hex(rom);
        var json = "[{\"id\":\"test-hack\",\"name\":\"Pokémon Test Hack\",\"version\":\"1.0\",\"author\":\"Me\",\"system\":\"GBA\",\"patchFormat\":\"bps\",\"patchSha1\":\"" + new string('a', 40)
            + "\",\"baseGame\":{\"name\":\"Pokemon - Emerald Version (USA, Europe)\",\"crc32\":\"1F1C08FB\",\"sha1\":\"" + new string('b', 40) + "\"},\"targetSha1\":\"" + sha1 + "\"}]";
        var cat = HackCatalogue.Parse(json);
        var r = HackHealth.Check(rom, "h.gba", cat);
        Assert.Equal(HealthLevel.Ok, Of(r, "Base").Level);
        Assert.Contains("built on Pokémon Emerald", Of(r, "Base").Text);
    }

    [Fact]
    public void ReportTextListsEveryFinding()
    {
        var text = Check(Gba(), "h.gba").ToText();
        Assert.Contains("Looks fine, with notes", text);
        Assert.Contains("Header:", text);
        Assert.Contains("Save:", text);
        Assert.Contains("Clock:", text);
        Assert.Contains("Base:", text);
    }

    [Fact]
    public void AdviceOnlyNothingIsWrittenBesideTheGame()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hh-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "h.gba");
            File.WriteAllBytes(path, Gba());
            var before = File.ReadAllBytes(path);
            _ = HackHealth.CheckFile(path, HackCatalogue.Empty);
            Assert.Equal(["h.gba"], Directory.GetFileSystemEntries(dir).Select(Path.GetFileName));
            Assert.Equal(before, File.ReadAllBytes(path));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void CheckFileReadsTheFirstRomInsideAZipAndTheSaveBesideIt()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hh-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var zip = Path.Combine(dir, "h.zip");
            using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
            using (var s = z.CreateEntry("h.gba").Open())
            {
                s.Write(Gba());
            }

            File.WriteAllBytes(Path.Combine(dir, "h.sav"), new byte[32768]);
            var r = HackHealth.CheckFile(zip, HackCatalogue.Empty);
            Assert.Equal(GameSystem.GameBoyAdvance, r.System);
            Assert.Contains(r.Findings, f => f.Check == "Save" && f.Level == HealthLevel.Warning);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void RealHacksAreHealthyWhenPresent()
    {
        var folder = FindFolder();
        if (folder is null)
        {
            return;
        }

        foreach (var path in Directory.GetFiles(folder).Where(p => p.EndsWith(".gba", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".gbc", StringComparison.OrdinalIgnoreCase)))
        {
            var r = HackHealth.CheckFile(path, HackCatalogue.Empty);
            Assert.True(r.Worst < HealthLevel.Problem, Path.GetFileName(path) + "\n" + r.ToText());
            Assert.Contains(r.Findings, f => f.Check == "Save");
        }
    }

    private static string? FindFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "test-games", "rom-hacks", "hacks");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    // ---- boot check ----

    private static string Report(string a, string b) => $"snap boot1 @ frame 1800: core frame hash {a}; window 1x1\nsnap boot2 @ frame 3600: core frame hash {b}; window 1x1\n";

    [Fact]
    public void BootJudgesTheFrameFingerprints()
    {
        Assert.Equal(HealthLevel.Ok, HackBootCheck.Judge(new(0, Report("AA", "BB"), false), 60).Level);
        Assert.Equal(HealthLevel.Note, HackBootCheck.Judge(new(0, Report("AA", "AA"), false), 60).Level);
        Assert.Equal(HealthLevel.Warning, HackBootCheck.Judge(new(0, null, false), 60).Level);
        Assert.Equal(HealthLevel.Problem, HackBootCheck.Judge(new(2, null, false, "no core"), 60).Level);
        Assert.Contains("no core", HackBootCheck.Judge(new(2, null, false, "no core"), 60).Text);
        Assert.Equal(HealthLevel.Problem, HackBootCheck.Judge(new(-1, null, true), 60).Level);
    }

    [Fact]
    public void BootScriptHasTwoSnapsOverTheDuration()
    {
        Assert.Equal("wait:1800,snap:boot1,wait:1800,snap:boot2,", HackBootCheck.ScriptFor(TimeSpan.FromSeconds(60)));
    }

    [Fact]
    public void BootPlaysOnlyAScratchCopyAndCleansUp()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hb-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var rom = Path.Combine(dir, "h.gba");
            File.WriteAllBytes(rom, Gba());
            var player = Path.Combine(dir, "Player.exe");
            File.WriteAllText(player, "x");
            var scratchRoot = Path.Combine(dir, "scratch");
            BootRequest? seen = null;
            string? playedCopy = null;
            var found = HackBootCheck.Run(rom, player, TimeSpan.FromSeconds(60), req =>
            {
                seen = req;
                playedCopy = req.Arguments[1];
                Assert.True(File.Exists(playedCopy));
                Assert.NotEqual(rom, playedCopy);
                Assert.Equal("--play", req.Arguments[0]);
                Assert.Contains("--script", req.Arguments);
                Assert.Equal("wait:1800,snap:boot1,wait:1800,snap:boot2,", File.ReadAllText(req.Arguments[req.Arguments.ToList().IndexOf("--script") + 1]));
                File.WriteAllText(playedCopy + ".sav", "the player wrote a save here"); // the Player does this beside the game it plays
                return new BootRunResult(0, Report("AA", "BB"), false);
            }, scratchRoot);

            Assert.NotNull(seen);
            Assert.Equal(HealthLevel.Ok, Assert.Single(found).Level);
            Assert.False(File.Exists(playedCopy), "the scratch copy is removed afterwards");
            Assert.Equal("Player.exe|h.gba|scratch", string.Join("|", Directory.GetFileSystemEntries(dir).Select(e => Path.GetFileName(e)).Order(StringComparer.Ordinal)));
            Assert.False(File.Exists(Path.Combine(dir, "h.sav")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void BootHandsTheCancelTokenToTheRunnerSoClosingTheWindowCanStopThePlayer()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hb-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var rom = Path.Combine(dir, "h.gba");
            File.WriteAllBytes(rom, Gba());
            var player = Path.Combine(dir, "Player.exe");
            File.WriteAllText(player, "x");
            using var cts = new CancellationTokenSource();
            CancellationToken seen = default;
            HackBootCheck.Run(rom, player, null, req =>
            {
                seen = req.Cancel;
                return new BootRunResult(-1, null, false, "The test was stopped.");
            }, Path.Combine(dir, "s"), cts.Token);
            cts.Cancel();
            Assert.True(seen.IsCancellationRequested, "the runner got the caller's token");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void BootSkipsWhenThePlayerIsMissingOrFailsToStart()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hb-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var rom = Path.Combine(dir, "h.gba");
            File.WriteAllBytes(rom, Gba());
            Assert.Equal(HealthLevel.Note, Assert.Single(HackBootCheck.Run(rom, Path.Combine(dir, "none.exe"))).Level);
            var player = Path.Combine(dir, "Player.exe");
            File.WriteAllText(player, "x");
            var r = HackBootCheck.Run(rom, player, null, _ => throw new InvalidOperationException("boom"), Path.Combine(dir, "s"));
            Assert.Contains("boom", Assert.Single(r).Text);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
