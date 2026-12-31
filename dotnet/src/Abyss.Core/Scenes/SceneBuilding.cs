using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core.Scenes;

/// <summary>Building a document in a world, a piece at a time.</summary>
public static partial class SceneFile
{
    /// <summary>How many entities of one set of components are spawned as one piece.</summary>
    /// <remarks>
    /// Small enough that a piece fits a frame's budget with room to spare, big enough that one command
    /// still spawns many.
    /// </remarks>
    internal const int SpawnedAtOnce = 64;

    /// <summary>
    /// A document being built in a world: prefabs expanded, then assets, then entities spawned, given
    /// what Bevy adds, named and filled, each a piece, done until the caller says to stop for now.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The pieces are the same however it is built: <see cref="Apply(World, SceneDocument, SceneId,
    /// AssetDatabase, IPrefabSource)"/> does all at once, and <see cref="SceneLoader"/> does what fits a
    /// frame's budget, into a loading scene that is unseen until complete. The result does not depend on
    /// how many frames it took.
    /// </para>
    /// <para>
    /// Order: every spawn before any addition, since adding moves an entity to another table and a value
    /// written first would land in a row about to be vacated; every name before any value, since naming
    /// moves it too; and parents and meshes after the values, by command at the end of each step.
    /// </para>
    /// </remarks>
    internal sealed class Building : ISceneBuild
    {
        private readonly World _world;
        private readonly SceneId _scene;
        private readonly AssetDatabase _database;
        private readonly IPrefabSource _prefabs;
        private readonly NoteBook _notes = new();
        private readonly Dictionary<string, ulong> _images = new(StringComparer.Ordinal);
        private readonly Dictionary<string, MeshId> _meshes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, MaterialId> _materials = new(StringComparer.Ordinal);
        private readonly Dictionary<uint, byte[]?> _starts = [];
        private readonly Dictionary<uint, ComponentId[]> _requires = [];
        private readonly List<Plan> _plans = [];
        private readonly List<List<int>> _groups = [];
        private readonly Dictionary<string, List<int>> _grouped = new(StringComparer.Ordinal);
        private readonly List<ulong> _spawned = [];
        private readonly Dictionary<string, ulong> _named = new(StringComparer.Ordinal);
        private readonly List<ulong> _roots = [];
        private readonly List<ulong> _loaded = [];
        private int _rootPlan = -1;

        private SceneDocument _document;
        private readonly Asked _asked = new();
        private Planning? _planning;
        private Stage _stage;
        private int _at;
        private int _within;
        private int _done;
        private int _unapplied;

        /// <summary>Starts building a document into a scene that already exists.</summary>
        /// <exception cref="SceneFormatException">The document is not a version this build applies.</exception>
        public Building(World world, SceneDocument document, SceneId scene, AssetDatabase database, IPrefabSource prefabs)
        {
            ArgumentNullException.ThrowIfNull(world);
            ArgumentNullException.ThrowIfNull(document);
            ArgumentNullException.ThrowIfNull(database);
            ArgumentNullException.ThrowIfNull(prefabs);

            if (!SceneDocument.Reads(document.Version))
            {
                throw new SceneFormatException(
                    $"This scene is version {document.Version} and this build applies version {SceneDocument.CurrentVersion} alone.");
            }

            _world = world;
            _document = document;
            _scene = scene;
            _database = database;
            _prefabs = prefabs;
        }

        /// <summary>The entity reserved for the document's one top entity, which is built at it: an instance's; zero to spawn it anywhere.</summary>
        public ulong Root { get; init; }

        /// <summary>
        /// Whether what the build loads is let go of once its entities hold it, so it goes when they
        /// do: a game's scene, and an instance. The editor's keep theirs, which an undo may need.
        /// </summary>
        public bool LetsGo { get; init; }

        private enum Stage
        {
            Expand,
            Pictures,
            Surfaces,
            Plan,
            Group,
            Spawn,
            Add,
            Name,
            Fill,
            Order,
            Done,
        }

        /// <summary>What it built, once it is done; null until then.</summary>
        public SceneLoad? Result { get; private set; }

        /// <summary>Whether every piece is done.</summary>
        public bool IsDone => _stage == Stage.Done;

        /// <summary>How far along it is, from nothing to all of it: the share of its pieces done.</summary>
        /// <remarks>
        /// Each asset is two pieces, each entity six (planned, grouped, added to, named, filled, listed), a
        /// spawn one per <see cref="SpawnedAtOnce"/>, and each stage one more. Counted from the expanded
        /// document and then from the groups, so never all of it until done.
        /// </remarks>
        public float Progress => IsDone ? 1f : Done / (float)Pieces;

        /// <summary>How many pieces are done.</summary>
        public int Done => _done;

