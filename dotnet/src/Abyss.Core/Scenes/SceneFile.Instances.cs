using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Abyss.Core.Scenes;

/// <summary>
/// What a scene's prefab instances keep of their prefabs: the entities each expands to, matched
/// with what was captured, and the values an instance gives that differ from its prefab's.
/// </summary>
public static partial class SceneFile
{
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
                // Not the prefab's, so the scene put it here and the scene has to say all of it -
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

            // What Bevy works out inside an enum - a camera's aspect ratio - is neither's to differ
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
                // which the instance holds too where it says what the prefab does - or where the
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
    /// which is the enum itself - the variant, then the field.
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
    /// An enum's value, with each of <paramref name="inside"/> - see <see cref="Inside"/> - taken out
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
}
