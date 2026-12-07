using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Avalonia.Headless;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V15-6: the Vault page against the Avalonia headless platform, on a scratch library of two fake Gen 1 games with
/// PKHeX-built saves (PKHeX's save detection wants a game-written save, so the view takes a loader in tests). Real dragging
/// is a hand-path check; the page's move path (click, then click the target) and the drag's own Drop use the same MoveTo. Part of
/// MainWindowTests because Avalonia's headless session is one per process (a second class's session breaks the first's).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class VaultViewTests : HeadlessTestBase
{
    [Fact]
    public async Task ThePageListsGamesWithSavesAndShowsThePartyAndBoxOfTheFirst()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var view = NewView(library);

            Assert.Equal(2, view.GameNames.Count);
            Assert.Contains("The Vault is empty.", view.VaultRows);
            view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));
            var slots = view.SlotLabels;
            Assert.Contains("Pikachu Lv7", slots);
            Assert.Equal(1, slots.Count(s => s == "Pikachu Lv7"));
            Assert.Contains("(empty)", slots);
        }, CancellationToken.None);
    }

    /// <summary>V200-19 LF4 G4: the Vault opens on the most recently played game whose save can be read (it opened on the first title, a
    /// blank Crystal save, with no slots); a save that cannot be read is one plain line.</summary>
    [Fact]
    public async Task TheVaultOpensOnTheNewestReadableSaveAndAnUnreadableOneIsOneLine()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            var (redSave, blueSave) = (LibrarySavePaths.BatterySavePath(red), LibrarySavePaths.BatterySavePath(blue));
            File.SetLastWriteTimeUtc(redSave, DateTime.UtcNow.AddDays(-2));
            File.SetLastWriteTimeUtc(blueSave, DateTime.UtcNow.AddDays(-1));
            Assert.Contains("BLUE", NewView(library).SelectedGameTitle, StringComparison.OrdinalIgnoreCase); // newest, not first by title

            File.WriteAllBytes(blueSave, Enumerable.Repeat((byte)0x5A, 64).ToArray()); // written (not blank), cannot be read, still the newest
            File.SetLastWriteTimeUtc(blueSave, DateTime.UtcNow.AddDays(-1));
            var blueEntry = new LibraryImporter(library).ReadManifest().Single(e => e.Title.Contains("BLUE", StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(LibraryCards.SavedAtOf(library, blueEntry)); // so the Vault passes over it for being unreadable, not for being blank
            // the loader turns the 64 bytes down, as PKHeX does a file it cannot recognise
            var view = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, bytes => bytes.Length == 64 ? null : Gen1(bytes));
            Assert.Contains("RED", view.SelectedGameTitle, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Pikachu Lv7", view.SlotLabels);
            view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("BLUE", StringComparison.OrdinalIgnoreCase)));
            var line = Assert.Single(view.GetLogicalDescendants().OfType<TextBlock>(), t => t.Name == "VaultUnreadable");
            Assert.Equal(VaultView.UnreadableLine, line.Text);
            Assert.Empty(view.SlotLabels);
        }, CancellationToken.None);
    }

    /// <summary>V200-19 LF B3 (look rules 10, 11): the save's heading is the catalogue title (never the ROM's file name) and each party
    /// slot holds a picture (a front, or the type emblem with no sprites), above its name and level.</summary>
    [Fact]
    public async Task TheSaveHeadingIsTheCatalogueTitleAndEveryPartySlotHasAPicture()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            var view = NewView(library);
            var index = Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase));
            view.PickGame(index);
            var texts = view.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
            var save = VaultService.ReadSave(red, Gen1)!;
            var party = save.Party.Count(s => !s.Empty);

            Assert.Contains($"{view.GameNames[index]} (Gen 1)", texts);
            if (save.Title != view.GameNames[index])
            {
                Assert.DoesNotContain($"{save.Title} (Gen 1)", texts); // the file's name, as the heading read before
            }

            Assert.True(party > 0);
            Assert.Equal(party, view.GetLogicalDescendants().OfType<Control>().Count(c => c.Name == "PartySlotPicture"));
        }, CancellationToken.None);
    }

    /// <summary>V200-19 LF3 F2 (look rule 11): the party grid keeps cells of at least 188 epx (the 160 picture slot, padding, edge and
    /// margins) and wraps a party of six into even rows (6, 3, 2 or 1 a row) instead of shrinking the pictures; each party slot's
    /// picture sits in the fixed 160 slot.</summary>
    [Theory]
    [InlineData(1200, 6, 200)]
    [InlineData(1128, 6, 188)]
    [InlineData(700, 3, 200)]
    [InlineData(560, 2, 200)]
    [InlineData(380, 2, 190)]
    [InlineData(300, 1, 200)]
    public async Task ThePartyGridWrapsSixIntoEvenRowsOfWholeCells(double width, int columns, double cell)
    {
        await Session.Dispatch(() =>
        {
            var grid = new BoxGridPanel { Party = true, RowHeight = BoxGridPanel.PartyCellHeight };
            for (var i = 0; i < 6; i++)
            {
                grid.Children.Add(new Border());
            }

            grid.Measure(new Avalonia.Size(width, double.PositiveInfinity));
            Assert.Equal(columns, grid.ColumnsShown);
            Assert.Equal(new Avalonia.Size(cell * columns, 6 / columns * BoxGridPanel.PartyCellHeight), grid.DesiredSize);
            Assert.True(cell >= BoxGridPanel.PartyMinCell || columns == 1);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EveryVaultPartySlotHoldsItsPictureInTheFixedPartySlot()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var view = NewView(library);
            view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));
            var window = new Window { Width = 1100, Height = 900, Content = new ScrollViewer { Content = view } };
            window.Show();
            window.UpdateLayout();
            var slots = view.GetVisualDescendants().OfType<Panel>().Where(p => p.Name == "PartyFrontSlot").ToList();
            var party = view.GetVisualDescendants().OfType<BoxGridPanel>().First();
            window.Close();

            Assert.NotEmpty(slots);
            Assert.All(slots, s => Assert.Equal((SpriteImages.PartyFrontSlot, SpriteImages.PartyFrontSlot), (s.Bounds.Width, s.Bounds.Height)));
            Assert.True(party.ColumnsShown is 1 or 2 or 3 or 6, $"{party.ColumnsShown} columns");
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnEmptySlotIsABareOutlineWithAnAccessibleName()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var view = NewView(library);
            view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));
            // V174-3: a free slot shows no "Empty" word (30 of them made a near-empty box a wall of text); it keeps a name for screen readers.
            var empty = view.GetVisualDescendants().OfType<Border>().Where(b => (b.Tag as string) == "(empty)").ToList();
            Assert.NotEmpty(empty);
            Assert.All(empty, b =>
            {
                Assert.Null(b.Child);
                Assert.Equal("Empty slot", Avalonia.Automation.AutomationProperties.GetName(b));
            });
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClickingAPokemonThenTheVaultButtonDepositsItWithTheBackupNamed()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            var view = NewView(library);
            view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));
            var before = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red));

            view.ClickRef(new SlotRef(red, 0, 0));
            view.ClickRef(new VaultListRef());

            Assert.Contains("is in the Vault", view.StatusText);
            Assert.Contains("backed up first as", view.StatusText);
            Assert.NotEqual(before, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red)));
            Assert.Contains(view.VaultRows, r => r.StartsWith("Pikachu Lv7 - from ", StringComparison.Ordinal) && r.EndsWith(" - legal", StringComparison.Ordinal));
            Assert.DoesNotContain("Pikachu Lv7", view.SlotLabels);
            Assert.False(view.AnyVaultCardHasTip, "a tooltip opening under the cursor swallowed the next real press (V115-3b)");
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PutInVaultLightsUpOnlyWhileASavePokemonIsPickedAndVaultToolsWaitForAFilledVault()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            var view = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1, editor: true);
            view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));

            Assert.True(view.PutInVaultEnabled);
            Assert.False(view.PutInVaultIsPrimary, "nothing picked: no bright button with nothing to put in");
            Assert.False(view.EditAndExportVisible, "an empty Vault has nothing to edit or export");
            view.ClickRef(new SlotRef(red, 0, 0));
            Assert.True(view.PutInVaultIsPrimary);
            view.ClickRef(new VaultListRef());
            Assert.False(view.PutInVaultIsPrimary);
            Assert.True(view.EditAndExportVisible);

            var empty = Path.Combine(Path.GetTempPath(), "tg-vault-nosave-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(empty);
            var none = NewView(empty);
            Assert.False(none.PutInVaultEnabled, "no game with a save: nothing can be picked");

            // V144-7 review minor 3: Find duplicates needs a Vault Pokemon or a save to compare.
            var dupesNone = new VaultView(empty, [], () => false, null, Gen1, findDuplicates: () => { });
            Assert.False(dupesNone.FindDuplicatesEnabled);
            // V145-L1: a disabled Find duplicates says why; an enabled one shows no note.
            Assert.Equal("Needs a save or a Vault Pokémon.", dupesNone.FindDuplicatesNote);
            var dupesSave = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1, findDuplicates: () => { });
            Assert.True(dupesSave.FindDuplicatesEnabled);
            Assert.Equal("", dupesSave.FindDuplicatesNote);

            // V145-L1: the list or empty block sits the 24 px grid gap under the buttons (8 column spacing + 16 margin), and the
            // no-save preview panel's top meets the mark's top instead of centring lower.
            Assert.Equal(16, dupesNone.VaultListMargin.Top);
            var panel = dupesNone.GetLogicalDescendants().OfType<Border>().Single(b => b.Classes.Contains("previewpanel"));
            Assert.Equal(VerticalAlignment.Top, panel.VerticalAlignment);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AVaultPokemonGoesBackOutIntoAnotherGamesFreeSlot()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            var view = NewView(library);
            Assert.Contains("is in the Vault", view.MoveTo(new SlotRef(red, 0, 0), new VaultListRef()));
            var id = VaultService.List(library).Single().Id;

            var message = view.MoveTo(new VaultItemRef(id), new SlotRef(blue, 0, 3));

            Assert.Contains("Pikachu", message);
            Assert.Contains("box 1", message);
            Assert.Empty(VaultService.List(library));
            Assert.Equal(25, VaultService.ReadSave(blue, Gen1)!.Boxes[0][0].Species); // Gen 1 boxes are packed lists
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ADragFromOneGamesBoxToAnothersMovesItAndARefusedMoveShowsItsReasonWithoutWriting()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            var view = NewView(library);
            var redBefore = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red));

            // Same game, and a party slot as the target: plain reasons, nothing written.
            Assert.Contains("same game", view.MoveTo(new SlotRef(red, 0, 0), new SlotRef(red, 0, 5)));
            Assert.Contains("boxes, not the party", view.MoveTo(new SlotRef(red, 0, 0), new SlotRef(blue, VaultService.Party, 0)));
            Assert.Equal(redBefore, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red)));

            var moved = view.MoveTo(new SlotRef(red, 0, 0), new SlotRef(blue, 0, 0));

            Assert.Contains("Backups:", moved);
            Assert.Equal(25, VaultService.ReadSave(blue, Gen1)!.Boxes[0][0].Species);
            Assert.True(VaultService.ReadSave(red, Gen1)!.Boxes[0][0].Empty);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task HoveringATargetChecksOffTheUiThreadThenAnswersFromTheCache()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, blue) = Scratch();
            var view = NewView(library);
            var from = new SlotRef(red, 0, 0);
            view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase))); // V122-8: select Red first, or the hovered source slot is not Red's
            var same = new SlotRef(red, 0, 5);
            var free = new SlotRef(blue, 0, 0);
            view.ClickRef(from);

            Assert.False(view.TryHover(from, same, out _)); // first look: not answered yet
            Assert.Equal("Checking...", view.StatusText);
            await view.LastHoverCheck;
            Assert.True(view.TryHover(from, same, out var reason));
            Assert.Contains("same game", reason);

            Assert.False(view.TryHover(from, free, out _));
            await view.LastHoverCheck;
            Assert.True(view.TryHover(from, free, out reason));
            Assert.Null(reason); // a free slot in another game: the move is allowed
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task WhileAGameIsOpenEveryMoveSaysSoAndNothingChanges()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            var view = NewView(library, () => true);
            var redBytes = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red));
            var blueBytes = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(blue));

            Assert.Equal(VaultService.GameRunningMessage, view.MoveTo(new SlotRef(red, 0, 0), new VaultListRef()));
            Assert.Equal(VaultService.GameRunningMessage, view.MoveTo(new SlotRef(red, 0, 0), new SlotRef(blue, 0, 0)));

            Assert.Equal(redBytes, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(red)));
            Assert.Equal(blueBytes, File.ReadAllBytes(LibrarySavePaths.BatterySavePath(blue)));
            Assert.Empty(VaultService.List(library));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLastPartyPokemonCannotGoIntoTheVaultAndTheReasonIsShown()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, blue) = Scratch();
            var view = NewView(library);

            var message = view.MoveTo(new SlotRef(blue, VaultService.Party, 0), new VaultListRef());

            Assert.Contains("last Pokémon in the party", message);
            Assert.Empty(VaultService.List(library));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheVaultButtonOpensThePageAndBackToLibraryRestoresTheShelves()
    {
        await Session.Dispatch(() =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-vault-window-").FullName;
            var window = new MainWindow(Path.Combine(dir, "library"), _ => { });
            window.Show();
            Assert.Null(window.VaultPage);

            window.ToggleVault();

            Assert.NotNull(window.VaultPage);
            Assert.Equal(AppPage.Vault, window.CurrentPage);
            Assert.False(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);
            Assert.Contains("No game with a save yet", string.Join(" ", window.VaultPage!.SaveTexts));

            window.ToggleJournal(); // opening the Journal closes the Vault page first
            Assert.Null(window.VaultPage);
            Assert.True(window.JournalOpen);
            window.ToggleJournal();
            Assert.Equal(AppPage.Pokemon, window.CurrentPage);
            Assert.Equal("Vault tab", Avalonia.Automation.AutomationProperties.GetName(window.FindControl<Button>("PokemonTabVault")!)); // V200-14 step 2.5
            window.Close();
        }, CancellationToken.None);
    }

    /// <summary>Looking at the page: with TALLGRASS_VAULT_PNG set to a file path, draws the page (one Pokemon in the Vault, Red's boxes
    /// open) to that PNG; otherwise does nothing.</summary>
    [Fact]
    public async Task ThePageDrawsToAPictureWhenAskedTo()
    {
        var target = Environment.GetEnvironmentVariable("TALLGRASS_VAULT_PNG");
        if (string.IsNullOrWhiteSpace(target))
        {
            return;
        }

        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            var view = NewView(library);
            view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));
            view.MoveTo(new SlotRef(red, 0, 0), new VaultListRef());
            view.ClickRef(new SlotRef(red, VaultService.Party, 0)); // one Pokemon picked up
            var page = new Border { Background = Avalonia.Media.Brushes.White, Child = view, Padding = new Avalonia.Thickness(24) };
            var size = new Avalonia.Size(960, 640);
            page.Measure(size);
            page.Arrange(new Avalonia.Rect(size));
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(960, 640), new Avalonia.Vector(96, 96));
            bitmap.Render(page);
            using var file = File.Create(target);
            bitmap.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AFilledVaultPageRendersToAPictureWithCardsChipsAndAnEmptySlotOutline()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            var view = NewView(library);
            view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));
            view.ClickRef(new SlotRef(red, 0, 0));
            view.ClickRef(new VaultListRef());
            view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));
            var window = new Window { Width = 1100, Height = 760, Content = new ScrollViewer { Content = view, Padding = new Avalonia.Thickness(24) } };
            window.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark; // the name says Dark; the app's current variant may be Light after another test
            window.Show();
            var path = Path.Combine(QaOutDir(), "vault-filled-1100-dark.png");
            SaveQaFrame(window, path);
            window.Close();
            Assert.True(new FileInfo(path).Length > 8000);
        }, CancellationToken.None);
    }

    /// <summary>V178-RL (review minor 4): the type chips wrap, so a chip never sticks out past the right edge of the card that holds it
    /// (V178-3 D2: Garchomp's "Ground" chip hung past the card once the card icon grew to 64 px).</summary>
    [Fact]
    public async Task TwoTypeChipsWrapInsteadOfRunningPastANarrowCard()
    {
        await Session.Dispatch(() =>
        {
            var one = VaultView.Chips(["Ground"]);
            one.Measure(new Avalonia.Size(400, 200));
            var narrow = new Avalonia.Size(one.DesiredSize.Width + 2, 200); // room for one chip but not two (Garchomp on a 64 px icon card)
            var chips = VaultView.Chips(["Ground", "Ground"]);
            chips.Measure(narrow);
            Assert.True(chips.DesiredSize.Width <= narrow.Width, $"chips ask for {chips.DesiredSize.Width}px in a card with {narrow.Width}px");
            Assert.True(chips.DesiredSize.Height > one.DesiredSize.Height, $"the second chip drops to a second line ({chips.DesiredSize.Height}px high, one chip {one.DesiredSize.Height}px, width {narrow.Width})");
        }, CancellationToken.None);
    }

    /// <summary>Task V115-S1: the same filled page with box icons read from a real Emerald dump in Ryan's test-games folder (skipped
    /// when it is absent). Every held Pokemon gets a picture; the empty slot and the text layout stay as they were.</summary>
    [Fact]
    public async Task AFilledVaultPageShowsBoxIconsFromAGen3Rom()
    {
        var gamesDir = Path.Combine(RepoRootDir(), "test-games");
        var zip = Directory.Exists(gamesDir) ? Directory.GetFiles(gamesDir, "Pokemon - Emerald*.zip").FirstOrDefault() : null;
        if (zip is null)
        {
            return;
        }

        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            var rom = Path.Combine(library, "emerald-test.gba");
            using (var archive = System.IO.Compression.ZipFile.OpenRead(zip))
            {
                System.IO.Compression.ZipFileExtensions.ExtractToFile(archive.Entries.First(e => e.Name.EndsWith(".gba", StringComparison.OrdinalIgnoreCase)), rom);
            }

            var sprites = new SpriteImages(new SpriteLibrary(Path.Combine(Path.GetDirectoryName(library)!, "sprite-cache"), [(rom, "0123456789ABCDEF")]));
            var view = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1, sprites: sprites);
            view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));
            view.ClickRef(new SlotRef(red, 0, 0));
            view.ClickRef(new VaultListRef());
            view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));
            var window = new Window { Width = 1100, Height = 760, Content = new ScrollViewer { Content = view, Padding = new Avalonia.Thickness(24) } };
            window.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
            window.Show();
            await sprites.Idle(); // V144-1: icons load off the UI thread
            var path = Path.Combine(QaOutDir(), "vault-sprites-1100-dark.png");
            SaveQaFrame(window, path);
            var shown = view.GetVisualDescendants().OfType<PixelImage>().Where(p => p.IsEffectivelyVisible).ToList(); // V148-5: a slot keeps a hidden compact body too
            var inParty = shown.Where(p => p.GetVisualAncestors().OfType<Panel>().Any(a => a.Name == "PartyFrontSlot")).ToList();
            var icons = shown.Except(inParty).Select(p => p.Bounds.Width).ToList();
            var fronts = inParty.Select(p => (W: p.Bounds.Width, H: p.Bounds.Height, Px: ((Avalonia.Media.Imaging.Bitmap)p.Source!).PixelSize)).ToList();
            window.Close();
            Assert.Equal([64.0], icons); // V178-3: Pikachu's Vault card draws its box icon 2x
            // V200-19 LF3 F2 (look rule 11): Charmander and Pidgey's party slots draw the trimmed front at a whole-number scale, at least 2x and 96 epx
            Assert.Equal(2, fronts.Count);
            Assert.All(fronts, f => Assert.True(Math.Max(f.W, f.H) >= SpriteImages.PartyFrontMin && f.W % f.Px.Width == 0 && f.W / f.Px.Width >= 2
                && f.W / f.Px.Width == f.H / f.Px.Height, $"party front {f.W}x{f.H} epx of {f.Px.Width}x{f.Px.Height} px"));
            Assert.True(new FileInfo(path).Length > 8000);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V145-5: picking a Vault Pokemon shows its ribbon card (Comfort only); Gen 1 says why there are none; letting go or
    /// Classic shows nothing.</summary>
    [Fact]
    public async Task PickingAVaultPokemonShowsItsRibbonChecklistOnlyWithComfort()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            Assert.True(VaultService.Deposit(library, red, 0, 0, DateTimeOffset.Now, Gen1).Ok);
            var pikachu = VaultService.List(library).Single().Id;
            WriteVaultTreecko(library);

            var view = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1, ribbons: true);
            Assert.Empty(view.RibbonTexts);
            view.ClickRef(new VaultItemRef("treecko"));
            await view.RibbonLoad;
            var texts = view.RibbonTexts;
            Assert.Equal("Ribbons", texts[0]);
            Assert.Matches(@"^Treecko · 0 held, \d+ to earn$", texts[1]);
            Assert.Contains("Can earn", texts);
            Assert.Contains("More ribbons open in Gen 4 after Pal Park.", texts);

            view.ClickRef(new VaultItemRef("treecko")); // a second click lets go
            Assert.Empty(view.RibbonTexts);
            view.ClickRef(new VaultItemRef(pikachu));
            await view.RibbonLoad;
            Assert.Contains(view.RibbonTexts, t => t.EndsWith(RibbonChecklists.Gen1Or2Reason, StringComparison.Ordinal));

            var classic = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1);
            classic.ClickRef(new VaultItemRef("treecko"));
            Assert.Empty(classic.RibbonTexts);
            return 0; // a value makes this Dispatch<Task<int>>: awaited (a plain async lambda binds to Dispatch(Action))
        }, CancellationToken.None);
    }

    /// <summary>V149-3: a star on each Vault card and a Starred only filter with Comfort (vault-stars); Classic shows no star.</summary>
    [Fact]
    public async Task StarringAVaultPokemonMarksItsCardAndTheStarredFilterShowsOnlyIt()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            Assert.True(VaultService.Deposit(library, red, 0, 0, DateTimeOffset.Now, Gen1).Ok);
            Assert.True(VaultService.Deposit(library, red, VaultService.Party, 0, DateTimeOffset.Now.AddMinutes(1), Gen1).Ok);
            var pikachu = VaultService.List(library).Single(e => e.Species == 25).Id;

            var view = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1, stars: true);
            Assert.Equal([false, false], view.StarMarks);
            view.ToggleStar(pikachu, true);
            Assert.Equal([true, false], view.StarMarks);
            Assert.True(VaultService.List(library).Single(e => e.Id == pikachu).Starred);
            Assert.Equal("", view.FilterCountText);

            view.ShowStarredOnly(true);
            Assert.Equal("Showing 1 of 2.", view.FilterCountText);
            Assert.Equal([true], view.StarMarks);
            view.ShowStarredOnly(false);
            Assert.Equal(2, view.StarMarks.Count);

            var classic = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1);
            Assert.Empty(classic.StarMarks);
            Assert.Contains(classic.VaultRows, r => r.StartsWith("Pikachu Lv7 - ", StringComparison.Ordinal));
        }, CancellationToken.None);
    }

    /// <summary>V146-2: every To earn row and every Held chip on the ribbon card leads with a ribbon glyph of its family.</summary>
    [Fact]
    public async Task EveryRibbonRowAndHeldChipShowsItsRibbonGlyph()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            Assert.True(VaultService.Deposit(library, red, 0, 0, DateTimeOffset.Now, Gen1).Ok); // makes the Vault folder
            WriteVaultTreecko(library, t =>
            {
                t.RibbonChampionG3 = true;
                t.RibbonCountG3Cool = 2;
            });

            var view = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1, ribbons: true);
            view.ClickRef(new VaultItemRef("treecko"));
            await view.RibbonLoad;
            var counts = System.Text.RegularExpressions.Regex.Match(view.RibbonTexts[1], @"(\d+) held, (\d+) to earn$");
            var glyphs = view.RibbonGlyphs;
            Assert.Equal(int.Parse(counts.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) + int.Parse(counts.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), glyphs.Count);
            Assert.Equal(RibbonKind.Cool, glyphs[0]); // Cool Contest (Gen 3), in progress, leads the To earn rows
            Assert.Equal(RibbonKind.League, glyphs[^1]); // Champion (Gen 3) is the one Held chip
            Assert.Contains(RibbonKind.Beauty, glyphs);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V146-2b: with a Platinum dump in the library, the ribbon card's rows and Held chips show the ribbon's own picture from it
    /// in place of the drawn glyph (pictures in TALLGRASS_PICS when set, else test-results/visual). Skipped when Platinum is absent.</summary>
    [Fact]
    public async Task RibbonCardShowsPicturesFromThePlatinumRom()
    {
        var gamesDir = Path.Combine(RepoRootDir(), "test-games");
        var zip = Directory.Exists(gamesDir) ? Directory.GetFiles(gamesDir, "Pokemon - Platinum*.zip").FirstOrDefault() : null;
        if (zip is null)
        {
            return;
        }

        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            Assert.True(VaultService.Deposit(library, red, 0, 0, DateTimeOffset.Now, Gen1).Ok);
            WriteVaultTreecko(library, t =>
            {
                t.RibbonChampionG3 = true;
                t.RibbonCountG3Cool = 2;
                t.RibbonCountG3Beauty = 4;
                t.RibbonWinning = true;
                t.RibbonEffort = true;
                t.RibbonArtist = true;
                t.RibbonNational = true;
            });
            var rom = Path.Combine(library, "platinum-test.nds");
            using (var archive = System.IO.Compression.ZipFile.OpenRead(zip))
            {
                System.IO.Compression.ZipFileExtensions.ExtractToFile(archive.Entries.First(e => e.Name.EndsWith(".nds", StringComparison.OrdinalIgnoreCase)), rom);
            }

            var sprites = new SpriteImages(new SpriteLibrary(Path.Combine(Path.GetDirectoryName(library)!, "sprite-cache"), [], [(rom, "PLATINUM0123456789AB")]));
            var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
            if (string.IsNullOrEmpty(folder))
            {
                folder = QaOutDir();
            }

            Directory.CreateDirectory(folder);
            foreach (var (theme, variant) in new[] { ("dark", Avalonia.Styling.ThemeVariant.Dark), ("light", Avalonia.Styling.ThemeVariant.Light) })
            {
                var view = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1, sprites: sprites, ribbons: true);
                view.ClickRef(new VaultItemRef("treecko"));
                await view.RibbonLoad;
                var window = new Window { Width = 1100, Height = 1440, Content = new ScrollViewer { Content = view, Padding = new Avalonia.Thickness(24) } };
                window.RequestedThemeVariant = variant;
                window.Show();
                await sprites.Idle();
                var pictures = view.GetVisualDescendants().OfType<PixelImage>().Count();
                Assert.True(pictures >= view.RibbonGlyphs.Count / 2, $"{pictures} ribbon pictures for {view.RibbonGlyphs.Count} rows and chips");
                SaveQaFrame(window, Path.Combine(folder, $"ribbons-platinum-{theme}-1100.png"));
                window.Close();
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V145-5: writes an Emerald Treecko (id "treecko") straight into the Vault; <paramref name="edit"/> sets ribbons.</summary>
    private static void WriteVaultTreecko(string library, Action<PK3>? edit = null)
    {
        var trainer = new SimpleTrainerInfo(GameVersion.E) { OT = "MAY", Language = 2 };
        var treecko = (PK3)EncounterMovesetGenerator.GenerateEncounters(new PK3 { Species = 252 }, trainer, ReadOnlyMemory<ushort>.Empty, GameVersion.E)
            .First().ConvertToPKM(trainer);
        edit?.Invoke(treecko);
        var store = new VaultStore(library);
        var bytes = new byte[treecko.SIZE_PARTY];
        treecko.WriteDecryptedDataParty(bytes);
        File.WriteAllBytes(Path.Combine(store.FolderPath, "treecko.pk3"), bytes);
        var index = store.ReadIndex();
        index.Entries.Add(new VaultEntry { Id = "treecko", FileName = "treecko.pk3", Format = "pk3", Generation = 3, Species = 252, SpeciesName = "Treecko", DepositedAt = "2026-10-16",
            Level = treecko.CurrentLevel, OriginalTrainer = "MAY", FromGame = "Emerald", Legal = true });
        store.SaveIndex(index);
    }

    /// <summary>V149-2: a level 100 Adamant Garchomp (Gen 7) in the Vault with Bottle Caps on Attack and Speed.</summary>
    private static void WriteVaultGarchomp(string library)
    {
        var pk = new PK7 { Species = 445, Nature = Nature.Adamant, OriginalTrainerName = "SUN", Language = 2 };
        pk.CurrentLevel = 100;
        (pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE) = (24, 12, 30, 16, 23, 5);
        (pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE) = (4, 252, 0, 0, 0, 252);
        (pk.HT_ATK, pk.HT_SPE) = (true, true);
        pk.ResetPartyStats();
        var store = new VaultStore(library);
        Directory.CreateDirectory(store.FolderPath);
        var bytes = new byte[pk.SIZE_PARTY];
        pk.WriteDecryptedDataParty(bytes);
        File.WriteAllBytes(Path.Combine(store.FolderPath, "garchomp.pk7"), bytes);
        var index = store.ReadIndex();
        index.Entries.Add(new VaultEntry { Id = "garchomp", FileName = "garchomp.pk7", Format = "pk7", Generation = 7, Species = 445, SpeciesName = "Garchomp",
            DepositedAt = "2026-10-17T01:00:00+11:00", Level = 100, OriginalTrainer = "SUN", FromGame = "Sun", Legal = true });
        store.SaveIndex(index);
    }

    /// <summary>V149-2: a Gen 7 Pokemon's Stats card shows each hyper-trained IV as "own → 31" with a Trained chip and a Bottle Cap line
    /// naming the stats a cap could still lift; a Gen 3 card has no Bottle Cap line.</summary>
    [Fact]
    public async Task AGen7StatCardShowsHyperTrainingAndTheBottleCapLine()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            WriteVaultGarchomp(library);
            WriteVaultTreecko(library);
            var view = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1, stats: true);
            view.ClickRef(new VaultItemRef("garchomp"));
            await view.StatLoad;
            var texts = view.StatTexts;
            Assert.StartsWith("Garchomp · Level 100 · Adamant", texts[1], StringComparison.Ordinal);
            Assert.Contains("12 → 31", texts);
            Assert.Contains("5 → 31", texts);
            Assert.Equal(2, texts.Count(t => t == "Trained"));
            Assert.Contains("Hyper trained: Attack and Speed count as 31. A Bottle Cap could lift HP, Defense, Sp. Atk and Sp. Def to 31.", texts);

            view.ClickRef(new VaultItemRef("treecko"));
            await view.StatLoad;
            Assert.DoesNotContain(view.StatTexts, t => t.Contains("Bottle Cap", StringComparison.Ordinal));
            Assert.DoesNotContain("Trained", view.StatTexts);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V150-1 (1.49 review minor 4): a Classic player picking the hyper-trained Gen 7 Garchomp in the real window sees no
    /// Trained chip, no "own → 31" IV and no Bottle Cap line; the same save in Comfortable shows them.</summary>
    [Fact]
    public async Task ClassicAlsoShowsHyperTrainingForAGen7Pokemon()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            WriteVaultGarchomp(library);
            foreach (var style in new[] { PlayStyle.Classic, PlayStyle.Comfortable })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(style, "1.49.0"));
                var window = new MainWindow(library, _ => { }) { Width = 1280, Height = 900 };
                window.Show();
                window.GoTo(AppPage.Vault);
                window.VaultPage!.ClickRef(new VaultItemRef("garchomp"));
                await window.VaultPage.StatLoad;
                var texts = window.VaultPage.StatTexts;
                if (style == PlayStyle.Classic)
                {
                    // V200-6: hyper training is always on, so a Classic player sees the chip, the IV and the Bottle Cap line too.
                    Assert.Contains("Trained", texts);
                    Assert.Contains("12 → 31", texts);
                    Assert.Contains(texts, t => t.Contains("Bottle Cap", StringComparison.Ordinal));
                }
                else
                {
                    Assert.Contains("Trained", texts);
                }

                window.Close();
            }

            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V151-2: a Gen 7 Pokemon's Stats card shows "Characteristic: ..." under the header when the feature is on (Garchomp's top
    /// IV is Defense 30, so "Sturdy body"), a Gen 3 card and a card with the feature off show none; Classic in the real window shows none.</summary>
    [Fact]
    public async Task TheStatCardShowsTheCharacteristicLineOnlyWhenOn()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            WriteVaultGarchomp(library);
            WriteVaultTreecko(library);
            var on = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1, stats: true, characteristic: true);
            on.ClickRef(new VaultItemRef("garchomp"));
            await on.StatLoad;
            Assert.Contains("Characteristic: Sturdy body", on.StatTexts);
            on.ClickRef(new VaultItemRef("treecko"));
            await on.StatLoad;
            Assert.DoesNotContain(on.StatTexts, t => t.StartsWith("Characteristic", StringComparison.Ordinal));

            var off = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1, stats: true);
            off.ClickRef(new VaultItemRef("garchomp"));
            await off.StatLoad;
            Assert.DoesNotContain(off.StatTexts, t => t.StartsWith("Characteristic", StringComparison.Ordinal));

            foreach (var style in new[] { PlayStyle.Classic, PlayStyle.Comfortable })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(style, "1.50.0"));
                var window = new MainWindow(library, _ => { }) { Width = 1280, Height = 900 };
                window.Show();
                window.GoTo(AppPage.Vault);
                window.VaultPage!.ClickRef(new VaultItemRef("garchomp"));
                await window.VaultPage.StatLoad;
                // V200-6: stat-characteristic is retired, so the real window shows no Characteristic line for any player.
                Assert.DoesNotContain("Characteristic: Sturdy body", window.VaultPage.StatTexts);
                window.Close();
            }

            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V149-2 pictures (when TALLGRASS_PICS names a folder): the Gen 7 Garchomp's Stats card, Dark and Light at 1100 and 1280.</summary>
    [Fact]
    public async Task HyperTrainingPicturesAreSavedForTheReview()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            WriteVaultGarchomp(library);
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.48.0") with { Theme = theme });
                foreach (var width in RibbonPictureWidths)
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = 1440 };
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.Vault);
                    window.VaultPage!.ClickRef(new VaultItemRef("garchomp"));
                    await window.VaultPage.StatLoad;
                    Assert.Contains("Trained", window.VaultPage.StatTexts);
                    SaveQaFrame(window, Path.Combine(folder, $"hyper-{theme.ToString().ToLowerInvariant()}-{width}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V149-4: Classic has no move card; Comfort shows it for the picked Pokemon with one block per way, 12 TM chips and a
    /// "Show all" button that lists the rest, and a footer naming the game. A level 100 Garchomp has nothing left by level up and its
    /// egg moves come from Gible.</summary>
    [Fact]
    public async Task ClassicHasNoMoveCardAndComfortListsTheMovesByWay()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            WriteVaultGarchomp(library); // makes the Vault folder the Treecko writer expects
            WriteVaultTreecko(library);
            var games = new LibraryImporter(library).ReadManifest();
            var classic = new VaultView(library, games, () => false, null, Gen1, stats: true);
            classic.ClickRef(new VaultItemRef("treecko"));
            await classic.MoveLoad;
            Assert.Empty(classic.MoveTexts);

            var view = new VaultView(library, games, () => false, null, Gen1, stats: true, moves: true);
            view.ClickRef(new VaultItemRef("treecko"));
            await view.MoveLoad;
            var texts = view.MoveTexts;
            Assert.Equal("Moves to learn", texts[0]);
            Assert.StartsWith("Treecko · Lv ", texts[1], StringComparison.Ordinal);
            Assert.Contains("By level up", texts);
            Assert.Contains("TM or HM", texts);
            Assert.Contains("Move tutor", texts);
            Assert.Contains("Egg moves (an egg of Treecko)", texts);
            Assert.StartsWith("Learn tables from Emerald.", texts[^1], StringComparison.Ordinal);
            var more = Assert.Single(view.MoveMoreButtons, b => b.Name == "VaultMovesMoreMachine");
            var before = texts.Count;
            more.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(view.MoveTexts.Count > before + 1, "Show all adds the rest of the TM chips");
            Assert.DoesNotContain(view.MoveMoreButtons, b => b.Name == "VaultMovesMoreMachine");

            view = new VaultView(library, games, () => false, null, Gen1, moves: true); // a second click on another Vault card is a move, not a pick
            view.ClickRef(new VaultItemRef("garchomp"));
            await view.MoveLoad;
            texts = view.MoveTexts;
            Assert.StartsWith("Garchomp · Lv 100 · ", texts[1], StringComparison.Ordinal);
            Assert.Contains("Relearn (Move Reminder)", texts);
            Assert.DoesNotContain("By level up", texts);
            Assert.Contains("Egg moves (an egg of Gible)", texts);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V150-2: Classic has no ability card; Comfort shows the Emerald Treecko's Overgrow, its one-ability chip, the Capsule line
    /// and the Patch named, with the footer naming the table's game.</summary>
    [Fact]
    public async Task ClassicHasNoAbilityCardAndComfortShowsTheAbility()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            WriteVaultGarchomp(library); // makes the Vault folder the Treecko writer expects
            WriteVaultTreecko(library);
            var games = new LibraryImporter(library).ReadManifest();
            var classic = new VaultView(library, games, () => false, null, Gen1, stats: true);
            classic.ClickRef(new VaultItemRef("treecko"));
            await classic.AbilityLoad;
            Assert.Empty(classic.AbilityTexts);

            var view = new VaultView(library, games, () => false, null, Gen1, stats: true, ability: true);
            view.ClickRef(new VaultItemRef("treecko"));
            await view.AbilityLoad;
            var texts = view.AbilityTexts;
            Assert.Equal("Ability", texts[0]);
            Assert.Equal("Treecko · Overgrow", texts[1]);
            Assert.Contains("Its species has one ability", texts);
            Assert.Contains("Only ability · has it", texts);
            Assert.Contains(texts, t => t.StartsWith("An Ability Capsule does nothing", StringComparison.Ordinal));
            Assert.Contains(texts, t => t.StartsWith("Ability Patch:", StringComparison.Ordinal));
            Assert.Equal("Ability lists from Emerald.", texts[^1]);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V150-3: Classic has no Where it came from card; Comfort shows the Emerald Treecko's game, place, level and ball, with no
    /// route chips and the footer naming the Gen 3 list.</summary>
    [Fact]
    public async Task ClassicHasNoOriginCardAndComfortShowsWhereItCameFrom()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            WriteVaultGarchomp(library); // makes the Vault folder the Treecko writer expects
            WriteVaultTreecko(library, t => (t.MetLocation, t.MetLevel, t.Ball) = (16, 5, (byte)Ball.Great));
            var games = new LibraryImporter(library).ReadManifest();
            var classic = new VaultView(library, games, () => false, null, Gen1, stats: true, ability: true);
            classic.ClickRef(new VaultItemRef("treecko"));
            await classic.OriginLoad;
            Assert.Empty(classic.OriginTexts);

            var view = new VaultView(library, games, () => false, null, Gen1, stats: true, ability: true, origin: true);
            view.ClickRef(new VaultItemRef("treecko"));
            await view.OriginLoad;
            var texts = view.OriginTexts;
            Assert.Equal("Where it came from", texts[0]);
            Assert.Equal("Treecko · from Emerald", texts[1]);
            Assert.Equal(["Met at", "Route 101", "Met at level", "Level 5", "Ball", "Great Ball"], texts.Skip(2).Take(6));
            Assert.DoesNotContain("How it got here", texts);
            Assert.Equal("Place names from the Gen 3 games' lists.", texts[^1]);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V150-3 pictures (when TALLGRASS_PICS names a folder): an Emerald Treecko moved by Pal Park and Poké Transfer, held as a
    /// PK5, so the rows, both route chips and the note show; Dark and Light at 1100 and 1280.</summary>
    [Fact]
    public async Task OriginCardPicturesAreSavedForTheReview()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            WriteVaultGarchomp(library); // makes the Vault folder
            var pk3 = new PK3 { Species = 252, Version = GameVersion.E, MetLocation = 16, MetLevel = 5, Ball = (byte)Ball.Poke, OriginalTrainerName = "MAY", Language = 2 };
            pk3.CurrentLevel = 32;
            var pk5 = pk3.ConvertToPK4().ConvertToPK5();
            pk5.ResetPartyStats();
            var store = new VaultStore(library);
            var bytes = new byte[pk5.SIZE_PARTY];
            pk5.WriteDecryptedDataParty(bytes);
            File.WriteAllBytes(Path.Combine(store.FolderPath, "treecko.pk5"), bytes);
            var index = store.ReadIndex();
            index.Entries.Add(new VaultEntry { Id = "treecko", FileName = "treecko.pk5", Format = "pk5", Generation = 5, Species = 252, SpeciesName = "Treecko",
                DepositedAt = "2026-10-17T08:00:00+11:00", Level = 32, OriginalTrainer = "MAY", FromGame = "Black", Legal = true });
            store.SaveIndex(index);
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.50.0") with { Theme = theme });
                foreach (var width in RibbonPictureWidths)
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = 2200 };
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.Vault);
                    window.VaultPage!.ClickRef(new VaultItemRef("treecko"));
                    await window.VaultPage.OriginLoad;
                    Assert.Contains("Poké Transfer", window.VaultPage.OriginTexts);
                    SaveQaFrame(window, Path.Combine(folder, $"origin-{theme.ToString().ToLowerInvariant()}-{width}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V150-2 pictures (when TALLGRASS_PICS names a folder): a Gen 7 Eevee with Adaptability, so the card shows both regular
    /// abilities, the hidden one and a Capsule swap; Dark and Light at 1100 and 1280.</summary>
    [Fact]
    public async Task AbilityCardPicturesAreSavedForTheReview()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            WriteVaultGarchomp(library); // makes the Vault folder
            var eevee = new PK7 { Species = 133, OriginalTrainerName = "SUN", Language = 2, Nickname = "Eevee" };
            eevee.CurrentLevel = 30;
            eevee.RefreshAbility(1);
            eevee.ResetPartyStats();
            var store = new VaultStore(library);
            var bytes = new byte[eevee.SIZE_PARTY];
            eevee.WriteDecryptedDataParty(bytes);
            File.WriteAllBytes(Path.Combine(store.FolderPath, "eevee.pk7"), bytes);
            var index = store.ReadIndex();
            index.Entries.Add(new VaultEntry { Id = "eevee", FileName = "eevee.pk7", Format = "pk7", Generation = 7, Species = 133, SpeciesName = "Eevee",
                DepositedAt = "2026-10-17T02:00:00+11:00", Level = 30, OriginalTrainer = "SUN", FromGame = "Sun", Legal = true });
            store.SaveIndex(index);
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.50.0") with { Theme = theme });
                foreach (var width in RibbonPictureWidths)
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = 1800 };
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.Vault);
                    window.VaultPage!.ClickRef(new VaultItemRef("eevee"));
                    await window.VaultPage.AbilityLoad;
                    Assert.Equal("Eevee · Adaptability", window.VaultPage.AbilityTexts[1]);
                    SaveQaFrame(window, Path.Combine(folder, $"ability-{theme.ToString().ToLowerInvariant()}-{width}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V149-4 pictures (when TALLGRASS_PICS names a folder): the Emerald Treecko's Moves to learn card, Dark and Light at
    /// 1100 and 1280.</summary>
    [Fact]
    public async Task MoveReminderPicturesAreSavedForTheReview()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            WriteVaultGarchomp(library); // makes the Vault folder the Treecko writer expects
            WriteVaultTreecko(library);
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.49.0") with { Theme = theme });
                foreach (var width in RibbonPictureWidths)
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = 1800 };
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.Vault);
                    window.VaultPage!.ClickRef(new VaultItemRef("treecko"));
                    await window.VaultPage.MoveLoad;
                    Assert.Contains("Moves to learn", window.VaultPage.MoveTexts);
                    SaveQaFrame(window, Path.Combine(folder, $"moves-{theme.ToString().ToLowerInvariant()}-{width}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V149-3 pictures (when TALLGRASS_PICS names a folder): two Vault cards, one starred, with the Starred only filter, then
    /// the filter on; Dark and Light at 1100 and 1280.</summary>
    [Fact]
    public async Task VaultStarPicturesAreSavedForTheReview()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            Assert.True(VaultService.Deposit(library, red, 0, 0, DateTimeOffset.Now, Gen1).Ok);
            Assert.True(VaultService.Deposit(library, red, VaultService.Party, 0, DateTimeOffset.Now.AddMinutes(1), Gen1).Ok);
            Assert.True(VaultService.SetStarred(library, VaultService.List(library).Single(e => e.Species == 25).Id, true).Ok);
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.48.0") with { Theme = theme });
                foreach (var width in RibbonPictureWidths)
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = 1440 };
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.Vault);
                    Assert.Equal([true, false], window.VaultPage!.StarMarks);
                    var name = theme.ToString().ToLowerInvariant();
                    SaveQaFrame(window, Path.Combine(folder, $"stars-{name}-{width}.png"));
                    window.VaultPage.ShowStarredOnly(true);
                    SaveQaFrame(window, Path.Combine(folder, $"stars-only-{name}-{width}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
        }, CancellationToken.None);
    }

    private static readonly int[] RibbonPictureWidths = [1100, 1280];

    /// <summary>V145-5 pictures (when TALLGRASS_PICS names a folder): the Vault with a Treecko picked and its ribbon card (two held,
    /// the rest to earn), Dark and Light at 1100 and 1280.</summary>
    [Fact]
    public async Task VaultRibbonPicturesAreSavedForTheReview()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            Assert.True(VaultService.Deposit(library, red, 0, 0, DateTimeOffset.Now, Gen1).Ok);
            WriteVaultTreecko(library, t =>
            {
                t.RibbonChampionG3 = true;
                t.RibbonCountG3Cool = 2;
                t.RibbonCountG3Beauty = 4; // V146-2: one held chip per family on the pictures
                t.RibbonWinning = true;
                t.RibbonEffort = true;
                t.RibbonArtist = true;
                t.RibbonNational = true;
            });
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.45.0") with { Theme = theme });
                foreach (var width in RibbonPictureWidths)
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = 1440 }; // tall enough for the Held chips under the To earn rows
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.Vault);
                    window.VaultPage!.ClickRef(new VaultItemRef("treecko"));
                    await window.VaultPage.RibbonLoad;
                    Assert.NotEmpty(window.VaultPage.RibbonGlyphs);
                    SaveQaFrame(window, Path.Combine(folder, $"ribbons-{theme.ToString().ToLowerInvariant()}-{width}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V147-3: picking a Vault Pokemon shows its Stats card (Comfort only) with the stat now, IV and range per stat; Gen 1
    /// says DV and has one Special; letting go or Classic shows nothing.</summary>
    [Fact]
    public async Task PickingAVaultPokemonShowsItsStatCardOnlyWithComfort()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            Assert.True(VaultService.Deposit(library, red, 0, 0, DateTimeOffset.Now, Gen1).Ok);
            var pikachu = VaultService.List(library).Single().Id;
            WriteVaultTreecko(library);

            var view = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1, stats: true);
            Assert.Empty(view.StatTexts);
            view.ClickRef(new VaultItemRef("treecko"));
            await view.StatLoad;
            var texts = view.StatTexts;
            Assert.Equal("Stats", texts[0]);
            Assert.StartsWith("Treecko · Level ", texts[1], StringComparison.Ordinal);
            Assert.Contains("IV", texts);
            Assert.Contains("Range", texts);
            Assert.Contains("Sp. Atk", texts);
            Assert.Contains(texts, t => t is "Max" or "Good" or "Low");

            view.ClickRef(new VaultItemRef("treecko")); // a second click lets go
            Assert.Empty(view.StatTexts);
            view.ClickRef(new VaultItemRef(pikachu));
            await view.StatLoad;
            texts = view.StatTexts;
            Assert.Contains("DV", texts);
            Assert.Contains("Special", texts);
            Assert.DoesNotContain("Sp. Atk", texts);

            view.PressEdit(); // the editor hides the card, and closing it lets go of the pick
            Assert.Empty(view.StatTexts);
            view.Editor!.PressCancel();
            Assert.Empty(view.StatTexts);

            var classic = new VaultView(library, new LibraryImporter(library).ReadManifest(), () => false, null, Gen1);
            classic.ClickRef(new VaultItemRef("treecko"));
            Assert.Empty(classic.StatTexts);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V147-3 pictures (when TALLGRASS_PICS names a folder): the Vault with a Treecko picked and its Stats card, Dark and
    /// Light at 1100 and 1280.</summary>
    [Fact]
    public async Task VaultStatPicturesAreSavedForTheReview()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            Assert.True(VaultService.Deposit(library, red, 0, 0, DateTimeOffset.Now, Gen1).Ok);
            WriteVaultTreecko(library, t =>
            {
                t.IV_ATK = 31; // one Max, one Good, the rest as generated, so the pictures show every chip
                t.IV_SPE = 24;
                t.EV_SPE = 252;
                t.ResetPartyStats();
            });
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.47.0") with { Theme = theme });
                foreach (var width in RibbonPictureWidths)
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = 1440 };
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.Vault);
                    window.VaultPage!.ClickRef(new VaultItemRef("treecko"));
                    await window.VaultPage.StatLoad;
                    Assert.NotEmpty(window.VaultPage.StatTexts);
                    SaveQaFrame(window, Path.Combine(folder, $"stats-{theme.ToString().ToLowerInvariant()}-{width}.png"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V148-5: the save's party and box grids fit their card at every window width (880 and 1024 logical = the 1100 and 1280 px
    /// windows on Ryan's 125 % display, where the old 840-wide grid cut columns 5 and 6 off). Narrow grids go compact (icon above the
    /// name), a wide window keeps the full slots. Pictures in TALLGRASS_PICS (Dark and Light) when it is set.</summary>
    private static readonly int[] GridPictureWidths = [880, 1024, 1280, 1440];

    [Fact]
    public async Task TheVaultBoxGridFitsItsCardAtEveryWidth()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        var themes = string.IsNullOrEmpty(folder) ? new[] { ThemeChoice.Dark } : [ThemeChoice.Dark, ThemeChoice.Light];
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            foreach (var theme in themes)
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.48.0") with { Theme = theme });
                foreach (var width in GridPictureWidths)
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = 900 };
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.Vault);
                    var view = window.VaultPage!;
                    view.PickGame(Array.FindIndex(view.GameNames.ToArray(), n => n.Contains("RED", StringComparison.OrdinalIgnoreCase)));
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    var grids = view.GetVisualDescendants().OfType<BoxGridPanel>().ToList();
                    Assert.Equal(2, grids.Count); // party, box
                    var card = grids[1].GetVisualAncestors().OfType<Border>().First(b => b.Name == "VaultSaveSection"); // LF D4: a section, not a card
                    var inner = card.Bounds.Width - card.Padding.Right;
                    foreach (var slot in grids.SelectMany(g => g.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("slot"))))
                    {
                        var right = Avalonia.VisualExtensions.TranslatePoint(slot,new Avalonia.Point(slot.Bounds.Width, 0), card)!.Value.X;
                        Assert.True(right <= inner + 0.5, $"{width}: a slot ends at {right:0}, past the card's inner edge {inner:0}");
                    }

                    if (width is 880 or 1440) // a Gen 1 box is 5 columns: 880 is compact, 1440 has room for full slots
                    {
                        Assert.Equal(width == 880, grids[1].Classes.Contains("compact"));
                    }
                    if (!string.IsNullOrEmpty(folder))
                    {
                        Directory.CreateDirectory(folder);
                        SaveQaFrame(window, Path.Combine(folder, $"vault-grid-{theme.ToString().ToLowerInvariant()}-{width}.png"));
                    }

                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of VaultViewTests that other test classes also use (imported with using static).</summary>
