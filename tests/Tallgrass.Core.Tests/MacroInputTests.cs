using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V126-5b: macro text, its rules and the frame-by-frame runner.</summary>
public sealed class MacroInputTests
{
    [Theory]
    [InlineData(49, true)]
    [InlineData(100, true)]
    [InlineData(53, false)]
    [InlineData(4, false)]
    public void BackslashKeysRunTheMacro(int scancode, bool runs) =>
        Assert.Equal(runs, PlayerShortcuts.RunsMacro(scancode));

    private static MacroPlan Plan(string text, GameSystem system = GameSystem.GameBoyAdvance)
    {
        var (plan, error) = MacroRules.Parse(text, system);
        Assert.Null(error);
        return Assert.IsType<MacroPlan>(plan);
    }

    private static string Run(MacroInput macro, int frames, bool allowed = true, params JoypadButton[] held)
    {
        var text = new System.Text.StringBuilder();
        var set = new HashSet<JoypadButton>(held);
        for (var i = 0; i < frames; i++)
        {
            var sent = macro.Step(set, allowed);
            text.Append(sent.Count == 0 ? '.' : sent.Contains(JoypadButton.A) ? 'A' : sent.Contains(JoypadButton.Down) ? 'D' : sent.Contains(JoypadButton.B) ? 'B' : '?');
        }

        return text.ToString();
    }

    [Fact]
    public void EmptyTextIsNoMacroAndNoError()
    {
        Assert.Equal((null, null), MacroRules.Parse("", GameSystem.GameBoyAdvance));
        Assert.Equal((null, null), MacroRules.Parse("   ", GameSystem.GameBoyAdvance));
        Assert.Equal((null, null), MacroRules.Parse(null, GameSystem.GameBoyAdvance));
    }

    [Fact]
    public void StepsTakeButtonsFramesAndWaits()
    {
        var plan = Plan("A:2 wait:3, Down+A Start:10 -:1");
        Assert.Equal(5, plan.Steps.Count);
        Assert.Equal([JoypadButton.A], plan.Steps[0].Buttons);
        Assert.Equal(2, plan.Steps[0].Frames);
        Assert.Empty(plan.Steps[1].Buttons);
        Assert.Equal(3, plan.Steps[1].Frames);
        Assert.Equal(2, plan.Steps[2].Buttons.Count);
        Assert.Equal(MacroRules.DefaultFrames, plan.Steps[2].Frames);
        Assert.Equal(10, plan.Steps[3].Frames);
        Assert.Empty(plan.Steps[4].Buttons);
        Assert.Equal(2 + 3 + 4 + 10 + 1, plan.TotalFrames);
    }

