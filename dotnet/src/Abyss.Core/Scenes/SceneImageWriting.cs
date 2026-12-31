using System.Buffers.Binary;
using System.Text;
using Abyss.Native;

namespace Abyss.Core.Scenes;

/// <summary>Writing a scene's column image; see <see cref="SceneImage"/>.</summary>
public static partial class SceneFile
{
    /// <summary>Writes a scene's image, as <see cref="SceneImage.Write"/> says.</summary>
    internal static SceneImageWritten WriteImage(
        World world,
        SceneDocument document,
        IPrefabSource prefabs,
        Stream output,
        Action<SceneDocument>? packing = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(prefabs);
        ArgumentNullException.ThrowIfNull(output);

        if (!SceneDocument.Reads(document.Version))
        {
            throw new SceneFormatException(
                $"This scene is version {document.Version} and this build applies version {SceneDocument.CurrentVersion} alone.");
        }

        // Planned and grouped as a load plans and groups it, so the image builds the world the file
        // builds: what a load would refuse is refused here, and said the way it says it.
        var notes = new NoteBook();
        SceneExpansion expansion = PrefabExpansion.Expand(document, prefabs);
        foreach (string note in expansion.Notes)
        {
            notes.Add(note);
        }

        // The instances built in first, so what a pack does to the assets reaches theirs too; the
        // marks the expansion says of each entity stay where they are.
        packing?.Invoke(expansion.Document);

        var planning = new Planning(world, expansion, notes);
        var plans = new List<Plan>(expansion.Document.Entities.Count);
        for (int at = 0; at < expansion.Document.Entities.Count; at++)
        {
            plans.Add(planning.PlanOf(at));
        }

        var grouped = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var groups = new List<List<int>>();
        for (int at = 0; at < plans.Count; at++)
        {
            GroupOf(plans, at, grouped, groups);
        }

        byte[] image = new ImageWriting(world, planning, notes).Write(expansion.Document, plans, groups);
        output.Write(image);
        return new SceneImageWritten(plans.Count, notes.ToArray());
    }

    /// <summary>Lays a planned scene out as an image.</summary>
    private sealed class ImageWriting(World world, Planning planning, NoteBook notes)
    {
        private readonly World _world = world;
        private readonly Planning _planning = planning;
        private readonly Dictionary<uint, ComponentLayout> _layouts = planning.Layouts;
        private readonly NoteBook _notes = notes;
        private readonly Dictionary<string, uint> _strings = new(StringComparer.Ordinal);
        private readonly List<string> _texts = [];
        private readonly Dictionary<uint, int> _indices = [];
        private readonly List<Described> _components = [];
        private readonly Dictionary<uint, byte[]> _starts = [];

