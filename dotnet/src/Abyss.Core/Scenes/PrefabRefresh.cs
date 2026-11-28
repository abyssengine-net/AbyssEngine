using System.Globalization;
using System.Runtime.InteropServices;

namespace Abyss.Core.Scenes;

/// <summary>
/// The prefabs a world's instances were built from, as they were then: what tells a prefab that
/// has changed since from one that has not, and what an instance's changes are read against.
/// </summary>
/// <remarks>
/// <para>
/// <b>Kept because the file is not.</b> When a prefab changes - a model imported again, a
/// <c>.prefab</c> written - its file says what it is now, and what the instances in the world
/// were built of is gone from the disk. Telling what a scene changed inside an instance from what
/// the prefab changed needs the prefab as the instance was built of it; so every document a build
/// reads is kept the first time, and replaced only when the instances have been brought up to
/// date with another (<see cref="Settle"/>).
/// </para>
/// <para>Any thread.</para>
/// </remarks>
public sealed class BuiltPrefabs
{
    private readonly Dictionary<AssetGuid, SceneDocument> _built = [];
    private readonly Lock _gate = new();

    /// <summary>How many prefabs are kept.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _built.Count;
            }
        }
    }

    /// <summary>
    /// Prefabs read from <paramref name="current"/>, each kept the first time it is: what a build
    /// reads through.
    /// </summary>
    public IPrefabSource Reading(IPrefabSource current)
    {
        ArgumentNullException.ThrowIfNull(current);
        return new Through(this, current, keep: true);
    }

    /// <summary>
    /// Prefabs as the world's instances were built of them, where they were, and from
    /// <paramref name="current"/> otherwise: what a capture reads what a scene changed against.
    /// </summary>
    public IPrefabSource Before(IPrefabSource current)
    {
        ArgumentNullException.ThrowIfNull(current);
        return new Through(this, current, keep: false);
    }

    /// <summary>The prefabs kept that <paramref name="current"/> says otherwise of now.</summary>
    /// <remarks>
    /// A prefab <paramref name="current"/> cannot read - deleted, or moved out of the project - is
    /// not among them: its instances keep what they were built of, as a scene opened now would
    /// keep nothing.
    /// </remarks>
    public IReadOnlyList<AssetGuid> Changed(IPrefabSource current) => Changed(current, []);

    /// <summary>
    /// The prefabs kept that <paramref name="current"/> says otherwise of now, and into
    /// <paramref name="unread"/> each kept one it cannot read, with why: its instances keep what they
    /// were built of, which is worth saying of a file written wrong.
    /// </summary>
    /// <param name="current">Where the prefabs are read now.</param>
    /// <param name="unread">Where each prefab that could not be read is put, with why, in the words of <paramref name="current"/>.</param>
    public IReadOnlyList<AssetGuid> Changed(IPrefabSource current, ICollection<(AssetGuid Prefab, string Why)> unread)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(unread);

        KeyValuePair<AssetGuid, SceneDocument>[] kept;
        lock (_gate)
        {
            kept = [.. _built];
        }

        var changed = new List<AssetGuid>();
        foreach ((AssetGuid id, SceneDocument was) in kept)
        {
            if (current.Open(id, null, out string why) is not SceneDocument now)
            {
                unread.Add((id, why));
            }
            else if (!string.Equals(SceneJson.ToJson(now), SceneJson.ToJson(was), StringComparison.Ordinal))
            {
                changed.Add(id);
            }
        }

        return changed;
    }

    /// <summary>Keeps <paramref name="now"/> as what a prefab's instances are built of from here on.</summary>
    public void Settle(AssetGuid id, SceneDocument now)
    {
        ArgumentNullException.ThrowIfNull(now);

        lock (_gate)
        {
            _built[id] = now;
        }
    }

    /// <summary>Forgets every prefab, as opening another scene does.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _built.Clear();
        }
    }

    private sealed class Through(BuiltPrefabs built, IPrefabSource current, bool keep) : IPrefabSource
    {
        public SceneDocument? Open(AssetGuid id, string? path, out string why)
        {
            if (id.Known)
            {
                lock (built._gate)
                {
                    if (!keep && built._built.TryGetValue(id, out SceneDocument? was))
                    {
                        why = string.Empty;
                        return was;
                    }
                }
            }

            SceneDocument? read = current.Open(id, path, out why);

            if (keep && read is not null && id.Known)
            {
                lock (built._gate)
                {
                    built._built.TryAdd(id, read);
                }
            }

            return read;
        }
    }
}