    [Theory]
    [InlineData("Q:4")]
    [InlineData("A:0")]
    [InlineData("A:x")]
    [InlineData("A:-3")]
    [InlineData("A+:4")]
    [InlineData("A:1801")]
    [InlineData("A:900 A:901")]
    public void ABadStepGivesASentenceNotAPlan(string text)
    {
        var (plan, error) = MacroRules.Parse(text, GameSystem.GameBoyAdvance);
        Assert.Null(plan);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void AButtonTheSystemLacksIsRefused()
    {
        Assert.NotNull(MacroRules.Parse("L", GameSystem.GameBoyAdvance).Plan);
        Assert.Null(MacroRules.Parse("L", GameSystem.GameBoy).Plan);
        Assert.Null(MacroRules.Parse("X", GameSystem.GameBoyAdvance).Plan);
        Assert.NotNull(MacroRules.Parse("X", GameSystem.NintendoDS).Plan);
        Assert.Null(MacroRules.Parse("ZL", GameSystem.NintendoDS).Plan);
        Assert.NotNull(MacroRules.Parse("ZL", GameSystem.Nintendo3DS).Plan);
    }

    [Fact]
    public void TooManyStepsOrTooLongTextIsRefused()
    {
        Assert.Null(MacroRules.Parse(string.Join(' ', Enumerable.Repeat("A:1", MacroRules.MaxSteps + 1)), GameSystem.GameBoyAdvance).Plan);
        Assert.NotNull(MacroRules.Parse(string.Join(' ', Enumerable.Repeat("A:1", MacroRules.MaxSteps)), GameSystem.GameBoyAdvance).Plan);
        Assert.Null(MacroRules.Parse(new string('A', MacroRules.MaxTextLength + 1), GameSystem.GameBoyAdvance).Plan);
    }

    [Fact]
    public void NothingIsSentUntilTheKeyIsPressed()
    {
        var macro = new MacroInput(Plan("A:2"));
        Assert.Equal("....", Run(macro, 4));
        Assert.False(macro.Running);
    }

    [Fact]
    public void ItRunsEachStepForItsFramesThenStops()
    {
        var macro = new MacroInput(Plan("A:2 wait:1 Down:2 B:1"));
        macro.Toggle();
        Assert.True(macro.Running);
        Assert.Equal("AA.DDB...", Run(macro, 9));
        Assert.False(macro.Running);
        Assert.Equal(1, macro.Starts);
    }

    [Fact]
    public void ThePressedKeyIsPressedAgainToStop()
    {
        var macro = new MacroInput(Plan("A:5"));
        macro.Toggle();
        Assert.Equal("AA", Run(macro, 2));
        macro.Toggle();
        Assert.False(macro.Running);
        Assert.Equal("...", Run(macro, 3));
        macro.Toggle();
        Assert.Equal("AAAAA.", Run(macro, 6));
        Assert.Equal(2, macro.Starts);
    }

    [Fact]
    public void ButtonsHeldByHandStillPassThroughWhileItRuns()
    {
        var macro = new MacroInput(Plan("wait:2 A:1"));
        macro.Toggle();
        Assert.Equal("BBA", Run(macro, 3, true, JoypadButton.B));
        macro.Toggle();
        var sent = macro.Step(new HashSet<JoypadButton> { JoypadButton.B }, true);
        Assert.Contains(JoypadButton.B, sent);
    }

    [Fact]
    public void ANuzlockeOrChallengeStopsItAndPassesTheHeldSetThrough()
    {
        var macro = new MacroInput(Plan("A:10"));
        macro.Toggle();
        Assert.Equal("AA", Run(macro, 2));
        Assert.Equal("...", Run(macro, 3, allowed: false));
        Assert.False(macro.Running);
        Assert.Equal("BBB", Run(new MacroInput(Plan("A:10")), 3, false, JoypadButton.B));
        Assert.Equal("...", Run(macro, 3));
    }

    [Fact]
    public void ResetStopsARunningMacro()
    {
        var macro = new MacroInput(Plan("A:10"));
        macro.Toggle();
        macro.Reset();
        Assert.False(macro.Running);
        Assert.Equal("..", Run(macro, 2));
    }

    [Fact]
    public void ItSharesTheTurboRulesForRulesRuns()
    {
        Assert.True(MacroRules.Allowed(false, false));
        Assert.False(MacroRules.Allowed(true, false));
        Assert.False(MacroRules.Allowed(false, true));
    }

    [Fact]
    public void TheGameSettingsKeepTheMacroTextAndNothingWhenEmpty()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-macro-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var rom = Path.Combine(root, "game.gba");
            File.WriteAllBytes(rom, [1, 2, 3]);
            var store = new GameSettingsStore(root);
            Assert.Null(store.Read(rom).MacroText);
            store.SaveMacro(rom, "A:4 wait:10");
            Assert.Equal("A:4 wait:10", store.Read(rom).MacroText);
            store.SaveTurbo(rom, TurboChoice.A, true);
            Assert.Equal("A:4 wait:10", store.Read(rom).MacroText);
            store.SaveMacro(rom, "  ");
            Assert.Null(store.Read(rom).MacroText);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
