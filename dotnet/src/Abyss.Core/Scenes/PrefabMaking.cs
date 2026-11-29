using Abyss.Native;

namespace Abyss.Core.Scenes;

/// <summary>An entity made a prefab: what the prefab's file says, and where the entity was.</summary>
/// <param name="Document">
/// The entity and everything under it, as a prefab's file says them: its top entity first, at the
/// origin, unturned and unscaled.
/// </param>
/// <param name="Placed">
/// Where the entity was under its parent, its own transform, which the instance taking its place is
/// put at; the identity for one with none.
/// </param>
/// <param name="Notes">What could not be written as it is, in words.</param>
public sealed record MadePrefab(SceneDocument Document, Transform Placed, IReadOnlyList<string> Notes);

/// <summary>
/// An entity and everything under it written as a prefab: what dragging one from the hierarchy onto
/// a folder makes.
/// </summary>
/// <remarks>
/// <para>
/// The top entity goes at the origin, unrotated and unscaled, since an instance is placed wherever the
/// instance is: the prefab says what its entities are and where each is relative to its top, and each
/// instance says where the top is. The entity's own placement is returned, so the instance replacing
/// it can be placed there.
/// </para>
/// <para>
/// An instance becomes a prefab of what it is now: it is unpacked while read, as Unpack does (each
/// instance inside its prefab stays one, and the scene's overrides are kept), and packed again at once,
/// so the world is unchanged. An instance nested under it stays an instance, a reference in the new
/// prefab as in a scene. An instance of a variant is unpacked through its bases, so the top of the new
/// prefab is not an instance of anything.
/// </para>
/// <para>
/// Alternatively it becomes a variant of its prefab (<see cref="CaptureVariant"/>), written as a scene
/// writes the instance, its top an instance of the prefab with its overrides, so it keeps following
/// the prefab.
/// </para>
/// </remarks>
public static class PrefabMaking
{
    /// <summary>
    /// What <paramref name="root"/> and everything under it are, as a prefab's file says them, its
    /// top at the origin; and where it was.
    /// </summary>
    /// <param name="world">The world it is in.</param>
    /// <param name="root">The entity to make a prefab of.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where the prefabs it, or what is under it, is an instance of are read.</param>
    /// <param name="writing">How the project writes its scenes, which its prefabs are written as.</param>
    /// <exception cref="AbyssException">The entity is not there, or is in no scene.</exception>
    public static MadePrefab Capture(World world, ulong root, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(prefabs);
        ArgumentNullException.ThrowIfNull(writing);

        Transform placed = world.ReadTransform(root) ?? Transform.Identity;

        // An instance of a variant unpacked is an instance of its base, which is unpacked in turn,
        // until the top is an instance of nothing: an original follows no prefab.
        var unpacks = new List<Unpacked>();
        SceneCapture captured;
        try
        {
            while (unpacks.Count < PrefabExpansion.MaximumDepth && PrefabUnpack.Unpack(world, root, completely: false, prefabs) is { } unpacked)
            {
                unpacks.Add(unpacked);
            }

            captured = Below(world, root, database, prefabs, writing);
        }
        finally
        {
            for (int at = unpacks.Count - 1; at >= 0; at--)
            {
                PrefabUnpack.Repack(world, root, unpacks[at]);
            }
        }

        return Made(captured, placed);
    }

    /// <summary>
    /// The instance topped by <paramref name="root"/> and everything under it, written as a variant of its
    /// prefab: its top an instance of that prefab with the instance's overrides and additions, at the
    /// origin; plus where it was.
    /// </summary>
    /// <remarks>
    /// Written as a scene writes an instance, against the prefab as built, so the variant holds only the
    /// differences and follows the prefab in everything else.
    /// </remarks>
    /// <param name="world">The world it is in.</param>
    /// <param name="root">The instance's top entity.</param>
    /// <param name="database">The names of all files under the asset root.</param>
    /// <param name="prefabs">Where its prefab, and the prefabs under it, are read from.</param>
    /// <param name="writing">How the project writes its scenes, which its prefabs are written as.</param>
    /// <exception cref="ArgumentException"><paramref name="root"/> is not the top of an instance.</exception>
    /// <exception cref="AbyssException">The entity is gone, or in no scene.</exception>
    public static MadePrefab CaptureVariant(World world, ulong root, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(prefabs);
        ArgumentNullException.ThrowIfNull(writing);

        if (SceneFile.PrefabOf(world, root) is null)
        {
            throw new ArgumentException("A variant is made of an instance of a prefab, and this is the top of none.", nameof(root));
        }

        Transform placed = world.ReadTransform(root) ?? Transform.Identity;
        return Made(Below(world, root, database, prefabs, writing), placed);
    }

    /// <summary>A prefab's file, written of nothing but an instance of <paramref name="basis"/>: a variant that changes nothing yet, as a new one is.</summary>
    /// <param name="basis">The prefab it is a variant of.</param>
    /// <param name="path">Where that prefab is, under the asset root.</param>
    public static SceneDocument NewVariant(AssetGuid basis, string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset
        {
            Name = Path.GetFileNameWithoutExtension(path),
            Kind = SceneAssetKind.Prefab,
            Path = path,
            Guid = basis,
        });
        document.Entities.Add(new SceneEntity { Id = SceneFile.NewId(), Prefab = document.Assets[0].Name });
        return document;
    }

    /// <summary>
    /// The prefab <paramref name="prefab"/> is a variant of - what its top entity is an instance of -
    /// or null for one that is no variant.
    /// </summary>
    public static AssetGuid? BaseOf(SceneDocument prefab)
    {
        ArgumentNullException.ThrowIfNull(prefab);
        return prefab.Entities.Find(entity => entity.Parent is null) is { Prefab: string key }
            && prefab.Assets.Find(asset => asset.Name == key && asset.Kind == SceneAssetKind.Prefab) is { Guid.Known: true } basis
            ? basis.Guid
            : null;
    }

    /// <summary><paramref name="root"/> and everything under it, written as a scene is.</summary>
    private static SceneCapture Below(World world, ulong root, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
    {
        ulong[] below = [.. PrefabUnpack.Below(world, root)];
        world.SortAsHierarchy(below);
        return SceneFile.Capture(world, below, database, prefabs, writing);
    }

    /// <summary>What was written, its top put at the origin, as a prefab's file says it.</summary>
    private static MadePrefab Made(SceneCapture captured, Transform placed)
    {
        SceneDocument document = captured.Document;
        if (document.Entities.Count > 0
            && document.Entities[0].Components.FirstOrDefault(component => component.Name == "Transform") is { } transform)
        {
            transform.Fields.RemoveAll(field => field.Name.StartsWith("translation.", StringComparison.Ordinal)
                || field.Name.StartsWith("rotation.", StringComparison.Ordinal)
                || field.Name.StartsWith("scale.", StringComparison.Ordinal));
        }

        // Its parent is the scene's, never the prefab's, which is what a prefab's top is.
        return new MadePrefab(document, placed, [.. captured.Notes.Where(note => note != SceneFile.ParentOutside)]);
    }
}
