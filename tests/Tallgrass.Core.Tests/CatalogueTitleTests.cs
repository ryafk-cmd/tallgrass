using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-11 (audit 03-design.md s7 item 6): a game reaches the screen by its catalogue title ("Pokémon Red Version"),
/// never by its ROM header name or file stem ("POKEMON_RED"). Covers the Vault row, Quick jump and Transfer texts, and scans the
/// source for any display string that prints the stored stem raw.</summary>
public class CatalogueTitleTests
{
    private static readonly string[] HeaderNames = ["POKEMON_RED", "POKEMON RED"];

    private static void NoHeaderName(string text)
    {
        foreach (var raw in HeaderNames)
        {
            Assert.DoesNotContain(raw, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void VaultRowAndQuickJumpShowTheCatalogueTitle()
    {
        var mon = new VaultEntry { Id = "a", SpeciesName = "Pikachu", Level = 7, Generation = 1, FromGame = "POKEMON_RED", Legal = true };
        var row = VaultPage.Row(mon);
        NoHeaderName(row);
        Assert.Contains("from Pokémon Red Version (Gen 1)", row, StringComparison.Ordinal);

        var index = QuickJumpIndex.Build([], _ => "", [mon]);
        var detail = Assert.Single(index.Search("Pikachu", QuickJumpKind.Vault)).Item.Detail;
        NoHeaderName(detail);
        Assert.Contains("Pokémon Red Version", detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ALibraryGameWinsOverTheCatalogueAndAnUnknownStemIsTidied()
    {
        var games = new[]
        {
            new LibraryEntry(GameSystem.GameBoy, "Pokémon Red Version", "", "USA", 1, "GameBoy/POKEMON_RED.gb", "00", DateTimeOffset.UnixEpoch, "red.gb"),
        };
        Assert.Equal("Pokémon Red Version", VaultService.FromGameTitle("POKEMON_RED", games));
        NoHeaderName(VaultService.FromGameTitle("POKEMON_RED", []));
    }

    [Fact]
    public void ATransferPlanNamesBothGamesByTitle()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-titles-").FullName;
        var from = Path.Combine(dir, "POKEMON_RED.gb");
        var to = Path.Combine(dir, "POKEMON_RED_2.gb");
        File.WriteAllBytes(from, new byte[16]);
        File.WriteAllBytes(to, new byte[16]);
        var plan = GameTransfer.Plan(GameTransferKind.PalPark, from, 0, 0, to, gameRunning: () => false);
        Assert.False(plan.Ok); // no saves: refused, but the names are still the titles
        NoHeaderName(plan.FromGame);
        Assert.Equal("Pokémon Red Version", plan.FromGame);
    }

    [Fact]
    public void NoDisplayStringPrintsTheStoredGameStemRaw()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Tallgrass.sln")))
        {
            root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("repo root");
        }

        // An interpolation hole or concatenation that prints a stored VaultEntry.FromGame stem itself (not FromGameTitle). A transfer
        // plan's FromGame is already the title (GameTransfer.Plan). Allowed: the --vault-list CLI line and the CSV export (data, not the screen).
        var allowed = new[] { "Vault.cs", "CollectionCsv.cs" };
        var raw = new System.Text.RegularExpressions.Regex(@"(?<![Pp]lan)\.FromGame\s*\)?\s*\}|\+\s*[\w.]+(?<![Pp]lan)\.FromGame\b(?!\w)");
        var hits = new List<string>();
        foreach (var project in new[] { "Tallgrass.App", "Tallgrass.Core" })
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", project), "*.cs", SearchOption.AllDirectories))
            {
                if (allowed.Contains(Path.GetFileName(file)) || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                {
                    continue;
                }

                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                {
                    if (lines[i].Contains('"') && raw.IsMatch(lines[i]))
                    {
                        hits.Add($"{Path.GetFileName(file)}:{i + 1}: {lines[i].Trim()}");
                    }
                }
            }
        }

        Assert.True(hits.Count == 0, "ROM file stems on screen (use VaultService.FromGameTitle):\n" + string.Join("\n", hits));
    }
}
