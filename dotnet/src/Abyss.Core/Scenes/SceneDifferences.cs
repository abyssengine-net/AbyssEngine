namespace Abyss.Core.Scenes;

/// <summary>What of an entity a prefab supplied differs from what the prefab says; see <see cref="SceneFile.Differences"/>.</summary>
/// <param name="Prefab">The prefab of the instance it is the top of, or is in.</param>
/// <param name="Changed">Each of the prefab's components it holds otherwise, with the fields that differ, at its own values.</param>
/// <param name="Added">Each component it carries that the prefab does not give it, by name: the instance's own.</param>
/// <param name="Removed">Each component the prefab gives it that it no longer carries, by name, as a scene says it took it off; see <see cref="SceneOverride.Removed"/>.</param>
public sealed record PrefabDifferences(AssetGuid Prefab, IReadOnlyList<SceneComponent> Changed, IReadOnlyList<string> Added, IReadOnlyList<string> Removed);

/// <summary>What taking back one change of an instance did; see <see cref="SceneFile.Revert(World, ulong, PrefabOverride?, AssetDatabase, IPrefabSource, SceneWriting)"/>.</summary>
/// <param name="Root">The instance's top entity, as it was before it was built again.</param>
/// <param name="Before">The instance as a scene's file of it alone says it, with the change.</param>
/// <param name="After">The same without it: what it was built again as.</param>
/// <param name="Rebuilt">Each of its entities as it was and as it is now.</param>
public sealed record PrefabReverted(ulong Root, SceneDocument Before, SceneDocument After, PrefabRefreshed Rebuilt);

/// <summary>What an instance did of its prefab, as a line of its Overrides list says it.</summary>
public enum OverrideKind
{
    /// <summary>A component the prefab gives it, some of whose fields it holds otherwise.</summary>
    Changed,

    /// <summary>A component it carries that the prefab does not give it.</summary>
    AddedComponent,

    /// <summary>An entity the scene put inside the instance, with everything under it.</summary>
    AddedEntity,

    /// <summary>A component the prefab gives it that it took off.</summary>
    RemovedComponent,
}

/// <summary>One thing an instance did of its prefab: a line of its Overrides list, and what Revert and Apply are asked of.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Entity">The entity it is about: whose component it is, or the entity added.</param>
/// <param name="Name">What that entity is called.</param>
/// <param name="Component">The component's name; null for an entity added.</param>
/// <param name="Field">
/// For a change, the one field it is narrowed to, or what the names of several begin with - a row's,
/// <c>translation</c> - or null for every field of the component it changed.
/// </param>
/// <param name="With">
/// For a component taken off, the others taken off with it, put back and applied with it: what one
/// section of the Inspector holds, as a mesh's section holds whether it casts shadows. Null for none.
/// </param>
public sealed record PrefabOverride(OverrideKind Kind, ulong Entity, string Name, string? Component = null, string? Field = null, IReadOnlyList<string>? With = null)
{
    /// <summary>For a component taken off, it and those taken off with it; for anything else, its component alone, if any.</summary>
    public IReadOnlyList<string> Components => Component is null ? [] : [Component, .. With ?? []];
}

/// <summary>What applying a change of an instance to a prefab wrote; see <see cref="SceneFile.ApplyTo"/>.</summary>
/// <param name="Prefab">The prefab it was applied to.</param>
/// <param name="File">Its file, on the ordinary filesystem.</param>
/// <param name="Before">What the file held.</param>
/// <param name="After">What it holds now, the change in it.</param>
/// <param name="Instance">The instance as a scene's file of it alone said it before: what an undo builds it again of.</param>
public sealed record PrefabApplied(AssetGuid Prefab, string File, string Before, string After, SceneDocument Instance);

