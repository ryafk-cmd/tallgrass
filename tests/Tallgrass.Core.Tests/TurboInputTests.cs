using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V126-5: auto-fire, hold to run and the rules that switch them off.</summary>
public class TurboInputTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-turbo-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static HashSet<JoypadButton> Held(params JoypadButton[] buttons) => [.. buttons];

    private static string Frames(TurboInput turbo, IReadOnlySet<JoypadButton> held, JoypadButton watch, int count, bool allowed = true) =>
        string.Concat(Enumerable.Range(0, count).Select(_ => turbo.Step(held, allowed).Contains(watch) ? '#' : '.'));

    [Fact]
    public void HeldAFiresOnTheFirstFrameThenAlternates()
    {
        var turbo = new TurboInput(TurboChoice.A, holdToRun: false);
        Assert.Equal("##..##..##", Frames(turbo, Held(JoypadButton.A), JoypadButton.A, 10));
    }

    [Fact]
    public void ReleasingStartsTheNextPressOnFromTheFirstFrame()
    {
        var turbo = new TurboInput(TurboChoice.A, holdToRun: false);
        Assert.Equal("##.", Frames(turbo, Held(JoypadButton.A), JoypadButton.A, 3));
        Assert.Equal(".", Frames(turbo, Held(), JoypadButton.A, 1));
        Assert.Equal("##", Frames(turbo, Held(JoypadButton.A), JoypadButton.A, 2));
    }

    [Fact]
    public void OnlyTheChosenButtonsFire()
    {
        var turbo = new TurboInput(TurboChoice.B, holdToRun: false);
        Assert.Equal("####", Frames(turbo, Held(JoypadButton.A), JoypadButton.A, 4));
        Assert.Equal("##..", Frames(turbo, Held(JoypadButton.B), JoypadButton.B, 4));
        var both = new TurboInput(TurboChoice.AAndB, holdToRun: false);
        Assert.Equal("##..", Frames(both, Held(JoypadButton.A, JoypadButton.B), JoypadButton.A, 4));
        Assert.Equal("##..", Frames(both, Held(JoypadButton.A, JoypadButton.B), JoypadButton.B, 4));
    }

    [Fact]
    public void OtherButtonsPassThroughUntouched()
    {
        var turbo = new TurboInput(TurboChoice.AAndB, holdToRun: false);
        Assert.Equal(Held(JoypadButton.Start, JoypadButton.Up), turbo.Step(Held(JoypadButton.Start, JoypadButton.Up), allowed: true));
    }

    [Fact]
    public void HoldToRunAddsBAfterTheDelayAndLetsGoWithTheDirection()
    {
        var turbo = new TurboInput(TurboChoice.Off, holdToRun: true);
        var line = Frames(turbo, Held(JoypadButton.Left), JoypadButton.B, TurboInput.RunDelayFrames + 3);
        Assert.Equal(new string('.', TurboInput.RunDelayFrames) + "###", line);
        Assert.Equal(".", Frames(turbo, Held(), JoypadButton.B, 1));
        Assert.Equal(".", Frames(turbo, Held(JoypadButton.Left), JoypadButton.B, 1)); // the count started over
    }

    [Fact]
    public void ATapOnTheDirectionNeverRuns()
    {
        var turbo = new TurboInput(TurboChoice.Off, holdToRun: true);
        Assert.Equal("..", Frames(turbo, Held(JoypadButton.Down), JoypadButton.B, 2));
        Assert.Equal(".", Frames(turbo, Held(), JoypadButton.B, 1));
        Assert.Equal("..", Frames(turbo, Held(JoypadButton.Up), JoypadButton.B, 2));
    }

    [Fact]
    public void ANuzlockeOrChallengePassesEverythingThroughAndStartsTheCountOver()
    {
        var turbo = new TurboInput(TurboChoice.A, holdToRun: true);
        Assert.Equal("####", Frames(turbo, Held(JoypadButton.A), JoypadButton.A, 4, allowed: false));
        Assert.Equal(new string('.', 20), Frames(turbo, Held(JoypadButton.Right), JoypadButton.B, 20, allowed: false));
        Assert.Equal("##..", Frames(turbo, Held(JoypadButton.A), JoypadButton.A, 4)); // back on: starts from a fresh press
        Assert.False(TurboRules.Allowed(nuzlockeActive: true, challengeActive: false));
        Assert.False(TurboRules.Allowed(nuzlockeActive: false, challengeActive: true));
        Assert.True(TurboRules.Allowed(nuzlockeActive: false, challengeActive: false));
    }

    [Fact]
    public void OffDoesNothingAndResetStartsOver()
    {
        var off = new TurboInput(TurboChoice.Off, holdToRun: false);
        Assert.False(off.Enabled);
        Assert.Equal("####", Frames(off, Held(JoypadButton.A), JoypadButton.A, 4));
        var turbo = new TurboInput(TurboChoice.A, holdToRun: false);
        Assert.Equal("##.", Frames(turbo, Held(JoypadButton.A), JoypadButton.A, 3));
        turbo.Reset();
        Assert.Equal("##", Frames(turbo, Held(JoypadButton.A), JoypadButton.A, 2));
    }

    [Fact]
    public void HoldToRunIsOnlyOfferedWhereBRuns()
    {
        Assert.False(TurboRules.SupportsRun(GameSystem.GameBoy));
        Assert.False(TurboRules.SupportsRun(GameSystem.GameBoyColor));
        Assert.True(TurboRules.SupportsRun(GameSystem.GameBoyAdvance));
        Assert.True(TurboRules.SupportsRun(GameSystem.NintendoDS));
        Assert.True(TurboRules.SupportsRun(GameSystem.Nintendo3DS));
    }

    [Fact]
    public void ChoicesAreStoredPerGameAndOffWritesNothing()
    {
        var rom = Path.Combine(root, "game.gba");
        File.WriteAllBytes(rom, [0]);
        var store = new GameSettingsStore(root);
        Assert.Equal(TurboChoice.Off, store.Read(rom).TurboButtons);
        Assert.False(store.Read(rom).HoldToRun);
        store.SaveTurbo(rom, TurboChoice.AAndB, holdToRun: true);
        var read = store.Read(rom);
        Assert.Equal(TurboChoice.AAndB, read.TurboButtons);
        Assert.True(read.HoldToRun);
        store.SaveTurbo(rom, TurboChoice.Off, holdToRun: false);
        var text = File.ReadAllText(store.PathFor(rom));
        Assert.DoesNotContain("TurboButtons", text);
        Assert.DoesNotContain("HoldToRun", text);
    }

    [Fact]
    public void TurboIsAComfortFeatureOnTheGamePage()
    {
        var item = FeatureCatalogue.All.Single(f => f.Id == "turbo-input");
        Assert.Equal(FeatureKind.Comfort, item.Kind);
        Assert.Equal(FeatureHome.GamePage, item.Home);
    }
}
