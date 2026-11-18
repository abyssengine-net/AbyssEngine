namespace Abyss.Core.Scenes;

/// <summary>A scene as it exists in a file: entities, what each one carries, and what they are drawn with.</summary>
/// <remarks>
/// A document, not a world: it holds no entity, component or asset id, each meaningful only in the
/// process that made it, only names, paths and keys of its own. <see cref="SceneFile"/> translates both
/// ways, so a document can be built and compared in a test with no world.
/// </remarks>
public sealed class SceneDocument
{
    /// <summary>The newest format version this build writes, and reads; a later file is refused, not half read.</summary>
    /// <remarks>
    /// 7: an entity's transform and visibility as fields of its own, no <c>GlobalTransform</c>, and no
    /// component another brings back as it is. 8: no field holding what a load starts it as. 9: an enum
    /// written as what differs of it. 10: an instance added inside another (<see cref="SceneOverride.Prefab"/>).
    /// 11: a part named through the instance holding it (<see cref="NamesThrough"/>). 12: components an
    /// instance took off (<see cref="SceneEntity.Removed"/>). 13: a UI corner's two radii and a generic font
    /// family as Bevy 0.20 holds them (<see cref="SceneJson"/>). A file is written at the oldest that holds
    /// it (<see cref="WrittenAt"/>).
    /// </remarks>
    public const int CurrentVersion = 13;

    /// <summary>
    /// The oldest format version this build still reads: 6 and 7 hold nothing 8 cannot, and 8's enums,
    /// written whole, read as 9's naming all of their variant's fields.
    /// </summary>
    public const int OldestReadable = 6;

    /// <summary>Whether this build reads a file written at <paramref name="version"/>.</summary>
    /// <param name="version">The version the file says it was written at.</param>
    public static bool Reads(int version) => version is >= OldestReadable and <= CurrentVersion;

    /// <summary>
    /// The version <paramref name="document"/> is written at: the oldest that holds all it says, 9 at least,
    /// so a file opens in an older build where it can and a project's files are not rewritten for a change
    /// none of them uses. See <see cref="CurrentVersion"/>.
    /// </summary>
    /// <param name="document">The document about to be written.</param>
    public static int WrittenAt(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        // What an entity that is no instance says it took off, and its overrides, are not written
        // (SceneJson.WriteEntity), so they ask for no version.
        List<SceneEntity> instances = document.Entities.FindAll(entity => entity.Prefab is not null);
        return document.Entities.Exists(entity => BevyTwenty(entity.Components)) || instances.Exists(entity => HoldsBevyTwenty(entity.Overrides)) ? CurrentVersion
            : instances.Exists(entity => entity.Removed.Count > 0 || Removes(entity.Overrides)) ? 12
            : document.NamesThrough ? 11
            : instances.Exists(entity => entity.Overrides.Exists(over => over.Prefab is not null)) ? 10
            : 9;

        static bool Removes(List<SceneOverride> overrides) =>
            overrides.Exists(over => over.Removed.Count > 0 || Removes(over.Overrides));

        static bool HoldsBevyTwenty(List<SceneOverride> overrides) =>
            overrides.Exists(over => BevyTwenty(over.Components) || HoldsBevyTwenty(over.Overrides));

        static bool BevyTwenty(List<SceneComponent> components) =>
            components.Exists(component =>
                (component.Name == "Node" && component.Fields.Exists(field => field.Name.StartsWith("border_radius.", StringComparison.Ordinal) && field.Name.Count(dot => dot == '.') == 2))
                || (component.Name == "TextFont" && component.Fields.Exists(field => field.Name == "font" && field.Choice?.Contains("\"Generic\"", StringComparison.Ordinal) == true)));
    }

    /// <summary>
    /// The components a scene leaves for the engine to recompute: <c>GlobalTransform</c>, derived every frame
    /// from the transforms. A load brings it back with the transform, which requires it (bevy_transform
    /// 0.19.1, <c>src/components/transform.rs:75</c>).
    /// </summary>
    public static IReadOnlySet<string> Derived { get; } =
        new HashSet<string>(StringComparer.Ordinal) { "GlobalTransform" };

