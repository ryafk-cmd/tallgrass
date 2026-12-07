using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V122-2: run recipes (RunRecipes, RunRecipeStore).</summary>
public class RunRecipesTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-recipes-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private const string Valid = """
        {
          "version": 1,
          "name": "Ironman",
          "rules": {
            "dupesClause": false,
            "firstEncounterOnly": true,
            "levelCaps": true,
            "noBattleItems": false
          }
        }
        """;

    [Fact]
    public void BuiltInsAreListedFirstAndMatchTheNuzlockePresets()
    {
        var list = new RunRecipeStore(root).List();
        Assert.Equal(["Classic", "Hardcore"], list.Select(r => r.Name));
        Assert.All(list, r => Assert.True(r.BuiltIn));
        var hard = RunRecipes.Apply(RunRecipes.Hardcore);
        Assert.True(hard.LevelCaps);
        Assert.True(hard.NoBattleItems);
        Assert.Equal("Custom", hard.Preset);
        Assert.Equal("Hardcore", hard.RecipeName);
        var classic = RunRecipes.Apply(RunRecipes.Classic);
        Assert.Equal((NuzlockeRules.Classic.DupesClause, NuzlockeRules.Classic.FirstEncounterOnly, NuzlockeRules.Classic.LevelCaps, NuzlockeRules.Classic.NoBattleItems),
            (classic.DupesClause, classic.FirstEncounterOnly, classic.LevelCaps, classic.NoBattleItems));
        Assert.False(Directory.Exists(new RunRecipeStore(root).FolderPath));
    }

    [Fact]
    public void AddWritesAVersionedFileThatRoundTripsAndExportsTheSameWay()
    {
        var store = new RunRecipeStore(root);
        store.Add("  Ironman ", new RunRecipeRules { DupesClause = false, LevelCaps = true });
        var path = store.PathFor("Ironman");
        Assert.True(File.Exists(path));
        Assert.EndsWith(".tgrecipe", path);
        Assert.Equal(VersionedJson.Current, VersionedJson.ReadVersion(path));
        var mine = store.List()[2];
        Assert.Equal("Ironman", mine.Name);
        Assert.False(mine.Rules.DupesClause);
        Assert.True(mine.Rules.LevelCaps);
        Assert.False(mine.BuiltIn);

        var exported = Path.Combine(root, "out.tgrecipe");
        store.Export("ironman", exported);
        var other = new RunRecipeStore(Path.Combine(root, "other"));
        var imported = other.ImportFile(exported);
        Assert.Null(imported.Problem);
        Assert.Equal(mine, imported.Recipe);
    }

    [Fact]
    public void ImportAcceptsBareDataAndNeverOverwrites()
    {
        var store = new RunRecipeStore(root);
        Assert.Null(store.Import(Valid).Problem);
        var again = store.Import(Valid.Replace("false", "true"));
        Assert.Null(again.Recipe);
        Assert.Equal("A recipe called \"Ironman\" already exists.", again.Problem);
        Assert.True(store.Find("Ironman")!.Rules.FirstEncounterOnly);
        Assert.False(store.Find("Ironman")!.Rules.DupesClause);
        var renamed = store.Import(Valid, "Ironman 2");
        Assert.Null(renamed.Problem);
        Assert.Equal(["Classic", "Hardcore", "Ironman", "Ironman 2"], store.List().Select(r => r.Name));
        Assert.Equal("A recipe called \"classic\" already exists.", store.Import(Valid, "classic").Problem);
    }

    [Theory]
    [InlineData("Line 2: unknown setting \"extra\".", "{\n \"extra\": 1,\n \"version\": 1}")]
    [InlineData("Line 6: unknown rule \"shinyOnly\".", "{\n \"version\": 1,\n \"name\": \"A\",\n \"rules\": {\n  \"levelCaps\": true,\n  \"shinyOnly\": true }}")]
    [InlineData("Line 4: levelCaps must be true or false.", "{\n \"version\": 1,\n \"name\": \"A\",\n \"rules\": {\"dupesClause\": true, \"firstEncounterOnly\": true, \"levelCaps\": \"yes\", \"noBattleItems\": false}}")]
    [InlineData("Line 4: rules must hold the four switches.", "{\n \"version\": 1,\n \"name\": \"A\",\n \"rules\": 3}")]
    [InlineData("Line 3: name must be text.", "{\n \"version\": 1,\n \"name\": 7,\n \"rules\": {}}")]
    [InlineData("Line 3: Give the recipe a name.", "{\n \"version\": 1,\n \"name\": \"  \",\n \"rules\": {}}")]
    [InlineData("This recipe was made by a newer Tallgrass.", "{\"version\": 2, \"name\": \"A\", \"rules\": {}}")]
    [InlineData("Line 1: a recipe file holds one object.", "[1,2]")]
    [InlineData("Line 3: this is not a valid recipe file.", "{\n \"version\": 1,\n \"name\": ,\n}")]
    public void ImportRefusesBadFilesWithALineNumberedReason(string expected, string text)
    {
        var store = new RunRecipeStore(root);
        var result = store.Import(text);
        Assert.Null(result.Recipe);
        Assert.Equal(expected, result.Problem);
        Assert.False(Directory.Exists(store.FolderPath));
    }

    [Fact]
    public void ImportRefusesDuplicateKeysAMissingRuleANewerEnvelopeAndOversizeFiles()
    {
        var store = new RunRecipeStore(root);
        Assert.Null(store.Import("{\"version\":1,\"version\":1,\"name\":\"A\",\"rules\":{}}").Recipe);
        Assert.Equal("Line 4: levelCaps must be true or false.", store.Import(Valid.Replace("\"levelCaps\": true,", "")).Problem);
        Assert.Equal("This recipe was made by a newer Tallgrass.", store.Import("{\"schemaVersion\": 99, \"data\": {}}").Problem);
        Assert.StartsWith("Line 1: expected schemaVersion and data.", store.Import("{\"schemaVersion\": 4}").Problem);

        var big = Path.Combine(root, "big.tgrecipe");
        File.WriteAllText(big, Valid + new string(' ', RunRecipes.MaxFileBytes));
        Assert.Equal("The file is too big for a recipe (16 KiB at most).", store.ImportFile(big).Problem);
        Assert.Equal("The file is too big for a recipe (16 KiB at most).", store.Import(File.ReadAllText(big)).Problem);
        Assert.Equal("That file could not be read.", store.ImportFile(Path.Combine(root, "missing.tgrecipe")).Problem);
        Assert.False(Directory.Exists(store.FolderPath));
    }

    [Fact]
    public void BuiltInsCannotBeChangedOrDeletedButCanBeDuplicated()
    {
        var store = new RunRecipeStore(root);
        Assert.Throws<ArgumentException>(() => store.Update("Hardcore", "Hardcore", new RunRecipeRules()));
        Assert.Throws<ArgumentException>(() => store.Remove("classic"));
        Assert.Throws<ArgumentException>(() => store.Add("Classic", new RunRecipeRules()));
        var copy = store.Duplicate("Hardcore", "Hardcore mine");
        Assert.True(copy.Rules.LevelCaps);
        Assert.True(copy.Rules.NoBattleItems);
        Assert.Throws<ArgumentException>(() => store.Duplicate("Nope", "X"));
        Assert.Throws<ArgumentException>(() => store.Duplicate("Hardcore", "hardcore MINE"));
    }

    [Fact]
    public void UpdateRenameAndRemoveWorkOnTheFiles()
    {
        var store = new RunRecipeStore(root);
        store.Add("One", new RunRecipeRules());
        store.Add("Two", new RunRecipeRules());
        Assert.True(store.Update("One", "One", new RunRecipeRules { NoBattleItems = true }));
        Assert.True(store.Find("one")!.Rules.NoBattleItems);
        Assert.True(store.Update("One", "Uno", new RunRecipeRules()));
        Assert.Null(store.Find("One"));
        Assert.False(File.Exists(store.PathFor("One")));
        Assert.Throws<ArgumentException>(() => store.Update("Uno", "Two", new RunRecipeRules()));
        Assert.True(store.Update("Uno", "UNO", new RunRecipeRules()));
        Assert.Equal(["Classic", "Hardcore", "Two", "UNO"], store.List().Select(r => r.Name));
        Assert.Equal(2, Directory.GetFiles(store.FolderPath).Length);
        Assert.False(store.Update("Ghost", "Ghost", new RunRecipeRules()));
        Assert.True(store.Remove("two"));
        Assert.False(store.Remove("two"));
        Assert.Equal(["Classic", "Hardcore", "UNO"], store.List().Select(r => r.Name));
    }

    [Fact]
    public void NamesThatDifferOnlyInPunctuationGetTheirOwnFilesAndBadNamesAreRefused()
    {
        var store = new RunRecipeStore(root);
        store.Add("a b", new RunRecipeRules());
        store.Add("a-b", new RunRecipeRules { LevelCaps = true });
        store.Add("a?b", new RunRecipeRules { NoBattleItems = true });
        Assert.Equal(3, Directory.GetFiles(store.FolderPath).Length);
        Assert.Equal(new HashSet<string> { "a b", "a-b", "a?b" }, store.List().Skip(2).Select(r => r.Name).ToHashSet());
        Assert.Equal("Give the recipe a name.", Assert.Throws<ArgumentException>(() => store.Add("   ", new RunRecipeRules())).Message);
        Assert.Equal("Use 40 characters or fewer.", Assert.Throws<ArgumentException>(() => store.Add(new string('x', 41), new RunRecipeRules())).Message);
        Assert.Equal("Use letters, numbers and punctuation only.", Assert.Throws<ArgumentException>(() => store.Add("a\nb", new RunRecipeRules())).Message);
        Assert.Equal(3, Directory.GetFiles(store.FolderPath).Length);
    }

    [Fact]
    public void RecipeLimitStopsNewRecipes()
    {
        var store = new RunRecipeStore(root);
        for (var i = 0; i < RunRecipeStore.MaxRecipes; i++)
        {
            store.Add("r" + i, new RunRecipeRules());
        }

        Assert.Equal("Recipe limit reached (100). Delete one to add more.", Assert.Throws<ArgumentException>(() => store.Add("one more", new RunRecipeRules())).Message);
        Assert.Equal(102, store.List().Count);
    }

    [Fact]
    public void ABrokenFileIsLeftAloneAndReportedNotListed()
    {
        var store = new RunRecipeStore(root);
        store.Add("Good", new RunRecipeRules());
        var bad = Path.Combine(store.FolderPath, "bad.tgrecipe");
        File.WriteAllText(bad, "{ not json");
        var skipped = new List<string>();
        Assert.Equal(["Classic", "Hardcore", "Good"], store.List((p, _) => skipped.Add(Path.GetFileName(p))).Select(r => r.Name));
        Assert.Equal(["bad.tgrecipe"], skipped);
        Assert.Equal("{ not json", File.ReadAllText(bad));
    }

    [Fact]
    public void NextRunRecipeIsRememberedPerGameWithoutTouchingOtherSettings()
    {
        var rom = Path.Combine(root, "g.gba");
        File.WriteAllBytes(rom, [1, 2, 3, 4]);
        var settings = new GameSettingsStore(root);
        settings.SaveComfort(rom, new ComfortSwitches(true, false, false, false, false));
        Assert.Null(settings.Read(rom).NextRunRecipe);
        settings.SaveNextRunRecipe(rom, "  Ironman ");
        Assert.Equal("Ironman", settings.Read(rom).NextRunRecipe);
        Assert.True(settings.Read(rom).ComfortInstantText);
        settings.SaveNextRunRecipe(rom, null);
        Assert.Null(settings.Read(rom).NextRunRecipe);
        Assert.DoesNotContain("NextRunRecipe", File.ReadAllText(settings.PathFor(rom)));
    }

    [Fact]
    public void UniqueNameCountsUpAndStaysInsideTheNameLimit()
    {
        var store = new RunRecipeStore(root);
        Assert.Equal("Marathon", store.UniqueName("Marathon"));
        store.Add("Marathon", new RunRecipeRules());
        Assert.Equal("marathon 2", store.UniqueName(" marathon "));
        store.Add("Marathon 2", new RunRecipeRules());
        Assert.Equal("Marathon 3", store.UniqueName("Marathon"));
        Assert.Equal("Classic 2", store.UniqueName("Classic"));
        var longName = new string('x', RunRecipes.MaxNameLength);
        store.Add(longName, new RunRecipeRules());
        var next = store.UniqueName(longName);
        Assert.Equal(RunRecipes.MaxNameLength, next.Length);
        Assert.EndsWith(" 2", next);
        Assert.Null(RunRecipes.NameProblem(next));
    }

    [Fact]
    public void CustomRulesUseTheChosenRecipeAndFallBackToPlainCustom()
    {
        var store = new RunRecipeStore(root);
        store.Add("Ironman", new RunRecipeRules { DupesClause = false, LevelCaps = true });
        var chosen = store.CustomRules("ironman");
        Assert.Equal("Custom", chosen.Preset);
        Assert.Equal("Ironman", chosen.RecipeName);
        Assert.False(chosen.DupesClause);
        Assert.True(chosen.LevelCaps);
        foreach (var missing in new string?[] { null, "", "Gone" })
        {
            var plain = store.CustomRules(missing);
            Assert.Equal("Custom", plain.Preset);
            Assert.Null(plain.RecipeName);
            Assert.True(plain.DupesClause);
        }
    }
}