        public byte[] Write(SceneDocument document, List<Plan> plans, List<List<int>> groups)
        {
            // Every asset but a prefab's: its instances are built into the image already.
            var assets = new List<SceneAsset>();
            var assetAt = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (SceneAsset asset in document.Assets)
            {
                if (asset.Kind != SceneAssetKind.Prefab && assetAt.TryAdd(asset.Name, assets.Count))
                {
                    assets.Add(asset);
                }
            }

            List<Columns> columns = [.. groups.Select(group => Columned(plans, group))];
            List<Valued> values = [.. Records(plans)];

            using var file = new MemoryStream();
            using var writer = new BinaryWriter(file, Encoding.UTF8, leaveOpen: true);
            writer.Write(new byte[SceneImage.HeaderSize]);

            int componentsAt = (int)file.Position;
            foreach (Described component in _components)
            {
                writer.Write(Ref(_world.NameOf(component.Id)));
                writer.Write((component.Plain ? 1u : 0u) | (component.List ? 2u : 0u));
                writer.Write(component.Size);
                writer.Write(component.Fields.Length);
                writer.Write(component.Hash);

                foreach (ComponentField field in component.Fields)
                {
                    writer.Write(Ref(field.Name));
                    writer.Write(field.Offset);
                    writer.Write((uint)field.Kind);
                    writer.Write(field.Count);
                }
            }

            int assetsAt = (int)file.Position;
            Span<byte> identity = stackalloc byte[16];
            foreach (SceneAsset asset in assets)
            {
                writer.Write((uint)asset.Kind);
                writer.Write(Ref(asset.Name));
                writer.Write(Ref(asset.Path));
                asset.Guid.Value.TryWriteBytes(identity);
                writer.Write(identity);
                writer.Write(asset.Material is null ? 0u : 1u);

                if (asset.Material is SceneMaterial material)
                {
                    writer.Write(material.BaseColor.R);
                    writer.Write(material.BaseColor.G);
                    writer.Write(material.BaseColor.B);
                    writer.Write(material.BaseColor.A);
                    writer.Write(material.Emissive.R);
                    writer.Write(material.Emissive.G);
                    writer.Write(material.Emissive.B);
                    writer.Write(material.Emissive.A);
                    writer.Write(material.Metallic);
                    writer.Write(material.Roughness);
                    writer.Write(material.Reflectance);
                    writer.Write(material.AlphaCutoff);
                    writer.Write(material.TilingX);
                    writer.Write(material.TilingY);
                    writer.Write(material.OffsetX);
                    writer.Write(material.OffsetY);
                    writer.Write((material.Unlit ? 1u : 0u) | (material.DoubleSided ? 2u : 0u) | (material.FlipNormalMapY ? 4u : 0u) | (material.VertexColors ? 8u : 0u));
                    writer.Write((uint)material.Transparency);
                    writer.Write(Ref(material.Texture));
                    writer.Write(Ref(material.EmissiveTexture));
                    writer.Write(Ref(material.MetallicRoughnessTexture));
                    writer.Write(Ref(material.NormalMapTexture));
                    writer.Write(Ref(material.OcclusionTexture));
                    writer.Write((uint)material.Uv1Textures);
                }
            }

            int entitiesAt = (int)file.Position;
            for (int at = 0; at < plans.Count; at++)
            {
                SceneEntity source = plans[at].Source;
                writer.Write(Ref(source.Name));
                writer.Write(ParentOf(plans, at));

                // Drawn only with both a mesh and a material, as a load draws it.
                bool drawn = source.Mesh is string mesh && source.Material is string material
                    && assetAt.TryGetValue(mesh, out int shape) && assets[shape].Kind == SceneAssetKind.Mesh
                    && assetAt.TryGetValue(material, out int surface) && assets[surface].Kind == SceneAssetKind.Material;
                writer.Write(drawn ? assetAt[source.Mesh!] : -1);
                writer.Write(drawn ? assetAt[source.Material!] : -1);
            }

            int groupsAt = (int)file.Position;
            foreach (Columns group in columns)
            {
                writer.Write(group.Components.Length);
                writer.Write(group.Members.Count);
                foreach (int component in group.Components)
                {
                    writer.Write(component);
                }

                foreach (int member in group.Members)
                {
                    writer.Write(member);
                }

                foreach (byte[] column in group.Bytes)
                {
                    writer.Write(new byte[SceneImage.Aligned((int)file.Position) - (int)file.Position]);
                    writer.Write(column);
                }
            }

            int valuesAt = (int)file.Position;
            foreach (Valued record in values)
            {
                writer.Write(record.Entity);
                writer.Write(record.Component);
                writer.Write(record.Fields.Count);
                writer.Write(record.Choices.Count);

                foreach ((int field, int count, byte[] bytes) in record.Fields)
                {
                    writer.Write(field);
                    writer.Write(count);
                    writer.Write(bytes);
                    writer.Write(new byte[((bytes.Length + 3) & ~3) - bytes.Length]);
                }

                foreach ((string path, string choice) in record.Choices)
                {
                    writer.Write(Ref(path));
                    writer.Write(Ref(choice));
                }
            }

            // The strings last, since everything before them names them.
            int stringsAt = (int)file.Position;
            byte[][] texts = [.. _texts.Select(static text => Encoding.UTF8.GetBytes(text))];
            int heap = 0;
            foreach (byte[] text in texts)
            {
                writer.Write(heap);
                writer.Write(text.Length);
                heap += text.Length + 1;
            }

            foreach (byte[] text in texts)
            {
                writer.Write(text);
                writer.Write((byte)0);
            }

            writer.Flush();
            byte[] image = file.ToArray();

            Span<byte> header = image.AsSpan(0, SceneImage.HeaderSize);
            SceneImage.Magic.CopyTo(header);
            int[] counts =
            [
                SceneImage.CurrentVersion, plans.Count, _components.Count, assets.Count, columns.Count, values.Count,
                _texts.Count, componentsAt, assetsAt, entitiesAt, groupsAt, valuesAt, stringsAt, image.Length,
            ];

            for (int at = 0; at < counts.Length; at++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(header[(8 + (at * 4))..], counts[at]);
            }

            return image;
        }

