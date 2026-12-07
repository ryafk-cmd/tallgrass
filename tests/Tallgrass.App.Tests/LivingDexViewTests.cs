using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V15-7: the Living Dex page on the same scratch library as the Vault page (Red: Charmander, Pidgey, box Pikachu;
/// Blue: Squirtle). Runs on the shared headless session for the same reason as the Vault view tests.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class LivingDexViewTests : HeadlessTestBase
{
    private static async Task<LivingDexView> NewDex(string library)
    {
        var view = new LivingDexView(library, new LibraryImporter(library).ReadManifest(), Gen1);
        await view.Ready;
        return view;
    }

    [Fact]
    public async Task TheLivingDexPageCountsBothSavesAndTheVault()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            Assert.True(VaultService.Deposit(library, red, 0, 0, DateTimeOffset.Now, Gen1).Ok); // Pikachu into the Vault

            var view = await NewDex(library);

            Assert.Contains(view.SummaryLines, l => l.StartsWith("Gen 1 (Kanto): 4 of 151", StringComparison.Ordinal));
            Assert.Contains(view.SummaryLines, l => l.StartsWith("National: 4 of 649", StringComparison.Ordinal));
            Assert.Contains("#025 Pikachu - owned (Vault)", view.RowLines);
            Assert.Contains("#007 Squirtle - owned (POKEMON_BLUE)", view.RowLines);
            Assert.Equal(649, view.RowLines.Count); // National is the page's first scope
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ThePickerAndFiltersChangeTheRows()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = await NewDex(library);

            view.PickScope(0);
            Assert.Equal(151, view.RowLines.Count);
            view.PickScope(1);
            Assert.Equal(100, view.RowLines.Count);
            Assert.StartsWith("#152 Chikorita - missing", view.RowLines[0]);

            view.PickScope(0);
            view.SetFilters(shiny: false, legal: false, hideOwned: true);
            Assert.Equal(151 - 4, view.RowLines.Count);
            Assert.DoesNotContain(view.RowLines, l => l.Contains("owned ("));

            view.SetFilters(shiny: true, legal: false, hideOwned: false);
            Assert.Contains(view.SummaryLines, l => l.StartsWith("Gen 1 (Kanto): 0 of 151", StringComparison.Ordinal));
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnEmptyLibraryShowsOneSentence()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-dex-empty-").FullName;

            var view = await NewDex(Path.Combine(dir, "library"));

            Assert.Contains("Nothing to count yet", string.Join(" ", view.AllTexts));
            Assert.Empty(view.RowLines);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLivingDexButtonOpensThePageAndTheOtherPagesCloseIt()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-dex-window-").FullName;
            var window = new MainWindow(Path.Combine(dir, "library"), _ => { });
            window.Show();
            Assert.Null(window.LivingDexPage);

            window.ToggleLivingDex();
            await window.LivingDexPage!.Ready;

            Assert.NotNull(window.LivingDexPage);
            Assert.Equal(AppPage.LivingDex, window.CurrentPage);
            Assert.False(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);

            window.ToggleVault(); // opening the Vault closes the Living Dex first
            Assert.Null(window.LivingDexPage);
            Assert.NotNull(window.VaultPage);
            window.ToggleLivingDex(); // and the other way round
            Assert.Null(window.VaultPage);
            Assert.NotNull(window.LivingDexPage);
            window.ToggleLivingDex();
            Assert.Equal(AppPage.Pokemon, window.CurrentPage);
            // ESC-7: the box grid is the Living Dex, so the pill that opens the plain text list is "Dex list" and the Collection home stays the grid.
            Assert.Equal("Dex list", Avalonia.Automation.AutomationProperties.GetName(window.FindControl<Button>("LivingDexButton")!));
            Assert.NotNull(window.CollectionPage);
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }
}

public sealed partial class LivingDexViewTests
{
    [Fact]
    public async Task TheLivingDexPageSaysLoadingWhileTheSavesAreRead()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = new LivingDexView(library, new LibraryImporter(library).ReadManifest(), Gen1);

            Assert.Contains("Loading...", view.AllTexts);
            await view.Ready;

