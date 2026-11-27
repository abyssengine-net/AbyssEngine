using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Native;

namespace Abyss.Core.Scenes;

/// <summary>Turns a world into a <see cref="SceneDocument"/> and a document back into a world.</summary>
/// <remarks>
/// A file holds no number that only means something in the process that wrote it (an entity, component
/// or asset id), only names, paths and the document's own keys. Which entities belong to a scene is a
/// mark a load puts on each (<see cref="SceneId"/>), so <see cref="Capture(World, SceneId)"/> asks the
/// world: an entity a system spawned into the scene is saved, one that died is not.
/// </remarks>
public static partial class SceneFile
{
    /// <summary>
    /// The components recorded another way, as each holds what cannot cross as bytes: <c>ChildOf</c> as
    /// <see cref="SceneEntity.Parent"/>, <c>Name</c> as <see cref="SceneEntity.Name"/>, <c>Mesh3d</c> and
    /// <c>MeshMaterial3d</c> as <see cref="SceneEntity.Mesh"/> and <see cref="SceneEntity.Material"/>.
    /// </summary>
    private static readonly string[] Represented = ["ChildOf", "Mesh3d", "MeshMaterial3d", "Name"];

    /// <summary>
    /// Writes everything in a scene into a document, as the engine says the scene holds, in a stable order:
    /// two captures of an unchanged scene agree. <see cref="Capture(World, ReadOnlySpan{ulong})"/> keeps
    /// the caller's order.
    /// </summary>
    /// <param name="world">The world to read.</param>
    /// <param name="scene">Which scene to save.</param>
    public static SceneCapture Capture(World world, SceneId scene) =>
        Capture(world, EntitiesIn(world, scene), AssetDatabase.Empty);

    /// <summary>Writes a scene into a document, naming its files by identity as well as by path.</summary>
    /// <param name="world">The world to read.</param>
    /// <param name="scene">Which scene.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    public static SceneCapture Capture(World world, SceneId scene, AssetDatabase database) =>
        Capture(world, EntitiesIn(world, scene), database);

    /// <summary>Writes what the named entities hold into a document.</summary>
    /// <param name="world">The world to read.</param>
    /// <param name="entities">
    /// The entities that belong to this scene, in the order they are written. What they refer to outside
    /// the list, a parent say, is dropped with a note.
    /// </param>
    public static SceneCapture Capture(World world, ReadOnlySpan<ulong> entities) =>
        Capture(world, entities, AssetDatabase.Empty);

    /// <summary>Writes what the named entities hold into a document.</summary>
    /// <param name="world">The world to read.</param>
    /// <param name="entities">The entities that belong to this scene, in order.</param>
    /// <param name="database">
    /// What every file under the asset root is called, so an asset from a file is written with its identity
    /// as well as its path; <see cref="AssetDatabase.Empty"/> writes paths alone.
    /// </param>
    public static SceneCapture Capture(
        World world,
        ReadOnlySpan<ulong> entities,
        AssetDatabase database) =>
        Capture(world, entities, database, PrefabSource.None);

    /// <summary>Writes what the named entities hold, folding instances back into references.</summary>
    /// <param name="world">The world to read.</param>
    /// <param name="entities">The entities that belong to this scene, in order.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">
    /// Where the prefabs this scene instances come from, so an instance is written as a reference and what
    /// differs from it. Without one, every value of an instance is written as an override: it opens the
    /// same, but stops following the prefab.
    /// </param>
    public static SceneCapture Capture(
        World world,
        ReadOnlySpan<ulong> entities,
        AssetDatabase database,
        IPrefabSource prefabs) =>
        Capture(world, entities, database, prefabs, SceneWriting.Default);

    /// <summary>Writes what the named entities hold, as a project says scenes are written.</summary>
    /// <param name="world">The world to read.</param>
    /// <param name="entities">The entities that belong to this scene, in order.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where the prefabs this scene instances come from.</param>
    /// <param name="writing">
    /// Whether every field is written, or only what a load would not give back (<see cref="World.Given"/>);
    /// a component marked <see cref="SerializeAllFieldsAttribute"/> is written whole either way. See
    /// <see cref="SceneWriting"/>.
    /// </param>
    public static SceneCapture Capture(
        World world,
        ReadOnlySpan<ulong> entities,
        AssetDatabase database,
        IPrefabSource prefabs,
        SceneWriting writing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(prefabs);
        ArgumentNullException.ThrowIfNull(writing);

        var notes = new NoteBook();
        var document = new SceneDocument();

        Dictionary<ulong, AssetGuid> instances = Instanced(world, entities);
        HashSet<ulong> supplied = Supplied(world, entities, instances);
        Dictionary<ulong, ulong> named = Named(world, entities);
        Name(world, entities, named);

        Dictionary<ulong, List<ulong>> children = Children(world, entities);

        // Where each entity will sit in the document, which is how a parent is referred to: an
        // index into the file's own array rather than a key invented for the purpose. Entities a
        // prefab supplied are not in the file at all, so they take no position.
        var positions = new Dictionary<ulong, int>();
        var kept = new List<ulong>(entities.Length);

        foreach (ulong entity in entities)
        {
            if (supplied.Contains(entity))
            {
                continue;
            }

            positions[entity] = kept.Count;
            kept.Add(entity);
        }

        var assets = new AssetKeys(world, document, notes, database);
        var naming = new EntityNames(world, named, instances, prefabs, database, notes);
        var around = new Surroundings(prefabs, database, document, assets, named, children, instances, writing, naming);

        foreach (ulong entity in kept)
        {
            int? parent = null;

            if (world.ParentOf(entity) is ulong found)
            {
                if (positions.TryGetValue(found, out int at))
                {
                    parent = at;
                }
                else if (!supplied.Contains(found))
                {
                    notes.Add(ParentOutside);
                }
                else
                {
                    // Inside somebody's instance, and therefore written as one of that instance's
                    // overrides rather than as an entity of the scene. Nothing to say and nothing
                    // to do here: `supplied` already kept it out of the list above.
                }
            }

            (string? mesh, string? material) = assets.Drawn(entity);
            Description described = Describe(world, entity, notes, writing, database, naming);
            List<SceneComponent> components = described.Written();
            string? reference = null;
            var overrides = new List<SceneOverride>();
            List<string> removed = [];

            if (instances.TryGetValue(entity, out AssetGuid came))
            {
                (reference, components, mesh, material, overrides, removed) =
                    AsInstance(world, entity, came, described, mesh, material, around, notes);
            }

            document.Entities.Add(new SceneEntity
            {
                Id = named[entity],
                Name = world.EntityName(entity),
                Parent = parent,
                Mesh = mesh,
                Material = material,
                Prefab = reference,
                Overrides = overrides,
                Components = components,
                Removed = removed,
            });
        }

        Prune(document);
        return new SceneCapture(document, notes.ToArray());
    }

    /// <summary>
    /// What an instance's root says: of what, what it changed of the prefab's root, and what it
    /// changed and added below — the same for one of the scene's entities and one the scene added
    /// inside another instance.
    /// </summary>
    /// <remarks>Its mesh and material are kept only where they are not the prefab root's.</remarks>
    private static (string Prefab, List<SceneComponent> Components, string? Mesh, string? Material, List<SceneOverride> Overrides, List<string> Removed) AsInstance(
        World world,
        ulong entity,
        AssetGuid came,
        Description described,
        string? mesh,
        string? material,
        Surroundings around,
        NoteBook notes)
    {
        // One whose prefab could not be built when it was loaded has none of the prefab's entities to compare,
        // so what its file said below the root and took off it is written back as it was; its root's own
        // components are what it carries, those the prefab's root has as well left out where that can be read.
        if (around.Named.TryGetValue(entity, out ulong id)
            && world.UnbuiltInstances.TryGetValue(id, out UnbuiltInstance? unbuilt)
            && unbuilt.Prefab == came)
        {
            List<SceneComponent> carried = described.Written();
            if (Root(around.Prefabs, came, around.Database, new NoteBook()) is (SceneDocument, SceneEntity top))
            {
                carried = Overrides(world, described, top);
            }

            return (
                around.Assets.Prefab(came, unbuilt.Path),
                carried,
                mesh,
                material,
                [.. unbuilt.Overrides.Select(change => around.Assets.Carried(change, unbuilt.Assets))],
                [.. unbuilt.Removed]);
        }

        string reference = around.Assets.Prefab(came);
        List<SceneComponent> components = described.Written();
        List<string> removed = [];

        if (Root(around.Prefabs, came, around.Database, notes) is (SceneDocument prefab, SceneEntity root))
        {
            components = Overrides(world, described, root);
            mesh = Inherited(around.Document, mesh, prefab, root.Mesh);
            material = Inherited(around.Document, material, prefab, root.Material);
            removed = Removals(world, entity, root, prefab, around.Database);
        }

        return (reference, components, mesh, material, Below(world, entity, came, around, notes), removed);
    }

    /// <summary>
    /// The components <paramref name="theirs"/>, a prefab's entity, gives that <paramref name="entity"/> no
    /// longer carries, by name: what a scene says it took off.
    /// </summary>
    /// <remarks>
    /// Only what a load could have put on: one that cannot be made from nothing, or nothing declares, is no
    /// removal. The mesh and material by the components drawing them, and only where the project has the
    /// prefab's files for them; the material only where the mesh is drawn.
    /// </remarks>
    /// <param name="world">The world it is in.</param>
    /// <param name="entity">The entity.</param>
    /// <param name="theirs">The prefab's entity it is.</param>
    /// <param name="document">The prefab, built, whose keys <paramref name="theirs"/> names its assets by.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    internal static List<string> Removals(World world, ulong entity, SceneEntity theirs, SceneDocument document, AssetDatabase database)
    {
        var removed = new List<string>();
        ComponentId[] carried = world.ComponentsOf(entity);
        bool Carries(Func<ComponentId, bool> which) => Array.Exists(carried, held => which(held));

        foreach ((ComponentId id, SceneComponent component) in Found(world, theirs.Components, notes: null))
        {
            if (Carries(held => held.Value == id.Value))
            {
                continue;
            }

            ComponentTraits traits = world.TraitsOf(id);
            if (world.IsMissing(id) || (traits & ComponentTraits.PlainData) != 0
                || ((traits & ComponentTraits.CanBeAdded) != 0 && (traits & ComponentTraits.Computed) == 0))
            {
                removed.Add(component.Name);
            }
        }

        bool Drawn(string prefix) => Carries(held => world.NameOf(held).StartsWith(prefix, StringComparison.Ordinal));
        bool surfaced = theirs.Material is not { } surface || Kept(document, surface, database);
        if (theirs.Mesh is { } mesh && Kept(document, mesh, database) && surfaced && !Drawn(PrefabExpansion.MeshName))
        {
            removed.Add(PrefabExpansion.MeshName);
        }

        if (theirs.Material is { } material && Kept(document, material, database) && Drawn(PrefabExpansion.MeshName)
            && !Drawn(PrefabExpansion.MaterialName))
        {
            removed.Add(PrefabExpansion.MaterialName);
        }

        return removed;

        // Whether the asset the key names is one the project has, or one no file stands for.
        static bool Kept(SceneDocument document, string key, AssetDatabase database) =>
            Asset(document, key) is { } asset && (!asset.Guid.Known || database.PathOf(asset.Guid) is not null);
    }

    /// <summary>Everything writing an instance's overrides needs and does not otherwise have, read-only for one capture.</summary>
    private sealed record Surroundings(
        IPrefabSource Prefabs,
        AssetDatabase Database,
        SceneDocument Document,
        AssetKeys Assets,
        Dictionary<ulong, ulong> Named,
        Dictionary<ulong, List<ulong>> Children,
        Dictionary<ulong, AssetGuid> Instances,
        SceneWriting Writing,
        EntityNames Names);

