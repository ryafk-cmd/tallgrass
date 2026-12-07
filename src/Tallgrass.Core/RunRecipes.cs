using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Tallgrass.Core;

/// <summary>Task V122-2: the four challenge switches of a run recipe (the same four a <see cref="NuzlockeRules"/> has).</summary>
public sealed record RunRecipeRules
{
    [JsonPropertyName("dupesClause")]
    public bool DupesClause { get; init; } = true;

    [JsonPropertyName("firstEncounterOnly")]
    public bool FirstEncounterOnly { get; init; } = true;

    [JsonPropertyName("levelCaps")]
    public bool LevelCaps { get; init; }

    [JsonPropertyName("noBattleItems")]
    public bool NoBattleItems { get; init; }

    [JsonPropertyName("shinyClause")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ShinyClause { get; init; }

    [JsonPropertyName("giftStaticClause")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool GiftStaticClause { get; init; }

    [JsonPropertyName("evolutionFamilyDupes")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool EvolutionFamilyDupes { get; init; }
}

/// <summary>Task V122-2: a challenge setup as one small rules file (<c>recipes/&lt;name&gt;.tgrecipe</c>, <see cref="VersionedJson"/>).
/// <see cref="Version"/> is the recipe format (1): a later Tallgrass can add rule keys (Shiny rules are not in v1) without breaking old files.
/// <see cref="BuiltIn"/> recipes are code, never files, and cannot be changed or deleted.</summary>
public sealed record RunRecipe
{
    [JsonPropertyName("version")]
    public int Version { get; init; } = RunRecipes.FormatVersion;

    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("rules")]
    public RunRecipeRules Rules { get; init; } = new();

    [JsonIgnore]
    public bool BuiltIn { get; init; }
}

/// <summary>The result of reading a recipe: the recipe, or the one plain line that says what is wrong.</summary>
public sealed record RunRecipeParse(RunRecipe? Recipe, string? Problem);

public static class RunRecipes
{
    public const int FormatVersion = 1;
    public const string Extension = ".tgrecipe";
    public const int MaxFileBytes = 16 * 1024;
    public const int MaxNameLength = 40;

    public static RunRecipe Classic { get; } = new() { Name = "Classic", BuiltIn = true };

    public static RunRecipe Hardcore { get; } = new() { Name = "Hardcore", BuiltIn = true, Rules = new RunRecipeRules { LevelCaps = true, NoBattleItems = true } };

    public static IReadOnlyList<RunRecipe> BuiltIns { get; } = [Classic, Hardcore];

    private static readonly string[] TopKeys = ["version", "name", "rules"];
    private static readonly string[] RuleKeys = ["dupesClause", "firstEncounterOnly", "levelCaps", "noBattleItems"];
    private static readonly string[] OptionalRuleKeys = ["shinyClause", "giftStaticClause", "evolutionFamilyDupes"];

    /// <summary>The rules a run uses for this recipe: Preset "Custom" plus the recipe's name.</summary>
    public static NuzlockeRules Apply(RunRecipe recipe) =>
        NuzlockeRules.Custom(
            recipe.Rules.DupesClause,
            recipe.Rules.FirstEncounterOnly,
            recipe.Rules.LevelCaps,
            recipe.Rules.NoBattleItems,
            recipe.Rules.ShinyClause,
            recipe.Rules.GiftStaticClause,
            recipe.Rules.EvolutionFamilyDupes) with { RecipeName = recipe.Name };

    /// <summary>What is wrong with this recipe name (the one plain line the page shows), or null when it can be used.</summary>
    public static string? NameProblem(string? name)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0)
        {
            return "Give the recipe a name.";
        }

        if (trimmed.Length > MaxNameLength)
        {
            return $"Use {MaxNameLength} characters or fewer.";
        }

        return trimmed.Any(char.IsControl) ? "Use letters, numbers and punctuation only." : null;
    }

