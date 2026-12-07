using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tallgrass.Core;

/// <summary>Thrown when a manifest was written by a newer Tallgrass than this one (for example after rolling back an
/// update). The file is left untouched: guessing at a newer layout could destroy data.</summary>
public sealed class NewerSchemaException(string path, int found, int supported)
    : InvalidOperationException($"{path} has schema version {found}, newer than the {supported} this Tallgrass understands.")
{
    public int Found { get; } = found;
    public int Supported { get; } = supported;
}

/// <summary>Thrown when a manifest cannot be parsed at all (empty, cut off, not JSON, wrong shape; task V1-11). The file is left
/// untouched; <see cref="ManifestRecovery"/> moves it aside and offers a backup.</summary>
public sealed class CorruptManifestException(string path, Exception inner)
    : InvalidOperationException($"{path} is damaged and could not be read ({inner.Message}).", inner)
{
    public string ManifestPath { get; } = path;
}

/// <summary>Task V1-7: schema-versioned JSON manifests (library.json, history.json, controllers.json). Version 1 is the
/// original bare layout (a JSON array or object, no envelope); version 2 onwards wraps the same data as
/// <c>{ "schemaVersion": n, "data": ... }</c>. Reading upgrades any older file in memory through a chain of forward
/// migrations, one per version step, so an old file always loads; writing always produces the current version.</summary>
public static class VersionedJson
{
    /// <summary>The schema version every manifest is written at today. V1-15 (2 -> 3): no envelope change, but
    /// library.json entries are re-titled by the migration step the caller supplies (see LibraryImporter.MigrateEntryTitles) -
    /// controllers.json and every history.json just get re-wrapped at the new version, unchanged. D1-11 (3 -> 4): same shape again,
    /// library entries are re-titled from the ROM inside their library file (LibraryImporter.RetitleFromRomContent).</summary>
    public const int Current = 4;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>The version a file on disk carries: 1 for the legacy bare layout, else its schemaVersion. Null if the
    /// file does not exist.</summary>
    public static int? ReadVersion(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        return VersionOf(Parse(path));
    }

    /// <summary>Loads <typeparamref name="T"/> from <paramref name="path"/>, upgrading older versions. The migration
    /// for version v (taking the data shaped for v to the data shaped for v+1) is <c>migrations[v]</c>; a missing entry
    /// means the data layout did not change in that step. Returns <paramref name="fallback"/> when the file is absent
    /// or holds null.</summary>
    public static T Read<T>(string path, T fallback, IReadOnlyDictionary<int, Func<JsonNode?, JsonNode?>>? migrations = null)
    {
        if (!File.Exists(path))
        {
            return fallback;
        }

        var root = Parse(path);
        var data = Migrate(path, root, migrations);
        try
        {
            return data is null ? fallback : data.Deserialize<T>() ?? fallback;
        }
        catch (JsonException ex)
        {
            throw new CorruptManifestException(path, ex);
        }
    }

    /// <summary>Upgrades a file in place to <see cref="Current"/> (a no-op if it already is). Returns true if the file
    /// was rewritten. Throws <see cref="NewerSchemaException"/> for a newer file and leaves it untouched.</summary>
    public static bool UpgradeInPlace(string path, IReadOnlyDictionary<int, Func<JsonNode?, JsonNode?>>? migrations = null)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        var root = Parse(path);
        var version = VersionOf(root);
        if (version == Current)
        {
            return false;
        }

        var data = Migrate(path, root, migrations);
        WriteNode(path, data);
        return true;
    }

    /// <summary>Writes <paramref name="value"/> at the current schema version, via a temp file and rename so a crash
    /// mid-write never leaves a half-written manifest.</summary>
    public static void Write<T>(string path, T value) => WriteNode(path, JsonSerializer.SerializeToNode(value));

    private static void WriteNode(string path, JsonNode? data)
    {
        var envelope = new JsonObject { ["schemaVersion"] = Current, ["data"] = data };
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        AtomicFile.WriteAllText(path, envelope.ToJsonString(Indented));
    }

    private static JsonNode? Parse(string path)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(path));
        }
        catch (JsonException ex)
        {
            throw new CorruptManifestException(path, ex);
        }
    }

    private static int VersionOf(JsonNode? root) =>
        root is JsonObject o && o["schemaVersion"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : 1;

    private static JsonNode? Migrate(string path, JsonNode? root, IReadOnlyDictionary<int, Func<JsonNode?, JsonNode?>>? migrations)
    {
        var version = VersionOf(root);
        if (version > Current)
        {
            throw new NewerSchemaException(path, version, Current);
        }

        // Legacy files ARE the data; enveloped files carry it under "data".
        var data = version == 1 ? root : (root as JsonObject)?["data"]?.DeepClone();
        for (var v = version; v < Current; v++)
        {
            if (migrations is not null && migrations.TryGetValue(v, out var step))
            {
                data = step(data);
            }
        }

        return data;
    }
}
