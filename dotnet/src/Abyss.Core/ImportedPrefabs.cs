using System.Text;
using Abyss.Core.Scenes;

namespace Abyss.Core;

/// <summary>
/// A prefab an importer makes (<see cref="ImportContext.AddPrefab"/>), described as game code makes
/// entities: a root and what is under it, each with its name, its place, the components it carries and
/// what it is drawn with, or an instance of another prefab. The editor builds it in its world as the
/// import lands and keeps it as a prefab's file, which a scene instances and a game loads as any prefab's.
/// </summary>
/// <remarks>
/// <para>
/// What an entity is drawn with is named by path - <c>models/rock.glb#Mesh0/Primitive0</c>, or
/// <c>#Rock</c> for what this import makes itself - or by key.
/// </para>
/// <para>
/// Each entity's identity in the prefab is worked out from the names on the way to it from the root, so
/// what a scene changes on an instance's parts keeps applying as the file is imported again; two
/// siblings of one name are told apart by their order.
/// </para>
/// </remarks>
public sealed class ImportedPrefab
{
    private readonly List<Part> _parts = [];

    /// <summary>A prefab of one entity, its root, called <paramref name="name"/>.</summary>
    /// <param name="name">What the root is called: what an instance of the prefab is called.</param>
    public ImportedPrefab(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _parts.Add(new Part(name, null));
    }

    /// <summary>The prefab's root, which everything else is under.</summary>
    public PrefabEntity Root => new(0);

    /// <summary>How many entities it has, the root and every instance counted once.</summary>
    public int Count => _parts.Count;

    /// <summary>An entity called <paramref name="name"/> under <paramref name="parent"/>, at its parent's place until it is given its own.</summary>
    /// <param name="name">What it is called.</param>
    /// <param name="parent">What it is under; the root where none is given.</param>
    /// <exception cref="ArgumentException">A name of nothing, or a parent of another prefab.</exception>
    public PrefabEntity Spawn(string name, PrefabEntity? parent = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _parts.Add(new Part(name, Parented(parent)));
        return new PrefabEntity(_parts.Count - 1);
    }