    /// <summary>Reads a recipe from file text: a <see cref="VersionedJson"/> envelope (<c>schemaVersion</c> + <c>data</c>) or the bare data.
    /// Every key is checked: unknown keys, missing keys and wrong types are refused with a line-numbered reason. Size is capped at 16 KiB.</summary>
    public static RunRecipeParse Parse(string text)
    {
        if (Encoding.UTF8.GetByteCount(text) > MaxFileBytes)
        {
            return Fail("The file is too big for a recipe (16 KiB at most).");
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return Fail(ex is JsonException { LineNumber: { } line } ? $"Line {line + 1}: this is not a valid recipe file." : "This is not a valid recipe file.");
        }

        if (root is not JsonObject top)
        {
            return Fail("Line 1: a recipe file holds one object.");
        }

        var data = top;
        if (top.ContainsKey("schemaVersion") || top.ContainsKey("data"))
        {
            if (top.Count != 2 || top["schemaVersion"] is not JsonValue sv || !sv.TryGetValue<int>(out var schema) || top["data"] is not JsonObject inner)
            {
                return Fail($"Line {LineOf(text, top.ContainsKey("data") ? "schemaVersion" : "data")}: expected schemaVersion and data.");
            }

            if (schema > VersionedJson.Current)
            {
                return Fail("This recipe was made by a newer Tallgrass.");
            }

            data = inner;
        }

        if (data.Select(p => p.Key).FirstOrDefault(k => !TopKeys.Contains(k)) is { } unknown)
        {
            return Fail($"Line {LineOf(text, unknown)}: unknown setting \"{Shorten(unknown)}\".");
        }

        if (data["version"] is not JsonValue ver || !ver.TryGetValue<int>(out var version) || version < 1)
        {
            return Fail($"Line {LineOf(text, "version")}: version must be a number.");
        }

        if (version > FormatVersion)
        {
            return Fail("This recipe was made by a newer Tallgrass.");
        }

        if (data["name"] is not JsonValue nameValue || !nameValue.TryGetValue<string>(out var name))
        {
            return Fail($"Line {LineOf(text, "name")}: name must be text.");
        }

        if (NameProblem(name) is { } nameProblem)
        {
            return Fail($"Line {LineOf(text, "name")}: {nameProblem}");
        }

        if (data["rules"] is not JsonObject rules)
        {
            return Fail($"Line {LineOf(text, "rules")}: rules must hold the four switches.");
        }

        if (rules.Select(p => p.Key).FirstOrDefault(k => !RuleKeys.Contains(k) && !OptionalRuleKeys.Contains(k)) is { } unknownRule)
        {
            return Fail($"Line {LineOf(text, unknownRule)}: unknown rule \"{Shorten(unknownRule)}\".");
        }

        var values = new bool[RuleKeys.Length];
        for (var i = 0; i < RuleKeys.Length; i++)
        {
            if (rules[RuleKeys[i]] is not JsonValue v || !v.TryGetValue<bool>(out values[i]))
            {
                return Fail($"Line {LineOf(text, rules.ContainsKey(RuleKeys[i]) ? RuleKeys[i] : "rules")}: {RuleKeys[i]} must be true or false.");
            }
        }

        var optionalValues = new bool[OptionalRuleKeys.Length];
        for (var i = 0; i < OptionalRuleKeys.Length; i++)
        {
            var key = OptionalRuleKeys[i];
            if (!rules.ContainsKey(key))
            {
                continue;
            }

            if (rules[key] is not JsonValue ov || !ov.TryGetValue<bool>(out optionalValues[i]))
            {
                return Fail($"Line {LineOf(text, key)}: {key} must be true or false.");
            }
        }

        return new RunRecipeParse(new RunRecipe
        {
            Version = version,
            Name = name.Trim(),
            Rules = new RunRecipeRules
            {
                DupesClause = values[0],
                FirstEncounterOnly = values[1],
                LevelCaps = values[2],
                NoBattleItems = values[3],
                ShinyClause = optionalValues[0],
                GiftStaticClause = optionalValues[1],
                EvolutionFamilyDupes = optionalValues[2],
            },
        }, null);
    }

    private static RunRecipeParse Fail(string problem) => new(null, problem);

    private static string Shorten(string s) => s.Length <= 20 ? s : s[..20] + "...";

    /// <summary>The 1-based line where <c>"key"</c> first appears, or 1.</summary>
    private static int LineOf(string text, string key)
    {
        var at = text.IndexOf($"\"{key}\"", StringComparison.Ordinal);
        return at < 0 ? 1 : 1 + text.AsSpan(0, at).Count('\n');
    }
}

