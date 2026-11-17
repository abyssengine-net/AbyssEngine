using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>What sort of entity an <see cref="EntityRow"/> describes, by the markers Bevy and the engine put on their own entities.</summary>
[Flags]
public enum EntityKind : uint
{
    /// <summary>An ordinary entity: something a game or an editor put in the world.</summary>
    Ordinary = 0,

    /// <summary>
    /// The engine's machinery, not a thing in the world: a resource (in Bevy, a component on an
    /// entity), a one-shot system, an observer, a window, or a camera made to draw an interface.
    /// </summary>
    Engine = 1,

    /// <summary>A scene, standing for everything in it. See <see cref="World.CreateScene(string, string)"/>.</summary>
    Scene = 2,

    /// <summary>
    /// In a scene that is loading or unloading: left out of every query until the scene is shown
    /// (<see cref="World.SetSceneLoading"/>). A flag beside the others.
    /// </summary>
    Loading = 4,

    /// <summary>Part of a UI document shown, which the hierarchy leaves out. A flag beside the others.</summary>
    Ui = 8,

    /// <summary>
    /// An element of a UI document being edited: left out of every query, and listed only while its
    /// document is open (<see cref="World.SetSceneDraft"/>). A flag beside the others.
    /// </summary>
    Draft = 16,
}

/// <summary>
/// What a caller has to know about a component before touching it, as <see cref="World.TraitsOf"/>
/// reports it: the engine's <c>COMPONENT_IS_*</c> bits, unchanged.
/// </summary>
[Flags]
public enum ComponentTraits : uint
{
    /// <summary>None of the below — or the id names nothing.</summary>
    None = 0,

    /// <summary>
    /// The component has a Rust type: the engine's, Bevy's or a plugin's. Rust systems see a write only
    /// through Bevy's change ticks, so a query and a schedule publish a write from C# by this bit.
    /// </summary>
    Rust = 1 << 0,

    /// <summary>
    /// A value of it can be made from bytes: zeroed at a spawn, carried by a command buffer, or written
    /// as a whole row through <see cref="Chunk.GetSpan{T}"/>. Everything declared from C#, and the
    /// engine's own; never Bevy's or a plugin's, which hold handles, enums and strings.
    /// </summary>
    PlainData = 1 << 1,

    /// <summary>One of the components the engine declares itself.</summary>
    Engine = 1 << 2,

    /// <summary>
    /// Bevy or a plugin works it out (<c>GlobalTransform</c>, <c>ViewVisibility</c>, <c>Aabb</c>, anything
    /// marked <c>#[reflect(Computed)]</c>): a scene leaves it out, and the inspector does not let it be edited.
    /// </summary>
    Computed = 1 << 3,

    /// <summary>
    /// It can be put on an entity with a starting value through <see cref="World.AddComponent"/>: always
    /// for plain data, zeroed; for Bevy's and a plugin's where it registers <c>#[reflect(Component, Default)]</c>.
    /// </summary>
    CanBeAdded = 1 << 4,

    /// <summary>
    /// Part of it is out of reach of its fields and choices: a list, a handle, a string, or an enum that
    /// can hold an entity. Other enums are kept whole, as a <see cref="ComponentChoice"/>.
    /// </summary>
    Partial = 1 << 5,

    /// <summary>
    /// A scene writes every field of it, even one a load would give the same: marked
    /// <c>#[reflect(SerializeAllFields)]</c> in Rust, or <see cref="SerializeAllFieldsAttribute"/> in C#.
    /// </summary>
    SerializesAllFields = 1 << 6,

    /// <summary>
    /// A list declared with <see cref="AbyssListAttribute"/>: each entity's holds as many items as it
    /// needs, read and written through <see cref="World.ReadList"/> and its kind, never as the
    /// component's bytes.
    /// </summary>
    List = 1 << 7,
}

/// <summary>What a load would give one component by itself, as <see cref="World.Given"/> answers it.</summary>
/// <param name="Brought">Whether the load brings the component at all.</param>
/// <param name="Same">
/// The fields, by the names its layout gives them, and the enums, by their paths, in which the
/// entity holds exactly what that load gives: what a scene need not write down.
/// </param>
/// <param name="Differences">
/// Of the enums that differ, by path, what a scene writes of each: its variant, with only the
/// fields that load does not give as they are — <c>{"Perspective":{"fov":0.5}}</c>. One not
/// here is written whole.
/// </param>
public sealed record ComponentGiven(
    bool Brought,
    IReadOnlySet<string> Same,
    IReadOnlyDictionary<string, string> Differences);

