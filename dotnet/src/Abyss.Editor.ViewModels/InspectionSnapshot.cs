using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One entity, as a panel can show it.</summary>
/// <remarks>
/// The index is the stable half of an identity — the generation is what changes when the slot is
/// reused — which is why both are carried rather than only the packed id. The parent and the kind
/// come across in the same crossing that listed the entity, so a tree costs nothing beyond the
/// list it is built from.
/// </remarks>
/// <param name="Id">The packed identity, as every engine call wants it.</param>
/// <param name="Index">The slot, which is what a person sees when nothing named the entity.</param>
/// <param name="Generation">How many times that slot has been reused.</param>
/// <param name="Name">What it is called, or null if nothing named it.</param>
/// <param name="Parent">The packed identity of its parent, or zero.</param>
/// <param name="Kind">Whether this is a game's entity or the engine's own bookkeeping.</param>
/// <param name="Carries">
/// The names of the components it carries, or null if the capture did not say. The same list
/// object for every entity carrying the same components — see <see cref="WorldInspector"/> — which
/// is what lets a search ask about a list once rather than once per row.
/// </param>
/// <param name="Order">
/// Where it comes among its siblings, from zero, or <see cref="uint.MaxValue"/> for one with no
/// order, which comes after those that have one, by index; see <see cref="EntityRow.Order"/>.
/// </param>
/// <param name="Scene">The scene it is in, or <see cref="SceneId.None"/> for none; see <see cref="EntityRow.Scene"/>.</param>
public readonly record struct EntitySnapshot(
    ulong Id,
    uint Index,
    uint Generation,
    string? Name = null,
    ulong Parent = 0,
    EntityKind Kind = EntityKind.Ordinary,
    IReadOnlyList<string>? Carries = null,
    uint Order = uint.MaxValue,
    SceneId Scene = default)
{
    /// <summary>Whether this entity exists to hold a resource, a system or an observer.</summary>
    public bool IsEngine => Kind.HasFlag(EntityKind.Engine);

    /// <summary>Whether this entity is part of a UI document the game shows: its interface's, and no scene's.</summary>
    public bool IsInterface => Kind.HasFlag(EntityKind.Ui);
}

/// <summary>One scene, as the hierarchy heads the entities in it.</summary>
/// <param name="Id">Which scene.</param>
/// <param name="Name">What it is called: its file's name, or <c>Untitled</c>.</param>
/// <param name="Path">The file it was read from or last written to; empty for one never saved.</param>
/// <param name="State">
/// Where it is in being loaded and unloaded, as the world's loader says; a scene made any other way
/// is <see cref="SceneState.Active"/>, or <see cref="SceneState.None"/> before the loader has looked.
/// </param>
/// <param name="Progress">How far its load has got, from nothing to all of it.</param>
public sealed record SceneSnapshot(SceneId Id, string Name, string Path, SceneState State = SceneState.Active, float Progress = 1f);

/// <summary>One field of one component, with its values already read.</summary>
/// <param name="Name">The field's name in Rust.</param>
/// <param name="Offset">Byte offset of the first value from the start of the component.</param>
/// <param name="Kind">What kind of value it holds.</param>
/// <param name="Values">
/// One number per element: one for a scalar, three for a vector, four for a quaternion.
/// </param>
public sealed record FieldSnapshot(string Name, int Offset, FieldKind Kind, IReadOnlyList<FieldValue> Values)
{
    /// <summary>For a shared text, the string its handle names, read on the engine's thread; null for any other field, or a text gone.</summary>
    public string? Text { get; init; }
}