        /// <summary>How many pieces there are in all; see <see cref="Progress"/>.</summary>
        public int Pieces
        {
            get
            {
                if (IsDone)
                {
                    return _done;
                }

                int entities = _document.Entities.Count;
                int spawns = _stage > Stage.Group
                    ? _groups.Sum(static group => (group.Count + SpawnedAtOnce - 1) / SpawnedAtOnce)
                    : (entities + SpawnedAtOnce - 1) / SpawnedAtOnce;
                return 2 + (2 * (_document.Assets.Count + 1)) + (6 * (entities + 1)) + spawns;
            }
        }

        /// <summary>How many entities it builds: counted from the document as it is once its prefabs are expanded, which is the first piece.</summary>
        public int Entities => _document.Entities.Count;

        /// <summary>
        /// Does pieces, one after another, until it is done or <paramref name="enough"/> says so -
        /// asked after each piece, so a step does at least one.
        /// </summary>
        /// <returns>Whether it is done.</returns>
        public bool Step(Func<bool> enough)
        {
            ArgumentNullException.ThrowIfNull(enough);

            try
            {
                while (!IsDone)
                {
                    Piece();
                    _done++;

                    if (enough())
                    {
                        break;
                    }
                }
            }
            finally
            {
                // What the fill asked for - parents and meshes - lands at the end of every step, so a
                // step that ends leaves nothing half said.
                Flush();
            }

            return IsDone;
        }

        /// <summary>Does the next piece.</summary>
        private void Piece()
        {
            switch (_stage)
            {
                case Stage.Expand:
                    foreach (string note in _document.RepeatedIds(null))
                    {
                        _notes.Add(note);
                    }

                    // Instances are expanded before anything is spawned, and the expansion is a
                    // document: what the rest builds is a scene with no instances in it.
                    SceneExpansion expansion = PrefabExpansion.Expand(_document, _prefabs);
                    _document = expansion.Document;

                    // A field naming a prefab given the identity its file has now, found by its path
                    // where the one written is not known.
                    _document.ResolveReferences(_database);
                    foreach (string note in expansion.Notes)
                    {
                        _notes.Add(note);
                    }

                    _planning = new Planning(_world, expansion, _notes);

                    Next(Stage.Pictures);
                    break;

                // Images and meshes first, in two passes rather than one, because a material names an
                // image and a file is under no obligation to have put them in that order.
                case Stage.Pictures:
                    if (_at < _document.Assets.Count)
                    {
                        ResolveFirst(_world, _document.Assets[_at++], _notes, _database, _images, _meshes, _loaded);
                        break;
                    }

                    Next(Stage.Surfaces);
                    break;

                case Stage.Surfaces:
                    if (_at < _document.Assets.Count)
                    {
                        ResolveMaterial(_world, _document.Assets[_at++], _notes, _database, _images, _materials, _loaded);
                        break;
                    }

                    Next(Stage.Plan);
                    break;

                // What each entity will be spawned with, resolved before anything is spawned so that
                // a file naming a component this game does not have costs a note rather than half a
                // scene.
                case Stage.Plan:
                    if (_at < _document.Entities.Count)
                    {
                        _plans.Add(_planning!.PlanOf(_at));
                        _at++;
                        break;
                    }

                    // The one entity with no parent, which an instance's top is: the plans are the
                    // entities', in order.
                    _rootPlan = Root == 0 ? -1 : _document.Entities.FindIndex(static entity => entity.Parent is null);
                    Next(Stage.Group);
                    break;

                case Stage.Group:
                    if (_at < _plans.Count)
                    {
                        Group(_at++);
                        break;
                    }

                    _grouped.Clear();
                    Next(Stage.Spawn);
                    break;

                case Stage.Spawn:
                    if (_at < _groups.Count)
                    {
                        List<int> members = _groups[_at];
                        int count = Math.Min(SpawnedAtOnce, members.Count - _within);
                        SpawnSome(_world, _plans, members, _within, count, _scene, _notes, _starts, _rootPlan, Root);
                        _within += count;

                        if (_within >= members.Count)
                        {
                            _at++;
                            _within = 0;
                        }

                        break;
                    }

                    Next(Stage.Add);
                    break;

                case Stage.Add:
                    if (_at < _plans.Count)
                    {
                        AddTo(_world, _plans[_at++], _notes, _requires);
                        break;
                    }

                    Next(Stage.Name);
                    break;

                // Names before values, and one entity at a time, because naming inserts a component:
                // a structural change, which would move every row a write had just landed in.
                case Stage.Name:
                    if (_at < _plans.Count)
                    {
                        if (_plans[_at] is { Entity: ulong named, Source.Name: string name })
                        {
                            _world.SetEntityName(named, name);
                        }

                        _at++;
                        break;
                    }

                    Next(Stage.Fill);
                    break;

                case Stage.Fill:
                    if (_at < _plans.Count)
                    {
                        FillOne(_world, _plans, _plans[_at++], _planning!, _meshes, _materials, _notes, _asked);

                        // What the fill asks for - parents and meshes - lands every so many entities,
                        // inside the budget: all of a step's at its end ran past it, by a couple of
                        // milliseconds a step in a big scene.
                        if (++_unapplied >= SpawnedAtOnce)
                        {
                            Flush();
                        }

                        break;
                    }

                    Next(Stage.Order);
                    break;

                // A plan a piece, and then the roots put in order: listing a hundred thousand plans
                // at once is too long for one frame.
                case Stage.Order:
                    if (_at < _plans.Count)
                    {
                        List(_plans[_at++]);
                        break;
                    }

                    Finish();
                    _stage = Stage.Done;
                    break;
            }
        }

