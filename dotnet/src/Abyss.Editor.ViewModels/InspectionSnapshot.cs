using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One entity, as a panel can show it.</summary>
/// <remarks>
/// Both the index and the generation are carried: the index is stable, and the generation changes
/// when the slot is reused. The parent and kind come with the listing, so building the tree costs no
/// further calls.
/// </remarks>
/// <param name="Id">The packed entity id, as engine calls take it.</param>
/// <param name="Index">The slot, which is what a person sees for an unnamed entity.</param>
/// <param name="Generation">How many times the slot has been reused.</param>
/// <param name="Name">Its name, or null.</param>
/// <param name="Parent">Its parent's packed id, or zero.</param>
/// <param name="Kind">Whether it is a game's entity or the engine's own.</param>
/// <param name="Carries">
/// The names of its components, or null if the capture did not say. Entities with the same components
/// share one list object (see <see cref="WorldInspector"/>), so a search checks each list once.
/// </param>
/// <param name="Order">
/// Its place among its siblings from zero, or <see cref="uint.MaxValue"/> for none, which sorts after
/// the ordered ones by index; see <see cref="EntityRow.Order"/>.
/// </param>
/// <param name="Scene">Its scene, or <see cref="SceneId.None"/>; see <see cref="EntityRow.Scene"/>.</param>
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
/// A component the engine cannot describe is still reported, with its size, no fields and
/// <paramref name="Described"/> false: most of Bevy's components are not numbers at byte offsets
/// (<c>Mesh3d</c> holds an asset handle), and hiding them would hide what the entity carries.
/// </remarks>
/// <param name="Id">Which component.</param>
/// <param name="Name">Its short name, from the engine.</param>
/// <param name="Size">Its size in bytes.</param>
/// <param name="Described">Whether the engine could say where its fields are.</param>
/// <param name="Readable">Whether its bytes could be read this time.</param>
/// <param name="Fields">Its fields, empty unless <paramref name="Described"/>.</param>
/// <param name="Computed">
/// Whether Bevy or a plugin computes it, so its fields are shown read-only; see
/// <see cref="ComponentTraits.Computed"/>.
/// </param>
/// <param name="Required">
/// Whether another component on the entity requires it, so Bevy added it with that one; see
/// <see cref="World.Requires"/>.
/// </param>
/// <param name="RequiredBy">The names of the entity's components that require it; null when the capture did not say.</param>
/// <param name="Hints">
/// What the component's author said about showing its fields (<c>[Range]</c>, <c>[Tooltip]</c>,
/// <c>[HideInInspector]</c>), by dotted name; see <see cref="World.HintsOf"/>. Null or empty when it
/// said nothing, as for every Bevy or plugin component.
/// </param>
/// <param name="Choices">
/// The enums it holds and their current values (<c>Visibility</c>, a light's color), which no field
/// table can describe; see <see cref="ComponentChoice"/>. Null or empty for none.
/// </param>
/// <param name="ComputedFields">
/// The paths of the fields in it that Bevy computes (<c>computed</c> for a camera), each covering
/// everything under it; see <see cref="World.ComputedFieldsOf"/>. Null or empty for most.
/// </param>
/// <param name="Missing">
/// Whether no code declares it any more, so its value is kept, shown read-only, until something does;
/// see <see cref="World.KeepMissing(ComponentId)"/>.
/// </param>
/// <param name="Said">
/// The lines a plugin shows under it in the Inspector, from the entity's current state; empty for
/// none. See <see cref="Schedule.NoteInEditor{T}"/>.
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

    /// <summary>
    /// Whether something says what a new one holds, which Reset sets it back to: a type Bevy's registry can
    /// make, plain data, or a list; see <see cref="ComponentTraits.CanBeAdded"/>.
    /// </summary>
    public bool HasDefault { get; init; }

    /// <summary>What a list's items are shown as, one list of that name: its count <c>Items.Count</c>, its items <c>Items[0]</c> onwards.</summary>
    public const string ListItems = "Items";

    /// <summary>Where a list's count is said to be: before its items, which an edit of it sizes the list rather than writes.</summary>
    public const int ListCountOffset = -1;
}

/// <summary>One enum a component holds, and its value now.</summary>
/// <param name="Choice">Where it is and what it can be.</param>
/// <param name="Value">
/// Its value, as JSON as Bevy's reflection writes it - <c>"Hidden"</c>, or
/// <c>{"Srgba":{"red":1.0,...}}</c> - or null where the engine could not write it out.
/// </param>
public sealed record ChoiceSnapshot(ComponentChoice Choice, string? Value);