        /// <summary>The image's entity a plan's parent is, or -1 for none, saying so of one that names nothing.</summary>
        private int ParentOf(List<Plan> plans, int at)
        {
            if (plans[at].Source.Parent is not int parent)
            {
                return -1;
            }

            if (parent >= 0 && parent < plans.Count)
            {
                return parent;
            }

            _notes.Add("an entity's parent was not built, so the child was left a root");
            return -1;
        }

        /// <summary>A group's columns: each component made from bytes, every member's value of it laid out as the world keeps it.</summary>
        private Columns Columned(List<Plan> plans, List<int> members)
        {
            ComponentId[] ids = plans[members[0]].Components;
            int[] components = [.. ids.Select(id => Index(id, plain: true))];
            var bytes = new byte[ids.Length][];

            for (int column = 0; column < ids.Length; column++)
            {
                ComponentId id = ids[column];
                int size = _components[components[column]].Size;
                byte[] start = Start(id);
                var laid = new byte[size * members.Count];

                for (int member = 0; member < members.Count; member++)
                {
                    Span<byte> row = laid.AsSpan(member * size, size);
                    start.AsSpan(0, Math.Min(start.Length, size)).CopyTo(row);
                    Lay(id, plans[members[member]], column, row);
                }

                bytes[column] = laid;
            }

            return new Columns(components, members, bytes);
        }

        /// <summary>What a component made from bytes starts as, asked once.</summary>
        private byte[] Start(ComponentId id)
        {
            if (!_starts.TryGetValue(id.Value, out byte[]? start))
            {
                start = _world.StartOf(id);
                _starts[id.Value] = start;
            }

            return start;
        }

        /// <summary>Writes the values a file gives one component of a plan into its row, as the fill writes them into the world.</summary>
        /// <remarks>
        /// An entity is written as its place among the image's entities and one more, 0 for none: the
        /// image is built into entities that are not there yet, and its build gives each field the
        /// entity spawned there once all of them are.
        /// </remarks>
        private void Lay(ComponentId id, Plan plan, int column, Span<byte> row)
        {
            SceneComponent component = plan.Valued[column];
            _layouts.TryGetValue(id.Value, out ComponentLayout? layout);
            if (layout is null && component.Fields.Exists(field => field.Choice is null && Optional(_world, id, field) is null))
            {
                _notes.Add(
                    $"'{component.Name}' describes no fields in this world, so the numbers in " +
                    "the scene were not written");
            }

            foreach (SceneField field in component.Fields)
            {
                string? current = Current(_world, id, component, field, out bool passedOver);
                if (passedOver)
                {
                    continue;
                }

                if (NoMember(_world, id, component, field) is string unknown)
                {
                    _notes.Add(unknown);
                    continue;
                }

                // An enum's bytes are not among the fields a layout describes: it goes in the
                // component's value record, set once the column has spawned it; see `Records`.
                if (Chosen(id, component, field, current) is not null)
                {
                    continue;
                }

                if (layout is null || Target(component, field, current, layout) is not ComponentField target)
                {
                    continue;
                }

                int width = target.Kind.SizeOf();
                int count = Math.Min(target.Count, field.Values.Length);
                if (_planning.Names(id, target))
                {
                    int named = count == 1 ? _planning.Named(plan.At, component.Name, target.Name, field.Values[0]) : -1;
                    BinaryPrimitives.WriteUInt64LittleEndian(row.Slice(target.Offset, 8), (ulong)(named + 1));
                    continue;
                }

                if (target.Kind == FieldKind.Text)
                {
                    BinaryPrimitives.WriteUInt64LittleEndian(row.Slice(target.Offset, 8), TextAt(field.Text));
                    continue;
                }

                for (int value = 0; value < count; value++)
                {
                    target.Kind.Encode(field.Values[value], row.Slice(target.Offset + (value * width), width));
                }

                // A text shorter than its room is the rest zero.
                if (field.Text is not null && count < target.Count)
                {
                    row.Slice(target.Offset + (count * width), (target.Count - count) * width).Clear();
                }
            }
        }

        /// <summary>The field a value goes into, saying so where there is none or where the counts differ, as the fill says it.</summary>
        private ComponentField? Target(SceneComponent component, SceneField field, string? current, ComponentLayout layout)
        {
            if (current is not string name)
            {
                _notes.Add(
                    $"'{component.Name}' has no field called '{field.Name}' in this " +
                    "world, so that value was dropped");
                return null;
            }

            ComponentField target = layout[name];

            // A shared text is its string, however long: the one handle it is made as it is built.
            if (target.Kind != FieldKind.Text && field.Values.Length != target.Count && !(field.Text is not null && field.Values.Length < target.Count))
            {
                _notes.Add(
                    $"'{component.Name}.{name}' holds {target.Count} values here " +
                    $"and {field.Values.Length} in the scene");
            }

            return target;
        }