/// <summary>Task V122-2: the player's own recipes, one <c>.tgrecipe</c> file each under the library's <c>recipes</c> folder. Built-ins
/// (Classic, Hardcore) come from code and are listed first. Add and Import never overwrite a recipe; a file that does not pass
/// <see cref="RunRecipes.Parse"/> is left alone and not listed. Offline, no UI (the page is V122-3).</summary>
public sealed class RunRecipeStore(string libraryRoot)
{
    public const string FolderName = "recipes";
    public const int MaxRecipes = 100;

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    /// <summary>The built-ins, then the player's recipes by name. <paramref name="onSkipped"/> gets the path and reason of a file that is not a usable recipe.</summary>
    public IReadOnlyList<RunRecipe> List(Action<string, string>? onSkipped = null)
    {
        var mine = new List<RunRecipe>();
        if (Directory.Exists(FolderPath))
        {
            foreach (var path in Directory.EnumerateFiles(FolderPath, "*" + RunRecipes.Extension).Order(StringComparer.OrdinalIgnoreCase))
            {
                var parsed = ReadFile(path);
                if (parsed.Recipe is { } recipe && !IsBuiltInName(recipe.Name))
                {
                    mine.Add(recipe);
                }
                else
                {
                    onSkipped?.Invoke(path, parsed.Problem ?? "That name belongs to a built-in recipe.");
                }
            }
        }

        return [.. RunRecipes.BuiltIns, .. mine.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)];
    }

    public RunRecipe? Find(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : List().FirstOrDefault(r => SameName(r.Name, name));

    /// <summary>Saves a new recipe. Throws <see cref="ArgumentException"/> with the plain line when the name is bad or taken, or the limit is reached.</summary>
    public RunRecipe Add(string name, RunRecipeRules rules)
    {
        var recipe = new RunRecipe { Name = (name ?? "").Trim(), Rules = rules };
        if (Problem(recipe) is { } problem)
        {
            throw new ArgumentException(problem);
        }

        Write(recipe);
        return recipe;
    }

    /// <summary>Changes the rules (and optionally the name) of one of the player's recipes. False when it does not exist; a built-in or a taken name throws.</summary>
    public bool Update(string name, string newName, RunRecipeRules rules)
    {
        if (IsBuiltInName(name))
        {
            throw new ArgumentException("Built-in recipes cannot be changed. Duplicate it instead.");
        }

        var hit = OwnFiles().FirstOrDefault(f => SameName(f.Recipe.Name, name));
        if (hit.Path is null)
        {
            return false;
        }

        var recipe = new RunRecipe { Name = (newName ?? "").Trim(), Rules = rules };
        var problem = SameName(name, recipe.Name) ? RunRecipes.NameProblem(recipe.Name) : Problem(recipe);
        if (problem is not null)
        {
            throw new ArgumentException(problem);
        }

        Write(recipe);
        if (!string.Equals(hit.Path, PathFor(recipe.Name), StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(hit.Path);
        }

        return true;
    }

    /// <summary>A copy of any recipe (built-in too) under a new name.</summary>
    public RunRecipe Duplicate(string name, string newName)
    {
        var source = Find(name) ?? throw new ArgumentException("That recipe no longer exists.");
        return Add(newName, source.Rules);
    }

    /// <summary>Deletes one of the player's recipes. False when it does not exist; a built-in throws.</summary>
    public bool Remove(string name)
    {
        if (IsBuiltInName(name))
        {
            throw new ArgumentException("Built-in recipes cannot be deleted.");
        }

        var hit = OwnFiles().FirstOrDefault(f => SameName(f.Recipe.Name, name));
        if (hit.Path is null)
        {
            return false;
        }

        File.Delete(hit.Path);
        return true;
    }

    /// <summary>Imports recipe file text as a new recipe. Never overwrites: a name already in use is refused with a line the page can show.
    /// Pass <paramref name="renameTo"/> to import under another name.</summary>
    public RunRecipeParse Import(string text, string? renameTo = null)
    {
        var parsed = RunRecipes.Parse(text);
        if (parsed.Recipe is not { } recipe)
        {
            return parsed;
        }

        if (renameTo is not null)
        {
            recipe = recipe with { Name = renameTo.Trim() };
        }

        if (Problem(recipe) is { } problem)
        {
            return new RunRecipeParse(null, problem);
        }

        Write(recipe);
        return new RunRecipeParse(recipe, null);
    }

    /// <summary>Imports a file from disk. A file over the size cap is refused without being loaded.</summary>
    public RunRecipeParse ImportFile(string path, string? renameTo = null)
    {
        var read = ReadText(path);
        return read.Problem is not null ? read : Import(File.ReadAllText(path), renameTo);
    }

    /// <summary>Writes a recipe (built-in or the player's) to <paramref name="destination"/> as a .tgrecipe file (a path the caller chose).</summary>
    public void Export(string name, string destination)
    {
        var recipe = Find(name) ?? throw new ArgumentException("That recipe no longer exists.");
        VersionedJson.Write(destination, recipe);
    }

    /// <summary>Task V122-3: <paramref name="baseName"/> if no recipe uses it, else "name 2", "name 3" ... (cut so the result still fits the name limit).</summary>
    public string UniqueName(string baseName)
    {
        var taken = List().Select(r => r.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var trimmed = baseName.Trim();
        if (!taken.Contains(trimmed))
        {
            return trimmed;
        }

        for (var n = 2; ; n++)
        {
            var suffix = " " + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var candidate = (trimmed.Length + suffix.Length > RunRecipes.MaxNameLength ? trimmed[..(RunRecipes.MaxNameLength - suffix.Length)] : trimmed) + suffix;
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    /// <summary>Task V122-3: the rules a run gets when the player picks Custom: the game's chosen recipe, or the plain Custom rules when
    /// none is chosen or it no longer exists.</summary>
    public NuzlockeRules CustomRules(string? recipeName) =>
        Find(recipeName) is { } recipe ? RunRecipes.Apply(recipe) : NuzlockeRules.FromPreset("Custom");

    public string PathFor(string name) => Path.Combine(FolderPath, SafeFileName(name));

    /// <summary>The recipe file name for a recipe name: letters, digits, - and _ kept, anything else becomes _, plus a short hash of the
    /// lower-cased name so two names that differ only in punctuation never share a file.</summary>
    public static string SafeFileName(string name)
    {
        var trimmed = name.Trim();
        var safe = new string([.. trimmed.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(trimmed.ToLowerInvariant())))[..6].ToLowerInvariant();
        return $"{safe}-{hash}{RunRecipes.Extension}";
    }

    private static bool SameName(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool IsBuiltInName(string name) => RunRecipes.BuiltIns.Any(b => SameName(b.Name, name ?? ""));

    private string? Problem(RunRecipe recipe)
    {
        if (RunRecipes.NameProblem(recipe.Name) is { } nameProblem)
        {
            return nameProblem;
        }

        var own = OwnFiles().ToList();
        if (IsBuiltInName(recipe.Name) || own.Any(f => SameName(f.Recipe.Name, recipe.Name)))
        {
            return $"A recipe called \"{recipe.Name}\" already exists.";
        }

        return own.Count >= MaxRecipes ? $"Recipe limit reached ({MaxRecipes}). Delete one to add more." : null;
    }

    private IEnumerable<(string Path, RunRecipe Recipe)> OwnFiles()
    {
        if (!Directory.Exists(FolderPath))
        {
            yield break;
        }

        foreach (var path in Directory.EnumerateFiles(FolderPath, "*" + RunRecipes.Extension))
        {
            if (ReadFile(path).Recipe is { } recipe)
            {
                yield return (path, recipe);
            }
        }
    }

    /// <summary>Checks a file can be read at all and is not over the size cap; Problem is null when it can.</summary>
    private static RunRecipeParse ReadText(string path)
    {
        try
        {
            return new FileInfo(path).Length > RunRecipes.MaxFileBytes
                ? new RunRecipeParse(null, "The file is too big for a recipe (16 KiB at most).")
                : new RunRecipeParse(null, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RunRecipeParse(null, "That file could not be read.");
        }
    }

    private static RunRecipeParse ReadFile(string path)
    {
        if (ReadText(path).Problem is { } problem)
        {
            return new RunRecipeParse(null, problem);
        }

        try
        {
            return RunRecipes.Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RunRecipeParse(null, "That file could not be read.");
        }
    }

    private void Write(RunRecipe recipe)
    {
        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(PathFor(recipe.Name), recipe);
    }
}