    /// <summary>
    /// What a capture writes of an entity a field names: the id the document gives it, as a load finds it
    /// again from the field's own entity, nearest first (<see cref="SceneScopes"/>). An instance's root named
    /// from inside it is the prefab's id for its root; a part named from outside its instance only where
    /// nothing else in the scene has its id, else none, with a note.
    /// </summary>
    private sealed class EntityNames(
        World world,
        Dictionary<ulong, ulong> named,
        Dictionary<ulong, AssetGuid> instances,
        IPrefabSource prefabs,
        AssetDatabase database,
        NoteBook notes)
    {
        private readonly Dictionary<AssetGuid, ulong?> _roots = [];
        private Dictionary<ulong, int>? _counts;

        /// <summary>The id the document gives <paramref name="target"/>, named by a field of <paramref name="from"/>, or 0 for none.</summary>
        /// <param name="from">The entity whose field it is.</param>
        /// <param name="target">The entity the field names.</param>
        /// <param name="where">The component and field, for a note.</param>
        public ulong Of(ulong from, ulong target, string where)
        {
            if (target == 0)
            {
                return 0;
            }

            if (!named.TryGetValue(target, out ulong id))
            {
                notes.Add($"'{where}' {EntityOutside}");
                return 0;
            }

            if (instances.TryGetValue(target, out AssetGuid prefab) && Within(from, target) && RootOf(prefab) is ulong root)
            {
                return root;
            }

            if (_counts is null)
            {
                _counts = [];
                foreach (ulong one in named.Values)
                {
                    _counts[one] = _counts.GetValueOrDefault(one) + 1;
                }
            }

            if (_counts[id] > 1 && (InstanceAbove(target) is not ulong instance || !Within(from, instance)))
            {
                notes.Add(
                    $"'{where}' names a part of a prefab instance from outside it, which another instance " +
                    "of that prefab has too, so it was saved as naming none");
                return 0;
            }

            return id;
        }

        /// <summary>Whether <paramref name="entity"/> is <paramref name="above"/> or under it.</summary>
        private bool Within(ulong entity, ulong above)
        {
            var seen = new HashSet<ulong>();
            for (ulong? at = entity; at is ulong walk && seen.Add(walk); at = world.ParentOf(walk))
            {
                if (walk == above)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The nearest instance root above <paramref name="entity"/>, or null for none.</summary>
        private ulong? InstanceAbove(ulong entity)
        {
            var seen = new HashSet<ulong> { entity };
            for (ulong? at = world.ParentOf(entity); at is ulong walk && seen.Add(walk); at = world.ParentOf(walk))
            {
                if (instances.ContainsKey(walk))
                {
                    return walk;
                }
            }

            return null;
        }

        /// <summary>The id a prefab's file gives its root, asked once; null where it cannot be read.</summary>
        private ulong? RootOf(AssetGuid prefab)
        {
            if (!_roots.TryGetValue(prefab, out ulong? root))
            {
                root = Root(prefabs, prefab, database, new NoteBook()) is (_, SceneEntity found) ? found.Id : null;
                _roots[prefab] = root;
            }

            return root;
        }
    }

    /// <summary>The document-local name each of these entities was given, where it has one, asked once for the whole capture.</summary>
    internal static Dictionary<ulong, ulong> Named(World world, ReadOnlySpan<ulong> entities)
    {
        var found = new Dictionary<ulong, ulong>();

        if (world.ComponentByName("SceneEntityId") is not ComponentId id)
        {
            return found;
        }

        Span<byte> bytes = stackalloc byte[8];

        foreach (ulong entity in entities)
        {
            if (!Array.Exists(world.ComponentsOf(entity), held => held.Value == id.Value))
            {
                continue;
            }

            world.ReadComponent(entity, id, bytes);
            found[entity] = MemoryMarshal.Read<SceneEntityId>(bytes).Id;
        }

        return found;
    }

    /// <summary>What hangs off what, among these entities.</summary>
    private static Dictionary<ulong, List<ulong>> Children(World world, ReadOnlySpan<ulong> entities)
    {
        var children = new Dictionary<ulong, List<ulong>>();

        foreach (ulong entity in entities)
        {
            if (world.ParentOf(entity) is not ulong parent)
            {
                continue;
            }

            if (!children.TryGetValue(parent, out List<ulong>? list))
            {
                list = [];
                children[parent] = list;
            }

            list.Add(entity);
        }

        return children;
    }

    /// <summary>Gives a document name to every entity that has none, and puts it on the entity.</summary>
    /// <remarks>
    /// A capture writing back on purpose: a name must be the same next save or what points at it dangles,
    /// and only the world outlives the capture, so a file does not differ from itself when nothing changed.
    /// One structural change for all of them, made in front.
    /// </remarks>
    private static void Name(World world, ReadOnlySpan<ulong> entities, Dictionary<ulong, ulong> named)
    {
        var missing = new List<ulong>();

        foreach (ulong entity in entities)
        {
            if (!named.ContainsKey(entity))
            {
                missing.Add(entity);
            }
        }

        if (missing.Count == 0)
        {
            return;
        }

        Archetype archetype = world.CreateArchetype([NameComponent(world)]);

        CommandBuffer commands = world.CreateCommandBuffer();
        Span<SceneEntityId> values = commands
            .AddComponents(archetype, CollectionsMarshal.AsSpan(missing))
            .GetSpan<SceneEntityId>(0);

        for (int at = 0; at < missing.Count; at++)
        {
            ulong id = NewId();
            named[missing[at]] = id;
            values[at] = new SceneEntityId(id);
        }

        world.Apply(commands);
    }

    /// <summary>
    /// The component a document's name for an entity is kept in, found by its name and registered only where
    /// no entity has one yet: registering again would make another of the same name, which the entities
    /// built before do not carry.
    /// </summary>
    internal static ComponentId NameComponent(World world) =>
        world.ComponentByName("SceneEntityId") ?? SceneEntityId.Register(world).Id;

    /// <summary>The component an instance's root is marked with, as the entities carry it; see <see cref="NameComponent"/>.</summary>
    internal static ComponentId MarkComponent(World world) =>
        world.ComponentByName("PrefabInstance") ?? PrefabInstance.Register(world).Id;

    /// <summary>The component what a prefab supplied inside an instance is marked with, as the entities carry it; see <see cref="NameComponent"/>.</summary>
    internal static ComponentId PartComponent(World world) =>
        world.ComponentByName("PrefabPart") ?? PrefabPart.Register(world).Id;

    /// <summary>The component a UI template a prefab's file placed is marked with, as the entities carry it; see <see cref="NameComponent"/>.</summary>
    internal static ComponentId TemplateComponent(World world) =>
        world.ComponentByName("UiTemplate") ?? UiTemplate.Register(world).Id;

    /// <summary>What a capture says, after the component and field, of a field naming an entity it was not given.</summary>
    internal const string EntityOutside = "names an entity that is not part of what was saved, so it was saved as naming none";

    /// <summary>What a capture says of an entity whose parent it was not given.</summary>
    internal const string ParentOutside =
        "an entity is a child of one that is not part of this scene, so it was saved as a root";

    internal static ulong NewId() => (ulong)Random.Shared.NextInt64(1, 1L << 48);

    /// <summary>
    /// Takes off copies of a scene's entities the name a file knows each original by, which the next save
    /// gives each afresh, as two entities under one name are one to whatever names it.
    /// </summary>
    /// <remarks>
    /// Below a copied instance's root a part keeps the prefab's name, which is how a save tells the prefab's
    /// parts from what the scene added; what the scene added inside it is named afresh. A prefab's part
    /// copied on its own loses the part's mark as well (<see cref="PrefabPart"/>).
    /// </remarks>
    /// <param name="world">The world the copies are in.</param>
    /// <param name="copies">The copies, each after the one it is under; see <see cref="World.PutBackEntities"/>.</param>
    public static void Copied(World world, IReadOnlyList<ulong> copies)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(copies);

        if (world.ComponentByName("SceneEntityId") is not ComponentId named)
        {
            return;
        }

        ComponentId? instance = world.ComponentByName("PrefabInstance");
        ComponentId? part = world.ComponentByName("PrefabPart");
        var inside = new Dictionary<ulong, bool>(copies.Count);
        var renamed = new List<ulong>();
        var unparted = new List<ulong>();

        foreach (ulong copy in copies)
        {
            ComponentId[] held = world.ComponentsOf(copy);
            bool within = world.ParentOf(copy) is ulong parent
                && inside.TryGetValue(parent, out bool parentWithin)
                && (parentWithin || (instance is ComponentId mark && Array.Exists(world.ComponentsOf(parent), id => id.Value == mark.Value)));

            inside[copy] = within;
            bool carried = part is ComponentId mine && Array.Exists(held, id => id.Value == mine.Value);

            if (carried && !within)
            {
                unparted.Add(copy);
            }

            if (!(carried && within) && Array.Exists(held, id => id.Value == named.Value))
            {
                renamed.Add(copy);
            }
        }

        if (renamed.Count == 0 && unparted.Count == 0)
        {
            return;
        }

        // One structural change for all of them, as Name gives them in one.
        CommandBuffer commands = world.CreateCommandBuffer();
        if (renamed.Count > 0)
        {
            commands.RemoveComponents(world.CreateArchetype([named]), CollectionsMarshal.AsSpan(renamed));
        }

        if (unparted.Count > 0)
        {
            commands.RemoveComponents(world.CreateArchetype([part!.Value]), CollectionsMarshal.AsSpan(unparted));
        }

        world.Apply(commands);
    }

    /// <summary>What this scene changed or added below the root of one instance.</summary>
    /// <remarks>
    /// Compared against the prefab as it expands, its own instances built, which is what the world holds, so
    /// nesting needs nothing here. An entity with a name the prefab knows is a change, one without an
    /// addition; a change names the part as the prefab does, its instance's id and its own together
    /// (<see cref="Matched"/>).
    /// </remarks>
    private static List<SceneOverride> Below(
        World world,
        ulong root,
        AssetGuid prefab,
        Surroundings around,
        NoteBook notes)
    {
        var overrides = new List<SceneOverride>();

        if (!around.Children.ContainsKey(root))
        {
            return overrides;
        }

        SceneExpansion? flat = Expanded(around.Prefabs, prefab, around.Database, notes);

        if (flat is null)
        {
            return overrides;
        }

        // An entity with no name cannot be told apart from one this scene added, and guessing
        // would duplicate the prefab's own entities into the scene on the next load. So a
        // prefab that has not been named is a prefab nothing below its root can be said about.
        if (flat.Document.Entities.Exists(entity => entity.Id is null))
        {
            notes.Add(
                "a prefab has entities with no names, so what this scene did inside the " +
                "instance was not written — open and save the prefab to name them");
            return overrides;
        }

        ulong top = flat.Document.Entities.Find(entity => entity.Parent is null)?.Id ?? 0;
        Dictionary<ulong, int> matched = Matched(root, flat.Document, around.Named, around.Children, around.Instances);
        Walk(world, root, top, matched, flat, around, overrides, notes);
        return overrides;
    }

    /// <summary>
    /// Which entity of a prefab built, <paramref name="flat"/>, each entity under an instance's top
    /// <paramref name="root"/> is: the top its top, and below it the child of the same id under the one its
    /// parent is, as two instances of one prefab in another hold two of each id and a part stays where its
    /// prefab put it. Else the one entity of that id the prefab has, as a changed prefab may have moved a
    /// part. An entity the scene added is none; nor is anything inside an instance the scene put there.
    /// </summary>
    internal static Dictionary<ulong, int> Matched(
        ulong root,
        SceneDocument flat,
        Dictionary<ulong, ulong> named,
        Dictionary<ulong, List<ulong>> children,
        Dictionary<ulong, AssetGuid> instances)
    {
        var matched = new Dictionary<ulong, int>();
        var under = new Dictionary<(int Parent, ulong Id), int>();
        var once = new Dictionary<ulong, int>();
        var twice = new HashSet<ulong>();
        int top = -1;

        for (int at = 0; at < flat.Entities.Count; at++)
        {
            if (flat.Entities[at].Id is not ulong id)
            {
                continue;
            }

            if (flat.Entities[at].Parent is int parent)
            {
                under.TryAdd((parent, id), at);
            }
            else if (top < 0)
            {
                top = at;
            }

            if (!once.TryAdd(id, at))
            {
                twice.Add(id);
            }
        }

        if (top < 0)
        {
            return matched;
        }

        matched[root] = top;
        var waiting = new Queue<ulong>();
        waiting.Enqueue(root);
        while (waiting.TryDequeue(out ulong entity))
        {
            int? at = matched.TryGetValue(entity, out int found) ? found : null;
            foreach (ulong child in children.GetValueOrDefault(entity) ?? [])
            {
                if (named.TryGetValue(child, out ulong id)
                    && ((at is int parent && under.TryGetValue((parent, id), out int place))
                        || (!twice.Contains(id) && once.TryGetValue(id, out place))))
                {
                    matched[child] = place;
                }
                else if (instances.ContainsKey(child))
                {
                    continue;
                }

                waiting.Enqueue(child);
            }
        }

        return matched;
    }

    /// <summary>Walks one instance's subtree, writing an override for whatever differs.</summary>
    /// <param name="world">The world it is in.</param>
    /// <param name="entity">The entity whose children are walked.</param>
    /// <param name="mine">What the prefab calls it, which an entity added under it hangs from.</param>
    /// <param name="matched">Which of the prefab's entities each is; see <see cref="Matched"/>.</param>
    /// <param name="flat">The prefab built.</param>
    /// <param name="around">What the capture has.</param>
    /// <param name="overrides">What is written.</param>
    /// <param name="notes">What is said.</param>
    private static void Walk(
        World world,
        ulong entity,
        ulong mine,
        Dictionary<ulong, int> matched,
        SceneExpansion flat,
        Surroundings around,
        List<SceneOverride> overrides,
        NoteBook notes)
    {
        if (!around.Children.TryGetValue(entity, out List<ulong>? children))
        {
            return;
        }

        foreach (ulong child in children)
        {
            // Every entity in the capture has a name by now, so this is only ever a lookup.
            ulong id = around.Named[child];
            SceneEntity? theirs = matched.TryGetValue(child, out int at) ? flat.Document.Entities[at] : null;

            (string? mesh, string? material) = around.Assets.Drawn(child);
            Description described = Describe(world, child, notes, around.Writing, around.Database, around.Names);

            if (theirs is not null)
            {
                List<SceneComponent> differ = Overrides(world, described, theirs);
                string? ours = Inherited(around.Document, mesh, flat.Document, theirs.Mesh);
                string? surface = Inherited(around.Document, material, flat.Document, theirs.Material);
                string? name = string.Equals(world.EntityName(child), theirs.Name, StringComparison.Ordinal)
                    ? null
                    : world.EntityName(child);

                // What the prefab calls it, which is how the change is said and what an entity the
                // scene added under it hangs from.
                ulong called = flat.AddressOf(at) ?? id;
                List<string> removed = Removals(world, child, theirs, flat.Document, around.Database);
                if (differ.Count > 0 || ours is not null || surface is not null || name is not null || removed.Count > 0)
                {
                    overrides.Add(new SceneOverride
                    {
                        Id = called,
                        Name = name,
                        Mesh = ours,
                        Material = surface,
                        Components = differ,
                        Removed = removed,
                    });
                }

                Walk(world, child, called, matched, flat, around, overrides, notes);
                continue;
            }
            else if (around.Instances.TryGetValue(child, out AssetGuid came))
            {
                // An instance the scene put here, written as one: what it changed and added below
                // is said in its own overrides, against its own prefab's names, so nothing below it
                // is this instance's to say.
                (string reference, List<SceneComponent> components, string? own, string? itsMaterial, List<SceneOverride> inside, List<string> taken) =
                    AsInstance(world, child, came, described, mesh, material, around, notes);

                overrides.Add(new SceneOverride
                {
                    Id = id,
                    Parent = mine,
                    Name = world.EntityName(child),
                    Mesh = own,
                    Material = itsMaterial,
                    Prefab = reference,
                    Overrides = inside,
                    Components = components,
                    Removed = taken,
                });
                continue;
            }
            else
            {
                // Not the prefab's, so the scene put it here and the scene has to say all of it —
                // all that a load would not give back, as for an entity of its own.
                overrides.Add(new SceneOverride
                {
                    Id = id,
                    Parent = mine,
                    Name = world.EntityName(child),
                    Mesh = mesh,
                    Material = material,
                    Components = described.Written(),
                });
            }

            Walk(world, child, id, matched, flat, around, overrides, notes);
        }
    }

    /// <summary>
    /// A prefab with its own instances already built, or null with a note; each part given what the prefab
    /// calls it (<see cref="SceneExpansion.AddressOf"/>).
    /// </summary>
    private static SceneExpansion? Expanded(
        IPrefabSource prefabs,
        AssetGuid prefab,
        AssetDatabase database,
        NoteBook notes)
    {
        SceneDocument? document = prefabs.Open(prefab, database.PathOf(prefab), out string why);

        if (document is null)
        {
            notes.Add(
                "what a scene changed inside an instance could not be written, because the " +
                $"prefab it came from could not be read: {why}");
            return null;
        }

        return PrefabExpansion.Expand(document, prefabs);
    }

    /// <summary>Which of these entities a prefab supplied inside an instance, and which prefab; see <see cref="PrefabPart"/>.</summary>
    internal static Dictionary<ulong, AssetGuid> Parts(World world, ReadOnlySpan<ulong> entities)
    {
        var found = new Dictionary<ulong, AssetGuid>();

        if (world.ComponentByName("PrefabPart") is not ComponentId id)
        {
            return found;
        }

        Span<byte> bytes = stackalloc byte[16];

        foreach (ulong entity in entities)
        {
            if (!Array.Exists(world.ComponentsOf(entity), held => held.Value == id.Value))
            {
                continue;
            }

            world.ReadComponent(entity, id, bytes);
            PrefabPart part = MemoryMarshal.Read<PrefabPart>(bytes);
            found[entity] = AssetGuid.FromHalves(part.Low, part.High);
        }

        return found;
    }

    /// <summary>
    /// The prefab an entity is the top of an instance of, or null for one that is none: what the
    /// editor's Open Prefab opens. See <see cref="PrefabInstance"/>.
    /// </summary>
    public static AssetGuid? PrefabOf(World world, ulong entity)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Instanced(world, [entity]).TryGetValue(entity, out AssetGuid prefab) ? prefab : null;
    }