    /// <summary>The components a load supplies itself, and a capture therefore leaves out.</summary>
    /// <remarks>
    /// <c>InScene</c>, a scene entity meaningless outside its run, which the load gives every entity it
    /// builds; <c>PrefabInstance</c>, <c>SceneEntityId</c> and <c>UiTemplate</c>, which the file already says
    /// as <see cref="SceneEntity.Prefab"/> and <see cref="SceneEntity.Id"/>.
    /// </remarks>
    public static IReadOnlySet<string> Assigned { get; } =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "InScene",
            "PrefabInstance",
            "PrefabPart",
            "SceneEntityId",
            "UiTemplate",
        };

    /// <summary>The format version this document was written at.</summary>
    public int Version { get; init; } = CurrentVersion;

    /// <summary>
    /// Whether an instance's overrides in it name a part through an instance that holds it, which
    /// a build before version 11 would find nothing of: set by a capture that names one so, and by
    /// reading a file of version 11; see <see cref="WrittenAt"/>.
    /// </summary>
    public bool NamesThrough { get; set; }

    /// <summary>
    /// For a UI document, the name of the class the build makes of it — <c>MainMenu</c> — kept in the
    /// file so the class keeps its name as the file is renamed; null for a scene or a prefab.
    /// </summary>
    public string? UiClass { get; set; }

    /// <summary>Everything the entities refer to, by the keys they refer to it with.</summary>
    public List<SceneAsset> Assets { get; } = [];

    /// <summary>The entities, in the order they were captured.</summary>
    public List<SceneEntity> Entities { get; } = [];

    /// <summary>
    /// Gives every field that names a file (<see cref="SceneField.Reference"/>) the identity the file has now:
    /// its own where <paramref name="database"/> knows it, otherwise that of the file at the path written
    /// beside it, so a file given a new identity is still found. What neither finds keeps its identity.
    /// </summary>
    public void ResolveReferences(AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);

        if (database.Root.Length == 0)
        {
            return;
        }

        foreach (SceneEntity entity in Entities)
        {
            Resolve(entity.Components, database);
            Resolve(entity.Overrides, database);
        }
    }

    /// <summary>
    /// What a load says of each id two of its entities have, as a file edited by hand or merged can hold:
    /// that what names the id finds only one of them.
    /// </summary>
    /// <param name="where">The file, as a note names it; null for the one being loaded.</param>
    internal IEnumerable<string> RepeatedIds(string? where)
    {
        var first = new Dictionary<ulong, int>();
        for (int at = 0; at < Entities.Count; at++)
        {
            if (Entities[at].Id is ulong id && !first.TryAdd(id, at))
            {
                string within = where is null ? string.Empty : $"in '{where}', ";
                yield return $"{within}{Called(first[id])} and {Called(at)} are both entity {id}, so what names it finds only " +
                    "one of them: write another id for one of them in the file";
            }
        }

        string Called(int at) => Entities[at].Name is { Length: > 0 } name ? $"'{name}'" : "an entity with no name";
    }

    private static void Resolve(List<SceneOverride> overrides, AssetDatabase database)
    {
        foreach (SceneOverride over in overrides)
        {
            Resolve(over.Components, database);
            Resolve(over.Overrides, database);
        }
    }

    private static void Resolve(List<SceneComponent> components, AssetDatabase database)
    {
        foreach (SceneComponent component in components)
        {
            for (int at = 0; at < component.Fields.Count; at++)
            {
                if (component.Fields[at] is { Reference: { } reference } field
                    && Found(reference, database) is var id
                    && id != reference.Guid)
                {
                    component.Fields[at] = SceneField.Referring(field.Name, reference.Kind, id, database.PathOf(id) ?? reference.Path);
                }
            }
        }
    }

    /// <summary>The identity a reference names now: its own if it is known, the file at its path's if not.</summary>
    private static AssetGuid Found(SceneReference reference, AssetDatabase database)
    {
        if (reference.Guid.Known && database.PathOf(reference.Guid) is not null)
        {
            return reference.Guid;
        }

        return reference.Path is { } path && database.IdOf(path) is { Known: true } there ? there : reference.Guid;
    }
}

/// <summary>What kind of thing a <see cref="SceneAsset"/> is.</summary>
public enum SceneAssetKind
{
    /// <summary>A file under the asset root, which the engine loads by path.</summary>
    Image,

    /// <summary>A surface, written out in full because all of it is numbers.</summary>
    Material,

    /// <summary>
    /// Geometry, by a path when it came from a file and by name alone when it did not.
    /// </summary>
    Mesh,

