using System.Text;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>A material file one of a model's own materials is drawn as instead.</summary>
/// <param name="Guid">The material file's identity, by which it is found wherever it has moved since.</param>
/// <param name="Path">Where it was, under the asset root, when it was chosen.</param>
public readonly record struct RemappedMaterial(AssetGuid Guid, string Path);

/// <summary>
/// The material files a model's own materials are drawn as, instead of as its import describes them:
/// each by the name the material has in the file, or by its label — <c>Material0</c> — for one it
/// names nothing. What the model's inspector's Materials section sets, and what its prefab is made
/// with.
/// </summary>
/// <remarks>
/// <para>
/// <b>By name, not place</b>, so a model exported again with its materials reordered keeps them.
/// </para>
/// <para>
/// <b>Kept in the model's sidecar</b>, in its <c>import</c> block:
/// <c>"materials": { "Body": { "guid": "…", "path": "materials/body.mat" } }</c>, only where a material
/// is given another. Only the editor reads it: the engine's import makes the same meshes either way.
/// </para>
/// </remarks>
public sealed class MaterialRemap : IEquatable<MaterialRemap>
{
    private readonly SortedDictionary<string, RemappedMaterial> _by;

    /// <summary>Each material is drawn as the import describes it: what a model nobody configured has.</summary>
    public static MaterialRemap None { get; } = new([]);

    /// <summary>Makes one of what each named material is drawn as.</summary>
    /// <param name="remapped">The material file each is drawn as, by the material's name.</param>
    public MaterialRemap(IEnumerable<KeyValuePair<string, RemappedMaterial>> remapped)
    {
        ArgumentNullException.ThrowIfNull(remapped);
        _by = new SortedDictionary<string, RemappedMaterial>(StringComparer.Ordinal);
        foreach ((string name, RemappedMaterial to) in remapped)
        {
            _by[name] = to;
        }
    }

    /// <summary>The material file each material given one is drawn as, by its name, in order.</summary>
    public IReadOnlyDictionary<string, RemappedMaterial> Materials => _by;

    /// <summary>Whether no material is given another.</summary>
    public bool SaysNothing => _by.Count == 0;

    /// <summary>The material file the material of this name is drawn as, or null for its own.</summary>
    public RemappedMaterial? Of(string name) => _by.TryGetValue(name, out RemappedMaterial to) ? to : null;

    /// <summary>The same, but the material of this name drawn as <paramref name="to"/>, or as its own for null.</summary>
    public MaterialRemap With(string name, RemappedMaterial? to)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var changed = new SortedDictionary<string, RemappedMaterial>(_by, StringComparer.Ordinal);
        if (to is { } file)
        {
            changed[name] = file;
        }
        else
        {
            changed.Remove(name);
        }

        return new MaterialRemap(changed);
    }

    /// <summary>
    /// What it says, as the cache's record of a model's prefab keeps it: each name and the identity
    /// of the file it is drawn as; empty for none, so a prefab made before it was given any is
    /// current.
    /// </summary>
    public string ToJson()
    {
        if (SaysNothing)
        {
            return string.Empty;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach ((string name, RemappedMaterial to) in _by)
            {
                writer.WriteString(name, to.Guid.ToString());
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Writes <c>"materials"</c> into a sidecar's import block, unless it says nothing.</summary>
    internal void Write(Utf8JsonWriter writer)
    {
        if (SaysNothing)
        {
            return;
        }

        writer.WriteStartObject("materials");
        foreach ((string name, RemappedMaterial to) in _by)
        {
            writer.WriteStartObject(name);
            writer.WriteString("guid", to.Guid.ToString());
            writer.WriteString("path", to.Path);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// What a sidecar's import block says each material is drawn as; none for a block that says
    /// nothing of it, and an entry that cannot be read left out, said in the notes.
    /// </summary>
    internal static MaterialRemap Read(JsonElement root, string relative, List<string> notes)
    {
        if (!root.TryGetProperty("import", out JsonElement import) || import.ValueKind != JsonValueKind.Object
            || !import.TryGetProperty("materials", out JsonElement materials))
        {
            return None;
        }

        if (materials.ValueKind != JsonValueKind.Object)
        {
            notes.Add($"'{relative}' says what its materials are drawn as with {materials.GetRawText()}, which is not one of them for each by its name");
            return None;
        }

        var read = new Dictionary<string, RemappedMaterial>(StringComparer.Ordinal);
        foreach (JsonProperty material in materials.EnumerateObject())
        {
            if (material.Value.ValueKind == JsonValueKind.Object
                && material.Value.TryGetProperty("guid", out JsonElement guid) && guid.ValueKind == JsonValueKind.String
                && material.Value.TryGetProperty("path", out JsonElement path) && path.ValueKind == JsonValueKind.String
                && AssetGuid.Parse(guid.GetString()) is { Known: true } id)
            {
                read[material.Name] = new RemappedMaterial(id, path.GetString()!);
            }
            else
            {
                notes.Add($"'{relative}' says its material '{material.Name}' is drawn as {material.Value.GetRawText()}, which names no material file by its guid and path");
            }
        }

        return new MaterialRemap(read);
    }

    /// <summary>Whether two give the same materials the same files.</summary>
    public bool Equals(MaterialRemap? other) => other is not null && _by.SequenceEqual(other._by);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as MaterialRemap);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach ((string name, RemappedMaterial to) in _by)
        {
            hash.Add(name, StringComparer.Ordinal);
            hash.Add(to);
        }

        return hash.ToHashCode();
    }
}