            Assert.DoesNotContain("Loading...", view.AllTexts);
            Assert.NotEmpty(view.SummaryLines);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }
}

/// <summary>Task V121-4: the Plan half of the Living Dex page (Counts | Plan).</summary>
public sealed partial class LivingDexViewTests
{
    private static async Task<LivingDexView> NewPlanner(string library, bool planner = true)
    {
        // V122-8: the scratch ROMs have fake headers, so the importer shelves them as hacks; the planner only plans from official games.
        var view = new LivingDexView(library, [.. new LibraryImporter(library).ReadManifest().Select(e => e with { IsHack = false })], Gen1, null, planner);
        await view.Ready;
        return view;
    }

    private static readonly string[] ReasonLabels =
        ["In this game", "Version exclusive", "Trade evolution", "Through Pal Park", "Through Poke Transfer"];

    [Fact]
    public async Task TheClassicPlayStyleHasNoPlanChip()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();

            var view = await NewPlanner(library, planner: false);

            Assert.False(view.PlannerOffered);
            Assert.DoesNotContain("Plan", view.AllTexts);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ThePlanShowsFourTilesAndGameCardsAndKeepsTheHowHiddenUntilAsked()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = await NewPlanner(library);
            Assert.True(view.PlannerOffered);
            Assert.False(view.PlanShown);

            view.ChooseMode(plan: true);
            await view.PlanReady;

            Assert.True(view.PlanShown);
            var texts = view.Planner.Texts;
            Assert.Contains("missing", texts);
            Assert.Contains("your games can supply", texts);
            Assert.Contains("need a trade", texts);
            Assert.Contains("no game can supply", texts);
            Assert.Contains("Read only. Nothing here opens a game or changes a save.", texts);
            Assert.NotEmpty(view.Planner.CardTitles);
            Assert.DoesNotContain(texts, t => ReasonLabels.Contains(t)); // the how is a spoiler: hidden by default

            var first = view.Planner.CardTitles[0];
            view.Planner.ToggleHow(first);
            await view.PlanReady;
            Assert.Contains(view.Planner.Texts, t => ReasonLabels.Contains(t));
            Assert.Contains(view.Planner.GetVisualDescendants().OfType<Button>(), b => b.Content as string == "Hide how"); // V122-8: a button label is its Content, not a TextBlock in Texts

            view.Planner.ToggleHow(first);
            Assert.DoesNotContain(view.Planner.Texts, t => ReasonLabels.Contains(t));
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheShowHowSwitchRevealsEveryCardAndTheFiltersReplanTheScope()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = await NewPlanner(library);
            view.ChooseMode(plan: true);
            await view.PlanReady;

            view.SetShowHow(true);
            await view.PlanReady;
            Assert.Contains(view.Planner.Texts, t => ReasonLabels.Contains(t));

            view.PickScope(0); // Gen 1: 151 of which 4 are held
            await view.PlanReady;
            var gen1Missing = view.Planner.Texts[0];
            view.PickScope(1); // Gen 2: nothing held, 100 missing
            await view.PlanReady;
            Assert.Equal("100", view.Planner.Texts[0]);
            Assert.Equal("147", gen1Missing);

            view.ChooseMode(plan: false); // back to Counts: the plan is hidden, the rows are back
            Assert.False(view.PlanShown);
            Assert.False(view.Planner.IsVisible);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>Task V141-3b: the Find chip ("Where do I find it?") over the scratch Red and Blue.</summary>
    [Fact]
    public async Task TheFindChipSaysWhereAPokemonIsWildAndFallsBackToWhatItEvolvesFrom()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            Assert.Null((await NewPlanner(library, planner: false)).Finder); // Classic: no Find chip

            var view = await NewPlanner(library);
            view.ChooseFind();
            Assert.True(view.FindShown);
            Assert.False(view.CountsShown);
            Assert.False(view.Planner.IsVisible);
            var finder = view.Finder!;
            Assert.True(finder.IsVisible);
            Assert.Empty(finder.CardTitles); // nothing typed, nothing shown