/// <summary>One component of the selected entity.</summary>
/// <remarks>
/// <b>A component the engine cannot describe is still reported.</b> Most of what an entity carries
/// is Bevy's own and is not a set of numbers at byte offsets — <c>Mesh3d</c> holds an asset
/// handle — and an inspector that hid those would be hiding what is actually on the entity. They arrive with their size, no fields, and <paramref name="Described"/>
/// false, so a panel can say so instead of pretending.
/// </remarks>
/// <param name="Id">Which component.</param>
/// <param name="Name">Its short name, from the engine.</param>
/// <param name="Size">How many bytes it occupies.</param>
/// <param name="Described">Whether the engine could say where its fields are.</param>
/// <param name="Readable">Whether its bytes could be read this time round.</param>
/// <param name="Fields">Its fields, empty unless <paramref name="Described"/>.</param>
/// <param name="Computed">
/// Whether Bevy or a plugin works it out for itself, so its fields are shown and not edited; see
/// <see cref="ComponentTraits.Computed"/>.
/// </param>
/// <param name="Required">
/// Whether another component on the same entity requires it, so Bevy put it there along with that
/// one; see <see cref="World.Requires"/>.
/// </param>
/// <param name="RequiredBy">
/// Which of the entity's other components require it, by name — what would be left without it if
/// it were taken off. Null when the capture did not say.
/// </param>
/// <param name="Hints">
/// What the component's author said about showing its fields — <c>[Range]</c>, <c>[Tooltip]</c>,
/// <c>[HideInInspector]</c> — by dotted name; see <see cref="World.HintsOf"/>. Null or empty for a
/// component that said nothing, which is every one Bevy or a plugin declared.
/// </param>
/// <param name="Choices">
/// The enums it holds and what each holds now — <c>Visibility</c> is one, a light's color is one
/// — which no field table can describe; see <see cref="ComponentChoice"/>. Null or empty for a
/// component that holds none.
/// </param>
/// <param name="ComputedFields">
/// The paths of the fields inside it that Bevy works out for itself — <c>computed</c> for a camera —
/// each covering everything under it; see <see cref="World.ComputedFieldsOf"/>. Null or empty for
/// most.
/// </param>
/// <param name="Missing">
/// Whether no code declares it any more, so what it holds is kept until something does: shown and
/// not edited; see <see cref="World.KeepMissing(ComponentId)"/>.
/// </param>
/// <param name="Said">
/// What a plugin has the Inspector say under it, from what its entity is now, a line each; empty
/// for nothing. See <see cref="Schedule.NoteInEditor{T}"/>.
/// </param>
public sealed record ComponentSnapshot(
    ComponentId Id,
    string Name,
    int Size,
    bool Described,
    bool Readable,
    IReadOnlyList<FieldSnapshot> Fields,
    bool Computed = false,
    bool Required = false,
    IReadOnlyList<string>? RequiredBy = null,
    IReadOnlyList<FieldHint>? Hints = null,
    IReadOnlyList<ChoiceSnapshot>? Choices = null,
    IReadOnlyList<string>? ComputedFields = null,
    bool Missing = false,
    string Said = "")
{
    /// <summary>
    /// Whether it is a list: its fields <see cref="ListItems"/>' count and each item's, at offsets
    /// into its items, the count's at <see cref="ListCountOffset"/>; see <see cref="AbyssListAttribute"/>.
    /// </summary>
    public bool List { get; init; }

    /// <summary>What a list's items are shown as, one list of that name: its count <c>Items.Count</c>, its items <c>Items[0]</c> onwards.</summary>
    public const string ListItems = "Items";

    /// <summary>Where a list's count is said to be: before its items, which an edit of it sizes the list rather than writes.</summary>
    public const int ListCountOffset = -1;
}

/// <summary>One enum a component holds, and its value now.</summary>
/// <param name="Choice">Where it is and what it can be.</param>
/// <param name="Value">
/// Its value, as JSON as Bevy's reflection writes it — <c>"Hidden"</c>, or
/// <c>{"Srgba":{"red":1.0,...}}</c> — or null where the engine could not write it out.
/// </param>
public sealed record ChoiceSnapshot(ComponentChoice Choice, string? Value);