        private void Next(Stage stage)
        {
            _stage = stage;
            _at = 0;
            _within = 0;
        }

        /// <summary>
        /// Puts a plan in the group of those spawned with the same set of components, the groups in the order
        /// each set is first met, so four hundred cubes alike are one spawn command, not four hundred.
        /// </summary>
        /// <remarks>
        /// A plan a piece, as planning is: grouping a hundred thousand at once is too long for one frame.
        /// </remarks>
        private void Group(int plan) => GroupOf(_plans, plan, _grouped, _groups);

        private void Flush()
        {
            _unapplied = 0;
            _asked.Give(_world);
        }

        /// <summary>Lists what a plan built: among what was spawned, by its name, and among the roots if it has no parent.</summary>
        private void List(Plan plan)
        {
            if (plan.Entity is not ulong entity)
            {
                return;
            }

            _spawned.Add(entity);
            if (plan.Source.Name is string name)
            {
                _named[name] = entity;
            }

            if (BuiltParent(_plans, plan) is null)
            {
                _roots.Add(entity);
            }
        }

        /// <summary>Puts what has no parent after whatever else has none, and says what was built.</summary>
        private void Finish()
        {
            // After whatever else has no parent, in the order the file lists them, which is the order
            // it was saved in; see EntitiesIn. A child is in its parent's order already, parented in
            // the file's.
            _world.OrderRoots([.. _roots]);

            Result = new SceneLoad(_scene, _spawned, _named, _notes.ToArray());

            // Its entities hold what they are drawn with now, and keep it for as long as they are.
            if (LetsGo)
            {
                _world.ReleaseHeld(_loaded);
            }
        }
    }

    /// <summary>
    /// What each entity of an expanded document is spawned with, and given after: the same for a
    /// scene built from its file and for the image a build writes of it, so the two build one world.
    /// </summary>
    private sealed class Planning(World world, SceneExpansion expansion, NoteBook notes)
    {
        private readonly World _world = world;
        private readonly SceneExpansion _expansion = expansion;
        private readonly NoteBook _notes = notes;
        private ComponentId? _instanced;
        private ComponentId? _supplied;
        private ComponentId? _templated;
        private ComponentId? _identified;
        private readonly Dictionary<uint, HashSet<string>> _naming = [];

        /// <summary>The layout of each component planned, asked once; a component that describes no fields has none.</summary>
        public Dictionary<uint, ComponentLayout> Layouts { get; } = [];

        /// <summary>What the expanded document's entity at <paramref name="at"/> will be spawned with.</summary>
        public Plan PlanOf(int at)
        {
            SceneEntity entity = _expansion.Document.Entities[at];

            var ids = new List<ComponentId>(entity.Components.Count + 2);
            var present = new List<SceneComponent>(entity.Components.Count + 2);

            // An instance's root is marked with its prefab, as its scene is a mark on it: a capture asks the
            // world, as a list of roots goes stale once one despawns. Found by name, as instances built before
            // carry it, and registered on first use, so a scene with no instances adds no component; see
            // SceneFile.NameComponent.
            if (_expansion.Instances.TryGetValue(at, out AssetGuid came))
            {
                _instanced ??= SceneFile.MarkComponent(_world);
                Lay(_instanced.Value);
                ids.Add(_instanced.Value);
                present.Add(Mark(came));

                // What the file said below the root of one whose prefab could not be built, for a capture to
                // write back; one built from its prefab has the world's own, and nothing kept of it before.
                if (entity.Id is ulong instance)
                {
                    if (_expansion.Unbuilt.TryGetValue(at, out UnbuiltInstance? unbuilt))
                    {
                        _world.UnbuiltInstances[instance] = unbuilt;
                    }
                    else
                    {
                        _world.UnbuiltInstances.Remove(instance);
                    }
                }
            }

            // What a prefab supplied inside an instance, marked with whose it is, as the root is;
            // see PrefabPart.
            if (_expansion.Supplied.TryGetValue(at, out AssetGuid from))
            {
                _supplied ??= SceneFile.PartComponent(_world);
                Lay(_supplied.Value);
                ids.Add(_supplied.Value);
                present.Add(Part(from));
            }

            // A UI template a prefab's own file placed, marked with which document it is; see
            // UiTemplate.
            if (_expansion.Templates.TryGetValue(at, out AssetGuid document))
            {
                _templated ??= SceneFile.TemplateComponent(_world);
                Lay(_templated.Value);
                ids.Add(_templated.Value);
                present.Add(Template(document));
            }

            // The name the document gave this entity, so that a later capture writes the same one
            // and every override pointing at it keeps pointing at it. Found by its name and registered
            // on first use, the way the instance mark is.
            if (entity.Id is ulong called)
            {
                _identified ??= SceneFile.NameComponent(_world);
                Lay(_identified.Value);
                ids.Add(_identified.Value);
                present.Add(Called(called));
            }

            var added = new List<(ComponentId Id, SceneComponent Component)>();

            foreach ((ComponentId id, SceneComponent component) in Found(_world, entity.Components, _notes))
            {
                ComponentTraits traits = _world.TraitsOf(id);

                if ((traits & ComponentTraits.PlainData) == 0 && (traits & ComponentTraits.Computed) != 0)
                {
                    // A file naming what Bevy works out, written by hand or by another tool: restoring it would at best
                    // be overwritten and, for bounds, at worst trusted forever; see the capture. Where a camera draws is
                    // on the same list, decided by whatever shows the world.
                    _notes.Add(
                        $"'{component.Name}' is worked out rather than kept by a scene, so the " +
                        "scene's copy of it was not restored");
                    continue;
                }

                if ((traits & ComponentTraits.PlainData) == 0 && (traits & ComponentTraits.CanBeAdded) == 0)
                {
                    _notes.Add(
                        $"'{component.Name}' has no default the engine can make one from, so it " +
                        "was not restored");
                    continue;
                }

                Lay(id);

                if ((traits & ComponentTraits.PlainData) == 0)
                {
                    // Bevy's or a plugin's: not spawned out of bytes but added afterwards with its
                    // own default, and then written into like everything else.
                    added.Add((id, component));
                    continue;
                }

                ids.Add(id);
                present.Add(component);
            }

            return new Plan(entity, [.. ids], present) { Added = added, At = at };
        }

