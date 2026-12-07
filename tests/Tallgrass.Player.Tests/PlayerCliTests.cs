using Tallgrass.Player;
using Xunit;

namespace Tallgrass.Player.Tests;

public sealed class PlayerCliTests
{
    [Theory]
    [InlineData("--golden-boot")]
    [InlineData("--soak")]
    [InlineData("--startup-check")]
    [InlineData("--debug-run")]
    [InlineData("--debug-run-file")]
    [InlineData("--live-compare")]
    [InlineData("--spike-a")]
    [InlineData("--spike-b")]
    [InlineData("--spike-c")]
    [InlineData("--spike-d")]
    [InlineData("--battery-save-check")]
    [InlineData("--save-state-check")]
    [InlineData("--pacing-bench")]
    public void IsUnattendedReturnsTrueForFirstArgumentMatchingUnattendedFlags(string flag)
    {
        Assert.True(Program.IsUnattended([flag]));
    }

    [Fact]
    public void PacingBenchDefaultsTo300SecondsAnd20WarmUp()
    {
        var a = Tallgrass.Player.Sdl.PacingBenchArgs.Parse(["--pacing-bench", "game.zip"]);
        Assert.Equal(new Tallgrass.Player.Sdl.PacingBenchArgs("game.zip", 300, 20, null), a);
    }

    [Fact]
    public void PacingBenchReadsEveryOption()
    {
        var a = Tallgrass.Player.Sdl.PacingBenchArgs.Parse(["--pacing-bench", "g.zip", "--warmup", "5", "--out", "o", "--seconds", "20.5", "--allow-test-games"]);
        Assert.Equal(new Tallgrass.Player.Sdl.PacingBenchArgs("g.zip", 20.5, 5, "o"), a);
        Assert.Equal(0, Tallgrass.Player.Sdl.PacingBenchArgs.Parse(["--pacing-bench", "g.zip", "--warmup", "0"]).WarmupSeconds);
    }

    [Theory]
    [InlineData("--pacing-bench")]
    [InlineData("--pacing-bench --seconds 20")]
    [InlineData("--pacing-bench g.zip --seconds")]
    [InlineData("--pacing-bench g.zip --seconds 0")]
    [InlineData("--pacing-bench g.zip --seconds abc")]
    [InlineData("--pacing-bench g.zip --warmup -1")]
    [InlineData("--pacing-bench g.zip --out")]
    public void PacingBenchRejectsBadArguments(string argLine)
    {
        var e = Assert.Throws<ArgumentException>(() => Tallgrass.Player.Sdl.PacingBenchArgs.Parse(argLine.Split(' ')));
        Assert.StartsWith(Tallgrass.Player.Sdl.PacingBenchArgs.Usage, e.Message);
    }

    [Fact]
    public void IsUnattendedReturnsTrueWhenScriptFlagIsPresentAnywhere()
    {
        Assert.True(Program.IsUnattended(["--rom", "game.gb", "--script", "actions.txt"]));
        Assert.True(Program.IsUnattended(["--script"]));
    }

