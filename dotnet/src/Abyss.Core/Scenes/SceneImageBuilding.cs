using System.Buffers.Binary;
using Abyss.Native;

namespace Abyss.Core.Scenes;

/// <summary>What a scene being built a piece at a time says of itself, whether from its file or its image.</summary>
internal interface ISceneBuild
{
    /// <summary>What it built, once it is done; null until then.</summary>
    SceneLoad? Result { get; }

    /// <summary>Whether every piece is done.</summary>
    bool IsDone { get; }

    /// <summary>How far along it is, from nothing to all of it.</summary>
    float Progress { get; }

    /// <summary>How many pieces are done.</summary>
    int Done { get; }

    /// <summary>How many pieces there are in all.</summary>
    int Pieces { get; }

    /// <summary>How many entities it builds.</summary>
    int Entities { get; }

    /// <summary>Does pieces until it is done or <paramref name="enough"/> says so, asked after each.</summary>
    /// <returns>Whether it is done.</returns>
    bool Step(Func<bool> enough);
}

/// <summary>Building a scene's image in a world, a piece at a time; see <see cref="SceneImage"/>.</summary>
public static partial class SceneFile
{
    /// <summary>Builds an image's entities as part of a scene that already exists, all at once.</summary>
    /// <param name="world">The world to build in.</param>
    /// <param name="image">What to build.</param>
    /// <param name="scene">The scene every entity is put in.</param>
    /// <param name="database">What every file under the asset root is called, so a file that moved is found.</param>
    public static SceneLoad Apply(World world, SceneImage image, SceneId scene, AssetDatabase database)
    {
        var building = new ImageBuilding(world, image, scene, database);
        building.Step(static () => false);
        return building.Result!;
    }

    /// <summary>
    /// An image being built in a world: its components found as the world has them, its assets
    /// loaded, its groups spawned with their columns copied in, Bevy's components added, its entities
    /// named, its values written and its entities put under their parents - each a piece.
    /// </summary>
    /// <remarks>
    /// The pieces a scene's file is built in (<see cref="Building"/>), and in the same order, but for
    /// planning, which the image was written from: a spawn's values come with it, a column a block.
    /// </remarks>
    internal sealed class ImageBuilding : ISceneBuild
    {
        private readonly World _world;
        private readonly SceneImage _image;
        private readonly SceneId _scene;
        private readonly AssetDatabase _database;
        private readonly NoteBook _notes = new();
        private readonly Dictionary<string, ulong> _images = new(StringComparer.Ordinal);
        private readonly Dictionary<string, MeshId> _meshes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, MaterialId> _materials = new(StringComparer.Ordinal);
        private Dictionary<uint, ComponentId[]> _requires = [];
        private Found?[] _found;
        private readonly ulong[] _entities;
        private readonly int[] _firstValue;
        private readonly bool[] _added;
        private readonly List<ulong> _spawned = [];
        private readonly Dictionary<string, ulong> _named = new(StringComparer.Ordinal);
        private readonly List<ulong> _roots = [];
        private readonly List<ulong> _loaded = [];
        private readonly List<(int Entity, ComponentId Id, int Offset, int Named, bool List)> _pointing = [];

        private readonly Asked _asked = new();
        private Stage _stage;
        private int _at;
        private int _within;
        private int _done;
        private int _unapplied;

        public ImageBuilding(World world, SceneImage image, SceneId scene, AssetDatabase database)
        {
            ArgumentNullException.ThrowIfNull(world);
            ArgumentNullException.ThrowIfNull(image);
            ArgumentNullException.ThrowIfNull(database);

            _world = world;
            _image = image;
            _scene = scene;
            _database = database;
            _found = new Found?[image.Components.Length];
            _entities = new ulong[image.EntityCount];
            _added = new bool[image.Values.Length];

            // Where each entity's value records start, the records being in the entities' order.
            _firstValue = new int[image.EntityCount + 1];
            int record = 0;
            for (int entity = 0; entity <= image.EntityCount; entity++)
            {
                while (record < image.Values.Length && image.Values[record].Entity < entity)
                {
                    record++;
                }

                _firstValue[entity] = record;
            }
        }

        /// <summary>The entity reserved for the image's one top entity, which is built at it: an instance's; zero to spawn it anywhere.</summary>
        public ulong Root { get; init; }

