using System.Runtime.InteropServices;

namespace Abyss.Core.Scenes;

/// <summary>
/// The mark on an entity that came from a prefab, saying which one.
/// </summary>
/// <remarks>
/// <para>
/// <b>A component, not a list the loader kept</b>, as with which scene an entity is in
/// (<see cref="SceneId"/>): a list goes stale once anything despawns or reparents, and a capture that
/// asks the world cannot be wrong either way.
/// </para>
/// <para>
/// <b>An identity, not a path or an index:</b> a component is plain bytes, and an index means something
/// only in the process that wrote it. An <see cref="AssetGuid"/> is sixteen bytes that mean the same
/// everywhere, which a file writes down already. Two <c>ulong</c>s, as a <see cref="FieldValue"/> holds
/// all 64 bits of each; only the Inspector's Debug view shows them.
/// </para>
/// <para>
/// <b>Only an instance's root carries it.</b> What is under it is known by being under it, so a capture
/// writes one reference instead of a subtree (see
/// <see cref="SceneFile.Capture(World, ReadOnlySpan{ulong}, AssetDatabase, IPrefabSource)"/>); what the
/// prefab supplied there, not the scene, carries <see cref="PrefabPart"/>.
/// </para>
/// </remarks>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct PrefabInstance
{
    /// <summary>Bytes 0 to 7 of the prefab's identity.</summary>
    public ulong Low;

    /// <summary>Bytes 8 to 15 of the prefab's identity.</summary>
    public ulong High;

    /// <summary>Marks an entity as the root of an instance of <paramref name="prefab"/>.</summary>
    /// <param name="prefab">The prefab's identity.</param>
    public PrefabInstance(AssetGuid prefab)
    {
        Low = prefab.Low;
        High = prefab.High;
    }

    /// <summary>Which prefab this entity is an instance of.</summary>
    public readonly AssetGuid Prefab => AssetGuid.FromHalves(Low, High);
}

/// <summary>
/// The mark on an entity a prefab supplied inside an instance, saying which prefab: what tells it
/// from one the scene added there.
/// </summary>
/// <remarks>
/// <para>
/// <b>What an editor locks.</b> A prefab's own entities keep its arrangement (an instance cannot remove
/// or move one, only change what it holds), while what a scene added inside is the scene's to move,
/// copy or delete.
/// </para>
/// <para>
/// Put on by a load and never written, as the file says it by what the prefab holds. The prefab is the
/// one whose file holds the entity, an inner instance's own where it supplied it; two <c>ulong</c>s, as
/// <see cref="PrefabInstance"/>'s are.
/// </para>
/// </remarks>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct PrefabPart
{
    /// <summary>Bytes 0 to 7 of the prefab's identity.</summary>
    public ulong Low;

    /// <summary>Bytes 8 to 15 of the prefab's identity.</summary>
    public ulong High;
}

/// <summary>
/// The mark on the top element of a UI template placed in another document's file, saying which
/// document it is an instance of, so the game makes that document's class for it (<see cref="GameUi"/>).
/// </summary>
/// <remarks>
/// Put on where <see cref="PrefabInstance"/> is not: on an instance a prefab's own file placed, which a
/// load marks only as the prefab's part. Put on by a load and never written; two <c>ulong</c>s, as
/// <see cref="PrefabInstance"/>'s are.
/// </remarks>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct UiTemplate
{
    /// <summary>Bytes 0 to 7 of the document's identity.</summary>
    public ulong Low;

    /// <summary>Bytes 8 to 15 of the document's identity.</summary>
    public ulong High;

    /// <summary>Which document this element's instance is of.</summary>
    public readonly AssetGuid Document => AssetGuid.FromHalves(Low, High);
}