    /// <summary>Which of these entities are the root of a prefab instance, and of what.</summary>
    internal static Dictionary<ulong, AssetGuid> Instanced(World world, ReadOnlySpan<ulong> entities)
    {
        var found = new Dictionary<ulong, AssetGuid>();

        if (world.ComponentByName("PrefabInstance") is not ComponentId id)
        {
            return found;
        }

        Span<byte> bytes = stackalloc byte[16];

        foreach (ulong entity in entities)
        {
            if (!Array.Exists(world.ComponentsOf(entity), held => held.Value == id.Value))
            {
                continue;
            }

            world.ReadComponent(entity, id, bytes);
            found[entity] = MemoryMarshal.Read<PrefabInstance>(bytes).Prefab;
        }

        return found;
    }

    /// <summary>
    /// The entities inside an instance, which the file holds as its overrides: found by ancestry from the
    /// root's mark, told apart by the prefab's names. The part's mark is the editor's, never written.
    /// </summary>
    private static HashSet<ulong> Supplied(
        World world,
        ReadOnlySpan<ulong> entities,
        Dictionary<ulong, AssetGuid> instances)
    {
        var supplied = new HashSet<ulong>();

        if (instances.Count == 0)
        {
            return supplied;
        }

        var seen = new HashSet<ulong>();

        foreach (ulong entity in entities)
        {
            seen.Clear();
            ulong walk = entity;

            while (world.ParentOf(walk) is ulong parent && seen.Add(walk))
            {
                if (instances.ContainsKey(parent))
                {
                    supplied.Add(entity);
                    break;
                }

                walk = parent;
            }
        }

        return supplied;
    }

    /// <summary>The prefab an instance names and its root entity, or null with a note.</summary>
    private static (SceneDocument Document, SceneEntity Root)? Root(
        IPrefabSource prefabs,
        AssetGuid prefab,
        AssetDatabase database,
        NoteBook notes)
    {
        SceneDocument? document = prefabs.Open(prefab, database.PathOf(prefab), out string why);

        if (document is null)
        {
            notes.Add(
                "an instance was saved with every value on it, because the prefab it came from " +
                $"could not be read: {why}");
            return null;
        }

        foreach (SceneEntity entity in document.Entities)
        {
            if (entity.Parent is not null)
            {
                continue;
            }

            // A variant's root says only what it changed of its base's: what an instance of it is
            // compared against is the variant built, its base's root with those changes over it.
            if (entity.Prefab is not null)
            {
                SceneDocument built = PrefabExpansion.Expand(document, prefabs).Document;
                return built.Entities.Find(each => each.Parent is null) is { } top ? (built, top) : null;
            }

            return (document, entity);
        }

        return null;
    }

    /// <summary>
    /// The key to write for what an instance is drawn with, or null when the prefab already says it: the
    /// files the keys name are compared, as each document's keys are its own.
    /// </summary>
    private static string? Inherited(
        SceneDocument scene,
        string? key,
        SceneDocument prefab,
        string? theirs)
    {
        if (key is null || theirs is null)
        {
            return key;
        }

        SceneAsset? ours = Asset(scene, key);
        SceneAsset? other = Asset(prefab, theirs);

        return ours is not null && other is not null
            && PrefabExpansion.SameAsset(Identified(ours, scene), Identified(other, prefab))
            ? null
            : key;
    }

    /// <summary>
    /// A described material with each texture slot naming its image by what it is rather than by its key in
    /// <paramref name="document"/>, as a scene and a prefab key one image differently; any other asset as it is.
    /// </summary>
    private static SceneAsset Identified(SceneAsset asset, SceneDocument document)
    {
        if (asset.Material is not SceneMaterial material)
        {
            return asset;
        }

        string? Image(string? key) => key is null || Asset(document, key) is not SceneAsset image
            ? key
            : image.Guid.Known ? $"{image.Guid}#{AssetDatabase.Label(image.Path)}"
            : image.Path is string path ? $"path:{path}"
            : $"name:{image.Name}";

        return new SceneAsset
        {
            Name = asset.Name,
            Kind = asset.Kind,
            Path = asset.Path,
            Guid = asset.Guid,
            Material = material with
            {
                Texture = Image(material.Texture),
                EmissiveTexture = Image(material.EmissiveTexture),
                MetallicRoughnessTexture = Image(material.MetallicRoughnessTexture),
                NormalMapTexture = Image(material.NormalMapTexture),
                OcclusionTexture = Image(material.OcclusionTexture),
            },
        };
    }

    /// <summary>The asset a key names in a document, or null.</summary>
    private static SceneAsset? Asset(SceneDocument document, string key)
    {
        foreach (SceneAsset asset in document.Assets)
        {
            if (string.Equals(asset.Name, key, StringComparison.Ordinal))
            {
                return asset;
            }
        }

        return null;
    }