            finder.Type("pikachu");
            Assert.Equal(25, finder.Picked);
            Assert.NotEmpty(finder.CardTitles);
            Assert.Contains("Viridian Forest", finder.Texts);
            Assert.Contains("#025 Pikachu", finder.Texts);
            Assert.Contains(finder.Texts, t => t.StartsWith("You have it in: ", StringComparison.Ordinal)); // Red's box Pikachu

            finder.Type("Starmie"); // never wild in Red or Blue: the cards are for Staryu (Core SpeciesFinderTests has the spots)
            Assert.Equal(121, finder.Picked);
            Assert.Contains(finder.Texts, t => t.Contains("It evolves from Staryu", StringComparison.Ordinal));
            Assert.NotEmpty(finder.CardTitles);
            Assert.Contains("You do not hold one yet.", finder.Texts);

            finder.Type("mew"); // an exact name wins over Mewtwo, both are offered
            Assert.Equal(151, finder.Picked);
            Assert.Equal(["Mewtwo", "Mew"], finder.Matches.Order(StringComparer.Ordinal).Reverse());
            finder.PickMatch(finder.Matches.ToList().IndexOf("Mewtwo"));
            Assert.Equal(150, finder.Picked);

            finder.Type("zzz");
            Assert.Equal(0, finder.Picked);
            Assert.Empty(finder.CardTitles);
            Assert.Contains(finder.Texts, t => t.StartsWith("No Pokémon is called \"zzz\"", StringComparison.Ordinal));

            view.ChooseMode(plan: false); // back to Counts
            Assert.True(view.CountsShown);
            Assert.False(finder.IsVisible);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>Task V142-3: the Want list section (Comfort only) over the scratch Red and Blue.</summary>
    [Fact]
    public async Task TheWantListAddsAndRemovesPokemonSavesTheFileAndExportsTwoFiles()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            Assert.Null((await NewPlanner(library, planner: false)).Want); // Classic: no want list
            Assert.False(File.Exists(WantList.PathFor(library)));

            var view = await NewPlanner(library);
            var want = view.Want!;
            Assert.True(want.IsVisible);
            Assert.Empty(want.Wanted);

            want.Type("mew"); // the exact name comes first
            Assert.Equal("#151 Mew", want.Matches[0]);
            want.PressMatch(0);
            Assert.Equal(["#151 Mew"], want.Wanted);
            Assert.Empty(want.Matches); // the box is cleared after an add
            Assert.Equal([151], WantList.Load(library).Species);
            Assert.Contains("#151 Mew - missing - wanted", view.RowLines);

            want.Type("25");
            want.PressMatch(0);
            Assert.Equal(["#025 Pikachu", "#151 Mew"], want.Wanted);
            Assert.Contains(view.RowLines, r => r.StartsWith("#025 Pikachu - owned", StringComparison.Ordinal) && r.EndsWith(" - wanted", StringComparison.Ordinal));
            want.Type("mew");
            Assert.DoesNotContain("#151 Mew", want.Matches); // already on the list: not offered again

            want.PressExport();
            Assert.Matches(@"^Exported 4 you have and 2 you want\. Saved as Have and want .+\.csv and Have and want .+\.txt in the library's Exports folder\.$", want.Note);
            var folder = CollectionExport.Folder(library);
            Assert.Single(Directory.GetFiles(folder, "Have and want *.csv"));
            Assert.Single(Directory.GetFiles(folder, "Have and want *.txt"));

            want.PressWanted(1); // take Mew off
            Assert.Equal(["#025 Pikachu"], want.Wanted);
            Assert.Equal("", want.Note); // the export answer no longer describes the list
            Assert.Equal([25], WantList.Load(library).Species);
            Assert.DoesNotContain(view.RowLines, r => r.StartsWith("#151 Mew", StringComparison.Ordinal) && r.EndsWith(" - wanted", StringComparison.Ordinal));

            var again = await NewPlanner(library); // the list is read back from the library
            Assert.Equal(["#025 Pikachu"], again.Want!.Wanted);

