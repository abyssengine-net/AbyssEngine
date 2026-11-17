using System.Text.Json;

namespace Abyss.Core;

/// <summary>One asset a catalog lists: where it is, who it is, and what it is loaded by if it is addressable.</summary>
/// <param name="Path">Its path under the assets, as the pack names it.</param>
/// <param name="Id">Its identity.</param>
/// <param name="Address">Its address and labels, or null for an asset that is not addressable.</param>
public sealed record CatalogEntry(string Path, AssetGuid Id, AssetAddress? Address);

/// <summary>
/// What a pack says of the assets it holds beside their bytes: each one's path and identity, and the
/// address and labels of each addressable one.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a built game finds an asset by</b>, with no folders and no sidecars to read: an address a
/// game names, a label it asks for, or the identity a component's <see cref="PrefabRef"/> holds. The
/// editor finds the same things in its <see cref="AssetDatabase"/>, which this is written from.
/// </para>
/// <para>
/// Words, as the build's settings are: <c>abyssCatalog</c> says which version, and each asset is an
/// object of its path, its identity and, when it is addressable, its address and its labels.
/// </para>
/// </remarks>
public sealed class AssetCatalog
{
    /// <summary>What a pack calls its catalog; no asset is called so, as every asset has an extension.</summary>
    public const string PathName = "catalog";

    /// <summary>The version of the catalog's words, so a later one can be refused rather than misread.</summary>
    public const int Version = 1;

    private readonly Dictionary<AssetGuid, string> _byId = [];
    private readonly Dictionary<string, string> _byAddress = new(StringComparer.Ordinal);

    private AssetCatalog(IReadOnlyList<CatalogEntry> entries)
    {
        Entries = entries;
        foreach (CatalogEntry entry in entries)
        {
            if (entry.Id.Known)
            {
                _byId.TryAdd(entry.Id, entry.Path);
            }

            if (entry.Address is { } address)
            {
                _byAddress.TryAdd(address.Address, entry.Path);
            }
        }
    }

    /// <summary>A catalog listing nothing: what a pack written before catalogs has.</summary>
    public static AssetCatalog Empty { get; } = new([]);

    /// <summary>Every asset it lists, in order of their paths.</summary>
    public IReadOnlyList<CatalogEntry> Entries { get; }

    /// <summary>The catalog of the files at <paramref name="paths"/>, as <paramref name="database"/> knows them.</summary>
    /// <param name="database">The project's files: each one's identity, address and labels.</param>
    /// <param name="paths">The files to list: what a pack holds.</param>
    public static AssetCatalog Of(AssetDatabase database, IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(paths);

        return new([.. paths
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(path => new CatalogEntry(path, database.IdOf(path), database.AddressOf(path)))]);
    }

    /// <summary>The same catalog listing only the assets at <paramref name="paths"/>: what a pack was given of what it was to hold.</summary>
    public AssetCatalog Holding(IReadOnlySet<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return new([.. Entries.Where(entry => paths.Contains(entry.Path))]);
    }

    /// <summary>Where the asset of an identity is, or null for one the catalog does not list.</summary>
    public string? PathOf(AssetGuid id) => _byId.TryGetValue(id, out string? path) ? path : null;

    /// <summary>The asset an address names, the first by path where two have one; null for none.</summary>
    /// <param name="address">The address, matched exactly.</param>
    public string? Addressed(string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return _byAddress.TryGetValue(address, out string? path) ? path : null;
    }

    /// <summary>The addressable assets with a label, by path, in order of their paths.</summary>
    /// <param name="label">The label, matched exactly.</param>
    public IReadOnlyList<string> Labeled(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return [.. Entries
            .Where(entry => entry.Address is { } address && address.Labels.Contains(label, StringComparer.Ordinal))
            .Select(entry => entry.Path)];
    }

    /// <summary>The catalog as the words a pack keeps it in.</summary>
    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssCatalog", Version);
            writer.WriteStartArray("assets");
            foreach (CatalogEntry entry in Entries)
            {
                writer.WriteStartObject();
                writer.WriteString("path", entry.Path);
                writer.WriteString("id", entry.Id.ToString());
                if (entry.Address is { } address)
                {
                    writer.WriteString("address", address.Address);
                    if (address.Labels.Count > 0)
                    {
                        writer.WriteStartArray("labels");
                        foreach (string label in address.Labels)
                        {
                            writer.WriteStringValue(label);
                        }

                        writer.WriteEndArray();
                    }
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>A catalog from its words.</summary>
    /// <exception cref="FormatException">The words are not a catalog this build reads.</exception>
    public static AssetCatalog Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument read = JsonDocument.Parse(json);
            JsonElement root = read.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssCatalog", out JsonElement stamped)
                || stamped.ValueKind != JsonValueKind.Number)
            {
                throw new FormatException("it is not a catalog: it says no abyssCatalog version");
            }

            if (stamped.GetInt32() > Version)
            {
                throw new FormatException($"it is from a later build (version {stamped.GetInt32()})");
            }

            List<CatalogEntry> entries = [];
            if (root.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement asset in assets.EnumerateArray())
                {
                    string path = Text(asset, "path") ?? throw new FormatException("an asset in it has no path");
                    AssetGuid id = AssetGuid.Parse(Text(asset, "id"));
                    AssetAddress? address = null;
                    if (Text(asset, "address") is string named && AssetAddress.Problem(named) is null)
                    {
                        IEnumerable<string> labels = asset.TryGetProperty("labels", out JsonElement listed) && listed.ValueKind == JsonValueKind.Array
                            ? listed.EnumerateArray().Where(label => label.ValueKind == JsonValueKind.String).Select(label => label.GetString()!)
                            : [];
                        address = new AssetAddress(named, labels);
                    }

                    entries.Add(new CatalogEntry(path, id, address));
                }
            }

            return new AssetCatalog(entries);
        }
        catch (JsonException error)
        {
            throw new FormatException($"it cannot be read: {error.Message}", error);
        }
    }

    /// <summary>A catalog out of a pack, or <see cref="Empty"/> for a pack that holds none.</summary>
    /// <exception cref="FormatException">The pack's catalog is not one this build reads.</exception>
    public static AssetCatalog Read(Pack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);

        return pack.Find(PathName).Kind == PackEntryKind.Catalog && pack.Read(PathName) is { } bytes
            ? Parse(System.Text.Encoding.UTF8.GetString(bytes))
            : Empty;
    }

    private static string? Text(JsonElement asset, string name) =>
        asset.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
