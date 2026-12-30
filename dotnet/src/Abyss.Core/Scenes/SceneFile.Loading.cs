using System.Text.Json;

namespace Abyss.Core.Scenes;

/// <summary>
/// A scene file read and applied to a world: Apply and Open, and how each component the file names is
/// found in this world, by its name now, with its texts, its optional values and what no code declares.
/// </summary>
public static partial class SceneFile
{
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

    /// <summary>
    /// What a file gives an optional number - <c>"aspect_ratio": 1.5</c> - or optional vector -
    /// <c>"size": [14.5, 1.25]</c> - which Bevy writes bare, as the value or nothing
    /// (bevy_reflect 0.20.1, <c>src/serde/ser/enums.rs:56-60</c>), so a file holds it as numbers and not as an enum:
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
                merged.Add((id, Worded(world, id, only)));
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
            merged.Add((id, Worded(world, id, new SceneComponent { Name = name, Fields = fields })));
        }

        return merged;
    }

    /// <summary>
    /// <paramref name="component"/> as a load reads it, each string the file gives a field made what that field
    /// is here: the text of a text, <c>"Caption": "Mind the gap"</c>, and the number of the member of an enum
    /// declared in C#, <c>"Body": "Kinematic"</c>, or of each member of a flags enum, <c>"Style": "Bold, Italic"</c>.
    /// </summary>
    /// <remarks>
    /// A file is read before its components are known, and <see cref="SceneJson"/> keeps a plain string as an
    /// enum's value (<c>"Hidden"</c>) and <c>"NaN"</c>, <c>"Infinity"</c> and <c>"-Infinity"</c> as numbers; the
    /// component's field by that name, or its old one, says which: a fixed or shared text takes the string, an
    /// enum of C#'s the number its member has now, found by the name it has or one it had
    /// (<see cref="FieldChoice.FormerNames"/>). A word no member answers to is left as it was read, which a load
    /// says it could not set; a number is read as the number it is, as a file written before names were holds it.
    /// </remarks>
    internal static SceneComponent Worded(World world, ComponentId id, SceneComponent component)
    {
        List<SceneField>? fields = null;
        for (int at = 0; at < component.Fields.Count; at++)
        {
            SceneField field = component.Fields[at];
            if (Said(field) is not string text || Target(world, id, component, field) is not (ComponentField target, IReadOnlyList<FieldHint> hints))
            {
                continue;
            }

            SceneField? read = target.Kind == FieldKind.Text || (target.Kind == FieldKind.U8 && hints.Any(hint => hint.Field == target.Name && hint.Text))
                ? SceneField.Texted(field.Name, text)
                : target.Count == 1 && EnumNames.EnumOf(hints, target.Name) is { } members && EnumNames.TryValue(members, target.Kind, text, out FieldValue value)
                    ? new SceneField(field.Name, [value]) { EnumName = EnumNames.Of(members, target.Kind, value) }
                    : null;

            if (read is not null)
            {
                fields ??= [.. component.Fields];
                fields[at] = read;
            }
        }

        return fields is null ? component : new SceneComponent { Name = component.Name, Fields = fields };
    }

    /// <summary>
    /// What giving an entity's component of <paramref name="id"/> the values <paramref name="component"/> holds would
    /// write, read against the component as this world has it, as a load reads a file: each field by its name now
    /// or the one it had, a string as the text of a field that is one, an optional number as the enum it is.
    /// Nothing is written: the editor writes them as changes it can undo. What the component cannot take is said
    /// in <see cref="SceneWrites.Refused"/>, and left out.
    /// </summary>
    /// <param name="world">The world the entity is in.</param>
    /// <param name="id">The component, as this world has it.</param>
    /// <param name="component">Its values, as a scene file holds them.</param>
    internal static SceneWrites WritesOf(World world, ComponentId id, SceneComponent component)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(component);

        List<SceneNumbersWrite> numbers = [];
        List<SceneChoiceWrite> choices = [];
        List<string> refused = [];
        if (world.IsList(id))
        {
            refused.Add($"'{component.Name}' is a list, whose items are set in the Inspector");
            return new SceneWrites(numbers, choices, refused);
        }

        SceneComponent texted = Worded(world, id, component);
        ComponentLayout? layout = world.LayoutOf(id);
        HashSet<string> naming = [.. world.HintsOf(id).Where(static hint => hint.Entity).Select(static hint => hint.Field)];
        foreach (SceneField field in texted.Fields)
        {
            string? current = Current(world, id, texted, field, out bool passedOver);
            if (passedOver)
            {
                continue;
            }

            string where = field.Name.Length == 0 ? component.Name : $"{component.Name}.{field.Name}";
            if (NoMember(world, id, texted, field) is string unknown)
            {
                refused.Add(unknown);
                continue;
            }

            if (field.Choice is string chosen)
            {
                if (current is null)
                {
                    refused.Add($"'{component.Name}' has no enum called '{field.Name}'");
                }
                else
                {
                    choices.Add(new SceneChoiceWrite(current, chosen));
                }

                continue;
            }

            if (current is null && Optional(world, id, field) is { } optional)
            {
                choices.Add(new SceneChoiceWrite(optional.Path, optional.Value));
                continue;
            }

            if (layout is null)
            {
                refused.Add($"'{component.Name}' describes no fields in this world, so none of its numbers can be set");
                continue;
            }

            if (current is null)
            {
                refused.Add($"'{component.Name}' has no field called '{field.Name}'");
                continue;
            }

            ComponentField target = layout[current];
            if (!target.Kind.Writable())
            {
                refused.Add($"'{where}' is the engine's to set");
                continue;
            }

            if (target.Kind == FieldKind.Text)
            {
                numbers.Add(new SceneNumbersWrite(target, [], field.Text ?? string.Empty, Entity: false));
                continue;
            }

            // A text shorter than its room is the rest zero.
            bool shorter = field.Text is not null && field.Values.Length < target.Count;
            if (field.Values.Length != target.Count && !shorter)
            {
                refused.Add(field.Text is not null
                    ? $"'{where}' holds at most {target.Count} bytes of text, and was given {field.Values.Length}"
                    : $"'{where}' holds {target.Count} {(target.Count == 1 ? "value" : "values")}, and was given {field.Values.Length}");
                continue;
            }

            bool entity = target is { Kind: FieldKind.U64, Count: 1 } && naming.Contains(target.Name);
            if (field.Entity && !entity)
            {
                refused.Add($"'{where}' names no entity");
                continue;
            }

            numbers.Add(new SceneNumbersWrite(
                target,
                [.. field.Values, .. Enumerable.Repeat(FieldValue.Whole(0UL), target.Count - field.Values.Length)],
                null,
                entity));
        }

        return new SceneWrites(numbers, choices, refused);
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
    /// What a load says of a word a file gives an enum declared in C# that none of its members answers to,
    /// now or by a name it had - one taken out of the enum, or mistyped - which <see cref="Worded"/> left as it
    /// was read; null for any other field.
    /// </summary>
    internal static string? NoMember(World world, ComponentId id, SceneComponent component, SceneField field) =>
        Said(field) is string word
        && Target(world, id, component, field) is (ComponentField target, IReadOnlyList<FieldHint> hints)
        && EnumNames.EnumOf(hints, target.Name) is { } members
            ? $"'{component.Name}.{field.Name}' has no member called '{word}' (it has {string.Join(", ", members.Choices.Select(static choice => choice.Name))}), so it is what it starts as"
            : null;

    /// <summary>
    /// The field of this world's component a file names, by its name now or the one it had, a list's item's
    /// as well, with the hints about the component's fields; null for one it does not have.
    /// </summary>
    private static (ComponentField Field, IReadOnlyList<FieldHint> Hints)? Target(World world, ComponentId id, SceneComponent component, SceneField field)
    {
        IReadOnlyList<FieldHint> hints = world.HintsOf(id);
        ComponentField? target = world.IsList(id)
            ? TryListItemField(field.Name, out int index, out string named) && world.ListLayoutOf(id) is { } items
                ? ItemField(items, hints, component, index, named)
                : null
            : Current(world, id, component, field with { Choice = null }, out _) is string name && world.LayoutOf(id) is { } layout && layout.Has(name)
                ? layout[name]
                : null;

        return target is { } found ? (found, hints) : null;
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
}