            view.ChooseFind(); // the section belongs to Counts only
            Assert.False(want.IsVisible);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>Task V143-3: "Make a printable sheet" writes one HTML page to Exports and opens it; a failed open says where the file is.</summary>
    [Fact]
    public async Task ThePrintableSheetIsWrittenToExportsAndOpened()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var want = (await NewPlanner(library)).Want!;
            var opened = new List<string>();
            want.OpenFile = opened.Add;
            want.Type("mew");
            want.PressMatch(0);

            want.PressSheet();
            var sheet = Assert.Single(Directory.GetFiles(CollectionExport.Folder(library), "Living Dex sheet *.html"));
            Assert.Equal([sheet], opened);
            Assert.Matches(@"^Saved Living Dex sheet .+\.html in the library's Exports folder\. It opened in your browser: press Ctrl\+P there to print\.$", want.Note);
            var html = File.ReadAllText(sheet);
            Assert.Contains(">151</span>Mew <span class=\"tag want\">WANT</span></li>", html, StringComparison.Ordinal);
            Assert.Contains("<span class=\"box\">&#10003;</span><span class=\"num\">025</span>Pikachu", html, StringComparison.Ordinal); // held in the scratch Red

            want.OpenFile = _ => throw new System.ComponentModel.Win32Exception("no browser");
            want.PressSheet();
            Assert.Equal(2, Directory.GetFiles(CollectionExport.Folder(library), "Living Dex sheet *.html").Length); // never overwrites
            Assert.EndsWith("It could not be opened here; open it from that folder in your browser and print it.", want.Note, StringComparison.Ordinal);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PrintableSheetPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V143_3_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(async () =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var tag = theme.ToString().ToLowerInvariant();
                foreach (var (width, height) in new[] { (1100, 900), (1280, 900) })
                {
                    var (library, _, _) = Scratch();
                    new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                    window.UseVersionForTest("1.7.0");
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.LivingDex);
                    var dex = window.LivingDexPage!;
                    await dex.Ready;
                    var want = dex.Want!;
                    want.OpenFile = _ => { };
                    want.Type("mew");
                    want.PressMatch(0);
                    want.BringIntoView();
                    SaveQaFrame(window, Path.Combine(outDir, $"sheet-before-{width}-{tag}.png"));
                    want.PressSheet();
                    want.UpdateLayout();
                    want.GetVisualDescendants().OfType<TextBlock>().Last(t => t.Text?.StartsWith("Saved Living Dex", StringComparison.Ordinal) == true).BringIntoView();
                    SaveQaFrame(window, Path.Combine(outDir, $"sheet-done-{width}-{tag}.png"));
                    if (width == 1280 && theme == ThemeChoice.Light)
                    {
                        // The sheet itself, for the print-layout check (tools/win/v143-3-print.ps1 prints it to PDF).
                        File.Copy(Directory.GetFiles(CollectionExport.Folder(library), "*.html").Single(), Path.Combine(outDir, "sheet.html"), overwrite: true);
                    }

                    window.Close();
                }
            }

            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task WantListPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V142_3_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(async () =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var tag = theme.ToString().ToLowerInvariant();
                foreach (var (width, height) in new[] { (1100, 900), (1280, 900) })
                {
                    var (library, _, _) = Scratch();
                    new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                    window.UseVersionForTest("1.7.0");
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.LivingDex);
                    var dex = window.LivingDexPage!;
                    await dex.Ready;
                    var want = dex.Want!;
                    want.BringIntoView();
                    SaveQaFrame(window, Path.Combine(outDir, $"want-empty-{width}-{tag}.png"));
                    want.Type("mew");
                    SaveQaFrame(window, Path.Combine(outDir, $"want-matches-{width}-{tag}.png"));
                    want.PressMatch(0);
                    want.Type("25");
                    want.PressMatch(0);
                    want.Type("Charizard");
                    want.PressMatch(0);
                    want.PressExport();
                    want.BringIntoView();
                    SaveQaFrame(window, Path.Combine(outDir, $"want-listed-{width}-{tag}.png"));
                    dex.GetVisualDescendants().OfType<TextBlock>().Last(t => t.Text?.StartsWith("#025 Pikachu", StringComparison.Ordinal) == true).BringIntoView(); // Last: the pill says it too
                    SaveQaFrame(window, Path.Combine(outDir, $"want-rows-{width}-{tag}.png"));
                    window.Close();
                }
            }

            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }
}

