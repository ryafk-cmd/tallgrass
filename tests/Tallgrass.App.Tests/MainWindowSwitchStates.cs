using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V125-5b: an ON switch shows a hover, a pressed and an outside focus look; the pictures go to artifacts/V125-5b/after.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowSwitchStatesTests : HeadlessTestBase
{
    private static Rect SwitchBounds(Visual v) => new(v.TranslatePoint(new Point(0, 0), TopLevel.GetTopLevel(v)!) ?? default, v.Bounds.Size);

    [Fact]
    [Trait("Suite", "QaVisual")]
    public async Task OnSwitchPicturesAreWrittenForTheDesignCheck()
    {
        var outDir = Directory.CreateDirectory(Path.Combine(QaBaseline.RepoRoot(), "artifacts", "V125-5b", "after")).FullName;
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var library = QaSampleLibrary(theme);
                var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 720 };
                window.Show();
                window.GoTo(AppPage.Settings);
                window.OpenSettingsSectionForTest("about");
                var check = window.FindControl<ToggleSwitch>("IntroCardsCheck")!;
                check.IsChecked = true;
                check.BringIntoView();
                var pseudo = (Avalonia.Controls.IPseudoClasses)check.Classes;
                var name = theme.ToString().ToLowerInvariant();
                SaveQaFrame(window, Path.Combine(outDir, $"rest-{name}.png"));
                pseudo.Set(":pointerover", true);
                SaveQaFrame(window, Path.Combine(outDir, $"hover-{name}.png"));
                pseudo.Set(":pointerover", false);
                pseudo.Set(":pressed", true);
                SaveQaFrame(window, Path.Combine(outDir, $"pressed-{name}.png"));
                pseudo.Set(":pressed", false);
                check.Focus(NavigationMethod.Tab);
                SaveQaFrame(window, Path.Combine(outDir, $"focus-{name}.png"));
                var own = SwitchBounds(check);
                File.WriteAllText(Path.Combine(outDir, $"bounds-{name}.txt"),
                    $"switch {own}\n" + string.Join("\n", check.GetVisualDescendants().OfType<Control>().Select(c => $"{c.GetType().Name}#{c.Name} {SwitchBounds(c)}")));
                window.Close();
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