        /// <summary>
        /// What each of the image's entities with no parent is put under, as the rest are under theirs:
        /// an instance's parent; zero to leave them among the entities with no parent, after the rest.
        /// </summary>
        public ulong Parent { get; init; }

        /// <summary>Whether what the build loads is let go of once its entities hold it, so it goes when they do: a game's scene, and an instance.</summary>
        public bool LetsGo { get; init; }

        /// <summary>
        /// The image's components as an earlier build of it found them, taken rather than found again
        /// while they are still what the world has (<see cref="ImageComponents.Fits"/>).
        /// </summary>
        public ImageComponents? Known { get; init; }

        /// <summary>The image's components as this build found or took them, once it has: for the next build of the image, as its <see cref="Known"/>.</summary>
        public ImageComponents? Components { get; private set; }

        private enum Stage
        {
            Components,
            Pictures,
            Surfaces,
            Spawn,
            Add,
            Name,
            Fill,
            Order,
            Done,
        }

        public SceneLoad? Result { get; private set; }

        public bool IsDone => _stage == Stage.Done;

        public float Progress => IsDone ? 1f : Done / (float)Pieces;

        public int Done => _done;

        /// <summary>
        /// A component a piece; each asset two, one a pass; a spawn a piece for every
        /// <see cref="SpawnedAtOnce"/> of a group; each entity four, added to, named, filled and
        /// listed; and each stage one more to move on.
        /// </summary>
        public int Pieces
        {
            get
            {
                if (IsDone)
                {
                    return _done;
                }

                int spawns = _image.Groups.Sum(static group => (group.Members.Length + SpawnedAtOnce - 1) / SpawnedAtOnce);
                return _image.Components.Length + 1 + (2 * (_image.Assets.Length + 1)) + spawns + 1 + (4 * (_image.EntityCount + 1));
            }
        }

        public int Entities => _image.EntityCount;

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
                Flush();
            }