/// <summary>
/// The name a scene file gave this entity, carried in the world so a later save writes it again.
/// </summary>
/// <remarks>
/// <para>
/// <b>An id must survive a save</b>, as overrides outside a document point inside it by id: one minted
/// fresh at each capture would silently dangle every override naming it once the prefab is saved.
/// </para>
/// <para>
/// <b>It is the id of the document owning the entity</b>, not always the one being saved: an entity a
/// prefab supplied carries the prefab's id, as an override names that; one of the scene carries the
/// scene's.
/// </para>
/// <para>
/// One <c>ulong</c>, all 64 bits held exactly by a <see cref="FieldValue"/>.
/// </para>
/// </remarks>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct SceneEntityId
{
    /// <summary>The identity, as the document writes it.</summary>
    public ulong Id;

    /// <summary>Marks an entity with the name its document gave it.</summary>
    /// <param name="id">The document-local identity.</param>
    public SceneEntityId(ulong id) => Id = id;
}

/// <summary>
/// Where a prefab reference gets the document it names.
/// </summary>
/// <remarks>
/// A seam, not a file read, so a test describes a prefab in a few lines instead of writing one to a
/// folder, and an editor refresh can stand already-built prefabs in for the files.
/// </remarks>
public interface IPrefabSource
{
    /// <summary>The document a reference names, or <c>null</c> with a reason it could not be read.</summary>
    /// <param name="id">The prefab's identity, which wins where it is known.</param>
    /// <param name="path">Where it was when the reference was written, which is the fallback.</param>
    /// <param name="why">Why nothing came back, in words for a note. Empty on success.</param>
    SceneDocument? Open(AssetGuid id, string? path, out string why);
}

/// <summary>Prefab sources that are not a folder.</summary>
public static class PrefabSource
{
    /// <summary>A source with nothing in it, which is what a world with no project has.</summary>
    /// <remarks>
    /// Every instance loaded through it is a note and no entities: a file nobody can read is not guessed at.
    /// </remarks>
    public static IPrefabSource None { get; } = new Nothing();

    private sealed class Nothing : IPrefabSource
    {
        public SceneDocument? Open(AssetGuid id, string? path, out string why)
        {
            why = "this world has no project folder behind it";
            return null;
        }
    }
}

/// <summary>
/// Prefabs read out of the project folder, found by identity first and by path second.
/// </summary>
/// <remarks>
/// As every asset reference resolves, so a prefab moved to another folder empties no scene; a reference
/// with neither is a note.
/// <para>
/// <b>A model is a prefab too</b>: the one the editor made of its import, in the cache beside the asset
/// root (<see cref="ModelPrefab"/>), found by the model's identity. A model not imported yet has none,
/// and says so.
/// </para>
/// </remarks>
public sealed class PrefabFolder : IPrefabSource
{
    private readonly AssetDatabase _database;
    private readonly string _cache;
    private readonly Dictionary<string, SceneDocument> _read = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads prefabs from the folder a database describes.</summary>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="cache">
    /// Where the imports of its models are, its whole path; null for the cache folder beside the
    /// asset root, <see cref="ModelImporter.CacheFolder"/>.
    /// </param>
    public PrefabFolder(AssetDatabase database, string? cache = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
        _cache = cache ?? Path.Combine(
            Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(database.Root)) ?? string.Empty,
            ModelImporter.CacheFolder);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// <b>Each file is read once per source</b>, so twenty instances, and nested prefabs under each, are one
    /// read. A source is made per load, so an edited prefab is seen by the next load.
    /// </remarks>
    public SceneDocument? Open(AssetGuid id, string? path, out string why)
    {
        if (_database.Resolve(id, path) is not string found || found.Length == 0)
        {
            why = "the prefab it names is not in this project";
            return null;
        }

        if (_read.TryGetValue(found, out SceneDocument? already))
        {
            why = string.Empty;
            return already;
        }

        string file = Path.Combine(
            _database.Root,
            AssetDatabase.Source(found).Replace('/', Path.DirectorySeparatorChar));

        if (ModelImporter.IsModel(found))
        {
            file = ModelImporter.PrefabOf(ModelImporter.ArtifactOf(_cache, _database.IdOf(found)));
            if (!File.Exists(file))
            {
                why = $"'{found}' has not been imported yet, so it has no prefab to build";
                return null;
            }
        }

        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read);
            SceneDocument document = SceneJson.Read(stream);
            _read[found] = document;
            why = string.Empty;
            return document;
        }
        catch (Exception error)
            when (error is IOException or UnauthorizedAccessException or SceneFormatException)
        {
            why = $"'{found}' could not be read: {error.Message}";
            return null;
        }
    }
}