        /// <summary>Asks a component's layout once, for the fill.</summary>
        private void Lay(ComponentId id)
        {
            if (!Layouts.ContainsKey(id.Value) && _world.LayoutOf(id)?.WithoutEntities() is ComponentLayout layout)
            {
                Layouts[id.Value] = layout;
            }
        }

        /// <summary>
        /// Whether a component's field names an entity: one whole number of eight bytes its hints say
        /// is an <see cref="EntityRef"/>, which the file holds as the id its document gives the entity.
        /// </summary>
        public bool Names(ComponentId id, ComponentField field)
        {
            if (field is not { Kind: FieldKind.U64, Count: 1 })
            {
                return false;
            }

            if (!_naming.TryGetValue(id.Value, out HashSet<string>? names))
            {
                names = [.. _world.HintsOf(id).Where(static hint => hint.Entity).Select(static hint => hint.Field)];
                _naming[id.Value] = names;
            }

            return names.Contains(field.Name);
        }

        /// <summary>
        /// The entity of the expanded document a field of the one at <paramref name="from"/> names by
        /// <paramref name="value"/>, the id its document gives it, looked for nearest first; -1 for
        /// none, saying so of an id the scene has no entity of.
        /// </summary>
        public int Named(int from, string component, string field, FieldValue value)
        {
            ulong id = value.ToUInt64();
            if (id == 0)
            {
                return -1;
            }

            if (_expansion.Scopes.Find(from, id, out bool twice) is not int at)
            {
                _notes.Add($"'{component}.{field}' names entity {id}, which the scene has none of, so it names none");
                return -1;
            }

            if (twice)
            {
                _notes.Add(
                    $"'{component}.{field}' names entity {id}, which two entities in one place are called — " +
                    "one prefab placed twice inside another does this — so it names the first");
            }

            return at;
        }
    }

    /// <summary>
    /// The parents and meshes a fill asks for, given when it flushes in one command each, the engine
    /// batching them and giving an entity its mesh and material together: one command an entity was
    /// most of what a big scene cost to build.
    /// </summary>
    private sealed class Asked
    {
        private readonly List<ulong> _children = [];
        private readonly List<ulong> _parents = [];
        private readonly List<ulong> _drawn = [];
        private readonly List<ulong> _meshes = [];
        private readonly List<ulong> _materials = [];

        public void Parent(ulong child, ulong parent)
        {
            _children.Add(child);
            _parents.Add(parent);
        }

        public void Mesh(ulong entity, MeshId mesh, MaterialId material)
        {
            _drawn.Add(entity);
            _meshes.Add(mesh.Value);
            _materials.Add(material.Value);
        }

        /// <summary>Gives what was asked for, parents first, and forgets it.</summary>
        public void Give(World world)
        {
            if (_children.Count == 0 && _drawn.Count == 0)
            {
                return;
            }

            CommandBuffer commands = world.CreateCommandBuffer();
            commands.SetParent(CollectionsMarshal.AsSpan(_children), CollectionsMarshal.AsSpan(_parents));
            commands.SetMesh(CollectionsMarshal.AsSpan(_drawn), CollectionsMarshal.AsSpan(_meshes), CollectionsMarshal.AsSpan(_materials));

            _children.Clear();
            _parents.Clear();
            _drawn.Clear();
            _meshes.Clear();
            _materials.Clear();

            world.Apply(commands);
        }
    }