    /// <summary>Another scene, built inside this one: a prefab is a scene file and nothing else, so nesting needs nothing more.</summary>
    Prefab,
}

/// <summary>
/// Something the scene's entities refer to, under a key local to the file: an image, by its path; a
/// material, by its path where it came from a model, else by its numbers; a mesh, by its path where
/// loaded, else by a name its game supplies (one nobody supplies is reported).
/// </summary>
public sealed class SceneAsset
{
    /// <summary>The key entities refer to this by, unique within the document.</summary>
    public required string Name { get; init; }

    /// <summary>Which of the three kinds this is.</summary>
    public required SceneAssetKind Kind { get; init; }

    /// <summary>
    /// Where the file is, relative to the asset root, or <c>null</c> for something a program built or
    /// described, which only its own game can open: always set for an image.
    /// </summary>
    public string? Path { get; init; }

    /// <summary>What the file is called, as opposed to where it is.</summary>
    /// <remarks>
    /// The file's own identity, from its sidecar, so a scene survives the file being moved or renamed. Both
    /// it and <see cref="Path"/> are written, and the identity wins; the path answers where no database
    /// is behind it or the sidecar is lost. A container's label, <c>#Mesh0/Primitive0</c>, is the path's.
    /// </remarks>
    public AssetGuid Guid { get; init; }

    /// <summary>
    /// What the surface looks like, for a <see cref="SceneAssetKind.Material"/> somebody
    /// described. <c>null</c> for one that came from a file, which carries a
    /// <see cref="Path"/> instead.
    /// </summary>
    public SceneMaterial? Material { get; init; }
}

/// <summary>
/// A surface, in the part of PBR that is numbers: init properties for its sixteen, each defaulting to
/// Bevy's, so a file saying nothing of one means the default. See <c>MaterialSpec</c>.
/// </summary>
public sealed record SceneMaterial
{
    /// <summary>Linear red, 0 to 1.</summary>
    public float Red { get; init; } = 1f;

    /// <summary>Linear green, 0 to 1.</summary>
    public float Green { get; init; } = 1f;

    /// <summary>Linear blue, 0 to 1.</summary>
    public float Blue { get; init; } = 1f;

    /// <summary>Opacity, 0 to 1.</summary>
    public float Alpha { get; init; } = 1f;

    /// <summary>Linear red the surface emits regardless of lighting.</summary>
    public float EmissiveRed { get; init; }

    /// <summary>Linear green the surface emits regardless of lighting.</summary>
    public float EmissiveGreen { get; init; }

    /// <summary>Linear blue the surface emits regardless of lighting.</summary>
    public float EmissiveBlue { get; init; }

    /// <summary>Emissive alpha, which Bevy carries and does not blend with.</summary>
    public float EmissiveAlpha { get; init; } = 1f;

    /// <summary>0 for a dielectric, 1 for a metal.</summary>
    public float Metallic { get; init; }

    /// <summary>0 for a mirror, 1 for chalk.</summary>
    public float Roughness { get; init; } = 0.5f;

    /// <summary>How much light a non-metal reflects head on.</summary>
    public float Reflectance { get; init; } = 0.5f;

    /// <summary>The threshold <see cref="AlphaKind.Mask"/> compares against.</summary>
    public float AlphaCutoff { get; init; } = 0.5f;

    /// <summary>Whether to ignore lighting entirely.</summary>
    public bool Unlit { get; init; }

    /// <summary>Whether both faces of every triangle are drawn.</summary>
    public bool DoubleSided { get; init; }

    /// <summary>Whether the normal map's green channel points the other way.</summary>
    public bool FlipNormalMapY { get; init; }

    /// <summary>Which transparency rule the surface is drawn under.</summary>
    public AlphaKind Transparency { get; init; } = AlphaKind.Opaque;

    /// <summary>
    /// The key of the image asset to tint by, or <c>null</c> for an untextured surface: a key, so materials
    /// sharing a texture share one load, as every slot below.
    /// </summary>
    public string? Texture { get; init; }

    /// <summary>The key of the image asset whose colors are emitted.</summary>
    public string? EmissiveTexture { get; init; }

    /// <summary>The key of the image asset holding roughness and metalness.</summary>
    public string? MetallicRoughnessTexture { get; init; }

    /// <summary>The key of the image asset holding tangent-space normals.</summary>
    public string? NormalMapTexture { get; init; }