internal static class VaultViewSupport
{
    internal static SaveFile? Gen1(byte[] bytes) => new SAV1(bytes, LanguageID.English, GameVersion.RD);

    internal static PKM Mon(SaveFile sav, ushort species, byte level, params ushort[] moves)
    {
        var pk = sav.BlankPKM;
        pk.Species = species;
        pk.CurrentLevel = level;
        pk.SetMoves(moves);
        pk.HealPP();
        pk.OriginalTrainerName = sav.OT;
        pk.TID16 = sav.TID16;
        pk.ClearNickname();
        pk.ResetPartyStats();
        return pk;
    }

    internal static string Import(string dir, string title)
    {
        var src = Path.Combine(dir, "src", title.Replace(' ', '_') + ".gb");
        Directory.CreateDirectory(Path.GetDirectoryName(src)!);
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes(title).CopyTo(header, 0x134);
        header[0x104] = 0xCE; header[0x105] = 0xED; header[0x106] = 0x66; header[0x107] = 0x66;
        File.WriteAllBytes(src, header);
        new LibraryImporter(Path.Combine(dir, "library")).Import(src, _ => false);
        return title;
    }

    /// <summary>Library with Red (party Charmander + Pidgey, box 1 Pikachu) and Blue (party Squirtle, empty boxes), both with saves.</summary>
    internal static (string Library, string RedRom, string BlueRom) Scratch()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-vault-view-").FullName;
        Import(dir, "POKEMON RED");
        Import(dir, "POKEMON BLUE");
        var library = Path.Combine(dir, "library");
        var entries = new LibraryImporter(library).ReadManifest();
        var red = Path.Combine(library, entries.Single(e => e.Title.Contains("RED", StringComparison.OrdinalIgnoreCase)).LibraryFileName);
        var blue = Path.Combine(library, entries.Single(e => e.Title.Contains("BLUE", StringComparison.OrdinalIgnoreCase)).LibraryFileName);

        var redSave = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 17088 };
        redSave.SetPartySlotAtIndex(Mon(redSave, 4, 12, 10, 45), 0);
        redSave.SetPartySlotAtIndex(Mon(redSave, 16, 8, 16, 28), 1);
        redSave.SetBoxSlotAtIndex(Mon(redSave, 25, 7, 84, 45), 0, 0);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(red), redSave.Write().ToArray());

        var blueSave = new SAV1(LanguageID.English, GameVersion.RD) { OT = "BLUE", TID16 = 4242 };
        blueSave.SetPartySlotAtIndex(Mon(blueSave, 7, 5, 33), 0);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(blue), blueSave.Write().ToArray());
        return (library, red, blue);
    }

    internal static VaultView NewView(string library, Func<bool>? running = null) =>
        new(library, new LibraryImporter(library).ReadManifest(), running ?? (() => false), null, Gen1);

    internal static string RepoRootDir()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? "";
    }
}