/// <summary>Task V146-5: the "Forms" scope of the Living Dex page (Comfort only), owned by form from a Vault file.</summary>
public sealed partial class LivingDexViewTests
{
    private static void DropShellosEast(string library)
    {
        var vault = new VaultStore(library).FolderPath;
        Directory.CreateDirectory(vault);
        var pk = new PK4 { Species = 422, Form = 1, CurrentLevel = 20, OriginalTrainerName = "RYAN", Version = GameVersion.Pt };
        pk.ResetPartyStats();
        pk.RefreshChecksum();
        var bytes = new byte[pk.SIZE_PARTY]; // the Vault's party form, as CollectionExport.PartyBytes writes it
        pk.WriteDecryptedDataParty(bytes);
        File.WriteAllBytes(Path.Combine(vault, "shellos.pk4"), bytes);
    }

    [Fact]
    public async Task TheFormsScopeListsFormsOwnedByForm()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            DropShellosEast(library);

            var view = await NewPlanner(library);
            Assert.False(view.FormsPicked);
            Assert.Contains(view.SummaryLines, l => l.StartsWith($"Forms: 1 of {DexForms.Entries.Count}", StringComparison.Ordinal));

            view.PickScope(LivingDex.Scopes.Count);
            Assert.True(view.FormsPicked);
            Assert.Equal([DexForms.Note], view.RowLines);
            Assert.Equal(DexForms.Species.Count, view.FormGroups.Count);
            var shellos = view.FormGroups.Single(g => g[0].StartsWith("#422 ", StringComparison.Ordinal));
            Assert.Equal("#422 Shellos · 1 of 2", shellos[0]);
            Assert.Equal(["West", "East"], shellos.Skip(1).Take(2));
            Assert.Contains("East: owned (Vault)", shellos);
            Assert.Contains(shellos, l => l.StartsWith("West: find in Diamond and Pearl", StringComparison.Ordinal));
            var unown = view.FormGroups.Single(g => g[0].StartsWith("#201 ", StringComparison.Ordinal));
            Assert.Equal(1 + 28 + 2, unown.Count); // heading, 28 chips, A-Z and !-? share a line each

            view.SetFilters(shiny: false, legal: false, hideOwned: true);
            Assert.Contains(view.FormGroups, g => g[0] == "#422 Shellos · 1 of 2"); // West is still missing
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheClassicPlayStyleHasNoFormsScope()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();

            var view = await NewPlanner(library, planner: false);

            view.PickScope(LivingDex.Scopes.Count);
            Assert.False(view.FormsPicked);
            Assert.DoesNotContain(view.SummaryLines, l => l.StartsWith("Forms:", StringComparison.Ordinal));
            Assert.DoesNotContain(DexForms.Note, view.RowLines);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task FormsPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V146_5_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(async () =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var tag = theme.ToString().ToLowerInvariant();
                foreach (var (width, height) in new[] { (1100, 900), (1280, 900) })
                {
                    var (library, _, _) = Scratch();
                    DropShellosEast(library);
                    new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                    window.UseVersionForTest("1.7.0");
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.LivingDex);
                    var dex = window.LivingDexPage!;
                    await dex.Ready;
                    dex.PickScope(LivingDex.Scopes.Count);
                    dex.UpdateLayout();
                    SaveQaFrame(window, Path.Combine(outDir, $"forms-top-{width}-{tag}.png"));
                    dex.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text?.StartsWith("#422 Shellos", StringComparison.Ordinal) == true).BringIntoView(new Avalonia.Rect(0, 0, 100, 640)); // near the top, owned chip in view
                    SaveQaFrame(window, Path.Combine(outDir, $"forms-shellos-{width}-{tag}.png"));
                    dex.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text?.StartsWith("#201 Unown", StringComparison.Ordinal) == true).BringIntoView();
                    SaveQaFrame(window, Path.Combine(outDir, $"forms-rows-{width}-{tag}.png"));
                    window.Close();
                }
            }

            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }
}
