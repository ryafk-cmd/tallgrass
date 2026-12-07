using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-QA6 (C6, reduce motion): the setting exists in Settings > Display, is off by default, and when on every motion token
/// is zero, no control in any QA screen carries a transition with a duration, and pages change without a fade.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowReduceMotionTests : HeadlessTestBase
{
    /// <summary>Every transition on every element of the window, as (element type, property, duration).</summary>
    private static List<(string Element, string Property, TimeSpan Duration)> TransitionsOf(MainWindow window)
    {
        var found = new List<(string, string, TimeSpan)>();
        foreach (var element in window.GetSelfAndVisualDescendants().OfType<Visual>())
        {
            if (element.Transitions is not { } transitions)
            {
                continue;
            }

            foreach (var transition in transitions)
            {
                var duration = (TimeSpan)transition.GetType().GetProperty("Duration")!.GetValue(transition)!;
                found.Add((element.GetType().Name + "#" + (element as StyledElement)?.Name + " in " + string.Join(">", element.GetVisualAncestors().Take(4).Select(a => a.GetType().Name)), ((Avalonia.AvaloniaProperty?)transition.GetType().GetProperty("Property")?.GetValue(transition))?.Name ?? "?", duration));
            }
        }

        return found;
    }

    [Fact]
    public async Task ReduceMotionIsOffByDefaultAndZeroesEveryTransitionOnEveryScreen()
    {
        await Session.Dispatch(() =>
        {
            var pageFade = PageFade.Enabled;
            PageFade.Enabled = true;
            try
            {
                // Off (the default): the theme really animates, so the test below cannot pass because nothing ever moved.
                var offLibrary = QaSampleLibrary(ThemeChoice.Dark);
                Assert.False(new AppPrefsStore(offLibrary).Read().ReduceMotion);
                var offWindow = new MainWindow(offLibrary, _ => { });
                offWindow.Show();
                Assert.True(PageFade.IsOn);
                Assert.Contains(TransitionsOf(offWindow), t => t.Duration > TimeSpan.Zero);
                offWindow.Close();

                var library = QaSampleLibrary(ThemeChoice.Dark);
                new AppPrefsStore(library).Update(p => p with { ReduceMotion = true });
                var seen = 0;
                foreach (var (name, answered, open) in QaScreens)
                {
                    if (!answered)
                    {
                        continue;
                    }

                    var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 800 };
                    window.Show();
                    open(window);
                    Assert.False(PageFade.IsOn);
                    foreach (var key in Ui.MotionTokens)
                    {
                        Assert.True(window.TryFindResource(key, window.ActualThemeVariant, out var token), key);
                        Assert.Equal(TimeSpan.Zero, token);
                    }

                    var transitions = TransitionsOf(window);
                    seen += transitions.Count;
                    Assert.All(transitions, t => Assert.True(t.Duration == TimeSpan.Zero, $"{name}: {t.Element}.{t.Property} still takes {t.Duration}"));
                    window.Close();
                }

                Assert.True(seen > 0, "no transition was found on any screen, so the check proved nothing");
            }
            finally
            {
                PageFade.Enabled = pageFade;
                PageFade.ReduceMotion = false;
                Ui.ApplyReduceMotion(Avalonia.Application.Current!, false);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ReduceMotionCheckboxIsInSettingsDisplayAndSwitchesTheTokensLive()
    {
        await Session.Dispatch(() =>
        {
            try
            {
                var library = QaSampleLibrary(ThemeChoice.Dark);
                var store = new AppPrefsStore(library);
                var window = new MainWindow(library, _ => { });
                window.Show();
                window.GoTo(AppPage.Settings);
                window.OpenSettingsSectionForTest("display");
                Assert.Contains("reduce-motion", window.VisibleSettingIds);
                Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.All.Single(f => f.Id == "reduce-motion").Kind);

                var check = window.FindControl<ToggleSwitch>("ReduceMotionCheck")!;
                Assert.False(check.IsChecked);
                Assert.True(window.TryFindResource("TgMotionFast", window.ActualThemeVariant, out var normal));
                Assert.True((TimeSpan)normal! > TimeSpan.Zero);

                check.IsChecked = true;
                Assert.True(store.Read().ReduceMotion);
                Assert.True(window.TryFindResource("TgMotionFast", window.ActualThemeVariant, out var reduced));
                Assert.Equal(TimeSpan.Zero, reduced);

                // A play style or Reset to classic keeps it (a display setting like TV mode).
                store.ResetToClassic();
                Assert.True(store.Read().ReduceMotion);
                store.Choose(PlayStyle.Comfortable, "1.7.0");
                Assert.True(store.Read().ReduceMotion);

                check.IsChecked = false;
                Assert.False(store.Read().ReduceMotion);
                Assert.True(window.TryFindResource("TgMotionFast", window.ActualThemeVariant, out var back));
                Assert.Equal(normal, back);
                window.Close();
            }
            finally
            {
                PageFade.ReduceMotion = false;
                Ui.ApplyReduceMotion(Avalonia.Application.Current!, false);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