    /// <summary>
    /// An instance of a prefab or a model under <paramref name="parent"/>: what it is changes as the
    /// prefab does, and what is set on it here is laid over its root.
    /// </summary>
    /// <param name="prefab">The prefab's or the model's path: <c>props/door.prefab</c>, or <c>#Door</c> for one this import makes.</param>
    /// <param name="parent">What it is under; the root where none is given.</param>
    public PrefabEntity Instance(string prefab, PrefabEntity? parent = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefab);
        return Instanced(prefab, parent);
    }

    /// <summary>An instance of a prefab or a model, by its key; see <see cref="Instance(string, PrefabEntity?)"/>.</summary>
    /// <param name="prefab">The key the build wrote for it: <c>Addresses.Props.Door</c>.</param>
    /// <param name="parent">What it is under; the root where none is given.</param>
    public PrefabEntity Instance(PrefabAddress prefab, PrefabEntity? parent = null)
    {
        ArgumentNullException.ThrowIfNull(prefab);
        return Instanced(prefab, parent);
    }

    /// <summary>
    /// Gives an entity a component, or its <see cref="Transform"/> its place: one of the game's or a
    /// package's, its fields as they are given. A second of one kind replaces the first.
    /// </summary>
    /// <typeparam name="T">The component: <see cref="Transform"/>, or a struct marked <see cref="AbyssComponentAttribute"/>, registered in the editor's world as the game's are.</typeparam>
    /// <param name="entity">The entity.</param>
    /// <param name="component">Its fields.</param>
    public void Set<T>(PrefabEntity entity, in T component)
        where T : unmanaged
    {
        Part part = Of(entity);
        if (typeof(T) == typeof(Transform))
        {
            part.Transform = (Transform)(object)component;
            return;
        }

        part.Components.RemoveAll(held => held.Type == typeof(T));
        part.Components.Add(new Written<T>(component));
    }

    /// <summary>Draws an entity with a mesh, by path: <c>models/rock.glb#Mesh0/Primitive0</c>, or <c>#Rock</c> for one this import makes.</summary>
    public void SetMesh(PrefabEntity entity, string mesh)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mesh);
        Of(entity).Mesh = mesh;
    }

    /// <summary>Draws an entity with a mesh, by its key.</summary>
    public void SetMesh(PrefabEntity entity, MeshAddress mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        Of(entity).Mesh = mesh;
    }

    /// <summary>Draws an entity's mesh with a material, by path: <c>materials/stone.mat</c>, or <c>#Stone</c> for one this import makes.</summary>
    public void SetMaterial(PrefabEntity entity, string material)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(material);
        Of(entity).Material = material;
    }

    /// <summary>Draws an entity's mesh with a material, by its key.</summary>
    public void SetMaterial(PrefabEntity entity, MaterialAddress material)
    {
        ArgumentNullException.ThrowIfNull(material);
        Of(entity).Material = material;
    }

    /// <summary>
    /// Has an entity's sprite draw an image, or one of its slices, by path: <c>sprites/coin.png</c>, or
    /// <c>#Sheet</c> for one this import makes.
    /// </summary>
    /// <param name="entity">The entity.</param>
    /// <param name="image">The image.</param>
    /// <param name="slice">The slice's name, for an image cut into slices; null for the whole image.</param>
    public void SetSprite(PrefabEntity entity, string image, string? slice = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(image);
        Part part = Of(entity);
        part.Sprite = image;
        part.Slice = slice;
    }

    /// <summary>Has an entity's sprite draw an image, by its key.</summary>
    public void SetSprite(PrefabEntity entity, ImageAddress image)
    {
        ArgumentNullException.ThrowIfNull(image);
        Part part = Of(entity);
        part.Sprite = image;
        part.Slice = null;
    }

    /// <summary>Has an entity's sprite draw a slice, by its key: <c>Addresses.Coins.Slices.Spin0</c>.</summary>
    public void SetSprite(PrefabEntity entity, SliceAddress slice)
    {
        ArgumentNullException.ThrowIfNull(slice);
        Part part = Of(entity);
        part.Sprite = slice.Image;
        part.Slice = slice.Slice;
    }

    /// <summary>
    /// The prefab's file, as the file <paramref name="file"/>'s import made it under <paramref name="label"/>:
    /// built in <paramref name="world"/>, written as a scene is, and taken away again within the call, so
    /// no frame sees it. Engine thread.
    /// </summary>
    /// <param name="world">The editor's world, where the game's components are registered.</param>
    /// <param name="file">The imported file's path, which <c>#Label</c> names what its import made in.</param>
    /// <param name="id">The imported file's identity, which each entity's is worked out from.</param>
    /// <param name="label">The prefab's label.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    internal SceneDocument Build(World world, string file, AssetGuid id, string label, AssetDatabase database)
    {
        var entities = new ulong[_parts.Count];
        var meshes = new List<MeshId>();
        var materials = new List<MaterialId>();
        var images = new List<ImageId>();
        bool spawned = false;
        try
        {
            CommandBuffer commands = world.CreateCommandBuffer();
            ComponentType<Transform> transform = world.Transform();
            for (int at = 0; at < _parts.Count; at++)
            {
                Part part = _parts[at];
                ComponentId[] kinds = [transform.Id, .. part.Components.Select(component => component.Id(world))];
                SpawnBatch batch = commands.Spawn(world.CreateArchetype(kinds), 1);
                entities[at] = batch.Entities[0];
                batch.GetSpan<Transform>(0)[0] = part.Transform ?? Transform.Identity;
                for (int component = 0; component < part.Components.Count; component++)
                {
                    part.Components[component].Write(batch, component + 1);
                }
            }

            for (int at = 0; at < _parts.Count; at++)
            {
                Part part = _parts[at];
                commands.SetName(entities[at], part.Name);
                if (part.Parent is int parent)
                {
                    commands.SetParent(entities[at], entities[parent]);
                }

                if (part.Mesh is { } mesh)
                {
                    MeshId drawn = mesh is MeshAddress key ? world.LoadMesh(world.PathOf(key)) : world.LoadMesh(Own((string)mesh, file));
                    meshes.Add(drawn);
                    MaterialId surface = part.Material is { } material ? Material(world, material, file) : world.CreateMaterial(MaterialSpec.Default);
                    materials.Add(surface);
                    commands.SetMesh(entities[at], drawn, surface);
                }
                else if (part.Material is { } material)
                {
                    MaterialId surface = Material(world, material, file);
                    materials.Add(surface);
                    commands.SetMaterial(entities[at], surface);
                }
            }

            world.Apply(commands);
            spawned = true;

            for (int at = 0; at < _parts.Count; at++)
            {
                Part part = _parts[at];
                if (part.Sprite is null)
                {
                    continue;
                }

                ImageId image = part.Sprite is ImageAddress key ? world.LoadImage(key) : world.LoadImage(Own((string)part.Sprite, file));
                images.Add(image);
                _ = part.Slice is { } slice ? world.SetSpriteImage(entities[at], image, slice) : world.SetSpriteImage(entities[at], image);
            }

            SceneDocument document = SceneFile.Capture(world, entities, database).Document;
            return Identified(document, world, file, id, label, database);
        }
        finally
        {
            if (spawned)
            {
                CommandBuffer gone = world.CreateCommandBuffer();
                gone.Despawn(entities);
                world.Apply(gone);
            }

            meshes.ForEach(world.Release);
            materials.ForEach(world.Release);
            images.ForEach(world.Release);
        }
    }

    /// <summary>
    /// <paramref name="document"/> with each entity given the identity its path of names works out to, and
    /// each instance made one: a reference to its prefab, what was set on it laid over the prefab's root.
    /// </summary>
    private SceneDocument Identified(SceneDocument document, World world, string file, AssetGuid id, string label, AssetDatabase database)
    {
        var taken = new HashSet<ulong>();
        var paths = new string[_parts.Count];
        for (int at = 0; at < _parts.Count; at++)
        {
            Part part = _parts[at];
            string named = part.Parent is int parent ? $"{paths[parent]}/{part.Name}" : part.Name;
            int twin = Enumerable.Range(0, at).Count(before => _parts[before].Parent == part.Parent && _parts[before].Name == part.Name);
            paths[at] = twin == 0 ? named : $"{named}[{twin}]";
        }

        var made = new SceneDocument { UiClass = document.UiClass };
        made.Assets.AddRange(document.Assets);
        for (int at = 0; at < document.Entities.Count; at++)
        {
            SceneEntity entity = document.Entities[at];
            Part part = _parts[at];
            string? prefab = entity.Prefab;
            if (part.Instance is { } instanced)
            {
                string path = instanced is PrefabAddress key ? world.PathOf(key) : Own((string)instanced, file);
                // One this import makes by its own identity, which the database knows only once the
                // file's sidecar says what the import made.
                AssetGuid guid = instanced is string own && own.StartsWith('#')
                    ? AssetGuid.OfPart(id, own[1..])
                    : database.IdOf(path);
                prefab = $"instance{at}";
                made.Assets.Add(new SceneAsset { Name = prefab, Kind = SceneAssetKind.Prefab, Path = path, Guid = guid });
            }

            made.Entities.Add(new SceneEntity
            {
                Id = IdOf($"{id}#{label}\n{paths[at]}", taken),
                Name = entity.Name,
                Parent = entity.Parent,
                Mesh = entity.Mesh,
                Material = entity.Material,
                Prefab = prefab,
                Overrides = entity.Overrides,
                Components = entity.Components,
                Removed = entity.Removed,
            });
        }

        return made;
    }

    /// <summary>The 48 bits a document's entity id has of <paramref name="said"/>; one taken is hashed again with a count until it is free.</summary>
    private static ulong IdOf(string said, HashSet<ulong> taken)
    {
        for (int again = 0; ; again++)
        {
            byte[] hash = Digests.Sha256(Encoding.UTF8.GetBytes(again == 0 ? said : $"{said}\n{again}"));
            ulong found = BitConverter.ToUInt64(hash, 0) & ((1UL << 48) - 1);
            if (found != 0 && taken.Add(found))
            {
                return found;
            }
        }
    }

    /// <summary>A material by its key or its path, loaded.</summary>
    private static MaterialId Material(World world, object material, string file) =>
        material is MaterialAddress key ? world.LoadMaterial(world.PathOf(key)) : world.LoadMaterial(Own((string)material, file));

    /// <summary>A path, <c>#Label</c> naming what <paramref name="file"/>'s import makes.</summary>
    private static string Own(string path, string file) => path.StartsWith('#') ? file + path : path;

    private PrefabEntity Instanced(object prefab, PrefabEntity? parent)
    {
        string name = prefab switch
        {
            PrefabAddress key => key.Address[(key.Address.LastIndexOf('/') + 1)..],
            string path when path.StartsWith('#') => path[1..],
            string path => Path.GetFileNameWithoutExtension(path),
            _ => "Instance",
        };
        _parts.Add(new Part(name, Parented(parent)) { Instance = prefab });
        return new PrefabEntity(_parts.Count - 1);
    }

    /// <summary>The index of what a new entity is under: <paramref name="parent"/>, or the root for none.</summary>
    private int Parented(PrefabEntity? parent)
    {
        PrefabEntity under = parent ?? Root;
        _ = Of(under);
        return under.Index;
    }

    private Part Of(PrefabEntity entity) =>
        (uint)entity.Index < (uint)_parts.Count
            ? _parts[entity.Index]
            : throw new ArgumentException("that entity is another prefab's", nameof(entity));

    /// <summary>An entity as it is described: its name, its parent's index, and what is set on it.</summary>
    private sealed class Part(string name, int? parent)
    {
        public string Name { get; } = name;

        public int? Parent { get; } = parent;

        public object? Instance { get; init; }

        public Transform? Transform { get; set; }

        public List<Written> Components { get; } = [];

        public object? Mesh { get; set; }

        public object? Material { get; set; }

        public object? Sprite { get; set; }

        public string? Slice { get; set; }
    }

    /// <summary>A component's value, written into a spawn as the entity is made.</summary>
    private abstract class Written
    {
        public abstract Type Type { get; }

        public abstract ComponentId Id(World world);

        public abstract void Write(SpawnBatch batch, int component);
    }

    private sealed class Written<T>(T value) : Written
        where T : unmanaged
    {
        public override Type Type => typeof(T);

        public override ComponentId Id(World world) => world.Component<T>().Id;

        public override void Write(SpawnBatch batch, int component) => batch.GetSpan<T>(component)[0] = value;
    }
}

/// <summary>An entity of an <see cref="ImportedPrefab"/>, as it gives one.</summary>
public readonly record struct PrefabEntity
{
    internal PrefabEntity(int index) => Index = index;

    /// <summary>Where it is among the prefab's entities, the root first.</summary>
    internal int Index { get; }
}