            return IsDone;
        }

        private void Piece()
        {
            switch (_stage)
            {
                case Stage.Components:
                    if (_at == 0 && Known is { } known && known.Fits(_world, _image))
                    {
                        Take(known);
                        break;
                    }

                    if (_at < _image.Components.Length)
                    {
                        _found[_at] = Find(_image.Components[_at]);
                        _at++;
                        break;
                    }

                    // Taken as the world has them now, after the marks and what is kept for a missing name are registered.
                    Components = new ImageComponents(_world, _image, _found, _requires, _notes.Every());
                    Next(Stage.Pictures);
                    break;

                case Stage.Pictures:
                    if (_at < _image.Assets.Length)
                    {
                        ResolveFirst(_world, _image.Assets[_at++], _notes, _database, _images, _meshes, _loaded);
                        break;
                    }

                    Next(Stage.Surfaces);
                    break;

                case Stage.Surfaces:
                    if (_at < _image.Assets.Length)
                    {
                        ResolveMaterial(_world, _image.Assets[_at++], _notes, _database, _images, _materials, _loaded);
                        break;
                    }

                    Next(Stage.Spawn);
                    break;

                case Stage.Spawn:
                    if (_at < _image.Groups.Length)
                    {
                        ImageGroup group = _image.Groups[_at];
                        int count = Math.Min(SpawnedAtOnce, group.Members.Length - _within);
                        Spawn(group, _within, count);
                        _within += count;

                        if (_within >= group.Members.Length)
                        {
                            _at++;
                            _within = 0;
                        }

                        break;
                    }

                    Next(Stage.Add);
                    break;

                case Stage.Add:
                    if (_at < _image.EntityCount)
                    {
                        Add(_at++);
                        break;
                    }

                    Next(Stage.Name);
                    break;

                // Names before values, for the reason a file's are: naming moves an entity.
                case Stage.Name:
                    if (_at < _image.EntityCount)
                    {
                        if (_entities[_at] is not 0 and ulong named && _image.Entities[_at].Name != SceneImage.None)
                        {
                            _world.SetEntityNameUtf8(named, _image.Terminated(_image.Entities[_at].Name));
                        }

                        _at++;
                        break;
                    }

                    Next(Stage.Fill);
                    break;

                case Stage.Fill:
                    if (_at < _image.EntityCount)
                    {
                        Fill(_at++);

                        if (++_unapplied >= SpawnedAtOnce)
                        {
                            Flush();
                        }

                        break;
                    }

                    Point();
                    Next(Stage.Order);
                    break;

                case Stage.Order:
                    if (_at < _image.EntityCount)
                    {
                        List(_at++);
                        break;
                    }

                    // Ordering roots numbers every root in the world again: none for one built under a parent.
                    if (_roots.Count > 0)
                    {
                        _world.OrderRoots([.. _roots]);
                    }

                    Result = new SceneLoad(_scene, _spawned, _named, _notes.ToArray());
                    _stage = Stage.Done;

                    // Its entities hold what they are drawn with now, and keep it for as long as they are.
                    if (LetsGo)
                    {
                        _world.ReleaseHeld(_loaded);
                    }
                    break;
            }
        }

        private void Next(Stage stage)
        {
            _stage = stage;
            _at = 0;
            _within = 0;
        }

        private void Flush()
        {
            _unapplied = 0;
            _asked.Give(_world);
        }

        /// <summary>Takes the components an earlier build found, and what finding them said, as all of the stage's pieces at once.</summary>
        private void Take(ImageComponents known)
        {
            _found = known.Found;
            _requires = known.Requires;
            foreach (string note in known.Notes)
            {
                _notes.Add(note);
            }

            Components = known;
            _done += _image.Components.Length;
            Next(Stage.Pictures);
        }

        /// <summary>
        /// A component of the image as this world has it: by its name, by one it had before, or kept
        /// for a name nothing declares - as a file's are found - and whether it is laid out as the
        /// image has it, or each of the image's fields has to be found in it by name.
        /// </summary>
        private Found? Find(ImageComponent component)
        {
            // The marks a load puts on are registered the first time a world needs them, as a load
            // registers them, rather than taken for components nothing declares.
            ComponentId? id = _world.ComponentByName(component.Name) ?? component.Name switch
            {
                "SceneEntityId" => NameComponent(_world),
                "PrefabInstance" => MarkComponent(_world),
                "PrefabPart" => PartComponent(_world),
                "UiTemplate" => TemplateComponent(_world),
                _ => null,
            };

            if (id is null)
            {
                IReadOnlyList<ComponentId> had = _world.ComponentsFormerlyNamed(component.Name);
                if (had.Count == 1)
                {
                    id = had[0];
                }
                else if (had.Count > 1)
                {
                    _notes.Add(
                        $"'{component.Name}' is what {string.Join(" and ", had.Select(claim => $"'{_world.NameOf(claim)}'"))} " +
                        "each say they were called, so it was not restored");
                    return null;
                }
                else if (component.Plain)
                {
                    id = Kept(component);
                }
                else
                {
                    _notes.Add(
                        $"nothing in this world is called '{component.Name}', and what the scene holds of it is " +
                        "not all numbers, so it was not restored — register it before loading the scene");
                    return null;
                }
            }

            ComponentId found = id.Value;
            ComponentTraits traits = _world.TraitsOf(found);
            bool plain = (traits & ComponentTraits.PlainData) != 0;
            ListLayout? item = _world.ListLayoutOf(found);

            if ((item is not null) != component.List)
            {
                _notes.Add(
                    $"'{component.Name}' is {(item is not null ? "a list" : "no list")} in this world and was " +
                    $"{(component.List ? "a list" : "no list")} when the scene was built, so it was not restored");
                return null;
            }

            if (plain != component.Plain)
            {
                _notes.Add(
                    $"'{component.Name}' is {(plain ? "made from bytes" : "made by its own type")} in this world " +
                    $"and was {(component.Plain ? "made from bytes" : "made by its own type")} when the scene was built, so it was not restored");
                return null;
            }

            if (!plain && (traits & ComponentTraits.CanBeAdded) == 0)
            {
                _notes.Add(
                    $"'{component.Name}' has no default the engine can make one from, so it " +
                    "was not restored");
                return null;
            }

            ComponentLayout? layout = item is null ? _world.LayoutOf(found)?.WithoutEntities() : null;
            int size = item?.ItemSize ?? _world.SizeOf(found) ?? 0;
            ComponentField[] fields = [.. item?.Fields ?? layout?.Fields ?? []];
            byte[] hash = SceneImage.LayoutHash(size, fields.Select(static field => (field.Name, field.Offset, field.Kind, field.Count)));
            byte[]? start = plain || item is not null ? _world.StartOf(found) : null;

            IReadOnlyList<FieldHint> hints = _world.HintsOf(found);
            if (hash.AsSpan().SequenceEqual(component.Hash) && size == component.Size)
            {
                return new Found(found, start, size, null) { Naming = Naming(component, hints, null), Texting = Texting(component, null) };
            }

            // Laid out otherwise since: each of the image's fields where this world has it by name,
            // or by the name it had, as a file's field is found.
            var map = new ComponentField?[component.Fields.Length];

            for (int at = 0; at < component.Fields.Length; at++)
            {
                ImageField field = component.Fields[at];
                bool Has(string name) => Array.Exists(fields, field => field.Name == name);
                string? name = Has(field.Name) ? field.Name
                    : FieldHint.Renamed(hints, field.Name) is string now && Has(now) ? now
                    : null;

                if (name is null)
                {
                    _notes.Add(
                        $"'{component.Name}' has no field called '{field.Name}' in this " +
                        "world, so that value was dropped");
                    continue;
                }

                ComponentField target = Array.Find(fields, field => field.Name == name);
                if ((target.Kind == FieldKind.Text) != (field.Kind == FieldKind.Text))
                {
                    _notes.Add($"'{component.Name}.{name}' is {(target.Kind == FieldKind.Text ? "a text" : "no text")} here and was {(field.Kind == FieldKind.Text ? "a text" : "no text")} in the scene, so that value was dropped");
                    continue;
                }

                if (target.Count != field.Count)
                {
                    _notes.Add(
                        $"'{component.Name}.{name}' holds {target.Count} values here " +
                        $"and {field.Count} in the scene");
                }

                map[at] = target;
            }

            return new Found(found, start, size, map) { Naming = Naming(component, hints, map), Texting = Texting(component, map) };
        }

        /// <summary>
        /// Where each shared text of a component is, in the image's value and in the world's: a text
        /// onto a text, which the image holds as its place among the image's strings and one more.
        /// </summary>
        private static (int Image, int World)[] Texting(ImageComponent component, ComponentField?[]? map)
        {
            var texting = new List<(int Image, int World)>();
            for (int at = 0; at < component.Fields.Length; at++)
            {
                ImageField field = component.Fields[at];
                if (field.Kind != FieldKind.Text)
                {
                    continue;
                }

                if (map is null)
                {
                    texting.Add((field.Offset, field.Offset));
                }
                else if (map[at] is { Kind: FieldKind.Text } target)
                {
                    texting.Add((field.Offset, target.Offset));
                }
            }

            return [.. texting];
        }

        /// <summary>The handle of the text the image holds at its place among its strings and one more; none for zero.</summary>
        private ulong TextOf(ulong place) => place == 0 ? 0UL : _world.Text(_image.Text((uint)(place - 1))).Handle;

        /// <summary>
        /// Where each field of a component naming an entity is, in the image's value and in this world's:
        /// one whole number of eight bytes its hints say is an <see cref="EntityRef"/>, which the image
        /// holds as an entity's place among its own and one more.
        /// </summary>
        private static (int Image, int World)[] Naming(ImageComponent component, IReadOnlyList<FieldHint> hints, ComponentField?[]? map)
        {
            if (!hints.Any(static hint => hint.Entity))
            {
                return [];
            }

            var naming = new List<(int Image, int World)>();
            for (int at = 0; at < component.Fields.Length; at++)
            {
                ImageField field = component.Fields[at];
                (string name, FieldKind kind, int count, int offset) = map is null
                    ? (field.Name, field.Kind, field.Count, field.Offset)
                    : map[at] is ComponentField target ? (target.Name, target.Kind, target.Count, target.Offset) : (string.Empty, field.Kind, 0, 0);

                if (field is { Kind: FieldKind.U64, Count: 1 } && kind == FieldKind.U64 && count == 1
                    && hints.Any(hint => hint.Entity && hint.Field == name))
                {
                    naming.Add((field.Offset, offset));
                }
            }

            return [.. naming];
        }

        /// <summary>Gives each field naming an entity the entity spawned where the image says, now that all of them are.</summary>
        private void Point()
        {
            Span<byte> slot = stackalloc byte[8];
            foreach ((int entity, ComponentId id, int offset, int named, bool list) in _pointing)
            {
                if (_entities[entity] is not 0 and ulong spawned)
                {
                    BinaryPrimitives.WriteUInt64LittleEndian(slot, named < _entities.Length ? _entities[named] : 0);
                    if (list)
                    {
                        _world.WriteList(spawned, id, offset, slot);
                    }
                    else
                    {
                        _world.WriteComponent(spawned, id, offset, slot);
                    }
                }
            }

            _pointing.Clear();
        }

        /// <summary>The component kept for one no code declares, made with the image's fields where none holds them all.</summary>
        private ComponentId Kept(ImageComponent component)
        {
            ComponentId? kept = _world.MissingNamed(component.Name);
            ComponentLayout? layout = kept is ComponentId have ? _world.LayoutOf(have)?.WithoutEntities() : null;

            bool holds = layout is not null && Array.TrueForAll(component.Fields, field =>
                layout.Fields.Any(held => string.Equals(held.Name, field.Name, StringComparison.Ordinal) && held.Count >= field.Count));

            if (holds)
            {
                return kept!.Value;
            }

            _notes.Add(
                $"nothing in this world declares '{component.Name}', so what the scene holds of it is kept on " +
                "its entities, and is its again once something does");

            return _world.KeepMissing(component.Name, [.. component.Fields.Select(static field => new MissingField(field.Name, field.Count) { Text = field.Kind == FieldKind.Text })]);
        }

        /// <summary>Spawns some of a group's members, each column of theirs copied into the spawn.</summary>
        private void Spawn(ImageGroup group, int from, int count)
        {
            var columns = new List<(int Column, Found Found)>(group.Components.Length);
            for (int at = 0; at < group.Components.Length; at++)
            {
                if (_found[group.Components[at]] is Found found)
                {
                    columns.Add((at, found));
                }
            }

            CommandBuffer commands = _world.CreateCommandBuffer();
            ulong[] entities;

            try
            {
                Archetype archetype = _world.CreateArchetype([.. columns.Select(static column => column.Found.Id)]);
                // An instance's top - the one entity with no parent - at the entity reserved for it.
                int top = Root == 0 ? -1 : Array.IndexOf(group.Members, Array.FindIndex(_image.Entities, static entity => entity.Parent < 0), from, count);
                SpawnBatch batch = top < 0 ? commands.Spawn(archetype, count, _scene) : commands.SpawnInto(archetype, count, _scene, top - from, Root);

                for (int at = 0; at < columns.Count; at++)
                {
                    (int column, Found found) = columns[at];
                    ImageComponent component = _image.Components[group.Components[column]];
                    if (found.Size == 0)
                    {
                        continue;
                    }

                    Span<byte> into = batch.GetBytes(at, found.Size);
                    ReadOnlySpan<byte> held = _image.Column(group.Columns[column] + (from * component.Size), count * component.Size);

                    if (found.Map is null)
                    {
                        // Laid out as it was: the image's bytes are the world's.
                        held.CopyTo(into);
                    }
                    else
                    {
                        for (int row = 0; row < count; row++)
                        {
                            Span<byte> target = into.Slice(row * found.Size, found.Size);
                            found.Start!.AsSpan(0, Math.Min(found.Start!.Length, found.Size)).CopyTo(target);
                            Carry(component, found, held.Slice(row * component.Size, component.Size), target);
                        }
                    }

                    // A text the image holds as its place among its strings, made a text here.
                    foreach ((int image, int world) in found.Texting)
                    {
                        for (int row = 0; row < count; row++)
                        {
                            ulong place = BinaryPrimitives.ReadUInt64LittleEndian(held.Slice((row * component.Size) + image, 8));
                            BinaryPrimitives.WriteUInt64LittleEndian(into.Slice((row * found.Size) + world, 8), TextOf(place));
                        }
                    }
                }

                entities = batch.Entities.ToArray();
            }
            catch (AbyssException refused)
            {
                _notes.Add($"{count} entities could not be spawned: {refused.Message}");
                return;
            }

            _world.Apply(commands);

            for (int at = 0; at < count; at++)
            {
                _entities[group.Members[from + at]] = entities[at];
            }

            // What names an entity holds where it is among the image's, given the entity once all are spawned.
            foreach ((int column, Found found) in columns)
            {
                int size = _image.Components[group.Components[column]].Size;
                foreach ((int image, int world) in found.Naming)
                {
                    for (int row = 0; row < count; row++)
                    {
                        ulong named = BinaryPrimitives.ReadUInt64LittleEndian(_image.Column(group.Columns[column] + ((from + row) * size) + image, 8));
                        if (named != 0)
                        {
                            _pointing.Add((group.Members[from + row], found.Id, world, (int)Math.Min(named - 1, int.MaxValue), false));
                        }
                    }
                }
            }
        }

        /// <summary>Carries a value laid out as the image has it into one laid out as this world has it, field by field by name.</summary>
        private static void Carry(ImageComponent component, Found found, ReadOnlySpan<byte> from, Span<byte> into)
        {
            for (int at = 0; at < component.Fields.Length; at++)
            {
                if (found.Map![at] is not ComponentField target)
                {
                    continue;
                }

                ImageField field = component.Fields[at];
                int count = Math.Min(field.Count, target.Count);
                int width = field.Kind.SizeOf();
                int wide = target.Kind.SizeOf();

                for (int value = 0; value < count; value++)
                {
                    ReadOnlySpan<byte> held = from.Slice(field.Offset + (value * width), width);
                    Span<byte> put = into.Slice(target.Offset + (value * wide), wide);

                    if (field.Kind == target.Kind)
                    {
                        held.CopyTo(put);
                    }
                    else
                    {
                        target.Kind.Encode(field.Kind.Decode(held), put);
                    }
                }
            }
        }

        /// <summary>Gives an entity Bevy's and a plugin's components, in the order a file's are added (<see cref="AddingOrder"/>).</summary>
        private void Add(int entity)
        {
            ulong spawned = _entities[entity];
            if (spawned == 0 || _firstValue[entity] == _firstValue[entity + 1])
            {
                return;
            }

            // Worked out once for the image, as its components are: they are its, not the entity's.
            (int Record, ComponentId Id, string Name)[] adding = Components!.Adding[entity] ??= Adding(entity);

            for (int record = _firstValue[entity]; record < _firstValue[entity + 1]; record++)
            {
                // One made from bytes was spawned with its column, which holds all of it but its
                // enums: its record is only those, set by the fill.
                if (_found[_image.Values[record].Component] is not null && _image.Components[_image.Values[record].Component].Plain)
                {
                    _added[record] = true;
                }
            }

            foreach ((int record, ComponentId id, string name) in adding)
            {
                try
                {
                    _world.AddComponent(spawned, id);
                    _added[record] = true;
                }
                catch (AbyssException refused)
                {
                    _notes.Add($"'{name}' could not be added: {refused.Message}");
                }
            }
        }

        /// <summary>What of an entity's components is added rather than spawned with it, in <see cref="AddingOrder"/>: each by its record.</summary>
        private (int Record, ComponentId Id, string Name)[] Adding(int entity)
        {
            int first = _firstValue[entity];
            int last = _firstValue[entity + 1];
            var adding = new List<(int Record, ComponentId Id, string Name)>(last - first);
            for (int record = first; record < last; record++)
            {
                if (_found[_image.Values[record].Component] is not Found found || _image.Components[_image.Values[record].Component].Plain)
                {
                    continue;
                }

                adding.Add((record, found.Id, _image.Components[_image.Values[record].Component].Name));
            }

            ComponentId[] Requires(ComponentId id)
            {
                if (!_requires.TryGetValue(id.Value, out ComponentId[]? required))
                {
                    required = _world.Requires(id);
                    _requires[id.Value] = required;
                }

                return required;
            }

            return AddingOrder(adding, static each => each.Id, Requires);
        }

        /// <summary>Writes what an entity holds of Bevy's and a plugin's components, and asks for its parent and its mesh, given when the fill flushes.</summary>
        private void Fill(int entity)
        {
            ulong spawned = _entities[entity];
            if (spawned == 0)
            {
                return;
            }

            Span<byte> slot = stackalloc byte[8];

            for (int record = _firstValue[entity]; record < _firstValue[entity + 1]; record++)
            {
                if (!_added[record])
                {
                    continue;
                }

                ImageValues values = _image.Values[record];
                ImageComponent component = _image.Components[values.Component];
                Found found = _found[values.Component]!;

                if (component.List)
                {
                    FillList(entity, spawned, values, component, found);
                    continue;
                }

                foreach (ImageFieldValues given in values.Fields)
                {
                    ImageField field = component.Fields[given.Field];
                    ReadOnlySpan<byte> bytes = _image.Bytes(given.At, given.Count * field.Kind.SizeOf());

                    ComponentField? target = found.Map is null
                        ? new ComponentField(found.Id, field.Name, field.Offset, field.Kind, field.Count)
                        : found.Map[given.Field];

                    if (target is not ComponentField into)
                    {
                        continue;
                    }

                    // An entity by its place among the image's and one more, given once all are filled.
                    if (Array.Exists(found.Naming, naming => naming.Image == field.Offset && naming.World == into.Offset))
                    {
                        ulong named = BinaryPrimitives.ReadUInt64LittleEndian(bytes);
                        if (named != 0)
                        {
                            _pointing.Add((entity, found.Id, into.Offset, (int)Math.Min(named - 1, int.MaxValue), false));
                        }

                        continue;
                    }

                    int width = field.Kind.SizeOf();
                    int wide = into.Kind.SizeOf();
                    int count = Math.Min(given.Count, into.Count);

                    if (field.Kind == into.Kind)
                    {
                        // Every value of the field in one write: they sit one after another in both.
                        _world.WriteComponent(spawned, found.Id, into.Offset, bytes[..(count * width)]);
                        continue;
                    }

                    for (int value = 0; value < count; value++)
                    {
                        Span<byte> put = slot[..wide];
                        into.Kind.Encode(field.Kind.Decode(bytes.Slice(value * width, width)), put);
                        _world.WriteComponent(spawned, found.Id, into.Offset + (value * wide), put);
                    }
                }

                foreach ((string path, string choice) in values.Choices)
                {
                    try
                    {
                        _world.SetChoice(spawned, found.Id, path, choice);
                    }
                    catch (AbyssException refused)
                    {
                        string where = path.Length == 0 ? component.Name : $"{component.Name}.{path}";
                        _notes.Add($"'{where}' could not be set to what the scene says: {refused.Message}");
                    }
                }
            }

            ImageEntity described = _image.Entities[entity];

            if (described.Parent >= 0)
            {
                if (_entities[described.Parent] is not 0 and ulong parent)
                {
                    _asked.Parent(spawned, parent);
                }
                else
                {
                    _notes.Add("an entity's parent was not built, so the child was left a root");
                }
            }
            else if (Parent != 0)
            {
                _asked.Parent(spawned, Parent);
            }

            if (described.Mesh >= 0
                && _meshes.TryGetValue(_image.Assets[described.Mesh].Name, out MeshId geometry)
                && _materials.TryGetValue(_image.Assets[described.Material].Name, out MaterialId surface))
            {
                _asked.Mesh(spawned, geometry, surface);
            }
        }

        /// <summary>
        /// Gives an entity's list the items its record holds: as many as its fields' values say,
        /// each starting as a new item does and given its fields' values, carried by name onto the
        /// item as this world has it where that is laid out otherwise.
        /// </summary>
        private void FillList(int entity, ulong spawned, ImageValues values, ImageComponent component, Found found)
        {
            int count = values.Fields.Length == 0 ? 0 : values.Fields[0].Count / Math.Max(1, component.Fields[values.Fields[0].Field].Count);
            byte[] items = new byte[count * found.Size];
            for (int item = 0; item < count; item++)
            {
                found.Start?.CopyTo(items, item * found.Size);
            }

            foreach (ImageFieldValues given in values.Fields)
            {
                ImageField field = component.Fields[given.Field];
                ComponentField? target = found.Map is null
                    ? new ComponentField(found.Id, field.Name, field.Offset, field.Kind, field.Count)
                    : found.Map[given.Field];
                if (target is not ComponentField into)
                {
                    continue;
                }

                int width = field.Kind.SizeOf();
                int wide = into.Kind.SizeOf();
                int each = Math.Min(field.Count, into.Count);
                bool naming = Array.Exists(found.Naming, naming => naming.Image == field.Offset && naming.World == into.Offset);
                ReadOnlySpan<byte> bytes = _image.Bytes(given.At, given.Count * width);

                for (int item = 0; item < count && (item + 1) * field.Count <= given.Count; item++)
                {
                    for (int value = 0; value < each; value++)
                    {
                        ReadOnlySpan<byte> from = bytes.Slice(((item * field.Count) + value) * width, width);
                        int to = (item * found.Size) + into.Offset + (value * wide);
                        if (naming)
                        {
                            ulong named = BinaryPrimitives.ReadUInt64LittleEndian(from);
                            if (named != 0)
                            {
                                _pointing.Add((entity, found.Id, to, (int)Math.Min(named - 1, int.MaxValue), true));
                            }

                            continue;
                        }

                        if (field.Kind == FieldKind.Text && into.Kind == FieldKind.Text)
                        {
                            BinaryPrimitives.WriteUInt64LittleEndian(items.AsSpan(to, 8), TextOf(BinaryPrimitives.ReadUInt64LittleEndian(from)));
                            continue;
                        }

                        if (field.Kind == into.Kind)
                        {
                            from.CopyTo(items.AsSpan(to, wide));
                        }
                        else
                        {
                            into.Kind.Encode(field.Kind.Decode(from), items.AsSpan(to, wide));
                        }
                    }
                }
            }

            _world.SetList(spawned, found.Id, items);
        }

        /// <summary>Lists what an entity was built as: among what was spawned, by its name, and among the roots if it has no parent.</summary>
        private void List(int entity)
        {
            ulong spawned = _entities[entity];
            if (spawned == 0)
            {
                return;
            }

            _spawned.Add(spawned);
            ImageEntity described = _image.Entities[entity];

            if (described.Name != SceneImage.None)
            {
                _named[_image.Text(described.Name)!] = spawned;
            }

            if (described.Parent < 0 ? Parent == 0 : _entities[described.Parent] == 0)
            {
                _roots.Add(spawned);
            }
        }

        /// <summary>
        /// A component of the image as this world has it: its id, what it starts as where it is made
        /// from bytes, its size, and where each of the image's fields is in it - null where it is laid
        /// out as the image has it.
        /// </summary>
        internal sealed record Found(ComponentId Id, byte[]? Start, int Size, ComponentField?[]? Map)
        {
            /// <summary>Where each of its fields naming an entity is, in the image's value and in the world's; see <see cref="ImageBuilding.Naming"/>.</summary>
            public (int Image, int World)[] Naming { get; init; } = [];

            /// <summary>Where each of its shared texts is, in the image's value and in the world's; see <see cref="ImageBuilding.Texting"/>.</summary>
            public (int Image, int World)[] Texting { get; init; } = [];
        }
    }

    /// <summary>
    /// An image's components as a world has them, the first of <see cref="ImageBuilding"/>'s stages,
    /// kept for an image built again and again, as a prefab's is for each instance: finding them asks
    /// the engine of each component several times over.
    /// </summary>
    internal sealed class ImageComponents
    {
        private readonly World _world;
        private readonly SceneImage _image;
        private readonly int _declared;

        internal ImageComponents(World world, SceneImage image, ImageBuilding.Found?[] found, Dictionary<uint, ComponentId[]> requires, string[] notes)
        {
            _world = world;
            _image = image;
            _declared = world.DeclaredVersion;
            Found = found;
            Requires = requires;
            Notes = notes;
            Adding = new (int Record, ComponentId Id, string Name)[]?[image.EntityCount];
        }

        /// <summary>Each of the image's components as the world has it, by its place among the image's; null for one not restored.</summary>
        internal ImageBuilding.Found?[] Found { get; }

        /// <summary>What Bevy puts on an entity along with each component, asked as a build first adds it.</summary>
        internal Dictionary<uint, ComponentId[]> Requires { get; }

        /// <summary>What of each of the image's entities is added rather than spawned with it, in the order it is added, worked out as a build first adds it.</summary>
        internal (int Record, ComponentId Id, string Name)[]?[] Adding { get; }

        /// <summary>What finding them said, each as often as it did, for each build to say again.</summary>
        internal string[] Notes { get; }

        /// <summary>Whether they are the image's in the world, as it declares its components still.</summary>
        internal bool Fits(World world, SceneImage image) =>
            ReferenceEquals(world, _world) && ReferenceEquals(image, _image) && world.DeclaredVersion == _declared;
    }
}