/// <summary>What bringing a scene's instances up to date with their prefabs did.</summary>
/// <param name="Instances">How many instances were built again.</param>
/// <param name="Remade">Each entity of them that is still there, as the entity it was and the one it is now.</param>
/// <param name="Notes">What could not be carried over, in words.</param>
public sealed record PrefabRefreshed(
    int Instances,
    IReadOnlyList<(ulong Was, ulong Is)> Remade,
    IReadOnlyList<string> Notes);

/// <summary>
/// Brings a scene's instances up to date with prefabs that changed since they were built, keeping
/// what the scene changed in each.
/// </summary>
/// <remarks>
/// <para>
/// <b>Each instance is written down and built again.</b> What the scene changed inside it is read
/// against the prefab as the instance was built of it - the one thing that tells a change of the
/// scene's from one of the prefab's - and the instance is built again of the prefab as it is now,
/// with those changes, where it was among its siblings, under the id it had. Its parts keep their
/// ids too, being the prefab's, so each entity of it still there is told as the entity it was and
/// the one it is now, which is what an editor's undo and its pick follow.
/// </para>
/// <para>
/// <b>An instance of a prefab that holds the changed one is built again too</b>, since what it
/// holds is part of it; and one inside an instance built again is built with it.
/// </para>
/// <para>
/// <b>An entity is told by its names from the instance's root down</b>, not by its own alone: one
/// prefab put inside an instance of itself names its parts as the outer instance names its own.
/// </para>
/// </remarks>
public static class PrefabRefresh
{
    /// <summary>Builds again every instance in a scene of a prefab that changed, or of one holding one.</summary>
    /// <param name="world">The world the scene is in.</param>
    /// <param name="scene">The scene.</param>
    /// <param name="changed">The prefabs that changed.</param>
    /// <param name="before">The prefabs as the instances were built of them; see <see cref="BuiltPrefabs.Before"/>.</param>
    /// <param name="now">The prefabs as they are now.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    public static PrefabRefreshed Refresh(
        World world,
        SceneId scene,
        IReadOnlyCollection<AssetGuid> changed,
        IPrefabSource before,
        IPrefabSource now,
        AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(database);

        var notes = new List<string>();
        var remade = new List<(ulong Was, ulong Is)>();

        if (changed.Count == 0)
        {
            return new PrefabRefreshed(0, remade, notes);
        }

        ulong[] entities = SceneFile.EntitiesIn(world, scene);
        Dictionary<ulong, AssetGuid> instances = SceneFile.Instanced(world, entities);

        var parents = new Dictionary<ulong, ulong>(entities.Length);
        var children = new Dictionary<ulong, List<ulong>>();
        foreach (ulong entity in entities)
        {
            if (world.ParentOf(entity) is not ulong parent)
            {
                continue;
            }

            parents[entity] = parent;
            if (!children.TryGetValue(parent, out List<ulong>? under))
            {
                under = [];
                children[parent] = under;
            }

            under.Add(entity);
        }

        var holds = new Dictionary<AssetGuid, bool>();
        var set = new HashSet<AssetGuid>(changed);

        // Outermost first: one inside another is built again with it, and is gone by its turn.
        ulong[] affected =
        [
            .. instances
                .Where(instance => Holds(instance.Value, set, before, holds, []))
                .Select(instance => instance.Key)
                .OrderBy(root => Depth(root, parents)),
        ];

        var gone = new HashSet<ulong>();
        int built = 0;

        foreach (ulong root in affected)
        {
            if (gone.Contains(root))
            {
                continue;
            }

            ulong[] subtree = [.. Below(root, children)];
            gone.UnionWith(subtree);

            // Its parent is not among what is written, which a capture says of a scene; here it is
            // where the instance goes back, so that is not news.
            // And what its parts name outside it, a body in the scene a joint holds on to, which a
            // capture of it alone writes as none, said so: given back to what they are built again as.
            SceneCapture captured = SceneFile.Capture(world, subtree, database, before);
            bool parented = parents.ContainsKey(root);
            notes.AddRange(captured.Notes.Where(note =>
                !(parented && note == SceneFile.ParentOutside) && !note.EndsWith(SceneFile.EntityOutside, StringComparison.Ordinal)));
            Again(world, scene, root, subtree, captured.Document, database, now, remade, notes);
            built++;
        }