/// <summary>One entity, as a list of them crosses from the engine.</summary>
/// <remarks>
/// The index is carried rather than unpacked from <see cref="Id"/>, as Bevy does not promise how an
/// id's bits are laid out. The parent, flags and archetype are here so a panel showing a tree gets
/// every row's in one crossing.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public struct EntityRow
{
    /// <summary>The opaque id, which is what every call that takes an entity wants.</summary>
    public ulong Id;

    /// <summary>The opaque id of this entity's parent, or zero, never a valid entity, when it has none.</summary>
    public ulong Parent;

    /// <summary>The scene this entity is in, or <see cref="SceneId.None"/> when it is in none.</summary>
    public SceneId Scene;

    /// <summary>The index: short, stable while the entity lives, and worth showing a person.</summary>
    public uint Index;

    /// <summary>How many times this index has been reused.</summary>
    public uint Generation;

    /// <summary>What sort of entity this is.</summary>
    public EntityKind Flags;

    /// <summary>
    /// Which set of components this entity carries: the same number for every entity carrying the same
    /// ones, never changing while the world lives, so <see cref="World.ArchetypeComponents"/> is asked
    /// once a number. Meaningless in another world, and never written to a file.
    /// </summary>
    public uint Archetype;

    /// <summary>
    /// Where it comes among its siblings, from zero: its place in its parent's children, or among
    /// the entities with no parent; <see cref="uint.MaxValue"/> for the engine's own with none,
    /// which have no order. See <see cref="World.Place"/>.
    /// </summary>
    public uint Order;
}

/// <summary>Which platform's window handle <see cref="World.WindowHandle"/> returned, without which the handle cannot be used.</summary>
public enum WindowHandleKind : uint
{
    /// <summary>A Win32 <c>HWND</c>.</summary>
    Win32 = 1,

    /// <summary>An Xlib window id.</summary>
    Xlib = 2,

    /// <summary>A Wayland <c>wl_surface</c> pointer.</summary>
    Wayland = 3,

    /// <summary>An AppKit <c>NSView</c> pointer.</summary>
    AppKit = 4,
}

/// <summary>A component that could be added to an entity, as the Add Component list shows it.</summary>
/// <param name="Name">The name that finds it again, which is what <see cref="World.ComponentByName"/> takes.</param>
/// <param name="Module">The crate it comes from — <c>bevy_light</c> — or <c>game</c> for one declared from C#.</param>
public readonly record struct AddableComponent(string Name, string Module);

/// <summary>One enum a component holds: where it is, and what it can be.</summary>
/// <remarks>
/// Read and written whole, by name, as JSON as Bevy's reflection writes it (<c>"Hidden"</c>,
/// <c>{"Srgba":{...}}</c>), never at an offset: where Rust keeps a discriminant and each variant's
/// fields is the compiler's business. At the empty path for a component that is an enum, and at the
/// dotted path of each enum in its structs; never one that can hold an entity.
/// </remarks>
/// <param name="Path">Where it is: a dotted path, or empty for a component that is an enum.</param>
/// <param name="Variants">What it can be, in the order the enum declares them.</param>
public sealed record ComponentChoice(string Path, IReadOnlyList<ChoiceVariant> Variants)
{
    /// <summary>
    /// The variant a value holds: its only key, <c>{"Srgba":{...}}</c>, or itself for a variant with
    /// nothing in it, <c>"Hidden"</c>.
    /// </summary>
    /// <param name="value">A value, as JSON.</param>
    /// <returns>The variant's name, or null for text that is neither.</returns>
    public static string? VariantOf(string value)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(value);
            System.Text.Json.JsonElement root = document.RootElement;

            return root.ValueKind switch
            {
                System.Text.Json.JsonValueKind.String => root.GetString(),
                System.Text.Json.JsonValueKind.Object => root.EnumerateObject().Select(property => property.Name).FirstOrDefault(),
                _ => null,
            };
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}

/// <summary>One variant of a <see cref="ComponentChoice"/>, and the value choosing it gives.</summary>
/// <param name="Name">Its name, as the enum declares it.</param>
/// <param name="Value">
/// A value of the enum holding this variant, as JSON, made from what its fields' types make by
/// default, or what a Rust field says it starts as with <c>@VariantDefault</c>; null where one of
/// them has no default, so it cannot be chosen from nothing.
/// </param>
public sealed record ChoiceVariant(string Name, string? Value);

/// <summary>Where an entity is in the hierarchy: under which parent, and before which sibling.</summary>
/// <param name="Parent">Its parent, or zero for none.</param>
/// <param name="Before">The sibling it comes before, or zero for the last.</param>
public readonly record struct Placement(ulong Parent, ulong Before);

/// <summary>What <see cref="World.TakeEntities"/> took: where the entity was, and how many went with it.</summary>
/// <param name="Was">Where it was, which is where putting it back puts it.</param>
/// <param name="Count">How many entities went: it, and everything under it.</param>
public readonly record struct TakenEntities(Placement Was, int Count);

/// <summary>What <see cref="World.TakeEntities"/> keeps under one token.</summary>
/// <param name="Unkept">
/// The components whose values could not be kept, by name: what they held does not come back.
/// Nothing a scene writes, and nothing a game declares from C#, is among them.
/// </param>
/// <param name="Components">Every component the entities carried, once each.</param>
public sealed record TakenReport(IReadOnlyList<string> Unkept, IReadOnlyList<ComponentId> Components);