        /// <summary>
        /// The enum a file's field sets, by where it is in the component, as a load sets it: a choice, or
        /// an optional number, which a file holds bare; null for a field that is neither, and for a word
        /// no member of an enum declared in C# answers to, which <see cref="Lay"/> says.
        /// </summary>
        private (string Path, string Choice)? Chosen(ComponentId id, SceneComponent component, SceneField field, string? current) =>
            field.Choice is string chosen ? (NoMember(_world, id, component, field) is null ? (current ?? field.Name, chosen) : null)
            : current is null && Optional(_world, id, field) is { } optional ? (optional.Path, optional.Value)
            : null;

        /// <summary>
        /// What every entity holds of the components Bevy or a plugin makes, and the enums of those
        /// made from bytes, which their columns cannot hold, an entity at a time.
        /// </summary>
        private IEnumerable<Valued> Records(List<Plan> plans)
        {
            for (int at = 0; at < plans.Count; at++)
            {
                Plan plan = plans[at];
                for (int column = 0; column < plan.Components.Length; column++)
                {
                    ComponentId id = plan.Components[column];
                    var choices = new List<(string Path, string Choice)>();
                    foreach (SceneField field in plan.Valued[column].Fields)
                    {
                        string? current = Current(_world, id, plan.Valued[column], field, out bool passedOver);
                        if (!passedOver && Chosen(id, plan.Valued[column], field, current) is { } choice)
                        {
                            choices.Add(choice);
                        }
                    }

                    if (choices.Count > 0)
                    {
                        yield return new Valued(at, Index(id, plain: true), [], choices);
                    }
                }

                foreach ((ComponentId id, SceneComponent component) in plan.Added)
                {
                    if (_world.IsList(id))
                    {
                        yield return ListRecord(at, plans[at], id, component);
                        continue;
                    }

                    int index = Index(id, plain: false);
                    var fields = new List<(int Field, int Count, byte[] Bytes)>();
                    var choices = new List<(string Path, string Choice)>();

                    _layouts.TryGetValue(id.Value, out ComponentLayout? layout);
                    if (layout is null && component.Fields.Exists(field => field.Choice is null && Optional(_world, id, field) is null))
                    {
                        _notes.Add(
                            $"'{component.Name}' describes no fields in this world, so the numbers in " +
                            "the scene were not written");
                    }

                    foreach (SceneField field in component.Fields)
                    {
                        string? current = Current(_world, id, component, field, out bool passedOver);
                        if (passedOver)
                        {
                            continue;
                        }

                        if (Chosen(id, component, field, current) is { } choice)
                        {
                            choices.Add(choice);
                            continue;
                        }

                        if (layout is null || Target(component, field, current, layout) is not ComponentField target)
                        {
                            continue;
                        }

                        int width = target.Kind.SizeOf();
                        int count = Math.Min(target.Count, field.Values.Length);

                        // An entity by its place among the image's and one more, as a column holds one.
                        if (_planning.Names(id, target))
                        {
                            int named = count == 1 ? _planning.Named(plans[at].At, component.Name, target.Name, field.Values[0]) : -1;
                            var place = new byte[8];
                            BinaryPrimitives.WriteUInt64LittleEndian(place, (ulong)(named + 1));
                            fields.Add((Array.IndexOf([.. layout.Fields], target), 1, place));
                            continue;
                        }

                        var bytes = new byte[count * width];
                        for (int value = 0; value < count; value++)
                        {
                            target.Kind.Encode(field.Values[value], bytes.AsSpan(value * width, width));
                        }

                        fields.Add((Array.IndexOf([.. layout.Fields], target), count, bytes));
                    }

                    yield return new Valued(at, index, fields, choices);
                }
            }
        }