    /// <summary>The key of the image asset whose red channel darkens ambient light.</summary>
    public string? OcclusionTexture { get; init; }
}

/// <summary>One entity, and everything about it a file can hold.</summary>
public sealed class SceneEntity
{
    /// <summary>What this entity is called inside this document, for something else to refer to.</summary>
    /// <remarks>
    /// A number the document owns, minted when the entity is first written and carried back into the world,
    /// so a scene instancing this one as a prefab names the same entity after it is edited, reordered or
    /// added to. Forty-eight random bits: two documents edited apart do not collide, and every JSON reader,
    /// one parsing numbers as doubles too, holds it exactly. <c>null</c> for a document from before ids, or
    /// one built by hand: such an entity cannot be overridden.
    /// </remarks>
    public ulong? Id { get; init; }

    /// <summary>What the entity is called, or <c>null</c> if nothing named it.</summary>
    public string? Name { get; init; }

    /// <summary>
    /// The index in <see cref="SceneDocument.Entities"/> of this one's parent: a position in the file's own
    /// array, self-contained as a glTF accessor index is.
    /// </summary>
    public int? Parent { get; init; }

    /// <summary>The key of the mesh asset this entity is drawn with, if any.</summary>
    public string? Mesh { get; init; }

    /// <summary>The key of the material asset this entity is drawn with, if any.</summary>
    public string? Material { get; init; }

    /// <summary>The key of the prefab this entity is an instance of, or <c>null</c> for an ordinary entity.</summary>
    /// <remarks>
    /// One entity in the file and a subtree in the world: the prefab is built and this entity put in its root's
    /// place, so changing the prefab changes every instance. What it says overrides the root's: its
    /// <see cref="Components"/> merged field by field, its <see cref="Name"/>, <see cref="Mesh"/> and
    /// <see cref="Material"/> where set. Deeper changes are in <see cref="Overrides"/>, by <see cref="Id"/>.
    /// </remarks>
    public string? Prefab { get; init; }

    /// <summary>
    /// What this scene changed or added below the root of the instance, or empty; dropped where
    /// <see cref="Prefab"/> is not set. See <see cref="SceneOverride"/>.
    /// </summary>
    public List<SceneOverride> Overrides { get; init; } = [];

    /// <summary>What the entity carries, in name order.</summary>
    public List<SceneComponent> Components { get; init; } = [];

    /// <summary>
    /// For an instance, the components of its prefab's root it took off, by name, or empty; see
    /// <see cref="SceneOverride.Removed"/>.
    /// </summary>
    public List<string> Removed { get; init; } = [];
}

/// <summary>One thing a scene changed, or added, below the root of a prefab instance.</summary>
/// <remarks>
/// Without a <see cref="Parent"/>, a change to the entity the prefab has under that <see cref="Id"/>; with
/// one, a new entity hung under the entity it names, resolved against the same ids. One naming nothing
/// is a note: the scene opens without it, as a prefab edited elsewhere may lose an entity.
/// </remarks>
public sealed class SceneOverride
{
    /// <summary>
    /// Which entity of the instance this is about (<see cref="SceneEntity.Id"/>): the prefab's id for a
    /// change, one this scene minted for an addition, which a later addition hangs under.
    /// </summary>
    public required ulong Id { get; init; }

    /// <summary>
    /// The id of the entity this one hangs from, which makes it an addition; <c>null</c> for a change. One
    /// naming nothing is a note, and the entity hangs off the instance's root rather than being lost.
    /// </summary>
    public ulong? Parent { get; init; }

    /// <summary>What to call it, or <c>null</c> to leave the prefab's name alone.</summary>
    public string? Name { get; init; }

    /// <summary>The mesh asset's key in this document, or <c>null</c> to follow the prefab.</summary>
    public string? Mesh { get; init; }

    /// <summary>The material asset's key in this document, or <c>null</c> to follow the prefab.</summary>
    public string? Material { get; init; }

    /// <summary>The fields that differ, merged over the prefab's the way the root's are.</summary>
    public List<SceneComponent> Components { get; init; } = [];