/// <summary>What an instance changed of its prefab, entity by entity; taking a change back; and applying one to the prefab.</summary>
public static partial class SceneFile
{
    /// <summary>
    /// What <paramref name="entity"/>, the top of an instance or a part a prefab supplied inside one,
    /// holds otherwise than its prefab says: the fields a scene writes as the instance's changes,
    /// read against the prefab as it is built, and the components it carries the prefab does not
    /// give it. Null for an entity no prefab supplied - one of the scene's own, or one it added
    /// inside an instance.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Where an instance's top is is no change</b>: it is where the instance was put, so its
    /// Transform's translation, rotation and scale are left out, as a prefab's top has none.
    /// </para>
    /// <para>
    /// <b>A component the prefab has not is the instance's own</b>, every field of it, and is said
    /// among <see cref="PrefabDifferences.Added"/>, not as a change of one of the prefab's.
    /// </para>
    /// </remarks>
    /// <param name="world">The world it is in.</param>
    /// <param name="entity">The entity.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where its prefab is read.</param>
    /// <param name="writing">How the project writes its scenes, which a scene's changes are written as.</param>
    public static PrefabDifferences? Differences(World world, ulong entity, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(prefabs);
        ArgumentNullException.ThrowIfNull(writing);

        return InstanceAt(world, entity) is (ulong root, AssetGuid prefab)
            ? new InstanceReading(world, root, prefab, database, prefabs, writing).Of(entity)
            : null;
    }

    /// <summary>
    /// Everything the instance whose top is <paramref name="root"/> did of its prefab, in the order its
    /// entities are listed: each component it changed and each it added, entity by entity, and each
    /// entity the scene put inside it, which is one line with all that is under it. Null for an entity
    /// that is the top of no instance.
    /// </summary>
    /// <param name="world">The world it is in.</param>
    /// <param name="root">The instance's top entity.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where its prefab is read.</param>
    /// <param name="writing">How the project writes its scenes.</param>
    public static IReadOnlyList<PrefabOverride>? OverridesOf(World world, ulong root, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(prefabs);
        ArgumentNullException.ThrowIfNull(writing);

        if (!Instanced(world, [root]).TryGetValue(root, out AssetGuid prefab))
        {
            return null;
        }

        var reading = new InstanceReading(world, root, prefab, database, prefabs, writing);
        Dictionary<ulong, AssetGuid> instances = Instanced(world, reading.Below);
        Dictionary<ulong, AssetGuid> parts = Parts(world, reading.Below);
        Dictionary<ulong, List<ulong>> children = Children(world, reading.Below);
        var found = new List<PrefabOverride>();

        void Visit(ulong entity)
        {
            string name = world.EntityName(entity) ?? string.Empty;
            if (reading.Of(entity) is { } differences)
            {
                foreach (SceneComponent component in differences.Changed)
                {
                    found.Add(new PrefabOverride(OverrideKind.Changed, entity, name, component.Name));
                }

                foreach (string added in differences.Added)
                {
                    found.Add(new PrefabOverride(OverrideKind.AddedComponent, entity, name, added));
                }

                foreach (string removed in differences.Removed)
                {
                    found.Add(new PrefabOverride(OverrideKind.RemovedComponent, entity, name, removed));
                }
            }

            foreach (ulong child in children.GetValueOrDefault(entity) ?? [])
            {
                // What the scene put here, an instance of its own included, is one line with all
                // that is under it; what the prefab supplied is looked into in turn.
                if (instances.ContainsKey(child) || !parts.ContainsKey(child))
                {
                    found.Add(new PrefabOverride(OverrideKind.AddedEntity, child, world.EntityName(child) ?? string.Empty));
                    continue;
                }

                Visit(child);
            }
        }

        Visit(root);
        return found;
    }