    /// <summary>
    /// Puts a plan in the group of those spawned with the same set of components, the groups in the
    /// order each set is first met.
    /// </summary>
    private static void GroupOf(List<Plan> plans, int plan, Dictionary<string, List<int>> grouped, List<List<int>> groups)
    {
        string key = string.Join(',', plans[plan].Components.Select(static component => component.Value));

        if (!grouped.TryGetValue(key, out List<int>? members))
        {
            members = [];
            grouped[key] = members;
            groups.Add(members);
        }

        members.Add(plan);
    }

    /// <summary>Loads an image or a mesh a document names, where it says; a material waits for its images.</summary>
    private static void ResolveFirst(
        World world,
        SceneAsset asset,
        NoteBook notes,
        AssetDatabase database,
        Dictionary<string, ulong> images,
        Dictionary<string, MeshId> meshes,
        List<ulong> loaded)
    {
        // The identity wins and the path is the fallback, so a scene written before its file moved, carrying
        // the old path and the right identity, still opens. How the file is read is the file's, not this scene's.
        switch (asset.Kind)
        {
            case SceneAssetKind.Image:
                try
                {
                    string texture = database.Resolve(asset.Guid, asset.Path)!;
                    images[asset.Name] = world.LoadImage(texture, database.SettingsOf(texture)).Value;
                    loaded.Add(images[asset.Name]);
                }
                catch (AbyssException refused)
                {
                    notes.Add($"'{asset.Path}' could not be loaded: {refused.Message}");
                }

                break;

            case SceneAssetKind.Mesh:
                // A path first, because a mesh with one needs nothing from the host: the file is the
                // geometry, and this is the difference glTF made to the format.
                if (database.Resolve(asset.Guid, asset.Path) is string geometry)
                {
                    try
                    {
                        meshes[asset.Name] = world.LoadMesh(geometry, database.SettingsOf(geometry));
                        loaded.Add(meshes[asset.Name].Value);
                    }
                    catch (AbyssException refused)
                    {
                        notes.Add($"'{geometry}' could not be loaded: {refused.Message}");
                    }
                }
                else if (world.MeshByName(asset.Name) is MeshId named)
                {
                    meshes[asset.Name] = named;
                }
                else
                {
                    notes.Add(
                        $"no mesh called '{asset.Name}' has been given to this world and the " +
                        "scene names no file for it, so nothing that uses it is drawn");
                }

                break;

            case SceneAssetKind.Material:
            default:
                break;
        }
    }

    /// <summary>Loads or makes a material a document names, once its images are loaded.</summary>
    private static void ResolveMaterial(
        World world,
        SceneAsset asset,
        NoteBook notes,
        AssetDatabase database,
        Dictionary<string, ulong> images,
        Dictionary<string, MaterialId> materials,
        List<ulong> loaded)
    {
        if (asset.Kind != SceneAssetKind.Material)
        {
            return;
        }

        // A path first, for the same reason a mesh's path comes first: a material read out of a
        // model needs nothing from the scene, and staying tied to the file means re-exporting the
        // model changes how it looks rather than leaving the scene behind.
        if (database.Resolve(asset.Guid, asset.Path) is string surface)
        {
            try
            {
                materials[asset.Name] = world.LoadMaterial(surface, database.SettingsOf(surface));
                loaded.Add(materials[asset.Name].Value);
            }
            catch (AbyssException refused) when (MaterialFiles.Is(surface))
            {
                // Drawn magenta in its place rather than not drawn at all, and kept by its path and
                // identity, so a save keeps naming the file and the file put back is read into it.
                materials[asset.Name] = world.MissingMaterial(surface, asset.Guid);
                loaded.Add(materials[asset.Name].Value);
                notes.Add($"'{surface}' could not be loaded, so what is drawn with it is drawn magenta until it can be: {refused.Message}");
            }
            catch (AbyssException refused)
            {
                notes.Add($"'{surface}' could not be loaded: {refused.Message}");
            }

            return;
        }

        if (asset.Material is not SceneMaterial wanted)
        {
            notes.Add(
                $"the material '{asset.Name}' says nothing about itself and names no file, " +
                "so nothing that uses it is drawn");
            return;
        }

        materials[asset.Name] = world.CreateMaterial(new MaterialSpec
        {
            Red = wanted.Red,
            Green = wanted.Green,
            Blue = wanted.Blue,
            Alpha = wanted.Alpha,
            EmissiveRed = wanted.EmissiveRed,
            EmissiveGreen = wanted.EmissiveGreen,
            EmissiveBlue = wanted.EmissiveBlue,
            EmissiveAlpha = wanted.EmissiveAlpha,
            Metallic = wanted.Metallic,
            PerceptualRoughness = wanted.Roughness,
            Reflectance = wanted.Reflectance,
            AlphaCutoff = wanted.AlphaCutoff,
            TilingX = wanted.TilingX,
            TilingY = wanted.TilingY,
            OffsetX = wanted.OffsetX,
            OffsetY = wanted.OffsetY,
            Unlit = wanted.Unlit ? 1u : 0u,
            DoubleSided = wanted.DoubleSided ? 1u : 0u,
            FlipNormalMapY = wanted.FlipNormalMapY ? 1u : 0u,
            AlphaMode = (uint)wanted.Transparency,
            BaseColorTexture = Texture(asset.Name, wanted.Texture, images, notes),
            EmissiveTexture = Texture(asset.Name, wanted.EmissiveTexture, images, notes),
            MetallicRoughnessTexture = Texture(asset.Name, wanted.MetallicRoughnessTexture, images, notes),
            NormalMapTexture = Texture(asset.Name, wanted.NormalMapTexture, images, notes),
            OcclusionTexture = Texture(asset.Name, wanted.OcclusionTexture, images, notes),
            Uv1Textures = wanted.Uv1Textures,
        });
        loaded.Add(materials[asset.Name].Value);
    }