    [Fact]
    public void IsUnattendedReturnsFalseForStandardInteractiveLaunch()
    {
        Assert.False(Program.IsUnattended(["--rom", "game.gb"]));
        Assert.False(Program.IsUnattended(["--play", "game.gb"]));
        Assert.False(Program.IsUnattended([]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("p.ips")]
    [InlineData("p.ips b.gb")]
    [InlineData("p.ips b.gb out.gb 0 extra")]
    public void HandleApplyPatchRejectsWrongArgumentCount(string argLine)
    {
        var args = ("--apply-patch " + argLine).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        using var err = new StringWriter();
        var code = Program.HandleApplyPatch(args, err);
        Assert.Equal(1, code);
        Assert.Contains("usage: --apply-patch <patch> <base> <out> [bsp-menu-answer]", err.ToString());
    }

    [Fact]
    public void HandleApplyPatchRejectsNonNumericMenuAnswer()
    {
        using var err = new StringWriter();
        var code = Program.HandleApplyPatch(["--apply-patch", "p.bsp", "base.gb", "out.gb", "not-a-number"], err);
        Assert.Equal(1, code);
        Assert.Contains("the menu answer must be a number", err.ToString());
    }

    [Fact]
    public void HandleApplyPatchReportsFileErrorForMissingPatch()
    {
        using var err = new StringWriter();
        var code = Program.HandleApplyPatch(["--apply-patch", "non-existent-patch.ips", "base.gb", "out.gb"], err);
        Assert.Equal(1, code);
        Assert.Contains("file error", err.ToString());
    }

    [Fact]
    public void LookFailOnlyWhenNamed()
    {
        // V200-25b check aid: --look-fail makes the first look texture count as failed, so the real fallback runs.
        Assert.False(Program.LookFail(["--play", "g.zip", "--scale", "3"]));
        Assert.True(Program.LookFail(["--play", "g.zip", "--look-fail"]));
    }

    [Fact]
    public void PlayArgsParsesAllOptions()
    {
        var opts = PlayArgs.Parse(
            [
                "--play", "emerald.zip",
                "--core", "mgba.dll",
                "--out", "out-dir",
                "--scale", "4",
                "--seconds", "12.5",
                "--script", "s.txt",
                "--script-gamepad",
                "--stereo", "Anaglyph",
                "--load-slot", "2",
                "--core-option", "a=1",
                "--core-option", "b=two",
                "--qos", "on",
                "--look-fail",
                "--ds-link", "a",
                "--ds-link-pipe", "pipe1",
            ],
            defaultRom: "fallback.zip",
            coreFor: _ => "default.dll",
            defaultOutDir: "default-out");

        Assert.Equal("emerald.zip", opts.RomPath);
        Assert.Equal("mgba.dll", opts.CorePath);
        Assert.Equal("out-dir", opts.OutDir);
        Assert.Equal(4, opts.Scale);
        Assert.Equal(12.5, opts.Seconds);
        Assert.Equal("s.txt", opts.ScriptPath);
        Assert.True(opts.ScriptViaGamepad);
        Assert.Equal("Anaglyph", opts.Stereo);
        Assert.Equal(2, opts.LoadSlot);
        Assert.Equal(["a=1", "b=two"], opts.CoreOptions);
        Assert.True(opts.Qos);
        Assert.True(opts.LookFail);
        Assert.Equal("a", opts.DsLink);
        Assert.Equal("pipe1", opts.DsLinkPipe);
        Assert.False(opts.Fullscreen);
    }

    [Fact]
    public void PlayArgsDefaultsFullscreenToFalse()
    {
        var opts = PlayArgs.Parse(["--play", "emerald.zip"]);
        Assert.False(opts.Fullscreen);
        Assert.False(Program.IsUnattended(["--play", "emerald.zip", "--fullscreen"]));
    }

    [Theory]
    [InlineData("--play emerald.zip --fullscreen")]
    [InlineData("--play emerald.zip --fullscreen --load-slot 1 --core-option a=1")]
    [InlineData("--play emerald.zip --scale 3 --load-slot 2 --fullscreen --core-option k=v")]
    [InlineData("--fullscreen --play emerald.zip")]
    [InlineData("--play --fullscreen")]
    public void PlayArgsParsesFullscreenInAnyPosition(string argLine)
    {
        var opts = PlayArgs.Parse(argLine.Split(' '), defaultRom: "default.zip");
        Assert.True(opts.Fullscreen);
    }

    [Fact]
    public void PlayArgsFullscreenWorksAlongsideOtherFlagsAndRequiresExactLowercase()
    {
        var withFlags = PlayArgs.Parse(
            ["--play", "platinum.zip", "--load-slot", "3", "--fullscreen", "--core-option", "melonds_randomize_mac_address=enabled", "--scale", "2"],
            defaultRom: "fallback.zip");

        Assert.Equal("platinum.zip", withFlags.RomPath);
        Assert.Equal(3, withFlags.LoadSlot);
        Assert.Equal(2, withFlags.Scale);
        Assert.Equal(["melonds_randomize_mac_address=enabled"], withFlags.CoreOptions);
        Assert.True(withFlags.Fullscreen);

        var wrongCase = PlayArgs.Parse(["--play", "platinum.zip", "--Fullscreen"]);
        Assert.False(wrongCase.Fullscreen);
    }

    [Theory]
    [InlineData("--play g.zip --scale bad")]
    [InlineData("--play g.zip --seconds nope")]
    [InlineData("--play g.zip --load-slot x")]
    [InlineData("--play g.zip --core-option missing_equals")]
    [InlineData("--play g.zip --core-option =emptykey")]
    public void PlayArgsRejectsMalformedArguments(string argLine)
    {
        Assert.Throws<ArgumentException>(() => PlayArgs.Parse(argLine.Split(' ')));
    }

    [Fact]
    public void TryParseExtraOptionsHandlesValidAndMalformedEntries()
    {
        var vars = new Dictionary<string, string>();
        Assert.True(Program.TryParseExtraOptions("a=1; b=two ;c=x=y", vars, out var err));
        Assert.Null(err);
        Assert.Equal("1", vars["a"]);
        Assert.Equal("two", vars["b"]);
        Assert.Equal("x=y", vars["c"]);

        Assert.False(Program.TryParseExtraOptions("missing_equals", vars, out var badErr));
        Assert.Contains("missing_equals", badErr);

        Assert.False(Program.TryParseExtraOptions("=novaluekey", vars, out var leadErr));
        Assert.Contains("=novaluekey", leadErr);
    }
}
