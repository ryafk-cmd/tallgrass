using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowBreedingSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V148-4: the Collection > Box tidy page, opened from the Vault page's "Tidy boxes" button. Runs on the shared headless session (one
/// headless session). The save is a copy of the game-made Emerald fixture (git-ignored; the tests return early without it)
/// with its boxes emptied and five Pokémon scattered over boxes 1 and 2, written into a temp library.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowBoxTidyTests : HeadlessTestBase
{
    private static string BoxTidyFixture()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return Path.Combine(dir ?? "", "artifacts", "v14-1a", "emerald-base.sav");
    }

    /// <summary>The temp Emerald library with the scattered save next to the ROM, or null without the fixture.</summary>
    private static (string Library, string SavePath)? NewLibraryWithScatteredEmerald()
    {
        if (!File.Exists(BoxTidyFixture()))
        {
            return null;
        }

        var (library, rom) = NewLibraryWithEmerald(hack: false);
        var sav = new SAV3E(File.ReadAllBytes(BoxTidyFixture()));
        for (var b = 0; b < sav.BoxCount; b++)
        {
            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                sav.SetBoxSlotAtIndex(sav.BlankPKM, b, s);
            }
        }

        // Egg first in box 1, then Bulbasaur 30, Pikachu 12; Abra 5 and Zubat 30 in box 2.
        foreach (var (box, slot, species, level, egg) in new[] { (0, 0, (ushort)172, 5, true), (0, 2, (ushort)1, 30, false), (0, 5, (ushort)25, 12, false), (1, 0, (ushort)63, 5, false), (1, 3, (ushort)41, 30, false) })
        {
            var pk = sav.BlankPKM;
            pk.Species = species;
            pk.CurrentLevel = (byte)level;
            pk.PID = (uint)((species * 7919) + (box * 101) + slot + 1);
            pk.Language = (int)LanguageID.English;
            pk.IsEgg = egg;
            pk.RefreshChecksum();
            sav.SetBoxSlotAtIndex(pk, box, slot);
        }

        var savePath = LibrarySavePaths.BatterySavePath(rom);
        File.WriteAllBytes(savePath, sav.Write().ToArray());
        return (library, savePath);
    }

    private static Button? TidyBoxesButton(MainWindow window) =>
        window.VaultPage!.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "VaultTidyBoxesButton");

    [Fact]
    public async Task TheVaultOpensBoxTidyWhichPreviewsThenTidiesOnlyAfterConfirmAndUndoPutsTheSaveBack()
    {
        if (NewLibraryWithScatteredEmerald() is not { } made)
        {
            return;
        }

        var (library, savePath) = made;

        await Session.Dispatch(async () =>
        {
            var original = File.ReadAllBytes(savePath);
            new AppPrefsStore(library).Choose(PlayStyle.Comfortable, ""); // a Comfort feature; a fresh library defaults to Classic
            var window = new MainWindow(library, _ => { }) { _gameRunningOverride = () => false };
            window.Show();
            window.GoTo(AppPage.Vault);
            var button = TidyBoxesButton(window)!;
            Assert.True(button.IsEffectivelyVisible);
            Assert.True(window.VaultPage!.TidyBoxesEnabled);
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AppPage.BoxTidy, window.CurrentPage);

            // Dex order over all boxes: Bulbasaur, Pikachu, Zubat, Abra fill box 1 from slot 1, the egg follows; box 2 empties.
            var page = window.BoxTidyPage!;
            await page.Ready;
            Assert.Equal(["Pokémon Emerald Version"], page.Games);
            var p = page.Preview!;
            Assert.True(p.Ok, p.Message);
            Assert.Equal(5, p.Pokemon);
            Assert.Equal([0, 1], p.ChangedBoxes);
            Assert.Equal(2 * 2, page.GridsShown); // now and after, per box that changes
            Assert.Equal(15, page.BoxChoices.Count); // "All boxes" and Emerald's 14 box names
            Assert.Contains("Pokémon to sort", page.ResultTexts);
            Assert.True(page.CanTidy);
            Assert.False(page.CanUndo);
            Assert.Equal([(ushort)1, 25, 41, 63, 172], p.After!.Where(s => s.Box == 0 && s.Species != 0).OrderBy(s => s.Slot).Select(s => s.Species));
            Assert.True(p.After!.Single(s => s.Box == 0 && s.Slot == 4).IsEgg);

            // V174-RL minor 4: a free slot in the preview grids is a bare outline with an accessible name, as in the Vault.
            var empties = page.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("preview") && b.Classes.Contains("empty")).ToList();
            Assert.NotEmpty(empties);
            Assert.All(empties, b =>
            {
                Assert.Null(b.Child);
                Assert.Equal("Empty slot", Avalonia.Automation.AutomationProperties.GetName(b));
            });

            // One box only, by level: Zubat 30 before Abra 5, and box 1 is left as it is.
            page.Pick(0, BoxTidyOrder.Level, box: 1);
            await page.Pending;
            Assert.Equal([1], page.Preview!.ChangedBoxes);
            Assert.Equal([(ushort)41, 63], page.Preview.After!.Where(s => s.Box == 1 && s.Species != 0).OrderBy(s => s.Slot).Select(s => s.Species));

            // The preview and the question write nothing; the confirm then tidies all boxes by dex number.
            page.Pick(0, BoxTidyOrder.DexNumber);
            await page.Pending;
            Assert.Equal([("Tidy boxes", true)], page.ActionButtons);
            page.PressTidy();
            Assert.StartsWith("Sort ", page.ConfirmText, StringComparison.Ordinal);
            Assert.Contains("backs the save up first", page.ConfirmText, StringComparison.Ordinal);
            Assert.Empty(page.ActionButtons); // V149-1: "Yes, tidy" is the only primary while the question shows
            Assert.Equal(original, File.ReadAllBytes(savePath));
            page.PressConfirm();
            await page.Pending;
            Assert.True(page.CanUndo, page.Status);
            Assert.NotEqual(original, File.ReadAllBytes(savePath));
            Assert.Equal(0, page.Preview!.Moved); // already tidy now
            Assert.False(page.CanTidy);
            Assert.Equal([("Undo tidy", true)], page.ActionButtons); // V149-1: no disabled Tidy boxes beside it
            var tidied = new SAV3E(File.ReadAllBytes(savePath));
            Assert.Equal([(ushort)1, 25, 41, 63, 172], Enumerable.Range(0, 5).Select(i => tidied.GetBoxSlotAtIndex(0, i).Species));

            // Undo puts the exact bytes back and the page offers the tidy again.
            page.PressUndo();
            await page.Pending;
            Assert.Equal(original, File.ReadAllBytes(savePath));
            Assert.False(page.CanUndo);
            Assert.True(page.CanTidy);
            Assert.Equal([("Tidy boxes", true)], page.ActionButtons);

            window.GoTo(AppPage.Pokemon);
            Assert.Empty(window.FindControl<StackPanel>("BoxTidyPanel")!.Children); // left behind, not kept alive
            window.Close();

            // Classic: V200-6 (plans/V200-5.md row 37) merged box-tidy into the Vault, always on, so the button and the page are there too.
            new AppPrefsStore(library).Choose(PlayStyle.Classic, "");
            var classic = new MainWindow(library, _ => { });
            classic.Show();
            classic.GoTo(AppPage.Vault);
            Assert.NotNull(classic.VaultPage);
            Assert.True(TidyBoxesButton(classic)!.IsEffectivelyVisible);
            classic.GoTo(AppPage.BoxTidy);
            Assert.Equal(AppPage.BoxTidy, classic.CurrentPage);
            classic.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task BoxTidyWithNoGen3To5SaveSaysSoAndOffersNothing()
    {
        await Session.Dispatch(async () =>
        {
            var view = new BoxTidyView(NewLibraryWithOneRedGame(), []);
            await view.Ready;
            Assert.Empty(view.Games);
            Assert.False(view.CanTidy);
            Assert.Contains(view.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "No Gen 3 to 5 save yet");
            return 0;
        }, CancellationToken.None);
    }

    private static readonly string[] BoxTidyPictureStates = ["1-preview", "2-confirm", "3-done", "4-vault", "5-none"];

    /// <summary>V148-4 pictures (when TALLGRASS_PICS names a folder): the preview, the question, after the tidy, the Vault button and no
    /// save, Dark and Light at 1100 and 1280.</summary>
    [Fact]
    public async Task BoxTidyPicturesAreSavedForTheReview()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder) || NewLibraryWithScatteredEmerald() is not { } made)
        {
            return;
        }

        var (library, savePath) = made;

        Directory.CreateDirectory(folder);
        await Session.Dispatch(async () =>
        {
            var original = File.ReadAllBytes(savePath);
            var empty = NewLibraryWithOneRedGame();
            var sprites = EmeraldSprites(library);
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                foreach (var lib in new[] { library, empty })
                {
                    new AppPrefsStore(lib).Save(AppPrefs.For(PlayStyle.Comfortable, "1.48.0") with { Theme = theme });
                }

                foreach (var (width, height) in new[] { (1100, 900), (1280, 900) })
                {
                    var tag = $"{theme.ToString().ToLowerInvariant()}-{width}";
                    foreach (var name in BoxTidyPictureStates)
                    {
                        File.WriteAllBytes(savePath, original);
                        var window = new MainWindow(name == "5-none" ? empty : library, _ => { })
                        {
                            Width = width, Height = height, BreedingSprites = sprites, _gameRunningOverride = () => false,
                        };
                        window.FreezeClockForTest("9:41 AM");
                        window.Show();
                        window.GoTo(name == "4-vault" ? AppPage.Vault : AppPage.BoxTidy);
                        if (window.BoxTidyPage is { } page && name != "4-vault")
                        {
                            await page.Ready;
                            if (name is "2-confirm" or "3-done")
                            {
                                page.PressTidy();
                            }

                            if (name == "3-done")
                            {
                                page.PressConfirm();
                                await page.Pending;
                            }
                        }

                        if (sprites is not null)
                        {
                            await sprites.Idle();
                        }

                        SaveQaFrame(window, Path.Combine(folder, $"{name}-{tag}.png"));
                        window.Close();
                    }
                }
            }

            File.WriteAllBytes(savePath, original);
            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }
}