    /// <summary>
    /// Takes back what the instance <paramref name="entity"/> is the top of, or is a part of, changed
    /// of its prefab in <paramref name="component"/>'s <paramref name="field"/>; see
    /// <see cref="Revert(World, ulong, PrefabOverride?, AssetDatabase, IPrefabSource, SceneWriting)"/>.
    /// Null where it changed nothing there, or is in no instance.
    /// </summary>
    /// <param name="world">The world it is in.</param>
    /// <param name="entity">The entity whose field it is.</param>
    /// <param name="component">The component's name.</param>
    /// <param name="field">The field's name, or what the names of several begin with before a dot.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where its prefab, and what it holds, are read.</param>
    /// <param name="writing">How the project writes its scenes.</param>
    public static PrefabReverted? Revert(World world, ulong entity, string component, string field, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentException.ThrowIfNullOrEmpty(component);
        ArgumentException.ThrowIfNullOrEmpty(field);

        return InstanceAt(world, entity) is (ulong root, _)
            ? Revert(world, root, new PrefabOverride(OverrideKind.Changed, entity, world.EntityName(entity) ?? string.Empty, component, field), database, prefabs, writing)
            : null;
    }

    /// <summary>
    /// Takes back <paramref name="item"/> of what the instance whose top is <paramref name="root"/> did
    /// of its prefab - a change, a component added, which goes, or an entity added, which goes with all
    /// under it - or, for null, everything it did but where it was put: the instance written as a scene
    /// writes it, that left out, and built again of that in its place. Null where there was nothing to
    /// take back, or <paramref name="root"/> is the top of no instance.
    /// </summary>
    /// <param name="world">The world it is in.</param>
    /// <param name="root">The instance's top entity.</param>
    /// <param name="item">What to take back, or null for everything.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where its prefab, and what it holds, are read.</param>
    /// <param name="writing">How the project writes its scenes.</param>
    public static PrefabReverted? Revert(World world, ulong root, PrefabOverride? item, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(prefabs);
        ArgumentNullException.ThrowIfNull(writing);

        if (!Instanced(world, [root]).TryGetValue(root, out AssetGuid prefab))
        {
            return null;
        }

        var reading = new InstanceReading(world, root, prefab, database, prefabs, writing);
        SceneDocument before = Capture(world, reading.Below, database, prefabs, writing).Document;
        SceneDocument after = SceneJson.Parse(SceneJson.ToJson(before));
        SceneEntity top = after.Entities[0];

        if (item is null)
        {
            // Everything but where it was put.
            top.Components.RemoveAll(component => component.Name != "Transform");
            foreach (SceneComponent transform in top.Components)
            {
                transform.Fields.RemoveAll(field => !Placing(field.Name));
            }

            top.Overrides.Clear();
            top.Removed.Clear();
        }
        else if (item.Kind == OverrideKind.RemovedComponent)
        {
            // Put back: no longer said to be taken off.
            ulong? part = item.Entity == root ? null : reading.AddressOf(item.Entity);
            SceneOverride? over = part is ulong id ? top.Overrides.Find(each => each.Id == id && each.Parent is null) : null;
            List<string>? removed = part is null ? top.Removed : over?.Removed;
            if (removed is null || removed.RemoveAll(name => item.Components.Contains(name)) == 0)
            {
                return null;
            }

            if (over is { Components.Count: 0, Removed.Count: 0, Name: null, Mesh: null, Material: null })
            {
                top.Overrides.Remove(over);
            }
        }
        else if (item.Kind == OverrideKind.AddedEntity)
        {
            if (!Named(world, [item.Entity]).TryGetValue(item.Entity, out ulong added))
            {
                return null;
            }

            HashSet<ulong> going = Additions(top.Overrides, added);
            top.Overrides.RemoveAll(over => going.Contains(over.Id) && over.Parent is not null);
        }
        else
        {
            List<SceneComponent>? components = Holding(reading, top, item.Entity, out ulong? part);
            if (components?.Find(each => each.Name == item.Component) is not { } held)
            {
                return null;
            }

            bool atTop = part is null && held.Name == "Transform";
            int taken = held.Fields.RemoveAll(field => Says(item.Field, field.Name) && !(atTop && Placing(field.Name)));
            if (item.Field is null && !atTop)
            {
                // The whole of it: a component added goes, and one changed is the prefab's again.
                components.Remove(held);
            }
            else if (taken == 0)
            {
                return null;
            }
            else if (held.Fields.Count == 0)
            {
                components.Remove(held);
            }

            if (part is ulong reverted)
            {
                top.Overrides.RemoveAll(over => over.Id == reverted && over.Parent is null
                    && over.Components.Count == 0 && over.Name is null && over.Mesh is null && over.Material is null);
            }
        }

        if (SceneJson.ToJson(after) == SceneJson.ToJson(before))
        {
            return null;
        }

        return new PrefabReverted(root, before, after, PrefabRefresh.Rebuild(world, root, after, database, prefabs));
    }