/// <summary>One texture slot of a material, as a panel can show it.</summary>
/// <remarks>
/// The path rather than the id, because an id is a number that means nothing to a person and
/// nothing outside this process. An image the engine adopted out of a model carries its label —
/// <c>models/pyramid.gltf#Texture0</c> — and one that came from no file carries nothing, which is
/// a fact worth showing rather than hiding.
/// </remarks>
/// <param name="Name">Which slot, in the engine's own words.</param>
/// <param name="Image">The image id, or <see cref="Assets.None"/> for an empty slot.</param>
/// <param name="Path">The file it came from, or empty.</param>
public readonly record struct TextureSnapshot(string Name, ulong Image, string Path)
{
    /// <summary>Whether anything is in the slot.</summary>
    public bool Filled => Image != Assets.None;
}

/// <summary>The material the selected entity is drawn with.</summary>
/// <remarks>
/// <para>
/// <b>An asset rather than a component, and that is the whole difference.</b> Every other thing in
/// a capture belongs to one entity; this belongs to as many entities as are drawn with it, so
/// changing it changes all of them at once. The inspector shows it under the selected entity
/// because that is where somebody looks for it, and says whose it is rather than implying it is
/// this entity's alone.
/// </para>
/// <para>
/// <paramref name="Spec"/> is meaningless unless <paramref name="Described"/> is true. A material
/// loaded from a file exists from the moment it is asked for and is Bevy's white placeholder until
/// the bytes land, so describing it early would answer with white — a plausible-looking lie about
/// what is in the file. The panel waits instead.
/// </para>
/// </remarks>
/// <param name="Id">Which material.</param>
/// <param name="Path">The file it was read from, or empty for one created here.</param>
/// <param name="State">How far along its load is.</param>
/// <param name="Described">Whether <paramref name="Spec"/> holds anything.</param>
/// <param name="Spec">What the surface is.</param>
/// <param name="Textures">Its five texture slots, filled or not.</param>
/// <param name="Shader">
/// The shader file it runs, for a material running a game's shader rather than being Bevy's own
/// surface; null for Bevy's. Such a material has no spec, so it is never described; what it holds
/// is <paramref name="Values"/>, and its <paramref name="Textures"/> are named by the shader.
/// </param>
/// <param name="Values">What a material running a shader holds, value by value; null for Bevy's own.</param>
/// <param name="Problem">
/// Why a material file could not be read, in the engine's words; null for one that was. A file
/// picked in the Project panel that says what cannot be is shown as this, and nothing to edit.
/// </param>
/// <param name="ShaderTransparency">How a material running a shader is drawn over what is behind it; opaque for Bevy's own, whose <paramref name="Spec"/> says.</param>
/// <param name="ShaderDoubleSided">Whether a material running a shader is drawn from both sides; false for Bevy's own, whose <paramref name="Spec"/> says.</param>
public sealed record MaterialSnapshot(
    MaterialId Id,
    string Path,
    AssetState State,
    bool Described,
    MaterialSpec Spec,
    IReadOnlyList<TextureSnapshot> Textures,
    string? Shader = null,
    IReadOnlyList<ShaderValueSnapshot>? Values = null,
    string? Problem = null,
    AlphaKind ShaderTransparency = AlphaKind.Opaque,
    bool ShaderDoubleSided = false)
{
    /// <summary>What to call it: the file it came from, or its id.</summary>
    public string Name => Path.Length > 0 ? Path : Id.ToString();

    /// <summary>Whether it was read out of a material file of the game's, which an edit of it is saved to.</summary>
    public bool IsFile => MaterialFiles.Is(Path);
}

/// <summary>The mesh an entity carries, as the inspector's Mesh slot shows it.</summary>
/// <param name="Id">The mesh; <c>default</c> for one the engine did not make, or none.</param>
/// <param name="Key">
/// What a scene names it by: a built-in mesh's name, <c>Cube</c>, or a model's mesh's path,
/// <c>models/pyramid.gltf#Mesh0/Primitive0</c>; the id for one made by code, and empty for none.
/// </param>
public sealed record MeshSnapshot(MeshId Id, string Key);

