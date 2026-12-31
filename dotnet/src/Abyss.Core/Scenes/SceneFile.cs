using System.Runtime.InteropServices;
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
    /// changed and added below - the same for one of the scene's entities and one the scene added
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

        // What Bevy draws a sprite with is Bevy's to give it again, not the entity's to keep.
        if (sorted.Exists(static component => component.Name == "Sprite"))
        {
            sorted.RemoveAll(static component => SceneDocument.SpriteDrawing.Contains(component.Name));
        }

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
                // the loader's behavior back to itself - and the value is a number this run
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
                    // Nothing in it is a number at an offset or an enum - a mesh is a handle - and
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
                // A game's marker - a spawn point - describes no fields and holds nothing, its presence
                // being all of it, so it is listed by name and a load adds it with its start. Bytes that
                // are not that start are what is lost, and only then is there something to say.
                described.Add(new SceneComponent { Name = name });
                if (!HoldsItsStart(world, entity, id))
                {
                    notes.Add($"'{name}' describes no fields, so what it holds was not saved: a load gives it its start");
                }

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
                    // What Bevy works out inside a component somebody sets - a camera's projection
                    // matrix - is left out as a computed component is, and for the same reason.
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

                    // An enum declared in C# as the name of its member, which a renumbering leaves as it is.
                    fields.Add(SceneField.Numbered(field.Name, field.Kind, values, EnumNames.EnumOf(hints, field.Name)));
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
    /// Whether an entity's component holds just the bytes a load gives a new one of it - its start - so
    /// listing it by name loses nothing.
    /// </summary>
    private static bool HoldsItsStart(World world, ulong entity, ComponentId id)
    {
        byte[] start = world.StartOf(id);
        if (start.Length == 0)
        {
            return true;
        }

        var bytes = new byte[start.Length];
        return world.ReadComponent(entity, id, bytes) == bytes.Length && bytes.AsSpan().SequenceEqual(start);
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
                    Uv1Textures = spec.Uv1Textures,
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

            // The path is the key. It is unique by construction - asking twice for one file is one
            // id - and it is the one name for an image that means the same thing tomorrow.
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

        /// <summary>Every note as often as it was added, the first of each in the order they came: added to another book, it says what this one does.</summary>
        public string[] Every()
        {
            var every = new List<string>(_order.Count);
            foreach (string note in _order)
            {
                for (int count = _counts[note]; count > 0; count--)
                {
                    every.Add(note);
                }
            }

            return [.. every];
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