    /// <summary>
    /// The prefabs what the instance whose top is <paramref name="root"/> did can be applied to: its
    /// own first, then the one that is a variant of, and so on down to one that is no variant. None
    /// for a model's instance, whose prefab its import makes, nor beyond a prefab that cannot be read.
    /// </summary>
    public static IReadOnlyList<AssetGuid> ApplicableTo(World world, ulong root, AssetDatabase database, IPrefabSource prefabs)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(prefabs);

        var chain = new List<AssetGuid>();
        if (!Instanced(world, [root]).TryGetValue(root, out AssetGuid prefab))
        {
            return chain;
        }

        for (AssetGuid? at = prefab; at is AssetGuid one && !chain.Contains(one) && chain.Count < PrefabExpansion.MaximumDepth;)
        {
            if (database.PathOf(one) is not { } path || ModelImporter.IsModel(path))
            {
                break;
            }

            chain.Add(one);
            at = prefabs.Open(one, path, out _) is { } document ? PrefabMaking.BaseOf(document) : null;
        }

        return chain;
    }

    /// <summary>
    /// Applies <paramref name="item"/> of what the instance whose top is <paramref name="root"/> did (for
    /// null, everything but where it was put) to <paramref name="into"/>, its prefab or one it is a variant
    /// of: the prefab's file as it would be written had the change been made with the prefab open. Nothing
    /// is written; the file's before and after are given, with the instance as it was. Null where
    /// <paramref name="into"/> is not among <see cref="ApplicableTo"/>, lacks what the item is of (an entity a
    /// variant added, applied to its base), or there is nothing to apply.
    /// </summary>
    /// <remarks>
    /// Built as an instance of the prefab with only that change, in a scene of its own, unpacked once (a
    /// variant's top is then an instance of its base), the prefab's names for its entities given back,
    /// and written as a scene: so a change inside a held instance or a variant's base is said where a
    /// save of the prefab would say it. The scene goes after.
    /// </remarks>
    /// <param name="world">The world it is in.</param>
    /// <param name="root">The instance's top entity.</param>
    /// <param name="item">What to apply, or null for everything.</param>
    /// <param name="into">The prefab to apply it to.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where its prefabs are read.</param>
    /// <param name="writing">How the project writes its scenes, which its prefabs are written as.</param>
    public static PrefabApplied? ApplyTo(World world, ulong root, PrefabOverride? item, AssetGuid into, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(prefabs);
        ArgumentNullException.ThrowIfNull(writing);

        if (!ApplicableTo(world, root, database, prefabs).Contains(into)
            || database.PathOf(into) is not { } path
            || prefabs.Open(into, path, out _) is not { } target
            || target.Entities.Find(entity => entity.Parent is null) is not { Id: ulong targetRoot })
        {
            return null;
        }

        var reading = new InstanceReading(world, root, Instanced(world, [root])[root], database, prefabs, writing);
        SceneDocument instance = Capture(world, reading.Below, database, prefabs, writing).Document;
        SceneEntity top = instance.Entities[0];
        if (Said(reading, top, item) is not (List<SceneComponent> components, List<SceneOverride> overrides, List<string> removed)
            || (components.Count == 0 && overrides.Count == 0 && removed.Count == 0))
        {
            return null;
        }

        // What the prefab has, as it is built and calls each: what a change is of, and what an
        // addition hangs from.
        SceneExpansion prefab = PrefabExpansion.Expand(target, prefabs);
        var has = new HashSet<ulong>(Enumerable.Range(0, prefab.Document.Entities.Count).Select(prefab.AddressOf).OfType<ulong>());
        HashSet<ulong> adding = [.. overrides.Where(over => over.Parent is not null).Select(over => over.Id)];
        if (overrides.Exists(over => over.Parent is ulong parent ? !has.Contains(parent) && !adding.Contains(parent) : !has.Contains(over.Id)))
        {
            return null;
        }

        var placing = new SceneDocument();
        placing.Assets.AddRange(instance.Assets);
        string key = "applied";
        while (placing.Assets.Exists(asset => asset.Name == key))
        {
            key += "'";
        }

        placing.Assets.Add(new SceneAsset { Name = key, Kind = SceneAssetKind.Prefab, Path = path, Guid = into });
        placing.Entities.Add(new SceneEntity { Id = targetRoot, Prefab = key, Components = components, Overrides = overrides, Removed = removed });

        SceneId scene = world.CreateScene();
        try
        {
            SceneLoad load = Apply(world, placing, scene, database, prefabs);
            ulong made = load.Entities[0];
            if (PrefabUnpack.Unpack(world, made, completely: false, prefabs) is { Unnamed.Count: > 0 } unpacked)
            {
                Rename(world, unpacked.Unnamed);
            }

            ulong[] built = [.. PrefabUnpack.Below(world, made)];
            world.SortAsHierarchy(built);
            SceneDocument written = Capture(world, built, database, prefabs, writing).Document;

            string file = database.Root.Length > 0 ? Path.Combine(database.Root, path.Replace('/', Path.DirectorySeparatorChar)) : path;
            string was = File.Exists(file) ? File.ReadAllText(file) : SceneJson.ToJson(target);
            string now = SceneJson.ToJson(written);
            return now == was ? null : new PrefabApplied(into, file, was, now, instance);
        }
        finally
        {
            world.UnloadScene(scene);
        }
    }

    /// <summary>
    /// What of an instance's file <paramref name="item"/> is - its top's components, the overrides that
    /// say it, and what its top took off - or, for null, all of it but where its top was put; null
    /// where it says nothing of it.
    /// </summary>
    private static (List<SceneComponent> Components, List<SceneOverride> Overrides, List<string> Removed)? Said(InstanceReading reading, SceneEntity top, PrefabOverride? item)
    {
        if (item is null)
        {
            return ([.. top.Components.Select(Unplaced).Where(component => component.Fields.Count > 0 || component.Name != "Transform")], [.. top.Overrides], [.. top.Removed]);
        }

        if (item.Kind == OverrideKind.AddedEntity)
        {
            if (!reading.Names.TryGetValue(item.Entity, out ulong added))
            {
                return null;
            }

            HashSet<ulong> along = Additions(top.Overrides, added);
            return ([], [.. top.Overrides.Where(over => along.Contains(over.Id) && over.Parent is not null)], []);
        }

        if (item.Kind == OverrideKind.RemovedComponent)
        {
            // Taken off the prefab too: said so of the part, or of the top.
            List<string> names = [.. item.Components];
            if (item.Entity == reading.Root)
            {
                return top.Removed.Exists(names.Contains) ? ([], [], [.. top.Removed.Where(names.Contains)]) : null;
            }

            return reading.AddressOf(item.Entity) is ulong from
                && top.Overrides.Find(over => over.Id == from && over.Parent is null) is { } changed
                && changed.Removed.Exists(names.Contains)
                    ? ([], [new SceneOverride { Id = from, Removed = [.. changed.Removed.Where(names.Contains)] }], [])
                    : null;
        }

        List<SceneComponent>? components = Holding(reading, top, item.Entity, out ulong? part);
        if (components?.Find(each => each.Name == item.Component) is not { } held)
        {
            return null;
        }

        var chosen = new SceneComponent
        {
            Name = held.Name,
            Fields = [.. held.Fields.Where(field => Says(item.Field, field.Name) && !(part is null && held.Name == "Transform" && Placing(field.Name)))],
        };

        if (chosen.Fields.Count == 0 && held.Fields.Count > 0)
        {
            return null;
        }

        return part is ulong id
            ? ([], [new SceneOverride { Id = id, Components = [chosen] }], [])
            : ([chosen], [], []);
    }

    /// <summary>
    /// The components an instance's file says of <paramref name="entity"/>: its top's own, or those of
    /// the override that changes it, by what the prefab calls it, given back as <paramref name="part"/>;
    /// null where the file says nothing of it.
    /// </summary>
    private static List<SceneComponent>? Holding(InstanceReading reading, SceneEntity top, ulong entity, out ulong? part)
    {
        part = null;
        if (entity == reading.Root)
        {
            return top.Components;
        }

        if (reading.AddressOf(entity) is not ulong id)
        {
            return null;
        }

        part = id;
        return top.Overrides.Find(over => over.Id == id && over.Parent is null)?.Components;
    }

    /// <summary>The ids of an entity a scene added inside an instance and of every one it added under that.</summary>
    private static HashSet<ulong> Additions(List<SceneOverride> overrides, ulong added)
    {
        var along = new HashSet<ulong> { added };
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (SceneOverride over in overrides)
            {
                if (over.Parent is ulong parent && along.Contains(parent) && along.Add(over.Id))
                {
                    grew = true;
                }
            }
        }

        return along;
    }

    /// <summary>Whether a field named <paramref name="name"/> is among those <paramref name="field"/> says: it, one under it, or every field for null.</summary>
    private static bool Says(string? field, string name) =>
        field is null || name == field || name.StartsWith(field + ".", StringComparison.Ordinal);

    /// <summary>A component without what says where an entity is, where it is a Transform.</summary>
    private static SceneComponent Unplaced(SceneComponent component) =>
        component.Name == "Transform"
            ? new SceneComponent { Name = component.Name, Fields = [.. component.Fields.Where(field => !Placing(field.Name))] }
            : component;

    /// <summary>Gives the entities unpacking took the names of the prefab's names for them again.</summary>
    private static void Rename(World world, IReadOnlyList<(ulong Entity, ulong Id)> unnamed)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong[] entities = [.. unnamed.Select(each => each.Entity)];
        Span<SceneEntityId> ids = commands
            .AddComponents(world.CreateArchetype([NameComponent(world)]), entities)
            .GetSpan<SceneEntityId>(0);
        for (int at = 0; at < unnamed.Count; at++)
        {
            ids[at] = new SceneEntityId(unnamed[at].Id);
        }

        world.Apply(commands);
    }

    /// <summary>The top of the instance <paramref name="entity"/> is, or a prefab supplied it inside, and of what; null for neither.</summary>
    private static (ulong Root, AssetGuid Prefab)? InstanceAt(World world, ulong entity)
    {
        if (Instanced(world, [entity]).TryGetValue(entity, out AssetGuid own))
        {
            return (entity, own);
        }

        if (!Parts(world, [entity]).ContainsKey(entity))
        {
            return null;
        }

        var seen = new HashSet<ulong> { entity };
        for (ulong? at = world.ParentOf(entity); at is ulong walk && seen.Add(walk); at = world.ParentOf(walk))
        {
            if (Instanced(world, [walk]).TryGetValue(walk, out AssetGuid prefab))
            {
                return (walk, prefab);
            }
        }

        return null;
    }

    /// <summary>Whether a Transform's field says where an entity is: its translation, rotation or scale.</summary>
    private static bool Placing(string field) =>
        field.StartsWith("translation.", StringComparison.Ordinal)
        || field.StartsWith("rotation.", StringComparison.Ordinal)
        || field.StartsWith("scale.", StringComparison.Ordinal);

    /// <summary>One instance read once for what its entities differ in: its prefab built, and the names of what is in it.</summary>
    private sealed class InstanceReading
    {
        private readonly World _world;
        private readonly ulong _root;
        private readonly AssetGuid _prefab;
        private readonly AssetDatabase _database;
        private readonly IPrefabSource _prefabs;
        private readonly SceneWriting _writing;
        private readonly NoteBook _notes = new();
        private readonly Dictionary<ulong, ulong> _named;
        private readonly EntityNames _naming;
        private SceneEntity? _top;
        private SceneDocument? _topDocument;
        private bool _topRead;
        private SceneExpansion? _flat;
        private bool _flatRead;
        private Dictionary<ulong, int>? _matched;

        public InstanceReading(World world, ulong root, AssetGuid prefab, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
        {
            _world = world;
            _root = root;
            _prefab = prefab;
            _database = database;
            _prefabs = prefabs;
            _writing = writing;
            Below = [.. PrefabUnpack.Below(world, root)];
            _named = Named(world, Below);
            _naming = new EntityNames(world, _named, Instanced(world, Below), prefabs, database, _notes);
        }

        /// <summary>The instance's entities, its top first.</summary>
        public ulong[] Below { get; }

        /// <summary>The instance's top entity.</summary>
        public ulong Root => _root;

        /// <summary>The document's name for each of <see cref="Below"/>, where it has one.</summary>
        public IReadOnlyDictionary<ulong, ulong> Names => _named;

        /// <summary>
        /// What the prefab calls <paramref name="entity"/>, one of its parts in the instance: its id,
        /// through an instance the prefab holds where one supplied it; for an entity the scene added,
        /// the scene's name for it; null for none.
        /// </summary>
        public ulong? AddressOf(ulong entity) =>
            Match(entity) is int at ? Flat()!.AddressOf(at) : _named.TryGetValue(entity, out ulong id) ? id : null;

        /// <summary>What <paramref name="entity"/> differs in from the prefab's entity of its name; null for one the prefab did not supply.</summary>
        public PrefabDifferences? Of(ulong entity)
        {
            SceneEntity? theirs = entity == _root ? Top() : Match(entity) is int at ? Flat()!.Document.Entities[at] : null;
            if (theirs is null)
            {
                return null;
            }

            List<string> removed = Removals(_world, entity, theirs, entity == _root ? _topDocument! : Flat()!.Document, _database);

            Description described = Describe(_world, entity, _notes, _writing, _database, _naming);
            HashSet<uint> had = [.. Found(_world, theirs.Components, notes: null).Select(pair => pair.Id.Value)];
            var changed = new List<SceneComponent>();
            var added = new List<string>();

            foreach (SceneComponent component in Overrides(_world, described, theirs))
            {
                if ((_world.ComponentByName(component.Name) ?? _world.MissingNamed(component.Name)) is not ComponentId held)
                {
                    continue;
                }

                if (!had.Contains(held.Value))
                {
                    added.Add(component.Name);
                    continue;
                }

                List<SceneField> fields = entity == _root && component.Name == "Transform"
                    ? [.. component.Fields.Where(field => !Placing(field.Name))]
                    : component.Fields;

                if (fields.Count > 0)
                {
                    changed.Add(new SceneComponent { Name = component.Name, Fields = fields });
                }
            }

            return new PrefabDifferences(_prefab, changed, added, removed);
        }

        private SceneEntity? Top()
        {
            if (!_topRead)
            {
                _topRead = true;
                (_topDocument, _top) = Root(_prefabs, _prefab, _database, _notes) is (SceneDocument document, SceneEntity top) ? (document, top) : (null, null);
            }

            return _top;
        }

        private SceneExpansion? Flat()
        {
            if (!_flatRead)
            {
                _flatRead = true;
                _flat = Expanded(_prefabs, _prefab, _database, _notes);
            }

            return _flat;
        }

        /// <summary>Which of the prefab's entities, built, <paramref name="entity"/> is; null for one it did not supply, or its top. See <see cref="Matched"/>.</summary>
        private int? Match(ulong entity)
        {
            if (entity == _root || Flat() is not { } flat)
            {
                return null;
            }

            _matched ??= Matched(_root, flat.Document, _named, Children(_world, Below), Instanced(_world, Below));
            return _matched.TryGetValue(entity, out int at) ? at : null;
        }
    }
}