    /// <summary>
    /// For an addition that is an instance of a prefab, the prefab asset's key in this document; <c>null</c>
    /// for a change, and for an entity of the scene's own.
    /// </summary>
    /// <remarks>
    /// Built of its prefab as an instance in the scene is: <see cref="Name"/>, <see cref="Mesh"/>,
    /// <see cref="Material"/> and <see cref="Components"/> change its root, <see cref="Overrides"/> what is
    /// below. The scene's own instance, unpacked, moved and deleted as one. Version 10 and later.
    /// </remarks>
    public string? Prefab { get; init; }

    /// <summary>
    /// For an added instance, what this scene changed or added below its root, or empty; see
    /// <see cref="SceneEntity.Overrides"/>.
    /// </summary>
    public List<SceneOverride> Overrides { get; init; } = [];

    /// <summary>
    /// For a change, the components the prefab gives the entity that the scene took off, by name, or empty;
    /// for an added instance, those of its prefab's root.
    /// </summary>
    /// <remarks>
    /// Taken off before <see cref="Components"/> is merged, so one taken off and put on again is the
    /// scene's own. The mesh and material are taken off as <c>Mesh3d</c> and <c>MeshMaterial3d</c>.
    /// Version 12 and later.
    /// </remarks>
    public List<string> Removed { get; init; } = [];
}

/// <summary>One component on an entity, and the values of the fields the engine describes.</summary>
public sealed class SceneComponent
{
    /// <summary>The component's registered name, which is what survives being written down.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The fields and their values, or empty: the component is <see cref="SceneDocument.Derived">derived</see>,
    /// or describes no fields.
    /// </summary>
    public List<SceneField> Fields { get; init; } = [];
}

/// <summary>One field of one component, with as many values as the field holds.</summary>
/// <param name="Name">
/// The field's name as the engine describes it, which for a flattened vector is dotted —
/// <c>translation.x</c>.
/// </param>
/// <param name="Values">
/// One value for a scalar, N for an array: a whole number exactly, every bit of a 64-bit one, and a
/// fraction as a double; see <see cref="FieldValue"/>. Empty for an enum.
/// </param>
/// <param name="Choice">
/// For an enum the component holds, its value as JSON as Bevy's reflection writes it —
/// <c>"Hidden"</c>, or <c>{"Srgba":{"red":1.0,...}}</c> — with <see cref="Name"/> its path, which
/// is empty for a component that is an enum itself. Null for a number. A scene may leave fields of
/// its variant out, as it leaves out a field a load gives as it is:
/// <c>{"Perspective":{"fov":0.5}}</c>; see <see cref="World.SetChoice"/>. See
/// <see cref="ComponentChoice"/>.
/// </param>
public sealed record SceneField(string Name, FieldValue[] Values, string? Choice = null)
{
    /// <summary>
    /// For a field that names an asset, a <see cref="PrefabRef"/> or an Audio Source's clip, the file it names,
    /// written in place of its two numbers; null for any other field. <see cref="Values"/> are still the
    /// identity's halves, so what works on numbers is unchanged; the path finds a file whose identity is
    /// not known (<see cref="SceneDocument.ResolveReferences"/>).
    /// </summary>
    public SceneReference? Reference { get; init; }

    /// <summary>A field naming the prefab or model of <paramref name="id"/>, at <paramref name="path"/> as far as is known.</summary>
    /// <param name="name">The field's name.</param>
    /// <param name="id">The file's identity, which the field holds.</param>
    /// <param name="path">Where the file is, or null where nothing says.</param>
    public static SceneField Prefab(string name, AssetGuid id, string? path) => Referring(name, FieldAsset.Prefab, id, path);

    /// <summary>
    /// A field naming the file of <paramref name="id"/>, an asset of <paramref name="kind"/>, at
    /// <paramref name="path"/> as far as is known: its identity's two halves, as a
    /// <see cref="PrefabRef"/> holds them, whatever it names.
    /// </summary>
    /// <param name="name">The field's name.</param>
    /// <param name="kind">What kind of asset it names.</param>
    /// <param name="id">The file's identity, which the field holds.</param>
    /// <param name="path">Where the file is, or null where nothing says.</param>
    public static SceneField Referring(string name, FieldAsset kind, AssetGuid id, string? path)
    {
        var held = new PrefabRef(id);
        return new SceneField(name, [FieldValue.Whole(held.Low), FieldValue.Whole(held.High)])
        {
            Reference = new SceneReference(kind, path, id),
        };
    }