/// <summary>One value a material running a shader holds, as a panel can show it.</summary>
/// <param name="Value">Its name, where it is, what kind and how many numbers, as the shader says.</param>
/// <param name="Numbers">What it holds now: a float as itself, an integer as its whole number.</param>
public sealed record ShaderValueSnapshot(ShaderValue Value, IReadOnlyList<double> Numbers);

/// <summary>
/// Everything the inspector shows, as one value captured on the engine thread.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the boundary.</b> The world is not thread-safe and never leaves the thread that owns
/// the frame loop; what crosses to the interface is this, copied whole, and what crosses back is a
/// <see cref="FieldEdit"/>, as with the input snapshot and the frame readout one level down.
/// </para>
/// <para>
/// A flat value, not a live view: a panel bound to the world would read component storage from the
/// UI thread while systems write it, and the first symptom would be a torn transform, not a crash.
/// </para>
/// </remarks>
/// <param name="Sequence">Which capture this is; rises by one each time.</param>
/// <param name="Selected">The entity the components belong to, or zero; the one picked last, when several are.</param>
/// <param name="Total">How many entities the world holds altogether.</param>
/// <param name="Skip">How many were passed over to reach this page.</param>
/// <param name="Entities">The page of entities the list shows.</param>
/// <param name="Components">What the selected entity carries.</param>
/// <param name="Material">The surface it is drawn with, or null if it is not drawn.</param>
/// <param name="SelectedName">
/// What the selected entity is called, or null if nothing named it — asked of the entity rather
/// than found on the page, which it may not be on.
/// </param>
/// <param name="Addable">
/// Every component that could be added, when this capture was asked to read them; null otherwise,
/// since the list is the same from one capture to the next and costs a walk of the type registry.
/// </param>
/// <param name="Also">
/// The other entities picked with the selected one, each as a capture of its own with its own
/// <see cref="Selected"/>, <see cref="Components"/>, <see cref="Material"/> and
/// <see cref="SelectedName"/>; null or empty when one is picked. See
/// <see cref="WorldInspector.Also"/>.
/// </param>
/// <param name="File">
/// The material of the material file picked in the Project panel, read as it is now; null when no
/// material file is picked. See <see cref="WorldInspector.MaterialFile"/>.
/// </param>
/// <param name="Scenes">
/// Every scene in the world, in the order they were made, which the hierarchy heads its groups
/// with; null or empty for none. A scene is an entity, and is not among <see cref="Entities"/>.
/// </param>
/// <param name="Animator">What the picked entity's animator plays; null for one with no animator.</param>
/// <param name="AnimationEvents">The game's animation events, described, when they changed since the last capture; null otherwise.</param>
/// <param name="CurveFields">The fields a clip's curve can write, when they changed since the last capture; null otherwise.</param>
/// <param name="Mesh">The mesh the selected entity carries, material or no material; null for one with no <c>Mesh3d</c>.</param>
/// <param name="SpriteSize">The size its sprite takes from its image, in world units; null for one with no <c>Sprite</c>.</param>
/// <param name="HiddenBy">What above the selected entity hides it, whatever it is set to itself; 0 where nothing does. See <see cref="World.HiddenBy"/>.</param>
/// <param name="HiddenByName">What that is called, as the hierarchy calls it; null where nothing hides it.</param>
/// <param name="AnimatorAbove">
/// The nearest entity above the selected one carrying an Animator, where it carries none itself:
/// whose clips the Animation window shows, as a part of what it animates is picked. Null where none is.
/// </param>
/// <param name="DataAssets">
/// The kinds of data asset the game's and its packages' code declare, described, when they have
/// changed since the last capture said them — what Create offers and a data asset's inspector shows;
/// null otherwise.
/// </param>
/// <param name="ProjectSettings">
/// The project's settings the game's and its packages' code declare, described, when they have
/// changed since the last capture said them — a page of Project Settings each; null otherwise.
/// </param>
/// <param name="Bakers">
/// The bakers the game's and its packages' plugins registered, when they have changed since the last
/// capture said them — a tick each in a model's import settings; null otherwise.
/// </param>
/// <param name="BakesWanted">The models plugins asked to be baked since the last capture, which the editor ticks; null for none.</param>
/// <param name="SubEmitters">The sub-emitters of the picked entity's Particle Emitter, in the order they are under it; null where it carries none.</param>
/// <param name="Changed">
/// What the picked entity holds otherwise than its prefab says, each field as its component's name,
/// a slash and the field's — <c>Transform/translation.y</c>; null for an entity no prefab supplied.
/// See <see cref="Abyss.Core.Scenes.SceneFile.Differences"/>.
/// </param>
/// <param name="Added">
/// The components the picked entity carries that its prefab does not give it, by name: what its
/// instance added; null for an entity no prefab supplied.
/// </param>
/// <param name="Removed">
/// The components its prefab gives the picked entity that it no longer carries, as a scene says it
/// took them off: what its instance took off; null for an entity no prefab supplied.
/// </param>
/// <param name="DropdownOptions">The words of each of the picked dropdown's options, in order, which its Picked is listed by; null for an entity that is no dropdown.</param>
/// <param name="BlendShapeNames">The names of the blend shapes of the picked node's mesh, in the order its Blend Shapes list holds their weights; null for an entity carrying none.</param>
/// <param name="BlendShapeRanges">The weights each of those shapes reaches from and to, in the same order: its row's slider's ends; null for an entity carrying none.</param>
/// <param name="CurveTurns">The game's turns a clip's curves key by their angles, <c>Component.Field</c>, with <see cref="CurveFields"/>; null when they did not change.</param>
public sealed record InspectionSnapshot(
    long Sequence,
    ulong Selected,
    int Total,
    int Skip,
    IReadOnlyList<EntitySnapshot> Entities,
    IReadOnlyList<ComponentSnapshot> Components,
    MaterialSnapshot? Material = null,
    string? SelectedName = null,
    IReadOnlyList<AddableComponent>? Addable = null,
    IReadOnlyList<InspectionSnapshot>? Also = null,
    MaterialSnapshot? File = null,
    IReadOnlyList<SceneSnapshot>? Scenes = null,
    AnimatorSnapshot? Animator = null,
    IReadOnlyList<AnimationEventType>? AnimationEvents = null,
    IReadOnlyList<string>? CurveFields = null,
    MeshSnapshot? Mesh = null,
    System.Numerics.Vector2? SpriteSize = null,
    ulong HiddenBy = 0,
    string? HiddenByName = null,
    AnimatorAbove? AnimatorAbove = null,
    IReadOnlyList<SettingsType>? ProjectSettings = null,
    IReadOnlyList<DataAssetType>? DataAssets = null,
    IReadOnlyList<BakerInfo>? Bakers = null,
    IReadOnlyList<BakeWanted>? BakesWanted = null,
    IReadOnlyList<SubEmitterSnapshot>? SubEmitters = null,
    IReadOnlySet<string>? Changed = null,
    IReadOnlySet<string>? Added = null,
    IReadOnlyList<string>? Removed = null,
    IReadOnlyList<string>? DropdownOptions = null,
    IReadOnlyList<string>? BlendShapeNames = null,
    IReadOnlyList<(float Low, float High)>? BlendShapeRanges = null,
    IReadOnlyList<string>? CurveTurns = null)
{
    /// <summary>A capture that has not happened yet.</summary>
    public static InspectionSnapshot Empty { get; } = new(0, 0, 0, 0, [], []);
}