    /// <summary>Spawns some of one group of plans, which carry one set of components, as one command.</summary>
    private static void SpawnSome(
        World world,
        List<Plan> plans,
        List<int> members,
        int from,
        int count,
        SceneId scene,
        NoteBook notes,
        Dictionary<uint, byte[]?> starts,
        int rootPlan,
        ulong root)
    {
        // What each component starts as, asked once a load: null where that is zeroes, which the
        // spawn already is.
        byte[]? StartOf(ComponentId component)
        {
            if (!starts.TryGetValue(component.Value, out byte[]? start))
            {
                start = world.StartOf(component);
                start = Array.TrueForAll(start, static value => value == 0) ? null : start;
                starts[component.Value] = start;
            }

            return start;
        }

        ComponentId[] components = plans[members[from]].Components;
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong[] entities;

        try
        {
            Archetype archetype = world.CreateArchetype(components);

            // In the scene from the frame they appear, which is the whole of what a load adds that
            // the file did not carry - and loading with it, while the scene is.
            // An instance's top at the entity reserved for it when it was asked for.
            int top = root == 0 ? -1 : members.IndexOf(rootPlan, from, count);
            SpawnBatch batch = top < 0 ? commands.Spawn(archetype, count, scene) : commands.SpawnInto(archetype, count, scene, top - from, root);

            // What a new one starts as - the transform's identity - so a field the file leaves out
            // holds what the save compared it with; see `World.Given`. The file's values are written
            // over it afterwards.
            for (int at = 0; at < components.Length; at++)
            {
                if (StartOf(components[at]) is byte[] start)
                {
                    Span<byte> column = batch.GetBytes(at, start.Length);
                    for (int entity = 0; entity < count; entity++)
                    {
                        start.CopyTo(column.Slice(entity * start.Length, start.Length));
                    }
                }
            }

            entities = batch.Entities.ToArray();
        }
        catch (AbyssException refused)
        {
            notes.Add($"{count} entities could not be spawned: {refused.Message}");
            return;
        }

        world.Apply(commands);

        for (int i = 0; i < count; i++)
        {
            plans[members[from + i]].Entity = entities[i];
        }
    }

    /// <summary>
    /// Gives a spawned entity its non-byte components, with their defaults.
    /// </summary>
    /// <remarks>
    /// <para>
    /// After the spawn and before the values, since adding moves an entity to another table. An entity
    /// that already has the component (a light brings the shadow settings it requires) keeps it, and the
    /// file's values land in that one. Added in <see cref="AddingOrder"/>.
    /// </para>
    /// </remarks>
    private static void AddTo(World world, Plan plan, NoteBook notes, Dictionary<uint, ComponentId[]> requires)
    {
        if (plan.Entity is not ulong entity || plan.Added.Count == 0)
        {
            return;
        }

        ComponentId[] Requires(ComponentId id)
        {
            if (!requires.TryGetValue(id.Value, out ComponentId[]? found))
            {
                found = world.Requires(id);
                requires[id.Value] = found;
            }

            return found;
        }

        var kept = new List<(ComponentId Id, SceneComponent Component)>(plan.Added.Count);
        foreach ((ComponentId Id, SceneComponent Component) pair in AddingOrder(plan.Added, static pair => pair.Id, Requires))
        {
            try
            {
                world.AddComponent(entity, pair.Id);
                kept.Add(pair);
            }
            catch (AbyssException refused)
            {
                // Its values are not written either: there is nothing to write them into.
                notes.Add($"'{pair.Component.Name}' could not be added: {refused.Message}");
            }
        }

        plan.Added.Clear();
        plan.Added.AddRange(kept);
    }

