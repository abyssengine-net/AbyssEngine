using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Abyss.Native;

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
    /// <summary>None of the below - or the id names nothing.</summary>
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
/// fields that load does not give as they are - <c>{"Perspective":{"fov":0.5}}</c>. One not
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
/// <param name="Module">The crate it comes from - <c>bevy_light</c> - or <c>game</c> for one declared from C#.</param>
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

public sealed unsafe partial class World
{
    /// <summary>
    /// Fills <paramref name="into"/> with a page of this world's entities, in id order, the engine's own
    /// included. Walks and sorts every entity: not for every frame on a large world.
    /// </summary>
    /// <param name="skip">How many entities to pass over before filling the buffer.</param>
    /// <param name="into">Where the page goes. May be empty to ask only for the total.</param>
    /// <param name="total">How many entities the world holds altogether.</param>
    /// <returns>How many were written.</returns>
    public int Entities(int skip, Span<EntityRow> into, out int total)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(skip);

        uint written;
        uint all;
        fixed (EntityRow* buffer = into)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_entities(
                    _handle,
                    (uint)skip,
                    buffer,
                    (uint)into.Length,
                    &written,
                    &all));
        }

        total = (int)all;
        return (int)written;
    }

    /// <summary>The components an entity carries, in a stable order.</summary>
    /// <exception cref="AbyssException">The entity is gone or never existed.</exception>
    public ComponentId[] ComponentsOf(ulong entity)
    {
        ThrowIfDisposed();
        return Components(CallForArray<uint>(
            (output, capacity, written, total) => AbyssFfi.abyss_entity_components(_handle, entity, output, capacity, written, total),
            nameof(AbyssFfi.abyss_entity_components)));
    }

    /// <summary>
    /// The components every entity in one archetype carries, in <see cref="ComponentsOf"/>'s order: what a
    /// list asks instead of <see cref="ComponentsOf"/> for each entity. Kept for the world's life, as Bevy
    /// never changes what an archetype holds.
    /// </summary>
    /// <param name="archetype">A number from <see cref="EntityRow.Archetype"/>.</param>
    /// <exception cref="AbyssException">The number names no archetype this world has built.</exception>
    public ComponentId[] ArchetypeComponents(uint archetype)
    {
        ThrowIfDisposed();
        return Components(CallForArray<uint>(
            (output, capacity, written, total) => AbyssFfi.abyss_archetype_components(_handle, archetype, output, capacity, written, total),
            nameof(AbyssFfi.abyss_archetype_components)));
    }

    /// <summary>
    /// What Bevy puts on an entity along with a component: the components it requires, and theirs
    /// (a <c>Transform</c> brings <c>GlobalTransform</c>). The type's answer, the same for every entity.
    /// </summary>
    /// <exception cref="AbyssException">The id names nothing.</exception>
    public ComponentId[] Requires(ComponentId component)
    {
        ThrowIfDisposed();
        return Components(CallForArray<uint>(
            (output, capacity, written, total) => AbyssFfi.abyss_component_requires(_handle, component.Value, output, capacity, written, total),
            nameof(AbyssFfi.abyss_component_requires)));
    }

    /// <summary>
    /// What a load would give each of <paramref name="asked"/> on its own, field by field, if the entity
    /// were built from <paramref name="roots"/> as a load builds it: what a scene does not need to write.
    /// </summary>
    /// <remarks>
    /// Bevy is asked rather than the types' defaults, since a requirement can supply its own value: an
    /// empty entity is given the roots, with their hooks run as for a load, compared field by field and
    /// enum by enum, and despawned again. For an enum that differs, the result is its variant with only
    /// the fields the load does not give (<see cref="ComponentGiven.Differences"/>). Structural: chunks
    /// resolved before it are stale.
    /// </remarks>
    /// <param name="entity">The entity whose values are compared.</param>
    /// <param name="roots">What a load adds to it, in order.</param>
    /// <param name="asked">The components to answer for: any component, a root or one a root might bring.</param>
    /// <returns>One answer per entry of <paramref name="asked"/>, in order.</returns>
    /// <exception cref="AbyssException">The entity is gone, or an id names nothing.</exception>
    public ComponentGiven[] Given(ulong entity, ReadOnlySpan<ComponentId> roots, ReadOnlySpan<ComponentId> asked)
    {
        ThrowIfDisposed();

        if (asked.IsEmpty)
        {
            return [];
        }

        Span<uint> rootIds = roots.Length <= 64 ? stackalloc uint[roots.Length] : new uint[roots.Length];
        for (int i = 0; i < roots.Length; i++)
        {
            rootIds[i] = roots[i].Value;
        }

        // What the answer is laid out by: each component's fields and enums, in the engine's order.
        var names = new List<string>[asked.Length];
        uint[] askedIds = new uint[asked.Length];
        int length = 0;

        for (int i = 0; i < asked.Length; i++)
        {
            askedIds[i] = asked[i].Value;
            names[i] = [];

            if (LayoutOf(asked[i]) is ComponentLayout layout)
            {
                names[i].AddRange(layout.Fields.Select(static field => field.Name));
            }

            names[i].AddRange(ChoicesOf(asked[i]).Select(static choice => choice.Path));
            length += 1 + names[i].Count;
        }

        var answer = new byte[length];
        uint total = 0;

        // What differs of each enum comes as text beside the bytes, and seldom runs past this. A
        // longer one is asked for again with room for it, which asks Bevy again.
        var differences = new byte[1024];
        uint needed = 0;

        for (int asking = 0; asking < 2; asking++)
        {
            fixed (uint* rootBuffer = rootIds)
            fixed (uint* askedBuffer = askedIds)
            fixed (byte* written = answer)
            fixed (byte* text = differences)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_entity_given(
                        _handle,
                        entity,
                        rootBuffer,
                        (uint)roots.Length,
                        askedBuffer,
                        (uint)asked.Length,
                        written,
                        (uint)answer.Length,
                        &total,
                        text,
                        (uint)differences.Length,
                        &needed));
            }

            if (needed <= differences.Length)
            {
                break;
            }

            differences = new byte[needed];
        }

        RefreshVersion();

        if (total != answer.Length)
        {
            throw new InvalidOperationException(
                $"The engine answered {total} bytes about what a load gives, where the components' fields and enums make {answer.Length}.");
        }

        using var parts = JsonDocument.Parse(differences.AsMemory(0, (int)needed - 1));

        if (parts.RootElement.GetArrayLength() != asked.Length)
        {
            throw new InvalidOperationException(
                $"The engine answered what differs of {parts.RootElement.GetArrayLength()} components' enums, where {asked.Length} were asked about.");
        }

        var given = new ComponentGiven[asked.Length];
        int at = 0;

        for (int i = 0; i < asked.Length; i++)
        {
            bool brought = answer[at++] != 0;
            var same = new HashSet<string>(StringComparer.Ordinal);

            foreach (string name in names[i])
            {
                if (answer[at++] != 0)
                {
                    same.Add(name);
                }
            }

            // Each as the engine wrote it, so a variant's fields stay in the order its type
            // declares them.
            var differ = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (JsonProperty part in parts.RootElement[i].EnumerateObject())
            {
                differ[part.Name] = part.Value.GetRawText();
            }

            given[i] = new ComponentGiven(brought, same, differ);
        }

        return given;
    }

    /// <summary>
    /// What a new value of a component made from bytes starts as, which a scene load and
    /// <see cref="AddComponent"/> give it: the engine's default for its own (a transform's identity), the
    /// field initializers for one declared from C#, else zero.
    /// </summary>
    /// <param name="component">A component whose values are made from bytes, see <see cref="ComponentTraits.PlainData"/>; or a list, whose start is a new item's.</param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.ComponentNotPlainData"/> for one that is not, whose own type makes it.
    /// </exception>
    public byte[] StartOf(ComponentId component)
    {
        ThrowIfDisposed();

        // An id that names nothing has no size, and the engine says why it has no start either. A
        // list's is a new item's.
        var bytes = new byte[ListLayoutOf(component)?.ItemSize ?? SizeOf(component) ?? 0];
        byte none = 0;

        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_component_start(_handle, component.Value, bytes.Length == 0 ? &none : buffer, (uint)bytes.Length));
        }

        return bytes;
    }

    /// <summary>
    /// Whether a scene writes every field of a component, even one a load would give the same
    /// value: it is marked <see cref="SerializeAllFieldsAttribute"/>, or its Rust type
    /// <c>#[reflect(SerializeAllFields)]</c>.
    /// </summary>
    /// <param name="component">Which component.</param>
    public bool SerializesAllFields(ComponentId component)
    {
        ThrowIfDisposed();
        return _serializesAllFields.Contains(component.Value)
            || (TraitsOf(component) & ComponentTraits.SerializesAllFields) != 0;
    }

    /// <summary>What an entity is called (Bevy's <c>Name</c>), or <c>null</c> if nothing named it. See <see cref="SetEntityName"/>.</summary>
    /// <exception cref="AbyssException">The world does not hold that entity.</exception>
    public string? EntityName(ulong entity)
    {
        ThrowIfDisposed();

        // Asked for with a buffer already in hand rather than probing first, because a hierarchy
        // panel asks this of every entity it lists, ten times a second. Almost every name fits,
        // so the second call is the rare path rather than half of them.
        uint needed;
        uint found;
        Span<byte> bytes = stackalloc byte[128];

        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_name(_handle, entity, buffer, (uint)bytes.Length, &needed, &found));
        }

        if (found == 0)
        {
            return null;
        }

        if (needed <= 1)
        {
            return string.Empty;
        }

        if (needed > bytes.Length)
        {
            var longer = new byte[needed];
            fixed (byte* buffer = longer)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_entity_name(_handle, entity, buffer, needed, &needed, &found));
            }

            return Encoding.UTF8.GetString(longer.AsSpan(0, (int)(needed - 1)));
        }

        return Encoding.UTF8.GetString(bytes[..(int)(needed - 1)]);
    }

    /// <summary>
    /// Gives an entity a name, or takes it away for null. The engine owns the name, a string that cannot
    /// cross as bytes. Moves the entity between archetypes, so outstanding chunks are stale.
    /// </summary>
    /// <param name="entity">The entity to name.</param>
    /// <param name="name">What to call it, or null to remove the name.</param>
    /// <returns>Whether the entity was there to name.</returns>
    public bool SetEntityName(ulong entity, string? name)
    {
        ThrowIfDisposed();

        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_set_name(_handle, entity, name, &found));

        RefreshVersion();
        return found != 0;
    }

    /// <summary>
    /// Gives an entity a name held as UTF-8 bytes with a zero after them, as a scene's image holds
    /// one: the bytes cross as they are, where a string would be made of them and encoded again.
    /// </summary>
    /// <param name="entity">The entity to name.</param>
    /// <param name="terminated">The name's bytes, the zero after them included.</param>
    /// <returns>Whether the entity was there to name.</returns>
    internal bool SetEntityNameUtf8(ulong entity, ReadOnlySpan<byte> terminated)
    {
        ThrowIfDisposed();

        if (terminated.IsEmpty || terminated[^1] != 0)
        {
            throw new ArgumentException("A name's bytes are passed with the zero after them.", nameof(terminated));
        }

        uint found;
        fixed (byte* name = terminated)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_set_name_utf8(_handle, entity, name, &found));
        }

        RefreshVersion();
        return found != 0;
    }

    /// <summary>
    /// Finds the component registered under a name, as a file names it, or <c>null</c>: the engine's first,
    /// so a game's own <c>Transform</c> does not take the name over, then those declared from C#, then
    /// every one Bevy's type registry knows, by its short name or its full Rust path where two share one.
    /// </summary>
    public ComponentId? ComponentByName(string name)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        uint component;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_by_name(_handle, name, &component, &found));

        return found == 0 ? null : new ComponentId(component);
    }

    /// <summary>
    /// Every component that says it was called <paramref name="name"/> before, for a scene naming a
    /// component as it was: <see cref="FormerlySerializedAsAttribute"/> on a C# struct,
    /// <c>#[reflect(@FormerlySerializedAs("..."))]</c> on a Rust type. What an editor said
    /// (<see cref="SayRenamed"/>) first, then C#'s, then the engine's; more than one is the caller's to
    /// refuse. Only what the code declares now: a type let go of (<see cref="ForgetTypesFrom"/>) says nothing.
    /// </summary>
    /// <param name="name">The name a file holds.</param>
    public IReadOnlyList<ComponentId> ComponentsFormerlyNamed(string name)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        _formerlyDeclared ??= FormerlyDeclared();
        _formerlyDeclared.TryGetValue(name, out List<ComponentId>? declared);

        if (!_formerlyInRust.TryGetValue(name, out List<ComponentId>? rust))
        {
            rust = [.. Components(CallForArray<uint>(
                (output, capacity, written, total) => AbyssFfi.abyss_component_formerly_named(_handle, name, output, capacity, written, total),
                nameof(AbyssFfi.abyss_component_formerly_named)))];
            _formerlyInRust[name] = rust;
        }

        List<ComponentId> said = RenamedFrom(name);
        return [.. said, .. (declared ?? []).Except(said), .. rust.Except(said).Except(declared ?? [])];
    }

    /// <summary>
    /// Takes <paramref name="component"/> as a Rust component the engine says was called
    /// <paramref name="name"/>: for tests, as the engine's own library declares no component renamed.
    /// </summary>
    internal void SayFormerName(ComponentId component, string name)
    {
        _ = ComponentsFormerlyNamed(name);
        _formerlyInRust[name].Add(component);
    }

    /// <summary>
    /// Takes the components called <paramref name="was"/> and <paramref name="now"/> as one, as though its
    /// struct said <c>[FormerlySerializedAs(was)]</c>: for an editor that renamed a component in a game's
    /// code and files. Both ways, as the code is renamed before it is built again, and for the life of
    /// the world, so each earlier name finds it.
    /// </summary>
    /// <param name="was">What the component was called.</param>
    /// <param name="now">What it is called now.</param>
    public void SayRenamed(string was, string now)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(was);
        ArgumentException.ThrowIfNullOrEmpty(now);

        HashSet<string> names = new(StringComparer.Ordinal) { was, now };
        if (_renamed.TryGetValue(was, out HashSet<string>? before))
        {
            names.UnionWith(before);
        }

        foreach (string name in names)
        {
            _renamed[name] = names;
        }

        DeclaredVersion++;
    }

    /// <summary>The components by the other names <see cref="SayRenamed"/> gave <paramref name="name"/>'s, in name order.</summary>
    private List<ComponentId> RenamedFrom(string name)
    {
        List<ComponentId> found = [];

        if (_renamed.TryGetValue(name, out HashSet<string>? names))
        {
            foreach (string other in names.Where(other => other != name).Order(StringComparer.Ordinal))
            {
                if (ComponentByName(other) is ComponentId id)
                {
                    found.Add(id);
                }
            }
        }

        return found;
    }

    /// <summary>What each C# component registered here says it was called, from its struct.</summary>
    private Dictionary<string, List<ComponentId>> FormerlyDeclared()
    {
        var found = new Dictionary<string, List<ComponentId>>(StringComparer.Ordinal);

        foreach ((Type type, uint id) in _registered.OrderBy(pair => pair.Value))
        {
            foreach (string? old in System.Reflection.CustomAttributeExtensions.GetCustomAttributes<FormerlySerializedAsAttribute>(type, inherit: false)
                .Select(said => said.OldName))
            {
                if (string.IsNullOrEmpty(old))
                {
                    continue;
                }

                if (!found.TryGetValue(old, out List<ComponentId>? ids))
                {
                    ids = [];
                    found[old] = ids;
                }

                if (!ids.Contains(new ComponentId(id)))
                {
                    ids.Add(new ComponentId(id));
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Which entity this one is a child of, or <c>null</c> if it is a root. Bevy's <c>ChildOf</c> is read,
    /// never written: a parent is changed with <see cref="CommandBuffer.SetParent(ulong, ulong)"/>.
    /// </summary>
    public ulong? ParentOf(ulong entity)
    {
        ThrowIfDisposed();

        ulong parent;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_parent(_handle, entity, &parent, &found));

        return found == 0 ? null : parent;
    }

    /// <summary>
    /// Moves an entity in the hierarchy, as dragging it does: under <paramref name="parent"/>, or to the
    /// top level for zero, before <paramref name="before"/>, or last for zero.
    /// </summary>
    /// <param name="entity">The entity to move.</param>
    /// <param name="parent">The new parent, or zero for the top level.</param>
    /// <param name="before">The sibling it goes before there, or zero for last.</param>
    /// <param name="keepWorld">Whether it keeps its world position, rotation and scale; otherwise it keeps its local transform.</param>
    /// <returns>Where it was, which is what moves it back.</returns>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidPlacement"/> for a place it cannot go (under itself or a descendant,
    /// before itself or a non-sibling, or among the engine's own entities), and
    /// <see cref="AbyssStatus.EntityNotFound"/> for a missing entity. Nothing moves then.
    /// </exception>
    public Placement Place(ulong entity, ulong parent, ulong before, bool keepWorld)
    {
        ThrowIfDisposed();

        ulong wasParent;
        ulong wasBefore;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_place(_handle, entity, parent, before, keepWorld ? 1u : 0u, &wasParent, &wasBefore));

        RefreshVersion();
        return new Placement(wasParent, wasBefore);
    }

    /// <summary>An entity's transform, or null for one with none.</summary>
    /// <exception cref="AbyssException">The entity is not there.</exception>
    public Transform? ReadTransform(ulong entity)
    {
        ThrowIfDisposed();

        ComponentId id = Transform().Id;
        if (!Array.Exists(ComponentsOf(entity), carried => carried == id))
        {
            return null;
        }

        var read = default(Transform);
        ReadComponent(entity, id, MemoryMarshal.AsBytes(new Span<Transform>(ref read)));
        return read;
    }

    /// <summary>
    /// Writes a whole transform onto an entity, one field at a time, as the engine lets a
    /// transform be written: see <see cref="WriteComponent"/>. What puts an entity's transform back
    /// as it was, after a <see cref="Place"/> that did not keep it.
    /// </summary>
    /// <exception cref="AbyssException">The entity is not there, or has no transform.</exception>
    public void WriteTransform(ulong entity, Transform transform)
    {
        ThrowIfDisposed();

        ComponentLayout layout = LayoutOf(Transform().Id)
            ?? throw new InvalidOperationException("The engine did not describe its own transform.");
        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(new ReadOnlySpan<Transform>(in transform));

        foreach (ComponentField field in layout.Fields)
        {
            WriteComponent(entity, layout.Id, field.Offset, bytes.Slice(field.Offset, field.Size));
        }
    }

    /// <summary>
    /// Puts <paramref name="entities"/>, each with no parent, after every other entity with no
    /// parent, in the order given: what a load does with a scene's, in the order its file lists
    /// them.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidPlacement"/> for one with a parent, or the engine's own, and
    /// <see cref="AbyssStatus.EntityNotFound"/> for one that is not there. Nothing is ordered then.
    /// </exception>
    public void OrderRoots(ReadOnlySpan<ulong> entities)
    {
        ThrowIfDisposed();

        fixed (ulong* first = entities)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entities_order_roots(_handle, first, (uint)entities.Length));
        }

        RefreshVersion();
    }

    /// <summary>
    /// Sorts <paramref name="entities"/> into the order a hierarchy lists them: depth first, each
    /// entity's children after it in their order, from the entities with no parent in theirs.
    /// </summary>
    public void SortAsHierarchy(Span<ulong> entities)
    {
        ThrowIfDisposed();

        fixed (ulong* first = entities)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entities_sort_as_hierarchy(_handle, first, (uint)entities.Length));
        }
    }

    /// <summary>
    /// What a component is called: the shortest name that finds it again, <c>Transform</c>, and the full
    /// Rust path only where the short one finds something else, as a scene writes it. Empty when the id
    /// names nothing.
    /// </summary>
    public string NameOf(ComponentId component)
    {
        ThrowIfDisposed();

        uint needed;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_name(_handle, component.Value, null, 0, &needed));

        if (needed <= 1)
        {
            return string.Empty;
        }

        Span<byte> buffer = needed <= 128 ? stackalloc byte[(int)needed] : new byte[needed];
        fixed (byte* target = buffer)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_component_name(_handle, component.Value, target, needed, &needed));
        }

        return System.Text.Encoding.UTF8.GetString(buffer[..(int)(needed - 1)]);
    }

    /// <summary>How big one value of a component is, or <c>null</c> if the id names nothing.</summary>
    public int? SizeOf(ComponentId component)
    {
        ThrowIfDisposed();

        uint size;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_size(_handle, component.Value, &size, &found));

        return found == 0 ? null : (int)size;
    }

    /// <summary>
    /// Where a component's fields sit, found by id, or <c>null</c>: the ordinary answer for most of what
    /// Bevy declares, which an inspector shows as a component it cannot read. See <see cref="LayoutOf(string)"/>.
    /// </summary>
    public ComponentLayout? LayoutOf(ComponentId component)
    {
        ThrowIfDisposed();

        int? size = SizeOf(component);
        if (size is null)
        {
            return null;
        }

        ComponentLayout layout = ComponentLayout.LoadById(_handle, NameOf(component), component, size.Value);
        return layout.Fields.Count == 0 ? null : layout;
    }

    /// <summary>Copies one entity's component into <paramref name="into"/>, in one crossing, as bytes.</summary>
    /// <returns>How many bytes were written.</returns>
    /// <exception cref="AbyssException">
    /// The entity is gone, does not carry the component, or the buffer is too small.
    /// </exception>
    public int ReadComponent(ulong entity, ComponentId component, Span<byte> into)
    {
        ThrowIfDisposed();

        uint written;
        fixed (byte* buffer = into)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_component_read(
                    _handle,
                    entity,
                    component.Value,
                    buffer,
                    (uint)into.Length,
                    &written));
        }

        return (int)written;
    }

    /// <summary>Writes bytes into one entity's component at <paramref name="offset"/>.</summary>
    /// <remarks>
    /// Refused (<see cref="AbyssStatus.ComponentNotWritable"/>) unless the component is plain data
    /// (<see cref="RegisterComponent{T}(string?)"/>) or the write lies inside a field the engine described,
    /// where every bit pattern is valid: never over an <c>Entity</c> or a <c>Handle</c>. Published through
    /// Bevy's change detection, as a system's write is.
    /// </remarks>
    public void WriteComponent(ulong entity, ComponentId component, int offset, ReadOnlySpan<byte> bytes)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(offset);

        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_component_write(
                    _handle,
                    entity,
                    component.Value,
                    (uint)offset,
                    buffer,
                    (uint)bytes.Length));
        }
    }

    /// <summary>
    /// Whether the component is one the engine declares itself, which <see cref="EngineComponent{T}"/> binds
    /// a mirror to; whether writes to it are published is <see cref="TraitsOf"/>'s answer.
    /// </summary>
    public bool IsEngineComponent(ComponentId component) =>
        (TraitsOf(component) & ComponentTraits.Engine) != 0;

    /// <summary>What a component is, in one crossing; <see cref="ComponentTraits.None"/> if the id names nothing.</summary>
    public ComponentTraits TraitsOf(ComponentId component)
    {
        ThrowIfDisposed();

        uint traits;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_traits(_handle, component.Value, &traits, &found));

        return found == 0 ? ComponentTraits.None : (ComponentTraits)traits;
    }

    /// <summary>
    /// Puts a component on an entity with a starting value, as Add Component does: a Rust type's default,
    /// with what it requires (a light brings its transform), or zeroes for one declared from C#. How a
    /// Bevy or plugin component gets onto an entity from C#, as a spawn's bytes cannot hold a handle, an
    /// enum or a string. False where the entity has it already, which is left as it is. Structural.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.ComponentHasNoDefault"/> for a Rust type without
    /// <c>#[reflect(Component, Default)]</c>, or the entity is gone.
    /// </exception>
    public bool AddComponent(ulong entity, ComponentId component)
    {
        ThrowIfDisposed();

        uint added;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_component_add(_handle, entity, component.Value, &added));

        RefreshVersion();
        return added != 0;
    }

    /// <summary>
    /// Takes a component off an entity, and reports whether it was there to take. What it required stays,
    /// as something else may need it: taking <c>Transform</c> leaves <c>GlobalTransform</c>. Structural when
    /// it removed something.
    /// </summary>
    /// <exception cref="AbyssException">The entity is gone, or the id names a resource or nothing.</exception>
    public bool RemoveComponent(ulong entity, ComponentId component)
    {
        ThrowIfDisposed();

        uint removed;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_component_remove(_handle, entity, component.Value, &removed));

        RefreshVersion();
        return removed != 0;
    }

    /// <summary>
    /// Every component Add Component offers, by the name that finds it again: those of Bevy and every
    /// plugin that Bevy's registry can make, and every one declared from C#, listed as <c>game</c>'s. Not
    /// what Bevy works out for itself. Sorted by name.
    /// </summary>
    public IReadOnlyList<AddableComponent> AddableComponents()
    {
        ThrowIfDisposed();

        uint needed;
        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_components_addable(_handle, null, 0, &needed, &count));

        var bytes = new byte[needed];
        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_components_addable(_handle, buffer, needed, &needed, &count));
        }

        string text = Encoding.UTF8.GetString(bytes, 0, (int)needed - 1);
        var addable = new List<AddableComponent>((int)count);

        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int tab = line.IndexOf('\t', StringComparison.Ordinal);
            var component = tab < 0 ? new AddableComponent(line, string.Empty) : new AddableComponent(line[..tab], line[(tab + 1)..]);

            if (!IsFieldsOnly(component.Name))
            {
                addable.Add(component);
            }
        }

        return addable;
    }

    /// <summary>
    /// What the editor's Help > About says of the engine this world runs: the Bevy it is built on,
    /// and the graphics adapter its renderer chose and the API it draws through, none for a world
    /// that draws nothing.
    /// </summary>
    public EngineAbout About()
    {
        ThrowIfDisposed();

        string text = CallForText((output, capacity, written) => AbyssFfi.abyss_world_about(_handle, output, capacity, written), nameof(AbyssFfi.abyss_world_about));
        using var document = JsonDocument.Parse(text);
        JsonElement root = document.RootElement;
        string? Text(string name) => root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        return new EngineAbout(Text("bevy") ?? string.Empty, Text("adapter"), Text("backend"));
    }

    /// <summary>
    /// The enums a component holds, which its layout cannot describe; empty for one declared from C#, or one
    /// Bevy's registry cannot reach. Never changes while the world lives. See <see cref="ComponentChoice"/>.
    /// </summary>
    /// <param name="component">Which component.</param>
    /// <exception cref="AbyssException">The id names no component.</exception>
    public IReadOnlyList<ComponentChoice> ChoicesOf(ComponentId component)
    {
        ThrowIfDisposed();

        if (_choices.TryGetValue(component.Value, out IReadOnlyList<ComponentChoice>? known))
        {
            return known;
        }

        string text = CallForText(
            (output, capacity, written) => AbyssFfi.abyss_component_choices(_handle, component.Value, output, capacity, written),
            nameof(AbyssFfi.abyss_component_choices));

        using var document = JsonDocument.Parse(text);
        var choices = new List<ComponentChoice>();

        foreach (JsonElement choice in document.RootElement.EnumerateArray())
        {
            var variants = new List<ChoiceVariant>();
            foreach (JsonElement variant in choice.GetProperty("variants").EnumerateArray())
            {
                JsonElement value = variant.GetProperty("value");
                variants.Add(new ChoiceVariant(
                    variant.GetProperty("name").GetString() ?? string.Empty,
                    value.ValueKind == JsonValueKind.Null ? null : value.GetRawText()));
            }

            choices.Add(new ComponentChoice(choice.GetProperty("path").GetString() ?? string.Empty, variants));
        }

        _choices[component.Value] = choices;
        return choices;
    }

    /// <summary>
    /// The paths of the fields inside a component Bevy works out for itself, each covering what is under
    /// it (a camera's <c>computed</c>); one inside an enum named by the enum's path, the variant and the
    /// field, <c>Perspective.aspect_ratio</c>. A scene leaves them out and the inspector does not let them
    /// be edited, as <see cref="ComponentTraits.Computed"/> for a whole component. Kept: it never changes.
    /// </summary>
    /// <param name="component">Which component.</param>
    /// <exception cref="AbyssException">The id names no component.</exception>
    public IReadOnlyList<string> ComputedFieldsOf(ComponentId component)
    {
        ThrowIfDisposed();

        if (_computedFields.TryGetValue(component.Value, out IReadOnlyList<string>? known))
        {
            return known;
        }

        string text = CallForText(
            (output, capacity, written) => AbyssFfi.abyss_component_computed_fields(_handle, component.Value, output, capacity, written),
            nameof(AbyssFfi.abyss_component_computed_fields));

        using var document = JsonDocument.Parse(text);
        string[] paths = [.. document.RootElement.EnumerateArray().Select(path => path.GetString() ?? string.Empty)];

        _computedFields[component.Value] = paths;
        return paths;
    }

    /// <summary>
    /// Whether a field of a component - a path its layout or its enums name, or one inside an
    /// enum's variant - is one Bevy works out for itself; see <see cref="ComputedFieldsOf"/>.
    /// </summary>
    /// <param name="component">Which component.</param>
    /// <param name="path">The field's path, dotted through any nesting.</param>
    public bool IsComputedField(ComponentId component, string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        foreach (string prefix in ComputedFieldsOf(component))
        {
            if (path.StartsWith(prefix, StringComparison.Ordinal)
                && (path.Length == prefix.Length || path[prefix.Length] == '.'))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The value of every enum an entity's component holds, by path, as JSON as Bevy's reflection writes
    /// it; one holding an asset handle is left out.
    /// </summary>
    /// <param name="entity">The entity.</param>
    /// <param name="component">Which of its components.</param>
    /// <exception cref="AbyssException">
    /// The entity is gone (<see cref="AbyssStatus.EntityNotFound"/>) or does not carry the component.
    /// </exception>
    public IReadOnlyDictionary<string, string> ChoicesIn(ulong entity, ComponentId component)
    {
        ThrowIfDisposed();

        string text = CallForText(
            (output, capacity, written) => AbyssFfi.abyss_entity_choices(_handle, entity, component.Value, output, capacity, written),
            nameof(AbyssFfi.abyss_entity_choices));

        using var document = JsonDocument.Parse(text);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (JsonProperty value in document.RootElement.EnumerateObject())
        {
            values[value.Name] = value.Value.GetRawText();
        }

        return values;
    }

    /// <summary>
    /// Sets the enum at <paramref name="path"/> in an entity's component to a JSON value in Bevy's
    /// reflection format, marking it changed as any write through Bevy does. Fields may be left out, as a
    /// scene writes them: they keep the variant's current values, or start as choosing the variant starts
    /// them (<see cref="ChoiceVariant.Value"/>).
    /// </summary>
    /// <param name="entity">The entity.</param>
    /// <param name="component">Which of its components.</param>
    /// <param name="path">Where the enum is, as in <see cref="ComponentChoice.Path"/>.</param>
    /// <param name="value">The value, as JSON.</param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.ChoiceNotFound"/> for a path that names no enum,
    /// <see cref="AbyssStatus.InvalidChoice"/> for a value that is not one of its variants, or an entity
    /// error.
    /// </exception>
    public void SetChoice(ulong entity, ComponentId component, string path, string value)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(value);

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_choice_set(_handle, entity, component.Value, path, value));
    }

    /// <summary>
    /// Takes components off an entity and keeps each whole, an asset handle's included, under
    /// <paramref name="token"/> for <see cref="PutBackComponents"/>: what an undo of Remove Component needs.
    /// Components it lacks are passed over; the same token again replaces what was kept. Structural.
    /// </summary>
    /// <returns>How many it took.</returns>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public int TakeComponents(ulong entity, ReadOnlySpan<ComponentId> components, ulong token)
    {
        ThrowIfDisposed();

        Span<uint> ids = components.Length <= 64 ? stackalloc uint[components.Length] : new uint[components.Length];
        for (int at = 0; at < components.Length; at++)
        {
            ids[at] = components[at].Value;
        }

        uint taken;
        fixed (uint* buffer = ids)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_components_take(_handle, entity, buffer, (uint)ids.Length, token, &taken));
        }

        RefreshVersion();
        return (int)taken;
    }

    /// <summary>
    /// Puts back on an entity what <see cref="TakeComponents"/> kept under
    /// <paramref name="token"/>, as it was - and keeps it, so an undo can be redone and undone again.
    /// </summary>
    /// <returns>How many it put back: none for a token nothing is kept under.</returns>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public int PutBackComponents(ulong entity, ulong token)
    {
        ThrowIfDisposed();

        uint restored;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_components_restore(_handle, entity, token, &restored));

        RefreshVersion();
        return (int)restored;
    }

    /// <summary>
    /// Sets components of an entity back to what <see cref="AddComponent"/> starts them as, each value
    /// replaced where it is, and keeps what each held whole, an asset handle's included, under
    /// <paramref name="token"/> for <see cref="UndoReset"/>: what the Inspector's Reset does. A Rust
    /// type's value is replaced by an insert, which runs its hooks; a list is emptied. Components it
    /// lacks are passed over; the same token again replaces what was kept. Structural.
    /// </summary>
    /// <returns>How many it reset.</returns>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.ComponentHasNoDefault"/> for a component nothing says how to start, before
    /// any is reset, or the entity is gone.
    /// </exception>
    public int ResetComponents(ulong entity, ReadOnlySpan<ComponentId> components, ulong token)
    {
        ThrowIfDisposed();

        Span<uint> ids = components.Length <= 64 ? stackalloc uint[components.Length] : new uint[components.Length];
        for (int at = 0; at < components.Length; at++)
        {
            ids[at] = components[at].Value;
        }

        uint reset;
        fixed (uint* buffer = ids)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_components_reset(_handle, entity, buffer, (uint)ids.Length, token, &reset));
        }

        RefreshVersion();
        return (int)reset;
    }

    /// <summary>
    /// Puts what <see cref="ResetComponents"/> kept under <paramref name="token"/> back over an entity's
    /// components, each as it was - and keeps it, so a reset can be redone and undone again.
    /// </summary>
    /// <returns>How many it put back: none for a token nothing is kept under.</returns>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public int UndoReset(ulong entity, ulong token)
    {
        ThrowIfDisposed();

        uint restored;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_components_undo_reset(_handle, entity, token, &restored));

        RefreshVersion();
        return (int)restored;
    }

    /// <summary>
    /// Takes an entity and everything under it out of the world, each value kept whole under
    /// <paramref name="token"/> for <see cref="PutBackEntities"/>: what the hierarchy's Delete does. The
    /// same token again replaces what was kept. Structural.
    /// </summary>
    /// <returns>Where it was, and how many entities went.</returns>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidPlacement"/> for the engine's own, which nobody takes out of
    /// the world, and <see cref="AbyssStatus.EntityNotFound"/> for an entity that is not there.
    /// Nothing is taken then.
    /// </exception>
    public TakenEntities TakeEntities(ulong entity, ulong token)
    {
        ThrowIfDisposed();

        ulong parent;
        ulong before;
        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entities_take(_handle, entity, token, &parent, &before, &count));

        RefreshVersion();
        return new TakenEntities(new Placement(parent, before), (int)count);
    }

    /// <summary>
    /// Keeps an entity and everything under it under <paramref name="token"/>, as <see cref="TakeEntities"/>
    /// does, and leaves them in the world: what <see cref="PutBackEntities"/> spawns then is a copy, what
    /// Duplicate makes, an entity inside a value pointing at its copy. Not structural.
    /// </summary>
    /// <returns>Where it is, and how many entities were kept.</returns>
    /// <exception cref="AbyssException">As <see cref="TakeEntities"/>; nothing is kept then.</exception>
    public TakenEntities KeepEntities(ulong entity, ulong token)
    {
        ThrowIfDisposed();

        ulong parent;
        ulong before;
        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entities_keep(_handle, entity, token, &parent, &before, &count));

        return new TakenEntities(new Placement(parent, before), (int)count);
    }

    /// <summary>
    /// Lets go of what <see cref="TakeEntities"/> or <see cref="KeepEntities"/> kept under
    /// <paramref name="token"/>, and of the assets its values held with it.
    /// </summary>
    /// <returns>Whether anything was kept under it.</returns>
    public bool ForgetEntities(ulong token)
    {
        ThrowIfDisposed();

        uint forgotten;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entities_forget(_handle, token, &forgotten));

        return forgotten != 0;
    }

    /// <summary>
    /// Puts back what <see cref="TakeEntities"/> kept under <paramref name="token"/>, each as a new
    /// entity, and keeps it, so it can be put back again.
    /// </summary>
    /// <remarks>
    /// Bevy gives an id out once, so each comes back as another entity; an entity inside a value that
    /// went with it, an <see cref="EntityRef"/> included, is the one it is now. What names one from outside
    /// still names what it did, which <see cref="Repoint"/> moves to them. The one taken first has no
    /// parent until <see cref="Place"/> gives it one. Structural.
    /// </remarks>
    /// <returns>
    /// Each as its old id and its new one, the one taken first first; none for a token nothing is
    /// kept under.
    /// </returns>
    public IReadOnlyList<(ulong Was, ulong Is)> PutBackEntities(ulong token)
    {
        ThrowIfDisposed();

        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entities_put_back(_handle, token, null, 0, &count));

        if (count == 0)
        {
            return [];
        }

        var pairs = new ulong[count * 2];
        fixed (ulong* buffer = pairs)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entities_put_back(_handle, token, buffer, count, &count));
        }

        RefreshVersion();

        var back = new (ulong Was, ulong Is)[count];
        var made = new ulong[count];
        for (int at = 0; at < back.Length; at++)
        {
            back[at] = (pairs[at * 2], pairs[(at * 2) + 1]);
            made[at] = back[at].Is;
        }

        // An entity a C# component of one of them names, which went with it, is the one it is now too.
        Repoint(back, made);
        return back;
    }

    /// <summary>What <see cref="TakeEntities"/> keeps under <paramref name="token"/>; nothing for a token nothing is kept under.</summary>
    public TakenReport ReportTaken(ulong token)
    {
        ThrowIfDisposed();

        nint handle = _handle;
        string text = CallForText(
            (output, capacity, written) => AbyssFfi.abyss_entities_taken_report(handle, token, output, capacity, written),
            nameof(AbyssFfi.abyss_entities_taken_report));

        using var report = JsonDocument.Parse(text);
        JsonElement root = report.RootElement;

        return new TakenReport(
            [.. root.GetProperty("unkept").EnumerateArray().Select(name => name.GetString() ?? string.Empty)],
            [.. root.GetProperty("components").EnumerateArray().Select(id => new ComponentId(id.GetUInt32()))]);
    }
}