/// <summary>One texture slot of a material, as a panel can show it.</summary>
/// <remarks>
/// The path rather than the id, because an id is a number that means nothing to a person and
/// nothing outside this process. An image the engine adopted out of a model carries its label -
/// <c>models/pyramid.gltf#Texture0</c> - and one that came from no file carries nothing, which is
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
/// A material is an asset, not a component: every entity drawn with it changes when it does. The
/// Inspector shows it under the selected entity, where people look for it, and says whose it is.
/// </para>
/// <para>
/// <paramref name="Spec"/> means nothing unless <paramref name="Described"/> is true. A material
/// loaded from a file is Bevy's white placeholder until its bytes arrive, so describing it early
/// would show white instead of what the file holds.
/// </para>
/// </remarks>
/// <param name="Id">Which material.</param>
/// <param name="Path">The file it was read from, or empty for one made here.</param>
/// <param name="State">How far its load has got.</param>
/// <param name="Described">Whether <paramref name="Spec"/> holds anything.</param>
/// <param name="Spec">The surface.</param>
/// <param name="Textures">Its five texture slots, filled or not.</param>
/// <param name="Shader">
/// The shader file of a material running a game's shader; null for Bevy's own surface. Such a
/// material has no spec, so it is never described: it holds <paramref name="Values"/>, and the
/// shader names its <paramref name="Textures"/>.
/// </param>
/// <param name="Values">The values of a material running a shader; null for Bevy's own.</param>
/// <param name="Problem">
/// Why a material file could not be read, in the engine's words; null when it was. A file selected in
/// the Project panel shows this instead of anything to edit.
/// </param>
/// <param name="ShaderTransparency">How a material running a shader blends with what is behind it; opaque for Bevy's own, whose <paramref name="Spec"/> says.</param>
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
/// Everything the Inspector shows, as one value captured on the engine thread.
/// </summary>
/// <remarks>
/// The world is not thread-safe and stays on the thread that runs the frame loop. This is copied
/// whole to the interface thread, and edits come back as <see cref="FieldEdit"/>s; a live view would
/// read component storage while systems write it and show torn values.
/// </remarks>
/// <param name="Sequence">Which capture this is; rises by one each time.</param>
/// <param name="Selected">The entity the components belong to, or zero; the active one when several are selected.</param>
/// <param name="Total">How many entities the world holds.</param>
/// <param name="Skip">How many were skipped to reach this page.</param>
/// <param name="Entities">The page of entities the list shows.</param>
/// <param name="Components">The selected entity's components.</param>
/// <param name="Material">The material it is drawn with, or null if it is not drawn.</param>
/// <param name="SelectedName">The selected entity's name, or null; read from the entity, since it may not be on the page.</param>
/// <param name="Addable">
/// Every component that could be added, when this capture was asked for them; null otherwise, since
/// the list rarely changes and costs a walk of the type registry.
/// </param>
/// <param name="Also">
/// The other selected entities, each as a capture of its own (<see cref="Selected"/>,
/// <see cref="Components"/>, <see cref="Material"/>, <see cref="SelectedName"/>); null or empty when
/// one is selected. See <see cref="WorldInspector.Also"/>.
/// </param>
/// <param name="File">
/// The material of the material file selected in the Project panel, as it is now; null when none is.
/// See <see cref="WorldInspector.MaterialFile"/>.
/// </param>
/// <param name="Scenes">
/// Every scene in the world, in the order they were made, for the hierarchy's headings; null or empty
/// for none. A scene is an entity but is not in <see cref="Entities"/>.
/// </param>
/// <param name="Animator">What the selected entity's animator plays; null without an animator.</param>
/// <param name="AnimationEvents">The game's animation events, when they changed since the last capture; null otherwise.</param>
/// <param name="CurveFields">The fields a clip's curve can write, when they changed since the last capture; null otherwise.</param>
/// <param name="Mesh">The selected entity's mesh, with or without a material; null without <c>Mesh3d</c>.</param>
/// <param name="SpriteSize">Its sprite's size from its image, in world units; null without <c>Sprite</c>.</param>
/// <param name="HiddenBy">The ancestor that hides the selected entity whatever its own setting; 0 for none. See <see cref="World.HiddenBy"/>.</param>
/// <param name="HiddenByName">That ancestor's name as the hierarchy shows it; null for none.</param>
/// <param name="AnimatorAbove">
/// The nearest ancestor with an Animator when the selected entity has none: whose clips the Animation
/// window shows when part of what it animates is selected. Null for none.
/// </param>
/// <param name="DataAssets">
/// The data asset kinds the game's and packages' code declare, when they changed since the last
/// capture: what Create offers and a data asset's Inspector shows. Null otherwise.
/// </param>
/// <param name="ProjectSettings">
/// The project settings the game's and packages' code declare, one Project Settings page each, when
/// they changed since the last capture; null otherwise.
/// </param>
/// <param name="Bakers">
/// The bakers the game's and packages' plugins registered, one tick each in a model's import
/// settings, when they changed since the last capture; null otherwise.
/// </param>
/// <param name="BakesWanted">The models plugins asked to bake since the last capture, which the editor ticks; null for none.</param>
/// <param name="SubEmitters">The sub-emitters of the selected entity's Particle Emitter, in order; null for none.</param>
/// <param name="Changed">
/// The fields the selected entity holds differently from its prefab, as component/field
/// (<c>Transform/translation.y</c>); null for an entity not from a prefab. See
/// <see cref="Abyss.Core.Scenes.SceneFile.Differences"/>.
/// </param>
/// <param name="Added">The components the instance added to what its prefab gives, by name; null for an entity not from a prefab.</param>
/// <param name="Removed">The components the instance removed from what its prefab gives, by name; null for an entity not from a prefab.</param>
/// <param name="DropdownOptions">The text of each option of the selected dropdown, in order, as its Picked indexes them; null for no dropdown.</param>
/// <param name="BlendShapeNames">The blend shape names of the selected node's mesh, in the order of its Blend Shapes weights; null for none.</param>
/// <param name="BlendShapeRanges">Each shape's weight range, in the same order: its slider's ends; null for none.</param>
/// <param name="CurveTurns">The game's quaternion fields that clip curves key by angles, as <c>Component.Field</c>, with <see cref="CurveFields"/>; null when they did not change.</param>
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

    /// <summary>What is wrong with each settings class's file, by the file, when it has changed since the last capture said it; null otherwise.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<SettingsProblem>>? SettingsProblems { get; init; }

    /// <summary>The importers of files the game's and packages' code declare, when they changed since the last capture: what files of which extensions are imported, and how. Null otherwise.</summary>
    public IReadOnlyList<ImporterInfo>? Importers { get; init; }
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
/// touches. A material is not stored anywhere a caller can reach - it is rebuilt from a
/// description - so the smallest thing that can be asked for is a whole description, and fifteen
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
