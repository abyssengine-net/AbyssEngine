namespace Abyss.Core.Scenes;

/// <summary>What unpacking an instance took from its entities and gave them: what packs it again.</summary>
/// <param name="Prefab">What it was an instance of.</param>
/// <param name="Unnamed">Each entity whose prefab's name for it was taken, and the name.</param>
/// <param name="Unparted">Each entity made the scene's that was a prefab's part, and whose; see <see cref="PrefabPart"/>.</param>
/// <param name="Marked">Each instance it held, made an instance of its own: its root, and of what.</param>
/// <param name="Unmarked">Each instance the scene added inside it that was unpacked with it: its root, and of what.</param>
public sealed record Unpacked(
    AssetGuid Prefab,
    IReadOnlyList<(ulong Entity, ulong Id)> Unnamed,
    IReadOnlyList<(ulong Entity, AssetGuid Prefab)> Unparted,
    IReadOnlyList<(ulong Entity, AssetGuid Prefab)> Marked,
    IReadOnlyList<(ulong Entity, AssetGuid Prefab)> Unmarked);

/// <summary>
/// An instance of a prefab made the scene's own entities: unpacked, each instance it held is left
/// an instance of its own prefab; unpacked completely, nothing under it is one.
/// </summary>
/// <remarks>
/// <para>
/// <b>Nothing is built again</b>: the entities stay the entities they were, drawn and placed as they
/// are, with what the scene changed in them. What goes is what made them an instance's - the mark
/// on the root saying of what, the mark on each part saying whose, and the names the prefab gave its
/// parts. Those names are the prefab's, the same in every instance of it, so a scene with two
/// instances unpacked would hold two entities of each name; taken, each part is given a name of its
/// own the next time the scene is written, as a copy is (<see cref="SceneFile.Copied"/>).
/// </para>
/// <para>
/// <b>An instance it held stays one, unless completely.</b> Its root is marked with its own prefab,
/// as an instance in the scene is, and given a name of its own; what is under it keeps the names
/// its prefab gave, which is how a scene says what it changed in it. So does an instance the scene
/// added inside it, which was one of its own already; unpacked completely, that one is too.
/// </para>
/// <para>
/// <b>What the scene added inside it is the scene's already</b>, and keeps its name.
/// </para>
/// </remarks>
public static class PrefabUnpack
{
    /// <summary>Unpacks the instance whose root is <paramref name="root"/>.</summary>
    /// <param name="world">The world it is in.</param>
    /// <param name="root">The instance's root.</param>
    /// <param name="completely">Whether the instances it holds are unpacked too.</param>
    /// <param name="prefabs">Where its prefab is read, to find which of its parts are instances it holds.</param>
    /// <returns>What it took and gave, or null where <paramref name="root"/> is no instance's root.</returns>
    public static Unpacked? Unpack(World world, ulong root, bool completely, IPrefabSource prefabs)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(prefabs);

        if (!SceneFile.Instanced(world, [root]).TryGetValue(root, out AssetGuid prefab))
        {
            return null;
        }

        ulong[] inside = [.. Below(world, root).Skip(1)];
        Dictionary<ulong, ulong> named = SceneFile.Named(world, inside);
        Dictionary<ulong, AssetGuid> whose = SceneFile.Parts(world, inside);
        Dictionary<ulong, AssetGuid> added = SceneFile.Instanced(world, inside);

        // The instances the prefab holds, by the name it gave each: they stay instances. A variant's
        // root is an instance of its base, which the root stays.
        var held = new Dictionary<ulong, AssetGuid>();
        AssetGuid? based = null;
        if (!completely && prefabs.Open(prefab, null, out _) is SceneDocument document)
        {
            SceneExpansion expanded = PrefabExpansion.Expand(document, prefabs);
            foreach ((int at, AssetGuid nested) in expanded.Instances)
            {
                if (expanded.Document.Entities[at].Parent is null)
                {
                    based = nested;
                }
                else if (expanded.Document.Entities[at].Id is ulong id)
                {
                    held[id] = nested;
                }
            }
        }

        var unnamed = new List<(ulong Entity, ulong Id)>();
        var unparted = new List<(ulong Entity, AssetGuid Prefab)>();
        var marked = new List<(ulong Entity, AssetGuid Prefab)>();
        var unmarked = new List<(ulong Entity, AssetGuid Prefab)>();
        var kept = new HashSet<ulong>();
        if (based is AssetGuid basis)
        {
            marked.Add((root, basis));
        }

        // Parents before their children, so what is under an instance kept is known to be.
        foreach (ulong entity in inside)
        {
            if (world.ParentOf(entity) is ulong parent && kept.Contains(parent))
            {
                kept.Add(entity);
                continue;
            }

            // An instance the scene added inside, which is one of its own and stays one, with all
            // that is in it, unless this is unpacked completely. Its name is the scene's.
            if (added.TryGetValue(entity, out AssetGuid own))
            {
                if (completely)
                {
                    unmarked.Add((entity, own));
                }
                else
                {
                    kept.Add(entity);
                }

                continue;
            }

            // What the scene added is the scene's already; what an instance this holds supplied is
            // that instance's, which stays one.
            if (!whose.TryGetValue(entity, out AssetGuid from) || (!completely && from != prefab))
            {
                continue;
            }

            unparted.Add((entity, from));
            if (!named.TryGetValue(entity, out ulong id))
            {
                continue;
            }

            unnamed.Add((entity, id));
            if (held.TryGetValue(id, out AssetGuid nested))
            {
                marked.Add((entity, nested));
            }
        }

