using Abyss.Native;

namespace Abyss.Core;

/// <summary>A world's addresses: what a game names an asset by, wherever the file is.</summary>
public sealed partial class World
{
    private const string AddressSource = "address";

    /// <summary>The catalog of each pack mounted, in the order <see cref="Packs"/> has them.</summary>
    private readonly List<AssetCatalog> _catalogs = [];

    /// <summary>
    /// The file an address names: in the packs mounted, the last mounted first, and then in the
    /// project's folders; null for an address nothing has.
    /// </summary>
    /// <remarks>
    /// An address is a file's while it is ticked Addressable in the editor - its path, unless it was
    /// given another - and a built game's pack keeps it in its <see cref="AssetCatalog"/>. Where two
    /// files have one address, the first by path.
    /// </remarks>
    /// <param name="address">The address, matched exactly.</param>
    public string? Addressed(string address)
    {
        ArgumentNullException.ThrowIfNull(address);

        for (int at = _catalogs.Count - 1; at >= 0; at--)
        {
            if (_catalogs[at].Addressed(address) is string path)
            {
                return path;
            }
        }

        return SceneLoader.Database.Addressed(address) is string held && !Hidden(held) ? held : null;
    }

    /// <summary>
    /// The addressable files with a label, by path: the packs' mounted, the last mounted first, and
    /// then the project's, each once.
    /// </summary>
    /// <param name="label">The label, matched exactly.</param>
    public IReadOnlyList<string> Labeled(string label)
    {
        ArgumentNullException.ThrowIfNull(label);

        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int at = _catalogs.Count - 1; at >= 0; at--)
        {
            found.AddRange(_catalogs[at].Labeled(label).Where(seen.Add));
        }

        found.AddRange(SceneLoader.Database.Labeled(label).Where(path => !Hidden(path)).Where(seen.Add));
        return found;
    }

    /// <summary>Where the file of an identity is: in the project's folders, and then in the packs mounted; null for none.</summary>
    internal string? PathOf(AssetGuid id)
    {
        if (SceneLoader.Database.PathOf(id) is string path && !Hidden(path))
        {
            return path;
        }

        for (int at = _catalogs.Count - 1; at >= 0; at--)
        {
            if (_catalogs[at].PathOf(id) is string packed)
            {
                return packed;
            }
        }

        return null;
    }

    /// <summary>
    /// What a name a game loads by is the path of: the file at an address, with a piece of it after
    /// <c>#</c> as a path has - <c>pyramid#Mesh0/Primitive0</c> - or the file an add-on not attached
    /// lists for it or for <paramref name="id"/>, which is said; or, where nothing has the address,
    /// the name as a path.
    /// </summary>
    internal string PathByAddress(string name, AssetGuid id = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        string source = AssetDatabase.Source(name);
        string? path = Addressed(source) ?? InAddOn(id, source);
        if (path is null)
        {
            return name;
        }

        return AssetDatabase.Label(name) is string piece ? $"{path}#{piece}" : path;
    }

    /// <summary>
    /// What a key loads the path of: the file of its identity, wherever it is now, with the piece
    /// after <c>#</c> its address names - <c>models/fox.glb#Walk</c> - or, where no file has its
    /// identity, what its address is the path of, as <see cref="PathByAddress"/> says.
    /// </summary>
    internal string PathOf(AssetKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (key.Id.Known && PathOf(key.Id) is string path)
        {
            return AssetDatabase.Label(key.Address) is string piece ? $"{path}#{piece}" : path;
        }

        return PathByAddress(key.Address, key.Id);
    }

    /// <summary>
    /// The identity of the file a key names: its own, or, for a key made from an address alone, that of
    /// the file the address is the path of - in the project's folders, and then in the packs mounted;
    /// <see cref="AssetGuid.None"/> where no file has it.
    /// </summary>
    internal AssetGuid IdOf(AssetKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (key.Id.Known)
        {
            return key.Id;
        }

        string path = AssetDatabase.Source(PathByAddress(key.Address));
        if (SceneLoader.Database.IdOf(path) is { Known: true } id && !Hidden(path))
        {
            return id;
        }

        for (int at = _catalogs.Count - 1; at >= 0; at--)
        {
            if (_catalogs[at].IdOf(path) is { Known: true } packed)
            {
                return packed;
            }
        }

        return AssetGuid.None;
    }

    /// <summary>Reads the catalog of a pack just mounted; one this build cannot read is said, and lists nothing.</summary>
    private void Catalog(Pack pack)
    {
        try
        {
            _catalogs.Add(AssetCatalog.Read(pack));
        }
        catch (Exception refused) when (refused is FormatException or AbyssException)
        {
            _catalogs.Add(AssetCatalog.Empty);
            Log.Write(LogSeverity.Warning, AddressSource, $"{pack.Path}'s catalog {refused.Message}, so nothing in it is found by address");
        }
    }
}