/// <summary>A sub-emitter of the picked emitter's, as its Sub Emitters list shows it.</summary>
/// <param name="Entity">The entity it is on.</param>
/// <param name="Name">What it is called, as the hierarchy calls it.</param>
/// <param name="Trigger">What the picked emitter's particles do that fires it.</param>
public sealed record SubEmitterSnapshot(ulong Entity, string Name, SubEmitterTrigger Trigger);

/// <summary>What the picked entity's animator plays, as the inspector shows it under its Speed.</summary>
/// <param name="Clips">Each clip it plays, the one last played first, by name.</param>
/// <param name="Controller">The controller its Controller slot names, or <see cref="AssetGuid.None"/>; what the Animator tab follows.</param>
public sealed record AnimatorSnapshot(IReadOnlyList<AnimatorClip> Clips, AssetGuid Controller = default);

/// <summary>An entity above the picked one carrying an Animator: what the Animation window follows as a part of it is picked.</summary>
/// <param name="Entity">The entity.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Controller">The controller its Animator names, or <see cref="AssetGuid.None"/>.</param>
public sealed record AnimatorAbove(ulong Entity, string Name, AssetGuid Controller);

/// <summary>One clip an animator plays, named.</summary>
/// <param name="Name">The clip's name, after its model's path: <c>Walk</c>.</param>
/// <param name="Path">Its whole path: <c>models/fox.gltf#Walk</c>.</param>
/// <param name="State">How far into it it is, how long it is, and how much of what is drawn.</param>
public sealed record AnimatorClip(string Name, string Path, PlayingClip State);