    /// <summary>
    /// For a field that is a text, a <see cref="FixedText64"/> or a <see cref="SharedText"/>, the text it holds,
    /// written as its string, <c>"Sword"</c>; null for any other field. A fixed text's values are its bytes,
    /// the rest of its room zero. A file read keeps the string as <see cref="Choice"/>, which a load makes
    /// the text of a field that is one.
    /// </summary>
    public string? Text { get; init; }

    /// <summary>
    /// For a field that names an entity, an <see cref="EntityRef"/>, true: written as <c>{"entity": 4128}</c>,
    /// the id the document gives it, or <c>{"entity": null}</c>; false for any other field.
    /// </summary>
    /// <remarks>
    /// A load gives the field the entity of that id, looked for in the field's own prefab instance first,
    /// then each around it, then the whole scene, so each instance names its own parts; see
    /// <see cref="SceneFile.Capture(World, ReadOnlySpan{ulong}, AssetDatabase, IPrefabSource)"/>.
    /// </remarks>
    public bool Entity { get; init; }

    /// <summary>
    /// For a field that names a string of the game's, a <see cref="LocalizedString"/>, the string, written as
    /// <c>{"string": "Menu.Play", "table": "…", "entry": 3}</c> or <c>{"string": null}</c>; null for any
    /// other field. <see cref="Values"/> are still its three numbers, which a load goes by; the name is for
    /// whoever reads the file.
    /// </summary>
    public SceneLocalized? Localized { get; init; }

    /// <summary>A field naming the entry <paramref name="entry"/> of the string table <paramref name="table"/>, called <paramref name="said"/> as far as is known; none for <see cref="AssetGuid.None"/>.</summary>
    public static SceneField Localizing(string name, AssetGuid table, uint entry, string? said)
    {
        LocalizedString held = table.Known ? new LocalizedString(table, entry) : LocalizedString.None;
        return new SceneField(name, [FieldValue.Whole(held.Low), FieldValue.Whole(held.High), FieldValue.Whole(held.IsNone ? 0u : entry)])
        {
            Localized = new SceneLocalized(held.IsNone ? AssetGuid.None : table, held.IsNone ? 0u : entry, held.IsNone ? null : said),
        };
    }

    /// <summary>A field naming the entity the document calls <paramref name="id"/>, or none for 0.</summary>
    public static SceneField Naming(string name, ulong id) => new(name, [FieldValue.Whole(id)]) { Entity = true };

    /// <summary>A field that is a text holding <paramref name="text"/>, its values the text's bytes.</summary>
    public static SceneField Texted(string name, string text) =>
        new(name, [.. System.Text.Encoding.UTF8.GetBytes(text).Select(one => FieldValue.Whole(one))]) { Text = text };

    /// <summary>A field that is fixed text, as an entity holds it: <paramref name="room"/>, every byte of it, the text up to the first zero.</summary>
    public static SceneField Texted(string name, FieldValue[] room)
    {
        byte[] bytes = [.. room.Select(value => (byte)value.ToUInt64())];
        return new SceneField(name, room) { Text = FixedText.Get(bytes) };
    }
}

/// <summary>The file a field names: what kind of asset it is, where it was, and who it is.</summary>
/// <param name="Kind">What it names: a prefab, which is a model's too, or a sound clip.</param>
/// <param name="Path">Where it was when it was written, the fallback; null where nothing said.</param>
/// <param name="Guid">Its identity, which is what is looked for first.</param>
public sealed record SceneReference(FieldAsset Kind, string? Path, AssetGuid Guid);

/// <summary>The string of the game's a field names: its table and its entry, and what it is called.</summary>
/// <param name="Table">Its string table's identity; <see cref="AssetGuid.None"/> for no string.</param>
/// <param name="Entry">Its entry's identity in the table.</param>
/// <param name="Name">Its name, <c>Menu.Play</c>, as it was when the file was written; null where nothing said.</param>
public sealed record SceneLocalized(AssetGuid Table, uint Entry, string? Name);

/// <summary>A scene file that cannot be read as one.</summary>
public sealed class SceneFormatException : Exception
{
    /// <summary>Creates the exception with a message saying what is wrong with the file.</summary>
    /// <param name="message">What is wrong.</param>
    public SceneFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception wrapping whatever the parser complained about.</summary>
    /// <param name="message">What is wrong.</param>
    /// <param name="inner">The underlying failure.</param>
    public SceneFormatException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
