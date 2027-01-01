using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Captures, made by hand.
/// </summary>
/// <remarks>
/// <b>This is the point of the view models being a project with no toolkit in it.</b> A capture is
/// a plain value, so a test can write one describing a world that does not exist, feed it to a
/// panel and read what the panel would show - no engine, no window, no frame, no dispatcher. What
/// is left untested is XAML, which a test could not have checked meaningfully anyway.
/// </remarks>
internal static class Snapshots
{
    internal static ComponentId Component(uint id) => new(id);

    internal static EntitySnapshot Named(uint index, string name) =>
        new(index, index, 0, name);

    internal static EntitySnapshot Entity(uint index, uint generation = 0) =>
        new(((ulong)generation << 32) | index, index, generation);

    /// <summary>The same entity, hanging off another one.</summary>
    internal static EntitySnapshot Child(uint index, uint parent, string? name = null) =>
        new(index, index, 0, name, parent);

    /// <summary>An entity that exists to hold a resource, a system or an observer.</summary>
    internal static EntitySnapshot Engine(uint index) =>
        new(index, index, 0, null, 0, EntityKind.Engine);

    /// <summary>An entity that carries these components, hanging off another one or not.</summary>
    /// <remarks>
    /// Pass the same list object for entities carrying the same things, which is what a real
    /// capture does - one list per archetype.
    /// </remarks>
    internal static EntitySnapshot Carrying(
        uint index,
        string? name,
        IReadOnlyList<string> carries,
        uint parent = 0) =>
        new(index, index, 0, name, parent, EntityKind.Ordinary, carries);

    internal static FieldSnapshot Field(string name, int offset, double value, FieldKind kind = FieldKind.F32) =>
        new(name, offset, kind, [value]);

    internal static FieldSnapshot Array(string name, int offset, FieldKind kind, params double[] values) =>
        new(name, offset, kind, [.. values.Select(value => (FieldValue)value)]);

    internal static ComponentSnapshot Described(
        uint id,
        string name,
        int size,
        params FieldSnapshot[] fields) =>
        new(Component(id), name, size, true, true, fields);

    internal static ComponentSnapshot Undescribed(uint id, string name, int size) =>
        new(Component(id), name, size, false, true, []);

    internal static ComponentSnapshot Unreadable(uint id, string name, int size) =>
        new(Component(id), name, size, true, false, []);

    /// <summary>A surface the selected entity is drawn with.</summary>
    internal static MaterialSnapshot Surface(
        ulong id = 2UL << 56,
        MaterialSpec? spec = null,
        string path = "",
        AssetState state = AssetState.NotLoaded,
        params TextureSnapshot[] textures) =>
        new(new MaterialId(id), path, state, true, spec ?? MaterialSpec.Default, textures);

    /// <summary>A surface whose file has not arrived, so nothing can be said about it.</summary>
    internal static MaterialSnapshot Waiting(ulong id = 2UL << 56, string path = "models/x.gltf#Materials/Stone") =>
        new(new MaterialId(id), path, AssetState.Loading, false, default, []);

    internal static TextureSnapshot Slot(string name, ulong image = Assets.None, string path = "") =>
        new(name, image, path);

    internal static InspectionSnapshot Of(
        long sequence,
        IReadOnlyList<EntitySnapshot> entities,
        ulong selected = 0,
        IReadOnlyList<ComponentSnapshot>? components = null,
        int? total = null,
        MaterialSnapshot? material = null) =>
        new(sequence, selected, total ?? entities.Count, 0, entities, components ?? [], material);

    /// <summary>The same capture again, with a new sequence number so it is not ignored.</summary>
    internal static InspectionSnapshot Again(this InspectionSnapshot snapshot) =>
        snapshot with { Sequence = snapshot.Sequence + 1 };
}