    /// <summary>
    /// The order a load adds an entity's components in, one at a time, a scene's or a scene image's, so
    /// that what each requires arrives whole, as Bevy inserts a component with everything it requires at
    /// once.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A component another of them requires goes after it, arriving with it: a camera's <c>Camera</c>
    /// after its <c>Camera3d</c>. Of the rest, the one that requires more goes first, so one whose
    /// requirements are some of another's arrives after that other has brought them all:
    /// <c>Camera3d</c> before <c>AmbientLight</c>, which requires a <c>Camera</c> (bevy_light 0.20.1,
    /// <c>src/ambient_light.rs:11</c>) but not the render graph <c>Camera3d</c> brings with it. A
    /// <c>Camera</c> that arrives without its render graph makes Bevy warn of a camera without one (its
    /// hook, bevy_render 0.20.1, <c>src/camera.rs:120-125</c>), though <c>Camera3d</c> gives it one a
    /// moment later. Stable, so what neither rule orders keeps the file's order.
    /// </para>
    /// </remarks>
    internal static T[] AddingOrder<T>(List<T> added, Func<T, ComponentId> idOf, Func<ComponentId, ComponentId[]> requires) =>
    [
        .. added
            .OrderBy(each => added.Exists(other =>
                idOf(other).Value != idOf(each).Value && Array.Exists(requires(idOf(other)), required => required.Value == idOf(each).Value)))
            .ThenByDescending(each => requires(idOf(each)).Length),
    ];

    /// <summary>
    /// The entity a plan's parent was built as: what the fill puts it under, and null for one with
    /// no parent, or whose parent was not built, which is left a root.
    /// </summary>
    private static ulong? BuiltParent(List<Plan> plans, Plan plan) =>
        plan.Source.Parent is int parent && parent >= 0 && parent < plans.Count ? plans[parent].Entity : null;

    /// <summary>
    /// Gives an entity's list what the file says: as many items as its <c>Count</c>, each starting as
    /// a new item does, then each <c>[i].Field</c> the file holds written into its item - by the
    /// name the field has now, or one it had before; an entity as what it was built as.
    /// </summary>
    private static void FillList(World world, List<Plan> plans, Plan plan, Planning planning, ulong entity, ComponentId id, SceneComponent component, NoteBook notes)
    {
        ListLayout layout = world.ListLayoutOf(id)!;
        IReadOnlyList<FieldHint> hints = world.HintsOf(id);
        int count = SceneFile.ListCountOf(component);
        world.ResizeList(entity, id, count);

        Span<byte> slot = stackalloc byte[8];
        foreach (SceneField field in component.Fields)
        {
            if (field.Name == SceneFile.ListCount)
            {
                continue;
            }

            if (!SceneFile.TryListItemField(field.Name, out int index, out string named))
            {
                notes.Add($"'{component.Name}' holds '{field.Name}', which is no item's field, so that value was dropped");
                continue;
            }

            if (index >= count)
            {
                notes.Add($"'{component.Name}.{field.Name}' is past the {count} items it holds, so that value was dropped");
                continue;
            }

            if (SceneFile.ItemField(layout, hints, component, index, named) is not { } found)
            {
                notes.Add($"'{component.Name}' has no item field called '{named}' in this world, so '{field.Name}' was dropped");
                continue;
            }

            if (SceneFile.NoMember(world, id, component, field) is string unknown)
            {
                notes.Add(unknown);
                continue;
            }

            int width = found.Kind.SizeOf();
            int at = (index * layout.ItemSize) + found.Offset;
            int values = Math.Min(found.Count, field.Values.Length);
            if (found.Kind == FieldKind.Text)
            {
                MemoryMarshal.Write(slot, world.Text(field.Text).Handle);
                world.WriteList(entity, id, at, slot);
                continue;
            }

            if (field.Values.Length != found.Count && !(field.Text is not null && field.Values.Length < found.Count))
            {
                notes.Add($"'{component.Name}.{field.Name}' holds {found.Count} values here and {field.Values.Length} in the scene");
            }

            if (planning.Names(id, found))
            {
                int which = values == 1 ? planning.Named(plan.At, component.Name, field.Name, field.Values[0]) : -1;
                MemoryMarshal.Write(slot, which >= 0 && plans[which].Entity is ulong built ? built : 0UL);
                world.WriteList(entity, id, at, slot);
                continue;
            }

            for (int value = 0; value < values; value++)
            {
                Span<byte> bytes = slot[..width];
                found.Kind.Encode(field.Values[value], bytes);
                world.WriteList(entity, id, at + (value * width), bytes);
            }

            if (field.Text is not null && values < found.Count)
            {
                world.WriteList(entity, id, at + (values * width), new byte[(found.Count - values) * width]);
            }
        }
    }