        (ComponentId mark, ComponentId name, ComponentId part) = Marks(world);
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.RemoveComponents(world.CreateArchetype([mark]), [root, .. unmarked.Select(each => each.Entity)]);

        if (unnamed.Count > 0)
        {
            ulong[] entities = [.. unnamed.Select(each => each.Entity)];
            commands.RemoveComponents(world.CreateArchetype([name]), entities);
        }

        if (unparted.Count > 0)
        {
            ulong[] entities = [.. unparted.Select(each => each.Entity)];
            commands.RemoveComponents(world.CreateArchetype([part]), entities);
        }

        if (marked.Count > 0)
        {
            ulong[] roots = [.. marked.Select(each => each.Entity)];
            Span<PrefabInstance> values = commands
                .AddComponents(world.CreateArchetype([mark]), roots)
                .GetSpan<PrefabInstance>(0);
            for (int at = 0; at < marked.Count; at++)
            {
                values[at] = new PrefabInstance(marked[at].Prefab);
            }
        }

        world.Apply(commands);
        return new Unpacked(prefab, unnamed, unparted, marked, unmarked);
    }

    /// <summary>Makes what <paramref name="unpacked"/> unpacked an instance again, as it was.</summary>
    /// <param name="world">The world it is in.</param>
    /// <param name="root">The instance's root.</param>
    /// <param name="unpacked">What unpacking it took and gave.</param>
    /// <param name="now">The entity each is now, where it was made again since as another.</param>
    public static void Repack(World world, ulong root, Unpacked unpacked, Func<ulong, ulong>? now = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(unpacked);
        now ??= static entity => entity;

        (ComponentId mark, ComponentId name, ComponentId part) = Marks(world);
        CommandBuffer commands = world.CreateCommandBuffer();

        if (unpacked.Marked.Count > 0)
        {
            ulong[] roots = [.. unpacked.Marked.Select(each => now(each.Entity))];
            commands.RemoveComponents(world.CreateArchetype([mark]), roots);
        }

        if (unpacked.Unnamed.Count > 0)
        {
            ulong[] entities = [.. unpacked.Unnamed.Select(each => now(each.Entity))];
            Span<SceneEntityId> ids = commands
                .AddComponents(world.CreateArchetype([name]), entities)
                .GetSpan<SceneEntityId>(0);
            for (int at = 0; at < unpacked.Unnamed.Count; at++)
            {
                ids[at] = new SceneEntityId(unpacked.Unnamed[at].Id);
            }
        }

        if (unpacked.Unparted.Count > 0)
        {
            ulong[] entities = [.. unpacked.Unparted.Select(each => now(each.Entity))];
            Span<PrefabPart> parts = commands
                .AddComponents(world.CreateArchetype([part]), entities)
                .GetSpan<PrefabPart>(0);
            for (int at = 0; at < unpacked.Unparted.Count; at++)
            {
                var whose = new PrefabInstance(unpacked.Unparted[at].Prefab);
                parts[at] = new PrefabPart { Low = whose.Low, High = whose.High };
            }
        }

        (ulong Entity, AssetGuid Prefab)[] instances = [(root, unpacked.Prefab), .. unpacked.Unmarked];
        ulong[] tops = [.. instances.Select(each => now(each.Entity))];
        Span<PrefabInstance> marks = commands
            .AddComponents(world.CreateArchetype([mark]), tops)
            .GetSpan<PrefabInstance>(0);
        for (int at = 0; at < instances.Length; at++)
        {
            marks[at] = new PrefabInstance(instances[at].Prefab);
        }

        world.Apply(commands);
    }

    /// <summary>
    /// The instance's mark, a document's name for an entity and a part's mark, as the entities carry
    /// them; see <see cref="SceneFile.NameComponent"/>.
    /// </summary>
    private static (ComponentId Mark, ComponentId Name, ComponentId Part) Marks(World world) =>
        (SceneFile.MarkComponent(world), SceneFile.NameComponent(world), SceneFile.PartComponent(world));

    /// <summary>An entity and everything under it in its scene, parents before their children.</summary>
    internal static List<ulong> Below(World world, ulong root)
    {
        var children = new Dictionary<ulong, List<ulong>>();
        foreach (ulong entity in SceneFile.EntitiesIn(world, world.SceneOf(root)))
        {
            if (world.ParentOf(entity) is ulong parent)
            {
                if (!children.TryGetValue(parent, out List<ulong>? under))
                {
                    under = [];
                    children[parent] = under;
                }

                under.Add(entity);
            }
        }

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
