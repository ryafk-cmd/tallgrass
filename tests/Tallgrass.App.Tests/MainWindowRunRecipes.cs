using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V122-3: the Tools > Run recipes page. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowRunRecipesTests : HeadlessTestBase
{
    [Fact]
    public async Task TheRunRecipesPageListsBuiltInsMakesEditsDuplicatesAndDeletesInTwoSteps()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            // V200-14 step 2.7: the Tools page is gone; a game page's Connect tab opens Run recipes (ContextualActionsTests).
            window.GoTo(AppPage.RunRecipes);
            Assert.Equal(AppPage.RunRecipes, window.CurrentPage);
            var page = window.RunRecipesPage!;
            Assert.Equal(["Classic", "Hardcore"], page.Names);
            Assert.Equal("Classic", page.Selected);
            Assert.DoesNotContain(page.Switches, s => s.IsEnabled); // a built-in cannot be edited

            page.AddNew();
            Assert.Equal("New recipe", page.Selected);
            Assert.False(page.StatusIsProblem);
            Assert.Equal(4, page.Switches.Count(s => s.IsEnabled));

            page.SetRule(2, true);
            Assert.True(new RunRecipeStore(library).Find("New recipe")!.Rules.LevelCaps);
            page.Rename("Level capped");
            Assert.Equal("Level capped", page.Selected);
            Assert.NotNull(new RunRecipeStore(library).Find("Level capped"));
            Assert.Null(new RunRecipeStore(library).Find("New recipe"));

            page.Duplicate();
            Assert.Equal("Level capped copy", page.Selected);
            Assert.True(new RunRecipeStore(library).Find("Level capped copy")!.Rules.LevelCaps);

            page.Rename("Classic"); // a name already in use is refused in one plain line, and nothing changes
            Assert.True(page.StatusIsProblem);
            Assert.NotNull(new RunRecipeStore(library).Find("Level capped copy"));

            page.Delete(); // first press only arms
            Assert.NotNull(new RunRecipeStore(library).Find("Level capped copy"));
            page.Delete();
            Assert.Null(new RunRecipeStore(library).Find("Level capped copy"));
            Assert.Equal("Classic", page.Selected);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheRunRecipesPageImportsExportsAndRefusesBadFilesInOnePlainLine()
    {
        await Session.Dispatch(async () =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var dir = Path.Combine(library, "recipe-files");
            Directory.CreateDirectory(dir);
            var good = Path.Combine(dir, "good.tgrecipe");
            var bad = Path.Combine(dir, "bad.tgrecipe");
            File.WriteAllText(bad, "this is not a recipe");
            string? next = null;
            string? exportTo = Path.Combine(dir, "out.tgrecipe");
            var window = new MainWindow(library, _ => { })
            {
                RunRecipeImportPicker = () => Task.FromResult(next),
                RunRecipeExportPicker = _ => Task.FromResult<string?>(exportTo),
            };
            window.Show();
            window.GoTo(AppPage.RunRecipes);
            var page = window.RunRecipesPage!;

            page.AddNew();
            page.SetRule(3, true);
            await page.ExportAsync();
            Assert.True(File.Exists(exportTo));
            Assert.False(page.StatusIsProblem);
            File.Copy(exportTo, good);

            next = bad;
            await page.ImportAsync();
            Assert.True(page.StatusIsProblem);
            Assert.DoesNotContain("Exception", page.Status);

            next = good; // "New recipe" is already in use, so it arrives under the next free name
            await page.ImportAsync();
            Assert.False(page.StatusIsProblem);
            Assert.Equal("New recipe 2", page.Selected);
            Assert.Contains("was already in use", page.Status);
            Assert.True(new RunRecipeStore(library).Find("New recipe 2")!.Rules.NoBattleItems);

            next = null; // cancelled picker changes nothing
            var before = page.Names.Count;
            await page.ImportAsync();
            Assert.Equal(before, page.Names.Count);
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task UsingARecipeForAGameWritesItsNextRunRecipeAndClassicPlayersSeeNoRunRecipesPage()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, "");
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.RunRecipes);
            var page = window.RunRecipesPage!;
            Assert.Equal([entry.Title], page.GameTitles);
            page.Select("Hardcore");
            Assert.Null(page.NextRecipeOf(0));
            page.UseFor(0);
            Assert.Equal("Hardcore", page.NextRecipeOf(0));
            Assert.Equal("Hardcore", new GameSettingsStore(library).Read(Path.Combine(library, entry.LibraryFileName)).NextRunRecipe);
            page.UseFor(0, use: false);
            Assert.Null(page.NextRecipeOf(0));
            window.Close();

            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.GoTo(AppPage.RunRecipes); // a stale link or quick jump lands on Home for a Classic player
            Assert.Equal(AppPage.Home, classic.CurrentPage);
            classic.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>Task V122-3 step 4: the Run recipes page drawn at the QA widths in both themes (list + own recipe, Use-picker open, only built-ins);
    /// pictures go to artifacts/V122-3/after for the rubric against the V122-1 mocks.</summary>
    [Fact]
    [Trait("Suite", "QaVisual")]
    public async Task TheRunRecipesPageIsDrawnInBothThemesAtBothWidths()
    {
        var outDir = Directory.CreateDirectory(Path.Combine(QaOutDir(), "..", "..", "artifacts", "V122-3", "after")).FullName;
        string[] states = ["empty", "own", "use"];
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                foreach (var (width, height) in new[] { (1500, 900), (1100, 720) })
                {
                    var tag = $"{width}-{theme.ToString().ToLowerInvariant()}";
                    foreach (var state in states)
                    {
                        var library = QaSampleLibrary(theme);
                        new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                        var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(AppPage.RunRecipes);
                        var page = window.RunRecipesPage!;
                        if (state != "empty")
                        {
                            page.AddNew();
                            page.Rename("Level capped");
                            page.SetRule(2, true);
                        }

                        if (state == "use")
                        {
                            Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(window).OfType<Button>().First(b => b.Name == "RunRecipeUse").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                        }

                        SaveQaFrame(window, Path.Combine(outDir, $"recipes-{state}-{tag}.png"));
                        window.Close();
                    }
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