        // What names a part built again, from outside its instance or from another, names it as it is now.
        world.Repoint(remade);
        return new PrefabRefreshed(built, remade, notes);
    }

    /// <summary>
    /// Builds the instance whose top is <paramref name="root"/> again, as <paramref name="instance"/>
    /// says it - a scene's file of it alone, its top first - in its place among its siblings, each of
    /// its entities still there told as the entity it was and the one it is now: what taking back one
    /// change of an instance does, and putting it back.
    /// </summary>
    /// <param name="world">The world it is in.</param>
    /// <param name="root">The instance's top entity.</param>
    /// <param name="instance">What it is built again as.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where its prefab, and what it holds, are read.</param>
    public static PrefabRefreshed Rebuild(World world, ulong root, SceneDocument instance, AssetDatabase database, IPrefabSource prefabs)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(prefabs);

        var notes = new List<string>();
        var remade = new List<(ulong Was, ulong Is)>();
        Again(world, world.SceneOf(root), root, [.. PrefabUnpack.Below(world, root)], instance, database, prefabs, remade, notes);
        world.Repoint(remade);
        return new PrefabRefreshed(1, remade, notes);
    }

    /// <summary>
    /// Takes <paramref name="subtree"/>, the instance whose top is <paramref name="root"/>, out of the
    /// world and builds it again of <paramref name="instance"/> where it was, adding each entity of it
    /// still there, as it was and is, to <paramref name="remade"/>; what names outside it named again.
    /// </summary>
    private static void Again(
        World world,
        SceneId scene,
        ulong root,
        ulong[] subtree,
        SceneDocument instance,
        AssetDatabase database,
        IPrefabSource now,
        List<(ulong Was, ulong Is)> remade,
        List<string> notes)
    {
        List<(ulong Entity, ComponentId Id, int Offset, ulong Target)> beyond = Beyond(world, subtree);
        Dictionary<ulong, ulong> was = SceneFile.Named(world, subtree);
        Dictionary<ulong, string> wasAt = Paths(world, was);

        ulong token = SceneFile.NewId();
        TakenEntities taken = world.TakeEntities(root, token);
        world.ForgetEntities(token);

        SceneLoad load = SceneFile.Apply(world, instance, scene, database, now);
        notes.AddRange(load.Notes);

        Dictionary<ulong, ulong> named = SceneFile.Named(world, [.. load.Entities]);
        var found = new Dictionary<string, ulong>(named.Count);
        foreach ((ulong entity, string path) in Paths(world, named))
        {
            found.TryAdd(path, entity);
        }

        // Where the prefab moved one of its parts, by its own name, where that is one entity's
        // before and after.
        HashSet<ulong> once = Once(was.Values);
        once.IntersectWith(Once(named.Values));
        var only = new Dictionary<ulong, ulong>(named.Count);
        foreach ((ulong entity, ulong id) in named)
        {
            if (once.Contains(id))
            {
                only[id] = entity;
            }
        }

        var again = new Dictionary<ulong, ulong>(wasAt.Count);
        foreach ((ulong entity, string path) in wasAt)
        {
            if (found.TryGetValue(path, out ulong rebuilt) || only.TryGetValue(was[entity], out rebuilt))
            {
                remade.Add((entity, rebuilt));
                again[entity] = rebuilt;
            }
        }

        var slot = new byte[8];
        foreach ((ulong entity, ComponentId id, int offset, ulong target) in beyond)
        {
            if (again.TryGetValue(entity, out ulong rebuilt) && world.ComponentsOf(rebuilt).Contains(id))
            {
                MemoryMarshal.Write(slot, target);
                world.WriteComponent(rebuilt, id, offset, slot);
            }
        }

        ulong placed = wasAt.TryGetValue(root, out string? own) && found.TryGetValue(own, out ulong back)
            ? back
            : load.Entities.Count > 0 ? load.Entities[0] : 0;

        if (placed != 0)
        {
            world.Place(placed, taken.Was.Parent, taken.Was.Before, keepWorld: false);
        }
    }

    /// <summary>
    /// Each field of these entities naming an entity outside them, where it is and what it names:
    /// one whole number of eight bytes its hints say is an <see cref="EntityRef"/>.
    /// </summary>
    private static List<(ulong Entity, ComponentId Id, int Offset, ulong Target)> Beyond(World world, ulong[] subtree)
    {
        var beyond = new List<(ulong Entity, ComponentId Id, int Offset, ulong Target)>();
        var inside = new HashSet<ulong>(subtree);

        foreach (ulong entity in subtree)
        {
            foreach (ComponentId id in world.ComponentsOf(entity))
            {
                IReadOnlyList<FieldHint> hints = world.HintsOf(id);
                if (!hints.Any(static hint => hint.Entity) || world.LayoutOf(id) is not ComponentLayout layout)
                {
                    continue;
                }

                var bytes = new byte[world.SizeOf(id) ?? 0];
                world.ReadComponent(entity, id, bytes);
                foreach (ComponentField field in layout.Fields)
                {
                    if (field is { Kind: FieldKind.U64, Count: 1 } && hints.Any(hint => hint.Entity && hint.Field == field.Name)
                        && MemoryMarshal.Read<ulong>(bytes.AsSpan(field.Offset)) is not 0 and ulong target && !inside.Contains(target))
                    {
                        beyond.Add((entity, id, field.Offset, target));
                    }
                }
            }
        }

        return beyond;
    }

    /// <summary>Whether a prefab is one of those that changed, or holds one of them, at any depth.</summary>
    private static bool Holds(
        AssetGuid prefab,
        HashSet<AssetGuid> changed,
        IPrefabSource before,
        Dictionary<AssetGuid, bool> known,
        HashSet<AssetGuid> asking)
    {
        if (changed.Contains(prefab))
        {
            return true;
        }

        if (known.TryGetValue(prefab, out bool answer))
        {
            return answer;
        }

        // A ring is refused when it is built, so it holds nothing here.
        if (!asking.Add(prefab) || before.Open(prefab, null, out _) is not SceneDocument document)
        {
            return false;
        }

        answer = document.Assets.Exists(asset =>
            asset.Kind == SceneAssetKind.Prefab && asset.Guid.Known && Holds(asset.Guid, changed, before, known, asking));
        asking.Remove(prefab);
        known[prefab] = answer;
        return answer;
    }

    /// <summary>
    /// Each named entity's names from the topmost of them down to its own: what tells apart two
    /// entities one prefab named alike, one in each of two instances of it.
    /// </summary>
    private static Dictionary<ulong, string> Paths(World world, Dictionary<ulong, ulong> named)
    {
        var paths = new Dictionary<ulong, string>(named.Count);
        foreach (ulong entity in named.Keys)
        {
            PathOf(entity);
        }

        return paths;

        string PathOf(ulong entity)
        {
            if (paths.TryGetValue(entity, out string? known))
            {
                return known;
            }

            string own = named[entity].ToString(CultureInfo.InvariantCulture);
            string path = world.ParentOf(entity) is ulong parent && named.ContainsKey(parent)
                ? $"{PathOf(parent)}/{own}"
                : own;
            paths[entity] = path;
            return path;
        }
    }

    /// <summary>The names among these that only one entity has.</summary>
    private static HashSet<ulong> Once(IEnumerable<ulong> names)
    {
        var seen = new HashSet<ulong>();
        var twice = new HashSet<ulong>();
        foreach (ulong name in names)
        {
            if (!seen.Add(name))
            {
                twice.Add(name);
            }
        }

        seen.ExceptWith(twice);
        return seen;
    }

    /// <summary>How many ancestors an entity has.</summary>
    private static int Depth(ulong entity, Dictionary<ulong, ulong> parents)
    {
        int depth = 0;
        for (ulong at = entity; parents.TryGetValue(at, out ulong parent) && depth <= parents.Count; at = parent)
        {
            depth++;
        }

        return depth;
    }

    /// <summary>An entity and everything under it, parents before their children.</summary>
    private static List<ulong> Below(ulong root, Dictionary<ulong, List<ulong>> children)
    {
        var found = new List<ulong> { root };
        for (int at = 0; at < found.Count; at++)
        {
            if (children.TryGetValue(found[at], out List<ulong>? under))
            {
                found.AddRange(under);
            }
        }

        return found;
    }
}