    /// <summary>
    /// Drops asset entries nothing in the document refers to, such as the key asked for an instance that then
    /// inherited its prefab's mesh.
    /// </summary>
    private static void Prune(SceneDocument document)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);

        foreach (SceneEntity entity in document.Entities)
        {
            Use(used, entity.Mesh);
            Use(used, entity.Material);
            Use(used, entity.Prefab);

            // And what an instance's overrides draw with, inside it, which the file has to hold
            // as much as what its entities draw with; and an instance added inside it, with what
            // that one's draw with.
            Inside(used, entity.Overrides);
        }

        // Materials name their textures, so what a material keeps alive is only known once the
        // materials themselves are known to be alive.
        foreach (SceneAsset asset in document.Assets)
        {
            if (used.Contains(asset.Name) && asset.Material is SceneMaterial material)
            {
                Use(used, material.Texture);
                Use(used, material.EmissiveTexture);
                Use(used, material.MetallicRoughnessTexture);
                Use(used, material.NormalMapTexture);
                Use(used, material.OcclusionTexture);
            }
        }

        document.Assets.RemoveAll(asset => !used.Contains(asset.Name));

        static void Inside(HashSet<string> used, List<SceneOverride> overrides)
        {
            foreach (SceneOverride over in overrides)
            {
                Use(used, over.Mesh);
                Use(used, over.Material);
                Use(used, over.Prefab);
                Inside(used, over.Overrides);
            }
        }

        static void Use(HashSet<string> used, string? key)
        {
            if (key is not null)
            {
                used.Add(key);
            }
        }
    }

    /// <summary>The captured values that differ from what the prefab's root says.</summary>
    /// <remarks>
    /// The prefab's numbers are first made what the field stores, as <c>0.35</c> read back from an
    /// <c>f32</c> is <c>0.3499999940395355</c>, or every field would be an override. A component the root
    /// lacks is kept whole; one the root has and the instance lacks is a removal (<see cref="Removals"/>).
    /// What a load brings back by itself, and a field the prefab leaves out, are written only where the
    /// instance holds something else. An enum overriding one the prefab writes as what differs is written
    /// whole.
    /// </remarks>
    private static List<SceneComponent> Overrides(World world, Description described, SceneEntity root)
    {
        var overrides = new List<SceneComponent>();

        // The prefab's components as a load reads them, so one it holds under the name a component
        // had before a rename is compared with the component it became; see Found.
        List<(ComponentId Id, SceneComponent Component)> prefab = Found(world, root.Components, notes: null);

        foreach (SceneComponent component in described.Components)
        {
            bool brought = described.Implied.Contains(component.Name);

            // A derived component is recomputed from the others, so an instance cannot differ from its
            // prefab in one; without this every untouched part would override its GlobalTransform.
            if (SceneDocument.Derived.Contains(component.Name))
            {
                continue;
            }

            // A component no code declares is compared as it is kept, by the name it is written by.
            ComponentId? known = world.ComponentByName(component.Name) ?? world.MissingNamed(component.Name);
            SceneComponent? baseline = known is ComponentId held
                ? prefab.Find(pair => pair.Id == held).Component
                : null;

            if (baseline is null)
            {
                if (!brought)
                {
                    overrides.Add(described.Trim(component));
                }

                continue;
            }

            ComponentLayout? layout = known is ComponentId id ? world.LayoutOf(id)?.WithoutEntities() : null;

            // What Bevy works out inside an enum — a camera's aspect ratio — is neither's to differ
            // in, as a scene never writes it.
            IReadOnlyList<string> computed = known is ComponentId worked ? world.ComputedFieldsOf(worked) : [];
            ListLayout? items = known is ComponentId listed ? world.ListLayoutOf(listed) : null;

            var fields = new List<SceneField>();

            foreach (SceneField field in component.Fields)
            {
                SceneField? was = null;

                foreach (SceneField candidate in baseline.Fields)
                {
                    // A prefab written before a field was renamed holds it under the old name, which
                    // the instance's field was loaded from; see Current.
                    string name = known is ComponentId named
                        ? Current(world, named, baseline, candidate, out _) ?? candidate.Name
                        : candidate.Name;

                    if (string.Equals(name, field.Name, StringComparison.Ordinal))
                    {
                        was = candidate;
                        break;
                    }
                }

                // A prefab written since an enum was written as what differs of it holds that part,
                // which the instance holds too where it says what the prefab does — or where the
                // load gives the instance its value and the prefab's part says only its variant.
                bool differs = was is null
                    ? !described.Gives(component.Name, field.Name)
                    : !Same(field, was, layout, items, computed)
                        && !(described.Differs(component.Name, field.Name) is string part
                            && Same(field with { Choice = part }, was, layout, items, computed))
                        && !(described.Gives(component.Name, field.Name) && Unsaid(field, was, computed));

                if (differs)
                {
                    fields.Add(field);
                }
            }

            if (fields.Count > 0)
            {
                overrides.Add(new SceneComponent { Name = component.Name, Fields = fields });
            }
        }

        // By name, as a captured entity's are, with what a load brings back among the rest.
        overrides.Sort(static (first, second) => string.CompareOrdinal(first.Name, second.Name));
        return overrides;
    }

    /// <summary>
    /// Whether a field holds what the prefab's does: the same numbers, or the same enum value compared as
    /// JSON (<c>1</c> is <c>1.0</c>), less what Bevy works out inside it, <paramref name="computed"/>.
    /// </summary>
    private static bool Same(SceneField now, SceneField was, ComponentLayout? layout, ListLayout? items, IReadOnlyList<string> computed)
    {
        if (now.Choice is null && was.Choice is null)
        {
            return Matches(now.Values, was.Values, layout, items, now.Name);
        }

        if (now.Choice is not string chosen || was.Choice is not string before)
        {
            return false;
        }

        List<string> inside = Inside(computed, now.Name);
        return Settled(chosen, inside) is { } left
            && Settled(before, inside) is { } right
            && JsonNode.DeepEquals(left, right);
    }

    /// <summary>
    /// Whether the prefab's part of an enum says nothing but the variant the instance holds, once what Bevy
    /// works out in it is left out: a prefab's <c>{"Perspective":{"aspect_ratio":2.0}}</c> onto an
    /// instance the load gives its projection.
    /// </summary>
    private static bool Unsaid(SceneField now, SceneField was, IReadOnlyList<string> computed) =>
        now.Choice is string chosen
        && was.Choice is string before
        && Settled(before, Inside(computed, now.Name)) is JsonObject { Count: 1 } part
        && part.First() is { Key: var variant, Value: JsonObject { Count: 0 } }
        && variant == ComponentChoice.VariantOf(chosen);

    /// <summary>
    /// Of what Bevy works out inside a component, what is inside the enum at <paramref name="path"/>,
    /// each as a path inside its value: <c>Perspective.aspect_ratio</c> inside <c>Projection</c>,
    /// which is the enum itself — the variant, then the field.
    /// </summary>
    private static List<string> Inside(IReadOnlyList<string> computed, string path)
    {
        var inside = new List<string>();

        foreach (string each in computed)
        {
            string within = path.Length == 0
                ? each
                : each.Length > path.Length + 1 && each.StartsWith(path, StringComparison.Ordinal) && each[path.Length] == '.'
                    ? each[(path.Length + 1)..]
                    : string.Empty;

            if (within.Contains('.', StringComparison.Ordinal))
            {
                inside.Add(within);
            }
        }

        return inside;
    }

    /// <summary>
    /// An enum's value, with each of <paramref name="inside"/> — see <see cref="Inside"/> — taken out
    /// where the value holds it. Null for text that is not JSON.
    /// </summary>
    private static JsonNode? Settled(string value, List<string> inside)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(value);
        }
        catch (JsonException)
        {
            return null;
        }

        foreach (string each in inside)
        {
            string[] steps = each.Split('.');
            JsonNode? at = node;
            for (int step = 0; step < steps.Length - 1; step++)
            {
                at = at is JsonObject named ? named[steps[step]] : null;
            }

            (at as JsonObject)?.Remove(steps[^1]);
        }

        return node;
    }

    /// <summary>
    /// An enum's value as a scene writes it whole: less what Bevy works out inside it where its variant has a
    /// starting value a load applies it onto, a perspective projection without its aspect ratio; else as it
    /// is, an orthographic one keeping its area.
    /// </summary>
    private static string Unworked(World world, ComponentId id, ComponentChoice choice, string value)
    {
        List<string> inside = Inside(world.ComputedFieldsOf(id), choice.Path);
        string? variant = ComponentChoice.VariantOf(value);

        if (inside.Count == 0 || !choice.Variants.Any(each => each.Name == variant && each.Value is not null))
        {
            return value;
        }

        return Settled(value, inside)?.ToJsonString() ?? value;
    }

    /// <summary>
    /// Whether a field holds the prefab's numbers, each first made what the field stores: a component's
    /// field by its layout, a list item's, <c>[3].Weight</c>, by one item's (<paramref name="items"/>). A
    /// file's <c>0.009628093</c> is no <c>float</c> until it is stored.
    /// </summary>
    private static bool Matches(
        FieldValue[] now,
        FieldValue[] was,
        ComponentLayout? layout,
        ListLayout? items,
        string field)
    {
        if (now.Length != was.Length)
        {
            return false;
        }

        FieldKind? kind = layout is not null && layout.Has(field) ? layout[field].Kind : ItemKind(items, field);
        Span<byte> bytes = stackalloc byte[8];

        for (int i = 0; i < now.Length; i++)
        {
            FieldValue before = was[i];

            if (kind is FieldKind stored)
            {
                Span<byte> slot = bytes[..stored.SizeOf()];
                stored.Encode(before, slot);
                before = stored.Decode(slot);
            }

            if (now[i] != before)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// What an item's field of a list component a scene names <c>[3].Weight</c> holds, by the
    /// field's name in one item; null where <paramref name="items"/> is no list's, or has no such field.
    /// </summary>
    private static FieldKind? ItemKind(ListLayout? items, string field)
    {
        int end = field.IndexOf(']', StringComparison.Ordinal);
        if (items is null || !field.StartsWith('[') || end < 0)
        {
            return null;
        }

        string name = field[(end + 1)..].TrimStart('.');
        foreach (ComponentField each in items.Fields)
        {
            if (each.Name == name)
            {
                return each.Kind;
            }
        }

        return null;
    }

    /// <summary>Every entity in a scene, by entity id, in the order the hierarchy lists them.</summary>
    /// <param name="world">The world to ask.</param>
    /// <param name="scene">The scene to look for.</param>
    /// <exception cref="AbyssException">The scene is not one, or has been unloaded.</exception>
    public static ulong[] EntitiesIn(World world, SceneId scene)
    {
        ArgumentNullException.ThrowIfNull(world);

        // In the order the hierarchy lists them, each entity's children after it, which makes two captures of
        // an unchanged scene agree and is the order a load gives them back in. Not by id: a packed `Entity`
        // holds its row's complement (`NonMaxU32`), so ascending ids are descending rows.
        ulong[] ordered = world.EntitiesIn(scene);
        world.SortAsHierarchy(ordered);
        return ordered;
    }

    /// <summary>What a scene read from <paramref name="path"/> is called: the file's name, its extension off.</summary>
    /// <remarks><c>scenes/orbit.scene</c> is called <c>orbit</c>.</remarks>
    public static string NameOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        string name = System.IO.Path.GetFileNameWithoutExtension(path);
        return name.Length > 0 ? name : "Untitled";
    }

    /// <summary>What a scene file's name ends with: one that opens in place of the scene that is open.</summary>
    public const string SceneExtension = ".scene";

    /// <summary>What a prefab file's name ends with; inside it is the same document a scene is.</summary>
    public const string PrefabExtension = ".prefab";

    /// <summary>
    /// Builds the document's entities in a world, and returns what became of them. Nothing existing is
    /// removed: a camera, a light or another scene is not the file's business.
    /// </summary>
    /// <param name="world">The world to build in.</param>
    /// <param name="document">What to build.</param>
    public static SceneLoad Apply(World world, SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Apply(world, document, world.CreateScene(), AssetDatabase.Empty);
    }

    /// <summary>Builds the document's entities, finding its files by identity where it can.</summary>
    /// <param name="world">The world to build in.</param>
    /// <param name="document">What to build.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    public static SceneLoad Apply(World world, SceneDocument document, AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Apply(world, document, world.CreateScene(), database);
    }

    /// <summary>
    /// Builds the document's entities as part of a scene that already exists, which the file cannot say, a
    /// <see cref="SceneId"/> being an entity of one run; it is how the scene is found and unloaded later.
    /// </summary>
    /// <param name="world">The world to build in.</param>
    /// <param name="document">What to build.</param>
    /// <param name="scene">The scene every entity is put in.</param>
    public static SceneLoad Apply(World world, SceneDocument document, SceneId scene) =>
        Apply(world, document, scene, AssetDatabase.Empty);

    /// <summary>Builds the document's entities as part of a scene that already exists.</summary>
    /// <param name="world">The world to build in.</param>
    /// <param name="document">What to build.</param>
    /// <param name="scene">The scene every entity is put in.</param>
    /// <param name="database">
    /// What every file under the asset root is called, so a reference whose file moved still finds it;
    /// <see cref="AssetDatabase.Empty"/> follows the paths alone.
    /// </param>
    public static SceneLoad Apply(
        World world,
        SceneDocument document,
        SceneId scene,
        AssetDatabase database) =>
        Apply(world, document, scene, database, PrefabSource.None);

    /// <summary>
    /// Builds the document's entities, building any prefabs it instances too: instances are expanded into a
    /// document with none before anything is spawned (<see cref="PrefabExpansion"/>).
    /// </summary>
    /// <param name="world">The world to build in.</param>
    /// <param name="document">What to build.</param>
    /// <param name="scene">The scene every entity is put in.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where the prefabs this scene instances come from.</param>
    public static SceneLoad Apply(
        World world,
        SceneDocument document,
        SceneId scene,
        AssetDatabase database,
        IPrefabSource prefabs)
    {
        // The same pieces the loader builds a scene from over several frames, all of them now.
        var building = new Building(world, document, scene, database, prefabs);
        building.Step(static () => false);
        return building.Result!;
    }

    /// <summary>Captures a scene and writes it to a file.</summary>
    /// <param name="world">The world to read.</param>
    /// <param name="scene">Which scene to save.</param>
    /// <param name="path">Where to write, on the ordinary filesystem.</param>
    public static SceneCapture Save(World world, SceneId scene, string path) =>
        Save(world, EntitiesIn(world, scene), path, AssetDatabase.Empty);

    /// <summary>Captures a scene and writes it to a file, naming its assets by identity too.</summary>
    /// <param name="world">The world to read.</param>
    /// <param name="scene">Which scene.</param>
    /// <param name="path">Where to write, on the ordinary filesystem.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    public static SceneCapture Save(
        World world,
        SceneId scene,
        string path,
        AssetDatabase database) =>
        Save(world, EntitiesIn(world, scene), path, database);

    /// <summary>
    /// Captures the entities and writes them to a file. The path is not held to the asset root, which guards
    /// a running game from a path a player typed, not a tool from where somebody chose to save.
    /// </summary>
    /// <param name="world">The world to read.</param>
    /// <param name="entities">The entities that belong to this scene.</param>
    /// <param name="path">Where to write, on the ordinary filesystem.</param>
    public static SceneCapture Save(World world, ReadOnlySpan<ulong> entities, string path) =>
        Save(world, entities, path, AssetDatabase.Empty);

    /// <summary>Captures the entities and writes them to a file.</summary>
    /// <param name="world">The world to read.</param>
    /// <param name="entities">The entities that belong to this scene.</param>
    /// <param name="path">Where to write, on the ordinary filesystem.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    public static SceneCapture Save(
        World world,
        ReadOnlySpan<ulong> entities,
        string path,
        AssetDatabase database) =>
        Save(world, entities, path, database, PrefabSource.None);

    /// <summary>Captures the entities and writes them to a file, instances included.</summary>
    /// <param name="world">The world to read.</param>
    /// <param name="entities">The entities that belong to this scene.</param>
    /// <param name="path">Where to write, on the ordinary filesystem.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where the prefabs this scene instances come from.</param>
    public static SceneCapture Save(
        World world,
        ReadOnlySpan<ulong> entities,
        string path,
        AssetDatabase database,
        IPrefabSource prefabs) =>
        Save(world, entities, path, database, prefabs, SceneWriting.Default);

    /// <summary>Captures the entities and writes them to a file, as a project says scenes are written.</summary>
    /// <param name="world">The world to read.</param>
    /// <param name="entities">The entities that belong to this scene.</param>
    /// <param name="path">Where to write, on the ordinary filesystem.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where the prefabs this scene instances come from.</param>
    /// <param name="writing">Whether every field is written; see <see cref="SceneWriting"/>.</param>
    public static SceneCapture Save(
        World world,
        ReadOnlySpan<ulong> entities,
        string path,
        AssetDatabase database,
        IPrefabSource prefabs,
        SceneWriting writing)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        SceneCapture captured = Capture(world, entities, database, prefabs, writing);

        using (FileStream file = File.Create(path))
        {
            SceneJson.Write(captured.Document, file);
        }

        return captured;
    }

    /// <summary>Reads a scene from a file and applies it to the world.</summary>
    /// <param name="world">The world to build in.</param>
    /// <param name="path">Where to read from.</param>
    /// <exception cref="SceneFormatException">The file is not a scene this build reads.</exception>
    public static SceneLoad Open(World world, string path) =>
        Open(world, path, AssetDatabase.Empty);

    /// <summary>Reads a scene from a file and applies it, finding its files by identity.</summary>
    /// <param name="world">The world to build in.</param>
    /// <param name="path">Where to read from.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <exception cref="SceneFormatException">The file is not a scene this build reads.</exception>
    public static SceneLoad Open(World world, string path, AssetDatabase database) =>
        Open(world, path, database, PrefabSource.None);

    /// <summary>Reads a scene from a file and applies it, building the prefabs it instances.</summary>
    /// <param name="world">The world to build in.</param>
    /// <param name="path">Where to read from.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where the prefabs this scene instances come from.</param>
    /// <exception cref="SceneFormatException">The file is not a scene this build reads.</exception>
    public static SceneLoad Open(
        World world,
        string path,
        AssetDatabase database,
        IPrefabSource prefabs)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentException.ThrowIfNullOrEmpty(path);

        return Open(world, Read(path), path, database, prefabs);
    }

    /// <summary>
    /// Reads the scene a file holds without building any of it, so that a caller replacing what it
    /// has open can find the file refused while what it has open is still there.
    /// </summary>
    /// <param name="path">Where to read from.</param>
    /// <exception cref="SceneFormatException">The file is not a scene this build reads: not one at all, or of a version it does not.</exception>
    public static SceneDocument Read(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        using FileStream file = File.OpenRead(path);
        return SceneJson.Read(file);
    }

    /// <summary>
    /// Builds a scene <see cref="Read"/> read from <paramref name="path"/>, in a scene of the world's named
    /// after the file, building the prefabs it instances.
    /// </summary>
    /// <param name="world">The world to build in.</param>
    /// <param name="document">What was read.</param>
    /// <param name="path">Where it was read from.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where the prefabs this scene instances come from.</param>
    /// <exception cref="SceneFormatException">The document is not a version this build applies.</exception>
    public static SceneLoad Open(
        World world,
        SceneDocument document,
        string path,
        AssetDatabase database,
        IPrefabSource prefabs)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrEmpty(path);

        return Apply(world, document, world.CreateScene(NameOf(path), path), database, prefabs);
    }

    /// <summary>The mark on what <paramref name="prefab"/> supplied inside an instance, as a load puts it on.</summary>
    private static SceneComponent Part(AssetGuid prefab)
    {
        var whose = new PrefabInstance(prefab);

        return new SceneComponent
        {
            Name = "PrefabPart",
            Fields =
            [
                new SceneField("Low", [FieldValue.Whole(whose.Low)]),
                new SceneField("High", [FieldValue.Whole(whose.High)]),
            ],
        };
    }

    /// <summary>The mark on a UI template a prefab's file placed, as a load puts it on.</summary>
    private static SceneComponent Template(AssetGuid document)
    {
        var which = new PrefabInstance(document);

        return new SceneComponent
        {
            Name = "UiTemplate",
            Fields =
            [
                new SceneField("Low", [FieldValue.Whole(which.Low)]),
                new SceneField("High", [FieldValue.Whole(which.High)]),
            ],
        };
    }

    private static SceneComponent Mark(AssetGuid prefab)
    {
        var came = new PrefabInstance(prefab);

        return new SceneComponent
        {
            Name = "PrefabInstance",
            Fields =
            [
                new SceneField("Low", [FieldValue.Whole(came.Low)]),
                new SceneField("High", [FieldValue.Whole(came.High)]),
            ],
        };
    }

    /// <summary>The document's name for an entity, as the values <see cref="FillOne"/> writes.</summary>
    private static SceneComponent Called(ulong id)
    {
        return new SceneComponent
        {
            Name = "SceneEntityId",
            Fields = [new SceneField("Id", [FieldValue.Whole(id)])],
        };
    }

    /// <summary>
    /// What a file could say an entity carries, every component whole, and what of it a load gives back by
    /// itself; what is left out is decided from that (<see cref="Description.Written"/>, <see cref="Overrides"/>).
    /// </summary>
    /// <param name="world">The world the entity is in.</param>
    /// <param name="entity">The entity.</param>
    /// <param name="notes">Where to say what could not be written down.</param>
    /// <param name="writing">Which components are written with every field.</param>
    /// <param name="database">Where each file is, for a field that names a prefab to say.</param>
    /// <param name="naming">The id the document gives each entity, for a field that names one to say.</param>
    private static Description Describe(World world, ulong entity, NoteBook notes, SceneWriting writing, AssetDatabase database, EntityNames naming)
    {
        ComponentId[] ids = world.ComponentsOf(entity);
        var sorted = new List<(string Name, ComponentId Id)>(ids.Length);

        foreach (ComponentId id in ids)
        {
            string name = world.NameOf(id);
            if (!string.IsNullOrEmpty(name))
            {
                sorted.Add((name, id));
            }
        }

        // By name, so a file does not change because Bevy handed the ids out in another order.
        sorted.Sort(static (first, second) => string.CompareOrdinal(first.Name, second.Name));

        var described = new List<SceneComponent>(sorted.Count);
        var implied = new HashSet<string>(StringComparer.Ordinal);
        var same = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        var differences = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        var whole = new HashSet<string>(StringComparer.Ordinal);

        // What the engine could not write down of a component another here brought (a `Camera3d` brings
        // `Camera`, `Exposure`, `ColorGrading`...), by what brought it: a load gets each back by bringing
        // the first again, so they are said once, as what it brings; see Say.
        var brought = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        Dictionary<uint, ComponentId[]>? requires = null;

        ComponentId[] Of(ComponentId of)
        {
            requires ??= [];
            if (!requires.TryGetValue(of.Value, out ComponentId[]? found))
            {
                found = world.Requires(of);
                requires[of.Value] = found;
            }

            return found;
        }

        (HashSet<uint> required, Dictionary<uint, ComponentGiven> given) = Gives(world, entity, sorted, Of);

        // Whether the component being described is one a load brings back as it is. Nothing is
        // said about one of those: nothing of it is lost.
        bool quiet = false;
        var unsaid = new NoteBook();

        void Say(string name, ComponentId id, string note)
        {
            if (quiet)
            {
                return;
            }

            if (BroughtBy(id) is string by)
            {
                if (!brought.TryGetValue(by, out List<string>? names))
                {
                    names = [];
                    brought[by] = names;
                }

                names.Add(name);
                return;
            }

            notes.Add(note);
        }

        // The component here that requires this one and that nothing here requires in turn: the
        // one somebody added, as Camera3d is. Asked only of what has a note to say, so an entity
        // with nothing to say asks nothing.
        string? BroughtBy(ComponentId id)
        {
            bool Needs((string Name, ComponentId Id) by, ComponentId what) =>
                by.Id.Value != what.Value && Array.Exists(Of(by.Id), required => required.Value == what.Value);

            foreach ((string Name, ComponentId Id) by in sorted)
            {
                if (Needs(by, id) && !sorted.Exists(other => Needs(other, by.Id)))
                {
                    return by.Name;
                }
            }

            return null;
        }

        foreach ((string name, ComponentId id) in sorted)
        {
            if (SceneDocument.Assigned.Contains(name))
            {
                // Not listed at all: the load puts it on, so writing it down would be recording
                // the loader's behavior back to itself — and the value is a number this run
                // invented, which is the one thing a scene may not hold.
                continue;
            }

            if (SceneDocument.Derived.Contains(name))
            {
                // Not listed either: the engine recomputes it, and the transform it is worked out
                // from requires it, so a load brings it back with the transform.
                continue;
            }

            if (Array.Exists(Represented, prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            {
                continue;
            }

            // A list, as many items as it holds; see SceneLists.
            if (world.IsList(id))
            {
                described.Add(new SceneComponent { Name = name, Fields = ListFields(world, entity, id, name, database, naming, out HashSet<string> started) });
                same[name] = started;
                continue;
            }

            given.TryGetValue(id.Value, out ComponentGiven? gives);
            quiet = required.Contains(id.Value) && gives is { Brought: true } && AllGiven(world, id, gives);
            NoteBook said = quiet ? unsaid : notes;

            if (quiet)
            {
                implied.Add(name);
            }

            if (gives is not null)
            {
                same[name] = gives.Same;
                differences[name] = gives.Differences;
            }

            if (writing.ForceSerializeAllFields || world.SerializesAllFields(id))
            {
                whole.Add(name);
            }

            ComponentTraits traits = world.TraitsOf(id);
            ComponentLayout? layout = world.LayoutOf(id)?.WithoutEntities();
            List<SceneField> chosen = [];

            if ((traits & ComponentTraits.PlainData) == 0)
            {
                // Bevy's or a plugin's: a load adds one with the type's default and writes the file's values into
                // it, so it is kept only where there is a default and Bevy would not just work the value out again.
                if ((traits & ComponentTraits.Computed) != 0)
                {
                    // Bevy makes it again: visibility changes as the camera moves, and an Aabb kept would never be
                    // recomputed, culling a re-imported model by the old one's box.
                    continue;
                }

                if ((traits & ComponentTraits.CanBeAdded) == 0)
                {
                    Say(name, id, $"'{name}' has no default a load could rebuild it from, so it was not saved");
                    continue;
                }

                if (world.SizeOf(id) == 0)
                {
                    // A marker. Its presence is everything it holds, so listing it is all of it.
                    described.Add(new SceneComponent { Name = name });
                    continue;
                }

                // Its enums, by name: `Visibility` is one, and a light's color is one.
                chosen = Chosen(world, entity, id, name, said);

                if ((layout is null || layout.Fields.Count == 0) && chosen.Count == 0)
                {
                    // Nothing in it is a number at an offset or an enum — a mesh is a handle — and
                    // it is still worth naming, as a marker is: that it is there is part of the
                    // entity. What it held comes back as its default, and the note says so.
                    Say(
                        name,
                        id,
                        $"'{name}' was saved by name alone: the engine cannot describe what it holds, " +
                        "so a load gives it its default");
                    described.Add(new SceneComponent { Name = name });
                    continue;
                }

                if ((traits & ComponentTraits.Partial) != 0)
                {
                    // Kept, and not all of it: a mesh is a handle and a name is a string, and
                    // neither is a number at an offset or an enum. Saying so here is the difference
                    // between a person finding out and a person being told.
                    Say(
                        name,
                        id,
                        $"'{name}' was saved without the parts the engine cannot describe, which a " +
                        "load gives their default");
                }
            }
            else if (world.IsMissing(id) && world.SizeOf(id) == 0)
            {
                // Kept for a component nothing declares, from a scene that wrote it with nothing in
                // it: that it is there is all it holds, as a marker's is.
                described.Add(new SceneComponent { Name = name });
                continue;
            }
            else if (layout is null || layout.Fields.Count == 0)
            {
                notes.Add($"'{name}' describes no fields, so what it holds was not saved");
                continue;
            }

            var fields = new List<SceneField>((layout?.Fields.Count ?? 0) + chosen.Count);

            if (layout is { Fields.Count: > 0 })
            {
                var bytes = new byte[layout.Size];
                world.ReadComponent(entity, id, bytes);
                IReadOnlyList<FieldHint> hints = world.HintsOf(id);

                foreach (ComponentField field in layout.Fields)
                {
                    // What Bevy works out inside a component somebody sets — a camera's projection
                    // matrix — is left out as a computed component is, and for the same reason.
                    if (world.IsComputedField(id, field.Name))
                    {
                        continue;
                    }

                    int width = field.Kind.SizeOf();
                    var values = new FieldValue[field.Count];

                    for (int i = 0; i < field.Count; i++)
                    {
                        values[i] = field.Kind.Decode(bytes.AsSpan(field.Offset + (i * width), width));
                    }

                    // A field naming a prefab or a sound clip is written as the file it names, with its
                    // path for a load to fall back on, rather than as its identity's two halves.
                    if (field is { Kind: FieldKind.U64, Count: 2 }
                        && hints.FirstOrDefault(hint => hint.Field == field.Name && hint.Asset != FieldAsset.None) is { } asset
                        && new PrefabRef(values[0].ToUInt64(), values[1].ToUInt64()) is { IsNone: false } named)
                    {
                        fields.Add(SceneField.Referring(field.Name, asset.Asset, named.Id, database.PathOf(named.Id)));
                        continue;
                    }

                    // A string of the game's as its table, its entry and its name, rather than as
                    // three numbers.
                    if (field is { Kind: FieldKind.U64, Count: 3 } && hints.Any(hint => hint.Field == field.Name && hint.Localized))
                    {
                        var localized = new LocalizedString(values[0].ToUInt64(), values[1].ToUInt64(), values[2].ToUInt64());
                        fields.Add(SceneField.Localizing(field.Name, localized.Table, localized.Entry, localized.IsNone ? null : StringNames.Of(database, localized.Table, localized.Entry)));
                        continue;
                    }

                    // An entity as the id the document gives it, rather than as its number, which
                    // names it only in this world.
                    if (field is { Kind: FieldKind.U64, Count: 1 } && hints.Any(hint => hint.Field == field.Name && hint.Entity))
                    {
                        fields.Add(SceneField.Naming(field.Name, naming.Of(entity, values[0].ToUInt64(), $"{name}.{field.Name}")));
                        continue;
                    }

                    // A fixed text as the text it holds.
                    if (field.Kind == FieldKind.U8 && hints.Any(hint => hint.Field == field.Name && hint.Text))
                    {
                        fields.Add(SceneField.Texted(field.Name, values));
                        continue;
                    }

                    // A shared text as its string, which names it in any world.
                    if (field.Kind == FieldKind.Text)
                    {
                        fields.Add(SceneField.Texted(field.Name, world.TryTextOf(new SharedText(values[0].ToUInt64())) ?? string.Empty));
                        continue;
                    }

                    fields.Add(new SceneField(field.Name, values));
                }
            }

            fields.AddRange(chosen);
            described.Add(new SceneComponent { Name = name, Fields = fields });
        }

        foreach ((string by, List<string> names) in brought)
        {
            string listed = names.Count == 1
                ? names[0]
                : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";

            notes.Add(
                $"'{by}' brings {listed}, which the engine cannot wholly write down: a load gives " +
                $"what it could not what '{by}' gives it");
        }

        return new Description(described, implied, same, differences, whole);
    }

    /// <summary>
    /// Whether a load gives a component every value a scene would write of it: each field and enum
    /// but what Bevy works out, which a scene never writes.
    /// </summary>
    private static bool AllGiven(World world, ComponentId id, ComponentGiven gives)
    {
        if (world.LayoutOf(id)?.WithoutEntities() is ComponentLayout layout)
        {
            foreach (ComponentField field in layout.Fields)
            {
                if (!gives.Same.Contains(field.Name) && !world.IsComputedField(id, field.Name))
                {
                    return false;
                }
            }
        }

        foreach (ComponentChoice choice in world.ChoicesOf(id))
        {
            if (!gives.Same.Contains(choice.Path) && !world.IsComputedField(id, choice.Path))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// What a load would give an entity by itself, component by component and field by field, and which of
    /// its components another it keeps requires.
    /// </summary>
    /// <remarks>
    /// What the load adds is what the file keeps, with the mesh and material, in the order it adds them:
    /// what it makes from bytes, then what it adds with a default, then the mesh. Bevy is asked, as a
    /// requirement can give a value of its own (<see cref="World.Given"/>). The transform is always written,
    /// as every entity is first read for it, though what it holds is still compared.
    /// </remarks>
    private static (HashSet<uint> Required, Dictionary<uint, ComponentGiven> Given) Gives(
        World world,
        ulong entity,
        List<(string Name, ComponentId Id)> sorted,
        Func<ComponentId, ComponentId[]> requires)
    {
        var loaded = new List<(string Name, ComponentId Id)>(sorted.Count);

        foreach ((string name, ComponentId id) in sorted)
        {
            if (SceneDocument.Assigned.Contains(name) || SceneDocument.Derived.Contains(name))
            {
                continue;
            }

            if (Drawn(name))
            {
                loaded.Add((name, id));
                continue;
            }

            if (Array.Exists(Represented, prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            {
                continue;
            }

            ComponentTraits traits = world.TraitsOf(id);
            bool kept = (traits & ComponentTraits.PlainData) != 0
                ? world.LayoutOf(id)?.WithoutEntities() is { Fields.Count: > 0 }
                : (traits & ComponentTraits.Computed) == 0 && (traits & ComponentTraits.CanBeAdded) != 0;

            if (kept)
            {
                loaded.Add((name, id));
            }
        }

        var roots = new List<(string Name, ComponentId Id)>(loaded.Count);
        var required = new HashSet<uint>();

        bool Required((string Name, ComponentId Id) component) =>
            !string.Equals(component.Name, "Transform", StringComparison.Ordinal)
            && loaded.Exists(other =>
                other.Id.Value != component.Id.Value
                && Array.Exists(requires(other.Id), needed => needed.Value == component.Id.Value));

        foreach ((string Name, ComponentId Id) component in loaded)
        {
            if (Required(component))
            {
                required.Add(component.Id.Value);
            }
            else
            {
                roots.Add(component);
            }
        }

        var asked = new List<ComponentId>(loaded.Select(static component => component.Id));

        // And what the file cannot hold at all and something it keeps brings: a camera's render
        // graph has no default a load could start from, and comes back with the camera. Asked so
        // that nothing is said about it where the load brings it back as it is.
        foreach ((string name, ComponentId id) in sorted)
        {
            if (loaded.Exists(component => component.Id.Value == id.Value)
                || SceneDocument.Assigned.Contains(name)
                || SceneDocument.Derived.Contains(name)
                || Array.Exists(Represented, prefix => name.StartsWith(prefix, StringComparison.Ordinal))
                || (world.TraitsOf(id) & ComponentTraits.Computed) != 0)
            {
                continue;
            }

            if (Required((name, id)))
            {
                required.Add(id.Value);
                asked.Add(id);
            }
        }

        var given = new Dictionary<uint, ComponentGiven>();

        if (asked.Count == 0)
        {
            return (required, given);
        }

        // In the order a load adds them; see the remarks. Stable, so the rest keep their names' order.
        ComponentId[] ordered =
        [
            .. roots
                .OrderBy(component => (world.TraitsOf(component.Id) & ComponentTraits.PlainData) != 0 ? 0 : Drawn(component.Name) ? 2 : 1)
                .Select(static component => component.Id),
        ];

        ComponentGiven[] answers = world.Given(entity, ordered, [.. asked]);

        for (int i = 0; i < asked.Count; i++)
        {
            given[asked[i].Value] = answers[i];
        }

        return (required, given);

        static bool Drawn(string name) =>
            name.StartsWith("Mesh3d", StringComparison.Ordinal)
            || name.StartsWith("MeshMaterial3d", StringComparison.Ordinal);
    }

    /// <summary>
    /// What a file could say of one entity, and what of it a load gives back by itself.
    /// </summary>
    /// <param name="Components">Every component the file can hold, whole, in name order.</param>
    /// <param name="Implied">
    /// Of those, the ones another component here requires, holding what the requirement gives them.
    /// </param>
    /// <param name="Same">For each component, the fields and enums a load gives it as they are.</param>
    /// <param name="Differences">
    /// For each component, what differs of each enum a load does not give as it is; see
    /// <see cref="ComponentGiven.Differences"/>.
    /// </param>
    /// <param name="Whole">
    /// The ones written with every field: marked <see cref="SerializeAllFieldsAttribute"/> or
    /// <c>#[reflect(SerializeAllFields)]</c>, or every one under
    /// <see cref="SceneWriting.ForceSerializeAllFields"/>.
    /// </param>
    private sealed record Description(
        List<SceneComponent> Components,
        HashSet<string> Implied,
        Dictionary<string, IReadOnlySet<string>> Same,
        Dictionary<string, IReadOnlyDictionary<string, string>> Differences,
        HashSet<string> Whole)
    {
        /// <summary>
        /// What an entity of the scene's own writes, what a load would not give back: no component another brings
        /// back as it is, unless written whole, and no field a load starts as it is (<see cref="Trim"/>).
        /// </summary>
        public List<SceneComponent> Written()
        {
            var written = new List<SceneComponent>(Components.Count);

            foreach (SceneComponent component in Components)
            {
                if (Implied.Contains(component.Name)
                    && !(Whole.Contains(component.Name) && component.Fields.Count > 0))
                {
                    continue;
                }

                written.Add(Trim(component));
            }

            return written;
        }

        /// <summary>A component without the fields a load gives it as they are.</summary>
        /// <remarks>
        /// An enum that differs is written as what differs of it, its variant with only those fields, less what
        /// Bevy works out: <c>{"Perspective":{"fov":0.5}}</c>. A component that is an enum keeps its value, which
        /// says it is there; one with nothing left is still written, empty, as a marker is.
        /// </remarks>
        public SceneComponent Trim(SceneComponent component)
        {
            if (Whole.Contains(component.Name))
            {
                return component;
            }

            Same.TryGetValue(component.Name, out IReadOnlySet<string>? same);
            Differences.TryGetValue(component.Name, out IReadOnlyDictionary<string, string>? differ);

            var fields = new List<SceneField>(component.Fields.Count);
            bool trimmed = false;

            foreach (SceneField field in component.Fields)
            {
                if (field.Choice is string whole
                    && differ is not null
                    && differ.TryGetValue(field.Name, out string? part)
                    && !string.Equals(part, whole, StringComparison.Ordinal))
                {
                    fields.Add(field with { Choice = part });
                    trimmed = true;
                }
                else if (field.Name.Length > 0 && same is not null && same.Contains(field.Name))
                {
                    trimmed = true;
                }
                else
                {
                    fields.Add(field);
                }
            }

            return trimmed ? new SceneComponent { Name = component.Name, Fields = fields } : component;
        }

        /// <summary>
        /// What a scene writes of a component's enum that a load does not give as it is, where it
        /// is written as what differs of it; null where it is written whole, or not at all.
        /// </summary>
        public string? Differs(string component, string field) =>
            Differences.TryGetValue(component, out IReadOnlyDictionary<string, string>? differ)
            && differ.TryGetValue(field, out string? part)
                ? part
                : null;

        /// <summary>Whether a load gives a component's field, or enum, as the entity holds it.</summary>
        public bool Gives(string component, string field) =>
            Same.TryGetValue(component, out IReadOnlySet<string>? same) && same.Contains(field);
    }

    /// <summary>
    /// The value of every enum a component holds, as fields named by their paths, kept whole as Bevy's
    /// reflection writes it (<see cref="ComponentChoice"/>); one holding an asset handle cannot be written, and
    /// comes back as its default, with a note.
    /// </summary>
    private static List<SceneField> Chosen(World world, ulong entity, ComponentId id, string name, NoteBook notes)
    {
        IReadOnlyList<ComponentChoice> choices = world.ChoicesOf(id);
        if (choices.Count == 0)
        {
            return [];
        }

        IReadOnlyDictionary<string, string> values = world.ChoicesIn(entity, id);
        var fields = new List<SceneField>(choices.Count);

        foreach (ComponentChoice choice in choices)
        {
            if (world.IsComputedField(id, choice.Path))
            {
                // Bevy's, as the fields beside it are; see the caller. Nothing is lost, so nothing
                // is said.
                continue;
            }

            if (values.TryGetValue(choice.Path, out string? value))
            {
                fields.Add(new SceneField(choice.Path, [], Unworked(world, id, choice, value)));
                continue;
            }

            string where = choice.Path.Length == 0 ? name : $"{name}.{choice.Path}";
            notes.Add($"'{where}' holds something the engine cannot write down, so a load gives it its default");
        }

        return fields;
    }

    /// <summary>
    /// The image a material's texture key names, or nothing plus a note: the rest of the material is still
    /// usable untextured.
    /// </summary>
    private static ulong Texture(
        string material,
        string? key,
        Dictionary<string, ulong> images,
        NoteBook notes)
    {
        if (key is null)
        {
            return Assets.None;
        }

        if (images.TryGetValue(key, out ulong found))
        {
            return found;
        }

        notes.Add(
            $"the material '{material}' is textured with '{key}', which this scene does not " +
            "have, so that slot was left empty");

        return Assets.None;
    }

    /// <summary>
    /// What a file gives an optional number — <c>"aspect_ratio": 1.5</c> — or optional vector —
    /// <c>"size": [14.5, 1.25]</c> — which Bevy writes bare, as the value or nothing (bevy_reflect
    /// 0.19.1, <c>src/serde/ser/enums.rs:56-60</c>), so a file holds it as numbers and not as an enum:
    /// the path of the enum it is, by the name it has now, and the value as JSON; null for a field
    /// that is anything else.
    /// </summary>
    internal static (string Path, string Value)? Optional(World world, ComponentId id, SceneField field)
    {
        if (field.Choice is not null || field.Values.Length == 0)
        {
            return null;
        }

        bool optional = world.ChoicesOf(id).Any(choice => string.Equals(choice.Path, field.Name, StringComparison.Ordinal) && choice.Variants is [{ Name: "None" }, { Name: "Some" }]);
        if (!optional)
        {
            return null;
        }

        static string Written(FieldValue value) => value.Number.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        return (field.Name, field.Values.Length == 1 ? Written(field.Values[0]) : $"[{string.Join(",", field.Values.Select(Written))}]");
    }

    /// <summary>
    /// The field a file's name for one is in this world: the same name, or the one a field renamed since says
    /// it had (<see cref="FormerlySerializedAsAttribute"/>, <c>abyss_core::renamed</c> for Rust); null for neither.
    /// </summary>
    /// <remarks>
    /// A name still there comes first; an old name counts only where the file does not name the new field as
    /// well, which an instance written after the rename over a prefab written before does, and that is no
    /// value lost (<paramref name="passedOver"/>). Numbers and enums are looked for apart (<see cref="ComponentChoice"/>).
    /// </remarks>
    /// <param name="world">The world the file is read into.</param>
    /// <param name="id">The component, as this world has it.</param>
    /// <param name="component">The component as the file holds it, every field it names.</param>
    /// <param name="field">The field the file names.</param>
    /// <param name="passedOver">Whether the name is an old one of a field the file names as well.</param>
    private static string? Current(
        World world,
        ComponentId id,
        SceneComponent component,
        SceneField field,
        out bool passedOver)
    {
        passedOver = false;

        Func<string, bool> has;
        if (field.Choice is null)
        {
            if (world.LayoutOf(id)?.WithoutEntities() is not { } layout)
            {
                return null;
            }

            has = layout.Has;
        }
        else
        {
            IReadOnlyList<ComponentChoice> choices = world.ChoicesOf(id);
            has = path => choices.Any(choice => string.Equals(choice.Path, path, StringComparison.Ordinal));
        }

        if (has(field.Name))
        {
            return field.Name;
        }

        if (FieldHint.Renamed(world.HintsOf(id), field.Name) is not string now || !has(now))
        {
            return null;
        }

        passedOver = component.Fields.Exists(other => string.Equals(other.Name, now, StringComparison.Ordinal));
        return passedOver ? null : now;
    }

    /// <summary>
    /// An entity's components as this world has them: each found by the name the file holds it under, else
    /// by a name it had before; one the file holds under both names read as one.
    /// </summary>
    /// <remarks>
    /// An old name is looked for only where nothing answers to the file's; where several components claim it,
    /// nothing says which, so it is not restored and the note says who claims it. Under both names, as an
    /// instance written after a rename over a prefab written before holds it, the new name's fields come
    /// first and the old fill in (<see cref="Current"/>); either way it is named as it is now.
    /// </remarks>
    /// <param name="world">The world the file is read into.</param>
    /// <param name="components">The components as the file holds them.</param>
    /// <param name="notes">Where a name that finds nothing is said; null to say nothing.</param>
    private static List<(ComponentId Id, SceneComponent Component)> Found(
        World world,
        IReadOnlyList<SceneComponent> components,
        NoteBook? notes)
    {
        var found = new List<(ComponentId Id, SceneComponent Component, bool Old)>(components.Count);

        foreach (SceneComponent component in components)
        {
            if (world.ComponentByName(component.Name) is ComponentId id)
            {
                found.Add((id, component, false));
                continue;
            }

            IReadOnlyList<ComponentId> had = world.ComponentsFormerlyNamed(component.Name);
            if (had.Count == 1)
            {
                found.Add((had[0], component, true));
                continue;
            }

            if (had.Count == 0 && Missing(world, component, notes) is ComponentId kept)
            {
                found.Add((kept, component, false));
                continue;
            }

            notes?.Add(had.Count == 0
                ? $"nothing in this world is called '{component.Name}', and what the scene holds of it is " +
                  "not all numbers, so it was not restored — register it before loading the scene"
                : $"'{component.Name}' is what {string.Join(" and ", had.Select(claim => $"'{world.NameOf(claim)}'"))} " +
                  "each say they were called, so it was not restored");
        }

        // One entry a component, where the file first names it by either name.
        var order = new List<ComponentId>();
        var named = new Dictionary<uint, List<(SceneComponent Component, bool Old)>>();

        foreach ((ComponentId id, SceneComponent component, bool old) in found)
        {
            if (!named.TryGetValue(id.Value, out List<(SceneComponent Component, bool Old)>? under))
            {
                under = [];
                named[id.Value] = under;
                order.Add(id);
            }

            under.Add((component, old));
        }

        var merged = new List<(ComponentId Id, SceneComponent Component)>(order.Count);

        foreach (ComponentId id in order)
        {
            List<(SceneComponent Component, bool Old)> under = named[id.Value];

            if (under is [(SceneComponent only, false)])
            {
                merged.Add((id, Texted(world, id, only)));
                continue;
            }

            // The name it has now first, and then the old ones in the file's order: stable.
            var fields = new List<SceneField>();
            foreach ((SceneComponent component, _) in under.OrderBy(entry => entry.Old))
            {
                foreach (SceneField field in component.Fields)
                {
                    if (!fields.Exists(held => string.Equals(held.Name, field.Name, StringComparison.Ordinal)))
                    {
                        fields.Add(field);
                    }
                }
            }

            string name = under.Find(entry => !entry.Old).Component?.Name ?? world.NameOf(id);
            merged.Add((id, Texted(world, id, new SceneComponent { Name = name, Fields = fields })));
        }

        return merged;
    }

    /// <summary>
    /// <paramref name="component"/> as a load reads it, each string the file gives a field that is a text here
    /// made that text: <c>"Caption": "Mind the gap"</c>.
    /// </summary>
    /// <remarks>
    /// A file is read before its components are known, and <see cref="SceneJson"/> keeps a plain string as an
    /// enum's value (<c>"Hidden"</c>) and <c>"NaN"</c>, <c>"Infinity"</c> and <c>"-Infinity"</c> as numbers; the
    /// component's field by that name, or its old one, says which: a fixed or shared text takes the string.
    /// </remarks>
    internal static SceneComponent Texted(World world, ComponentId id, SceneComponent component)
    {
        List<SceneField>? fields = null;
        for (int at = 0; at < component.Fields.Count; at++)
        {
            SceneField field = component.Fields[at];
            if (Said(field) is string text && IsText(world, id, component, field))
            {
                fields ??= [.. component.Fields];
                fields[at] = SceneField.Texted(field.Name, text);
            }
        }

        return fields is null ? component : new SceneComponent { Name = component.Name, Fields = fields };
    }

    /// <summary>
    /// What a field read from a file says if it is a text: a string kept as an enum's value is, or
    /// one of the three words a number is written as; null for anything else.
    /// </summary>
    private static string? Said(SceneField field)
    {
        if (field.Text is not null)
        {
            return null;
        }

        if (field.Choice is string choice)
        {
            if (!choice.StartsWith('"'))
            {
                return null;
            }

            using JsonDocument read = JsonDocument.Parse(choice);
            return read.RootElement.ValueKind == JsonValueKind.String ? read.RootElement.GetString() : null;
        }

        return field.Values is [var one] && !one.IsWhole && !double.IsFinite(one.Number)
            ? double.IsNaN(one.Number) ? "NaN" : one.Number > 0 ? "Infinity" : "-Infinity"
            : null;
    }

    /// <summary>
    /// Whether the field a file names is a text in this world's component: a fixed text's room or a
    /// shared text, by its name now or the one it had, a list's item's as well.
    /// </summary>
    private static bool IsText(World world, ComponentId id, SceneComponent component, SceneField field)
    {
        IReadOnlyList<FieldHint> hints = world.HintsOf(id);
        ComponentField? target = world.IsList(id)
            ? TryListItemField(field.Name, out int index, out string named) && world.ListLayoutOf(id) is { } items
                ? ItemField(items, hints, component, index, named)
                : null
            : Current(world, id, component, field with { Choice = null }, out _) is string name && world.LayoutOf(id) is { } layout && layout.Has(name)
                ? layout[name]
                : null;

        return target is { } found
            && (found.Kind == FieldKind.Text || (found.Kind == FieldKind.U8 && hints.Any(hint => hint.Field == found.Name && hint.Text)));
    }

    /// <summary>
    /// The component a name no code declares is read into: the one kept for it, or, while a scene is loaded,
    /// one made to keep what the scene holds of it, so a script that is gone loses nothing
    /// (<see cref="World.KeepMissing(ComponentId)"/>).
    /// </summary>
    /// <remarks>
    /// Made once a name with the first entity's fields; an entity naming a field it lacks is given another
    /// with both, as a registration cannot change, and both are written by the one name. Only for a
    /// component of numbers, as every C# one is: an enum's JSON needs its type.
    /// </remarks>
    /// <param name="world">The world the scene is read into.</param>
    /// <param name="component">The component as the scene holds it.</param>
    /// <param name="notes">Where a component made is said; null for a read that only compares, which makes nothing.</param>
    /// <returns>The component to read it into, or null if there is none.</returns>
    private static ComponentId? Missing(World world, SceneComponent component, NoteBook? notes)
    {
        ComponentId? kept = world.MissingNamed(component.Name);
        ComponentLayout? layout = kept is ComponentId have ? world.LayoutOf(have)?.WithoutEntities() : null;

        // A field naming something wants whole numbers, which one kept as doubles cannot give it.
        bool holds = layout is not null && component.Fields.TrueForAll(field =>
            layout.Fields.Any(held => string.Equals(held.Name, field.Name, StringComparison.Ordinal) && held.Count >= field.Values.Length
                && (HintOf(field) is null || held.Kind == FieldKind.U64)));

        // A string is a text's: a component declared from C# holds no enum.
        if (holds || notes is null || component.Fields.Exists(field => (field.Choice is not null && Said(field) is null) || field.Name.Length == 0))
        {
            return kept;
        }

        var fields = new List<MissingField>();
        IReadOnlyList<FieldHint> hints = kept is ComponentId those ? world.HintsOf(those) : [];

        foreach (ComponentField held in layout?.Fields ?? [])
        {
            fields.Add(new MissingField(held.Name, held.Count)
            {
                Text = held.Kind == FieldKind.Text,
                Hint = held.Kind == FieldKind.U64 ? hints.FirstOrDefault(hint => hint.Field == held.Name) : null,
            });
        }

        foreach (SceneField field in component.Fields)
        {
            bool text = field.Text is not null || field.Choice is not null;
            FieldHint? hint = HintOf(field);
            int at = fields.FindIndex(known => string.Equals(known.Name, field.Name, StringComparison.Ordinal));
            if (at < 0)
            {
                fields.Add(new MissingField(field.Name, field.Values.Length) { Text = text, Hint = hint });
            }
            else
            {
                MissingField known = fields[at];
                fields[at] = known with
                {
                    Count = Math.Max(known.Count, field.Values.Length),
                    Text = text || known.Text,
                    Hint = known.Hint ?? hint,
                };
            }
        }

        notes.Add(
            $"nothing in this world declares '{component.Name}', so what the scene holds of it is kept on " +
            "its entities, and is its again once something does");

        return world.KeepMissing(component.Name, fields);
    }

    /// <summary>
    /// What a field the scene wrote as a file, a string of the game's or an entity names, as the hint a
    /// declared component would give it; null for a field written as numbers or a text.
    /// </summary>
    private static FieldHint? HintOf(SceneField field) =>
        field.Reference is { } reference ? new FieldHint(field.Name) { Asset = reference.Kind }
        : field.Localized is not null ? new FieldHint(field.Name) { Localized = true }
        : field.Entity ? new FieldHint(field.Name) { Entity = true }
        : null;

    /// <summary>One entity on its way into the world, between resolving and spawning.</summary>
    private sealed class Plan(SceneEntity source, ComponentId[] components, List<SceneComponent> valued)
    {
        public SceneEntity Source { get; } = source;

        public ComponentId[] Components { get; } = components;

        /// <summary>The components of <see cref="Source"/> that resolved, in the same order.</summary>
        public List<SceneComponent> Valued { get; } = valued;

        /// <summary>
        /// Bevy's and a plugin's components, added with their defaults after the spawn rather
        /// than spawned; see <see cref="AddTo"/>.
        /// </summary>
        public List<(ComponentId Id, SceneComponent Component)> Added { get; init; } = [];

        /// <summary>Its place in the expanded document, which is where it looks for an entity a field of it names.</summary>
        public int At { get; init; }

        public ulong? Entity { get; set; }
    }

    /// <summary>Every component of a plan with what the file says it holds, spawned or added.</summary>
    private static IEnumerable<(ComponentId Id, SceneComponent Component)> Values(Plan plan)
    {
        for (int i = 0; i < plan.Components.Length; i++)
        {
            yield return (plan.Components[i], plan.Valued[i]);
        }

        foreach ((ComponentId Id, SceneComponent Component) added in plan.Added)
        {
            yield return added;
        }
    }

    /// <summary>The assets a capture has met so far, found by walking the entities, and the keys it gave them.</summary>
    private sealed class AssetKeys(
        World world,
        SceneDocument document,
        NoteBook notes,
        AssetDatabase database)
    {
        private readonly Dictionary<ulong, string> _images = [];
        private readonly Dictionary<ulong, string> _meshes = [];
        private readonly Dictionary<ulong, string> _materials = [];
        private readonly Dictionary<AssetGuid, string> _prefabs = [];
        private readonly HashSet<string> _taken = new(StringComparer.Ordinal);

        /// <summary>
        /// The key for a prefab an instance came from, adding it if it is new: the instance holds only the
        /// identity, so its path comes from the database, and with none the reference is identity alone.
        /// </summary>
        public string Prefab(AssetGuid prefab) => Prefab(prefab, null);

        /// <summary>
        /// The key for a prefab, as <see cref="Prefab(AssetGuid)"/> gives it, named by <paramref name="said"/> where
        /// the database no longer knows where it is: a prefab gone from the project, which a file named.
        /// </summary>
        public string Prefab(AssetGuid prefab, string? said)
        {
            if (_prefabs.TryGetValue(prefab, out string? known))
            {
                return known;
            }

            string? path = database.PathOf(prefab) ?? said;

            // `lamp.prefab` wants to be called `lamp`. A key is read by a person; it is not the
            // file's name and does not have to be.
            string called = path is null ? "prefab" : System.IO.Path.GetFileNameWithoutExtension(path);

            string name = Unique(called.Length > 0 ? called : "prefab");
            _prefabs[prefab] = name;

            document.Assets.Add(new SceneAsset
            {
                Name = name,
                Kind = SceneAssetKind.Prefab,
                Path = path,
                Guid = prefab,
            });

            return name;
        }

        /// <summary>The mesh and material keys for what an entity is drawn with, if anything.</summary>
        public (string? Mesh, string? Material) Drawn(ulong entity)
        {
            if (world.MeshOf(entity) is not (MeshId mesh, MaterialId material))
            {
                return (null, null);
            }

            // A material running a game's shader is a shader and its values, which a scene writes
            // down as the material file that says them; one a script made has no file to name.
            if (world.ShaderOf(material) is ShaderId shader && world.PathOf(material).Length == 0)
            {
                notes.Add(
                    $"an entity is drawn with a material running {world.PathOf(shader)} that came " +
                    "from no material file, so what it is drawn with was not saved");
                return (null, null);
            }

            if (Mesh(mesh) is not string geometry)
            {
                return (null, null);
            }

            return (geometry, Material(material));
        }

        private string? Mesh(MeshId mesh)
        {
            if (_meshes.TryGetValue(mesh.Value, out string? known))
            {
                return known;
            }

            // A mesh that came from a file needs nothing from anybody: the path is a name that
            // still means the same thing tomorrow, in this program or another one.
            (string path, AssetGuid id) = Now(world.PathOf(mesh));
            string? name = world.NameOfMesh(mesh) ?? (path.Length > 0 ? path : null);

            // And a mesh that came from neither a file nor a naming is where a capture has to
            // give up, for the honest reason: it is vertex data a program generated, an id naming
            // it means nothing in another process, and there is no file to point at.
            if (name is null)
            {
                notes.Add(
                    "an entity is drawn with a mesh that has no name and came from no file, so " +
                    "what it is drawn with was not saved — load it from a file, or name it with " +
                    "World.NameMesh before capturing");
                return null;
            }

            _meshes[mesh.Value] = name;
            _taken.Add(name);

            document.Assets.Add(new SceneAsset
            {
                Name = name,
                Kind = SceneAssetKind.Mesh,
                Path = path.Length > 0 ? path : null,
                Guid = id,
            });

            return name;
        }

        private string Material(MaterialId material)
        {
            if (_materials.TryGetValue(material.Value, out string? known))
            {
                return known;
            }

            // A model's material is written as the path it came from, as a loaded mesh is, so re-exporting
            // the model changes the scene.
            (string path, AssetGuid id) = Now(world.PathOf(material));

            if (path.Length > 0)
            {
                string loaded = Unique(path);
                _materials[material.Value] = loaded;
                _taken.Add(loaded);

                document.Assets.Add(new SceneAsset
                {
                    Name = loaded,
                    Kind = SceneAssetKind.Material,
                    Path = path,
                    Guid = id,
                });

                return loaded;
            }

            MaterialSpec spec = world.SpecOf(material);

            string name = Unique($"material{_materials.Count}");
            _materials[material.Value] = name;

            document.Assets.Add(new SceneAsset
            {
                Name = name,
                Kind = SceneAssetKind.Material,
                Material = new SceneMaterial
                {
                    Red = spec.Red,
                    Green = spec.Green,
                    Blue = spec.Blue,
                    Alpha = spec.Alpha,
                    EmissiveRed = spec.EmissiveRed,
                    EmissiveGreen = spec.EmissiveGreen,
                    EmissiveBlue = spec.EmissiveBlue,
                    EmissiveAlpha = spec.EmissiveAlpha,
                    Metallic = spec.Metallic,
                    Roughness = spec.PerceptualRoughness,
                    Reflectance = spec.Reflectance,
                    AlphaCutoff = spec.AlphaCutoff,
                    TilingX = spec.TilingX,
                    TilingY = spec.TilingY,
                    OffsetX = spec.OffsetX,
                    OffsetY = spec.OffsetY,
                    Unlit = spec.Unlit != 0,
                    DoubleSided = spec.DoubleSided != 0,
                    FlipNormalMapY = spec.FlipNormalMapY != 0,
                    Transparency = spec.Transparency,
                    Texture = Slot(spec.BaseColorTexture),
                    EmissiveTexture = Slot(spec.EmissiveTexture),
                    MetallicRoughnessTexture = Slot(spec.MetallicRoughnessTexture),
                    NormalMapTexture = Slot(spec.NormalMapTexture),
                    OcclusionTexture = Slot(spec.OcclusionTexture),
                },
            });

            return name;
        }

        /// <summary>The key an image id gets in this document, or nothing for an empty slot.</summary>
        private string? Slot(ulong image) =>
            image == Assets.None ? null : Image(new ImageId(image));

        private string? Image(ImageId image)
        {
            if (_images.TryGetValue(image.Value, out string? known))
            {
                return known;
            }

            (string path, AssetGuid id) = Now(world.PathOf(image));
            if (string.IsNullOrEmpty(path))
            {
                notes.Add("a material is textured with an image that came from no file");
                return null;
            }

            // The path is the key. It is unique by construction — asking twice for one file is one
            // id — and it is the one name for an image that means the same thing tomorrow.
            _images[image.Value] = path;
            _taken.Add(path);
            document.Assets.Add(new SceneAsset
            {
                Name = path,
                Kind = SceneAssetKind.Image,
                Path = path,
                Guid = id,
            });

            return path;
        }

        /// <summary>
        /// Where a file the world loaded is now, and who it is: where it was loaded from, or where the database
        /// says it went since (<see cref="AssetDatabase.IdOf"/>), a label such as <c>#Mesh0/Primitive0</c> kept.
        /// </summary>
        private (string Path, AssetGuid Id) Now(string loaded)
        {
            if (string.IsNullOrEmpty(loaded))
            {
                return (loaded ?? string.Empty, AssetGuid.None);
            }

            AssetGuid id = database.IdOf(loaded);

            // A material file that is missing is named by the identity it had, so the file put
            // back anywhere is found by it.
            if (!id.Known)
            {
                id = world.MissingIdOf(loaded);
            }

            return (database.Resolve(id, loaded) ?? loaded, id);
        }

        /// <summary>
        /// <paramref name="change"/>, which another file wrote, its assets' keys that file's
        /// (<paramref name="from"/>): the same change, naming the same assets by this document's keys,
        /// each added once.
        /// </summary>
        public SceneOverride Carried(SceneOverride change, IReadOnlyList<SceneAsset> from) => new()
        {
            Id = change.Id,
            Parent = change.Parent,
            Name = change.Name,
            Mesh = Carried(change.Mesh, from),
            Material = Carried(change.Material, from),
            Prefab = Carried(change.Prefab, from),
            Components = change.Components,
            Overrides = [.. change.Overrides.Select(inner => Carried(inner, from))],
            Removed = change.Removed,
        };

        /// <summary>This document's key for the asset another file called <paramref name="key"/>; the key as it was where that file has none.</summary>
        private string? Carried(string? key, IReadOnlyList<SceneAsset> from)
        {
            if (key is null || from.FirstOrDefault(asset => asset.Name == key) is not SceneAsset asset)
            {
                return key;
            }

            if (asset.Kind == SceneAssetKind.Prefab && asset.Guid.Known)
            {
                return Prefab(asset.Guid, asset.Path);
            }

            if (document.Assets.Find(written => written.Kind == asset.Kind && written.Path == asset.Path && written.Guid == asset.Guid && written.Material == asset.Material) is { } same)
            {
                return same.Name;
            }

            string name = Unique(asset.Name);
            document.Assets.Add(new SceneAsset
            {
                Name = name,
                Kind = asset.Kind,
                Path = asset.Path,
                Guid = asset.Guid,
                Material = asset.Material,
            });
            return name;
        }

        private string Unique(string wanted)
        {
            string name = wanted;
            int next = 0;

            while (!_taken.Add(name))
            {
                name = $"{wanted}-{next++}";
            }

            return name;
        }
    }

    /// <summary>Notes about a capture or a load, each identical one counted in the order first raised.</summary>
    private sealed class NoteBook
    {
        private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
        private readonly List<string> _order = [];

        public void Add(string note)
        {
            if (_counts.TryAdd(note, 1))
            {
                _order.Add(note);
                return;
            }

            _counts[note]++;
        }

        public string[] ToArray()
        {
            var notes = new string[_order.Count];

            for (int i = 0; i < _order.Count; i++)
            {
                int count = _counts[_order[i]];
                notes[i] = count == 1 ? _order[i] : $"{_order[i]} (x{count})";
            }

            return notes;
        }
    }
}

/// <summary>What came of writing a world down.</summary>
/// <param name="Document">The scene, ready to be written to a file.</param>
/// <param name="Notes">What the capture could not record, in plain words, repeats collapsed; empty is the good outcome.</param>
public sealed record SceneCapture(SceneDocument Document, IReadOnlyList<string> Notes);

/// <summary>What came of building a scene in a world.</summary>
/// <param name="Scene">The scene every entity was put in, by which it is found, saved or unloaded later.</param>
/// <param name="Entities">The entities that were spawned, in the document's order.</param>
/// <param name="Named">The entities the document named, by that name, for a caller to find one.</param>
/// <param name="Notes">
/// What the load could not honor: a component this world does not have, a mesh nobody supplied,
/// a field that has changed shape. Repeats are collapsed.
/// </param>
public sealed record SceneLoad(
    SceneId Scene,
    IReadOnlyList<ulong> Entities,
    IReadOnlyDictionary<string, ulong> Named,
    IReadOnlyList<string> Notes);