    /// <summary>
    /// Writes the values the file gives one entity, and asks for its parent and its mesh, which are
    /// given by command with everyone else's when the fill flushes.
    /// </summary>
    private static void FillOne(
        World world,
        List<Plan> plans,
        Plan plan,
        Planning planning,
        Dictionary<string, MeshId> meshes,
        Dictionary<string, MaterialId> materials,
        NoteBook notes,
        Asked asked)
    {
        if (plan.Entity is not ulong entity)
        {
            return;
        }

        Span<byte> slot = stackalloc byte[8];

        foreach ((ComponentId id, SceneComponent component) in Values(plan))
        {
            if (component.Fields.Count == 0)
            {
                continue;
            }

            if (world.IsList(id))
            {
                FillList(world, plans, plan, planning, entity, id, component, notes);
                continue;
            }

            planning.Layouts.TryGetValue(id.Value, out ComponentLayout? layout);

            if (layout is null && component.Fields.Exists(field => field.Choice is null && Optional(world, id, field) is null))
            {
                notes.Add(
                    $"'{component.Name}' describes no fields in this world, so the numbers in " +
                    "the scene were not written");
            }

            foreach (SceneField field in component.Fields)
            {
                string? current = Current(world, id, component, field, out bool passedOver);
                if (passedOver)
                {
                    continue;
                }

                if (NoMember(world, id, component, field) is string unknown)
                {
                    notes.Add(unknown);
                    continue;
                }

                if (field.Choice is string chosen)
                {
                    // An enum, by name, read against its own type; see `ComponentChoice`. One the
                    // component has by no name is refused by the engine, which says why.
                    try
                    {
                        world.SetChoice(entity, id, current ?? field.Name, chosen);
                    }
                    catch (AbyssException refused)
                    {
                        string where = field.Name.Length == 0 ? component.Name : $"{component.Name}.{field.Name}";
                        notes.Add($"'{where}' could not be set to what the scene says: {refused.Message}");
                    }

                    continue;
                }

                // An optional number, which a file holds bare as Bevy writes it: set as the enum it is.
                if (current is null && Optional(world, id, field) is { } optional)
                {
                    try
                    {
                        world.SetChoice(entity, id, optional.Path, optional.Value);
                    }
                    catch (AbyssException refused)
                    {
                        notes.Add($"'{component.Name}.{optional.Path}' could not be set to what the scene says: {refused.Message}");
                    }

                    continue;
                }

                if (layout is null)
                {
                    continue;
                }

                if (current is not string name)
                {
                    notes.Add(
                        $"'{component.Name}' has no field called '{field.Name}' in this " +
                        "world, so that value was dropped");
                    continue;
                }

                ComponentField target = layout[name];
                int width = target.Kind.SizeOf();
                int count = Math.Min(target.Count, field.Values.Length);

                // A shared text made of the string the file holds.
                if (target.Kind == FieldKind.Text)
                {
                    MemoryMarshal.Write(slot, world.Text(field.Text).Handle);
                    world.WriteComponent(entity, id, target.Offset, slot);
                    continue;
                }

                // A text shorter than its room is the rest zero, and says nothing of it.
                if (field.Values.Length != target.Count && !(field.Text is not null && field.Values.Length < target.Count))
                {
                    notes.Add(
                        $"'{component.Name}.{name}' holds {target.Count} values here " +
                        $"and {field.Values.Length} in the scene");
                }

                // An entity by the id the file gives it, as what that entity was built as: every entity
                // is spawned before any is filled.
                if (planning.Names(id, target))
                {
                    int named = count == 1 ? planning.Named(plan.At, component.Name, name, field.Values[0]) : -1;
                    MemoryMarshal.Write(slot, named >= 0 && plans[named].Entity is ulong built ? built : 0UL);
                    world.WriteComponent(entity, id, target.Offset, slot);
                    continue;
                }

                for (int value = 0; value < count; value++)
                {
                    Span<byte> bytes = slot[..width];
                    target.Kind.Encode(field.Values[value], bytes);
                    world.WriteComponent(entity, id, target.Offset + (value * width), bytes);
                }

                if (field.Text is not null && count < target.Count)
                {
                    world.WriteComponent(entity, id, target.Offset + (count * width), new byte[(target.Count - count) * width]);
                }
            }
        }

        if (plan.Source.Parent is not null)
        {
            if (BuiltParent(plans, plan) is ulong found)
            {
                asked.Parent(entity, found);
            }
            else
            {
                notes.Add("an entity's parent was not built, so the child was left a root");
            }
        }

        if (plan.Source.Mesh is string mesh && plan.Source.Material is string material
            && meshes.TryGetValue(mesh, out MeshId geometry)
            && materials.TryGetValue(material, out MaterialId surface))
        {
            asked.Mesh(entity, geometry, surface);
        }
        else if (plan.Source.Mesh is string bare && plan.Source.Material is null && meshes.TryGetValue(bare, out MeshId alone))
        {
            // A mesh with no material, as one whose material an instance took off is: put on alone,
            // which draws nothing, so what is saved of it again says the same.
            asked.Mesh(entity, alone, default);
        }
    }
}