        /// <summary>
        /// An entity's list as the image holds it: each field of its items a field of the record, every
        /// item's value of it one after another, as many values as the items have, from which a load
        /// knows how many items there are. Each item starts as a new one does and holds what the
        /// file gives it; an entity as its place among the image's and one more.
        /// </summary>
        private Valued ListRecord(int at, Plan plan, ComponentId id, SceneComponent component)
        {
            int index = Index(id, plain: false);
            ListLayout layout = _world.ListLayoutOf(id)!;
            IReadOnlyList<FieldHint> hints = _world.HintsOf(id);
            int count = ListCountOf(component);
            int size = layout.ItemSize;
            byte[] start = _world.StartOf(id);
            byte[] items = new byte[count * size];
            for (int item = 0; item < count; item++)
            {
                start.CopyTo(items, item * size);
            }

            foreach (SceneField field in component.Fields)
            {
                if (field.Name == ListCount)
                {
                    continue;
                }

                if (!TryListItemField(field.Name, out int item, out string named) || item >= count)
                {
                    _notes.Add($"'{component.Name}.{field.Name}' is no field of the {count} items it holds, so that value was dropped");
                    continue;
                }

                if (ItemField(layout, hints, component, item, named) is not { } target)
                {
                    _notes.Add($"'{component.Name}' has no item field called '{named}' in this world, so '{field.Name}' was dropped");
                    continue;
                }

                Span<byte> place = items.AsSpan((item * size) + target.Offset);
                int width = target.Kind.SizeOf();
                int values = Math.Min(target.Count, field.Values.Length);
                if (target.Kind == FieldKind.Text)
                {
                    BinaryPrimitives.WriteUInt64LittleEndian(place, TextAt(field.Text));
                    continue;
                }

                if (_planning.Names(id, target))
                {
                    int whose = values == 1 ? _planning.Named(plan.At, component.Name, field.Name, field.Values[0]) : -1;
                    BinaryPrimitives.WriteUInt64LittleEndian(place, (ulong)(whose + 1));
                    continue;
                }

                for (int value = 0; value < values; value++)
                {
                    target.Kind.Encode(field.Values[value], place.Slice(value * width, width));
                }

                if (field.Text is not null && values < target.Count)
                {
                    place.Slice(values * width, (target.Count - values) * width).Clear();
                }
            }

            var fields = new List<(int Field, int Count, byte[] Bytes)>();
            for (int f = 0; f < layout.Fields.Count && count > 0; f++)
            {
                ComponentField field = layout.Fields[f];
                int length = field.Kind.SizeOf() * field.Count;
                var column = new byte[count * length];
                for (int item = 0; item < count; item++)
                {
                    items.AsSpan((item * size) + field.Offset, length).CopyTo(column.AsSpan(item * length));
                }

                fields.Add((f, count * field.Count, column));
            }

            return new Valued(at, index, fields, []);
        }

        /// <summary>A shared text as the image holds it: its place among the image's strings and one more, zero for none.</summary>
        private ulong TextAt(string? text) => string.IsNullOrEmpty(text) ? 0UL : Ref(text) + 1UL;

        /// <summary>A component's place in the image, described the first time it is met: a list's as its item.</summary>
        private int Index(ComponentId id, bool plain)
        {
            if (_indices.TryGetValue(id.Value, out int index))
            {
                return index;
            }

            ListLayout? item = _world.ListLayoutOf(id);
            _layouts.TryGetValue(id.Value, out ComponentLayout? layout);
            int size = item?.ItemSize ?? _world.SizeOf(id) ?? 0;
            ComponentField[] fields = [.. item?.Fields ?? layout?.Fields ?? []];

            index = _components.Count;
            _indices[id.Value] = index;
            _components.Add(new Described(id, plain, size, fields, SceneImage.LayoutHash(size, fields.Select(static field => (field.Name, field.Offset, field.Kind, field.Count)))) { List = item is not null });
            return index;
        }

        /// <summary>A string's place among the image's, added the first time it is met; <see cref="SceneImage.None"/> for none.</summary>
        private uint Ref(string? text)
        {
            if (text is null)
            {
                return SceneImage.None;
            }

            if (!_strings.TryGetValue(text, out uint reference))
            {
                reference = (uint)_texts.Count;
                _strings[text] = reference;
                _texts.Add(text);
            }

            return reference;
        }

        private sealed record Described(ComponentId Id, bool Plain, int Size, ComponentField[] Fields, byte[] Hash)
        {
            /// <summary>Whether it is a list, its size and fields its item's.</summary>
            public bool List { get; init; }
        }

        private sealed record Columns(int[] Components, List<int> Members, byte[][] Bytes);

        private sealed record Valued(int Entity, int Component, List<(int Field, int Count, byte[] Bytes)> Fields, List<(string Path, string Choice)> Choices);
    }
}
