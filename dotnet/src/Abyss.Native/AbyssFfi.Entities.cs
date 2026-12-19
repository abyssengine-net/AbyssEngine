using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>Reads what image an entity's sprite draws: 0 for one the engine did not make or load, or none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_sprite_image(nint world, ulong entity, ulong* outImage, uint* outFound);

    /// <summary>Reads the size an entity's sprite takes from its image, in pixels: its rectangle of it, its atlas cell, or the whole image.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_sprite_size(nint world, ulong entity, float* outSize, uint* outFound);

    /// <summary>Has an entity's sprite draw an image, 0 for none, giving it a sprite if it has none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_set_sprite_image(nint world, ulong entity, ulong image, uint* outFound);

    /// <summary>Has an entity's sprite draw the slice of an image called a name, giving it a sprite if it has none.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_set_sprite_slice(nint world, ulong entity, ulong image, string name, uint* outFound);

    /// <summary>Finds the component registered under a name, if one is.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_by_name(nint world, string name, uint* outComponent, uint* outFound);

    /// <summary>Lists every Rust component that says it was called a name before; ask with a null buffer for the count.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_formerly_named(
        nint world,
        string name,
        uint* outIds,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Finds any component by name, with its size and alignment; an error if none.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_lookup(
        nint world,
        string name,
        uint* outComponent,
        uint* outSize,
        uint* outAlign);

    /// <summary>What a component is, as <c>COMPONENT_IS_*</c> bits.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_traits(nint world, uint component, uint* outTraits, uint* outFound);

    /// <summary>Puts a component on an entity with its starting value, unless it has one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_component_add(nint world, ulong entity, uint component, uint* outAdded);

    /// <summary>Writes every component that could be added, one to a line as name, tab, crate.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_components_addable(nint world, byte* output, uint capacity, uint* outWritten, uint* outCount);

    /// <summary>Writes the enums a component holds, as JSON: their paths, variants and starting values.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_choices(nint world, uint component, byte* output, uint capacity, uint* outWritten);

    /// <summary>Writes the paths of the fields in a component that Bevy works out, as a JSON array.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_computed_fields(nint world, uint component, byte* output, uint capacity, uint* outWritten);

    /// <summary>Writes what a component's fields say about themselves, as a JSON array of <c>{"field", "range"?, "tooltip"?, "hidden"?, "was"?}</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_hints(nint world, uint component, byte* output, uint capacity, uint* outWritten);

    /// <summary>Writes the value of every enum one entity's component holds, as a JSON object by path.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_choices(nint world, ulong entity, uint component, byte* output, uint capacity, uint* outWritten);

    /// <summary>Sets the enum at a path in one entity's component to a value written as JSON.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_choice_set(nint world, ulong entity, uint component, string path, string value);

    /// <summary>Writes how a move from one component declared from C# to another would carry each field, as JSON.</summary>
    /// <remarks><c>renamed</c> is a line per old name, a tab, and the field's name now; null for none.</remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_mapping(nint world, uint from, uint to, string? renamed, byte* output, uint capacity, uint* outWritten);

    /// <summary>Moves every entity's component onto another by field name, or old name, and takes the first off.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_move(nint world, uint from, uint to, string? renamed, uint* outMoved);

    /// <summary>Takes a component declared from C# off every entity that carries it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_strip(nint world, uint component, uint* outStripped);

    /// <summary>Stops a component declared from C# being found by its name, leaving it on every entity that carries it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_undeclare(nint world, uint component, uint* outCarrying);

    /// <summary>Takes components off an entity and keeps them under a token.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_components_take(
        nint world,
        ulong entity,
        uint* components,
        uint count,
        ulong token,
        uint* outTaken);

    /// <summary>Puts back on an entity what was kept under a token.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_components_restore(nint world, ulong entity, ulong token, uint* outRestored);

    /// <summary>Sets components of an entity back to what adding them starts them as, keeping what each held under a token.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_components_reset(
        nint world,
        ulong entity,
        uint* components,
        uint count,
        ulong token,
        uint* outReset);

    /// <summary>Puts what a reset kept under a token back over an entity's components.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_components_undo_reset(nint world, ulong entity, ulong token, uint* outRestored);

    /// <summary>Takes an entity and everything under it out of the world, kept under a token; writes where it was and how many went.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_take(
        nint world,
        ulong entity,
        ulong token,
        ulong* outParent,
        ulong* outBefore,
        uint* outCount);

    /// <summary>Keeps an entity and everything under it under a token and leaves them in the world, to be put back as a copy; writes where it is and how many.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_keep(
        nint world,
        ulong entity,
        ulong token,
        ulong* outParent,
        ulong* outBefore,
        uint* outCount);

    /// <summary>Lets go of what is kept under a token, writing non-zero if anything was.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_forget(nint world, ulong token, uint* outForgotten);

    /// <summary>Puts back what was taken under a token, each as a new entity, writing each as its old id and its new one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_put_back(nint world, ulong token, ulong* outPairs, uint capacity, uint* outCount);

    /// <summary>Writes what is kept under a token, as JSON: what could not be kept, and every component the entities carried.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_taken_report(nint world, ulong token, byte* output, uint capacity, uint* outWritten);

    /// <summary>Takes a component off an entity, if it has it. Only that component; what it required stays.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_component_remove(nint world, ulong entity, uint component, uint* outRemoved);

    /// <summary>Gives an entity a name, or takes its name away when the name is null.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_set_name(nint world, ulong entity, string? name, uint* outFound);

    /// <summary>Gives an entity a name from UTF-8 bytes ending in a zero, made into nothing on the way; see <see cref="abyss_entity_set_name"/>.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_entity_set_name")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_set_name_utf8(nint world, ulong entity, byte* name, uint* outFound);

    /// <summary>
    /// Puts an entity under a parent, or among those with none for zero, before a sibling, or last
    /// for zero, keeping where it is in the world when <paramref name="keepWorld"/> is not zero;
    /// writes where it was.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_place(
        nint world,
        ulong entity,
        ulong parent,
        ulong before,
        uint keepWorld,
        ulong* outParent,
        ulong* outBefore);

    /// <summary>Puts entities with no parent after the rest, in the order given, as a load does a scene's.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_order_roots(nint world, ulong* entities, uint count);

    /// <summary>Sorts entities in place into the order a hierarchy lists them.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_sort_as_hierarchy(nint world, ulong* entities, uint count);

    /// <summary>Reads what an entity is called, as null-terminated UTF-8.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_entity_name(
        nint world,
        ulong entity,
        byte* outName,
        uint capacity,
        uint* outWritten,
        uint* outFound);

    /// <summary>Reads which entity an entity is a child of.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_entity_parent(nint world, ulong entity, ulong* outParent, uint* outFound);

    /// <summary>Copies the entities under an entity, in the hierarchy's order, as many as there is room for, and says how many there are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_entity_children(nint world, ulong entity, ulong* outChildren, uint capacity, uint* outCount);

    /// <summary>Where the children a <c>Children</c> value in a column holds are, as entity ids, and how many: no world, any thread.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_children_at(byte* value, ulong** outItems, uint* outCount);

    /// <summary>Where the UTF-8 of a <c>Name</c> value in a column is, and how many bytes: no world, any thread.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_name_at(byte* value, byte** outBytes, uint* outLength);

    /// <summary>Reads what mesh and material an entity is drawn with.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_mesh(
        nint world,
        ulong entity,
        ulong* outMesh,
        ulong* outMaterial,
        uint* outFound);

    /// <summary>Reads what mesh an entity carries, material or no material: 0 for one the engine did not make, or none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_mesh_carried(nint world, ulong entity, ulong* outMesh, uint* outFound);

    /// <summary>Reads what material an entity is drawn with, mesh or no mesh.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_material(nint world, ulong entity, ulong* outMaterial, uint* outFound);

    /// <summary>Fills a buffer with the components Bevy puts on an entity along with this one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_requires(
        nint world,
        uint component,
        uint* outIds,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Writes, for each asked component, whether a load built from the roots brings it, then for
    /// each of its fields and enums whether the entity holds what that load gives; and, as JSON, what
    /// a scene writes of each enum that differs. Structural: spawns and takes away an entity to ask.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_given(
        nint world,
        ulong entity,
        uint* roots,
        uint rootCount,
        uint* asked,
        uint askedCount,
        byte* outGiven,
        uint capacity,
        uint* outTotal,
        byte* outDifferences,
        uint differencesCapacity,
        uint* outDifferencesWritten);

    /// <summary>Writes what a new value of a component made from bytes starts as.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_start(
        nint world,
        uint component,
        byte* outBytes,
        uint capacity);

    /// <summary>Says what a new value of a component declared from C# starts as: one value's bytes, from its field initializers.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_set_start(
        nint world,
        uint component,
        byte* start,
        uint len);

    /// <summary>Fills a buffer with the component ids an entity carries.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_components(
        nint world,
        ulong entity,
        uint* outIds,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Writes what a component is called, as UTF-8 with a trailing NUL.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_name(
        nint world,
        uint component,
        byte* buffer,
        uint capacity,
        uint* outWritten);

    /// <summary>Reports a component's size, and whether the id names anything.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_size(
        nint world,
        uint component,
        uint* outSize,
        uint* outFound);

    /// <summary>Fills a buffer with a component's field table, found by id.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_fields(
        nint world,
        uint component,
        NativeFieldDescriptor* outFields,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Copies one entity's component into a buffer.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_component_read(
        nint world,
        ulong entity,
        uint component,
        byte* outBytes,
        uint capacity,
        uint* outWritten);

    /// <summary>Writes bytes into one entity's component, if the engine can vouch for them.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_component_write(
        nint world,
        ulong entity,
        uint component,
        uint offset,
        byte* bytes,
        uint length);

    /// <summary>Copies one entity's component into a buffer, saying whether the entity is there and carries it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_entity_component_get(
        nint world,
        ulong entity,
        uint component,
        byte* outBytes,
        uint capacity,
        uint* outFound);

    /// <summary>Writes one whole value of a component onto an entity, saying whether it was there to write.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_entity_component_set(
        nint world,
        ulong entity,
        uint component,
        byte* bytes,
        uint length,
        uint* outFound);

    /// <summary>Registers a plain-data component type by name and memory layout.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_register(
        nint world,
        string name,
        uint size,
        uint align,
        uint* outComponentId);

    /// <summary>Registers a plain-data component type that also says where its fields are.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_register_described(
        nint world,
        string name,
        uint size,
        uint align,
        NativeFieldDescriptor* fields,
        uint fieldCount,
        uint* outComponentId);

    /// <summary>Says which fields of a declared component are turns, each the name its four numbers are under, one to a line.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_set_turns(nint world, uint component, string turns);

    /// <summary>How many items an entity's list holds.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_entity_list_len(nint world, ulong entity, uint component, uint* outLen);

    /// <summary>Copies an entity's list's items out, as many as there is room for, and says how many it holds.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_entity_list_read(
        nint world,
        ulong entity,
        uint component,
        byte* outBytes,
        uint capacity,
        uint* outCount);

    /// <summary>Writes bytes into an entity's list's items, at an offset into them.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_entity_list_write(
        nint world,
        ulong entity,
        uint component,
        uint offset,
        byte* bytes,
        uint length);

    /// <summary>Gives an entity's list these bytes as its items.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_entity_list_set(nint world, ulong entity, uint component, byte* bytes, uint length);

    /// <summary>Makes an entity's list hold this many items, each new one a copy of the last.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_entity_list_resize(nint world, ulong entity, uint component, uint count);

    /// <summary>Where an entity's list's header is, to read and write its items in place until the next structural change.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_entity_list_pointer(nint world, ulong entity, uint component, NativeListHeader** outHeader);

    /// <summary>Spawns zero-initialized entities carrying every listed component.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_spawn_batch(
        nint world,
        uint* componentIds,
        uint componentCount,
        uint entityCount);

    /// <summary>Reserves entity ids that a later spawn command will create.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_reserve(nint world, uint count, ulong* outEntities);

    /// <summary>Returns reserved ids that will not be used.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_release(nint world, ulong* entities, uint count);
}