/// <summary>A change a person made, on its way back to the world.</summary>
/// <remarks>
/// Carries an offset rather than a field name because that is what the engine's write gate checks
/// against: an edit is accepted if it lands inside a described field, and a name would have to be
/// resolved back to an offset to ask that question anyway.
/// </remarks>
/// <param name="Entity">Which entity.</param>
/// <param name="Component">Which component.</param>
/// <param name="Offset">Byte offset of the value being written.</param>
/// <param name="Kind">What kind of value sits there.</param>
/// <param name="Value">The number to store, a whole one exactly.</param>
public readonly record struct FieldEdit(
    ulong Entity,
    ComponentId Component,
    int Offset,
    FieldKind Kind,
    FieldValue Value)
{
    /// <summary>
    /// For a shared text, the string to write, made a text as it is written; null to write
    /// <see cref="Value"/>'s handle as it is.
    /// </summary>
    public string? Text { get; init; }
}

/// <summary>A change to a surface, on its way back to the world.</summary>
/// <remarks>
/// <b>The whole spec rather than the one field that changed</b>, which is the opposite of a
/// <see cref="FieldEdit"/> and is right for the opposite reason. A component is bytes in a table
/// and the engine will only take a write it can vouch for, so an edit names exactly the range it
/// touches. A material is not stored anywhere a caller can reach — it is rebuilt from a
/// description — so the smallest thing that can be asked for is a whole description, and fifteen
/// numbers crossing together is one call rather than fifteen.
/// </remarks>
/// <param name="Material">Which material.</param>
/// <param name="Spec">What it should be from now on.</param>
public readonly record struct MaterialEdit(MaterialId Material, MaterialSpec Spec);

/// <summary>A change to one value of a material running a shader, on its way back to the world.</summary>
/// <remarks>
/// <b>By name and as words</b>, which is what the engine's own write takes: a float's bits, or an
/// integer's, one for each of the value's numbers.
/// </remarks>
/// <param name="Material">Which material.</param>
/// <param name="Name">Which value, by the name its shader gives it.</param>
/// <param name="Words">What it should hold from now on.</param>
public sealed record ShaderValueEdit(MaterialId Material, string Name, IReadOnlyList<uint> Words);

/// <summary>How a material running a shader is drawn, as a person picked it: over what is behind it, and from which sides.</summary>
/// <param name="Material">Which material.</param>
/// <param name="Transparency">How it is drawn over what is behind it from now on.</param>
/// <param name="DoubleSided">Whether its back faces are drawn too from now on.</param>
public sealed record ShaderDrawEdit(MaterialId Material, AlphaKind Transparency, bool DoubleSided);
