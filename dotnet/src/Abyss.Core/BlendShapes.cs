using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// One blend shape's weight, an item of the engine's list <c>BlendShapes</c>: how much of the
/// shape a model's mesh is drawn with. A node of a model whose mesh has blend shapes — glTF's morph
/// targets, Blender's shape keys — carries the list, a weight for each shape in the mesh's order.
/// </summary>
/// <remarks>
/// Set by its shape's key through <see cref="World.BlendShapes"/> rather than by its place:
/// <c>world.BlendShapes(face)[Addresses.Face.BlendShapes.Smile] = 1f</c>. A clip of the model
/// that plays its weights writes them here as it plays, and wins over a script for the shapes it
/// plays, as it does for the transforms it moves.
/// </remarks>
[AbyssList(Name = BlendShapes.List, Page = "manual/graphics/blend-shapes")]
public partial struct BlendShapeWeight
{
    /// <summary>How much of the shape the mesh is drawn with: 0 none of it, 1 all of it; a script can go on past either.</summary>
    [Range(0, 1)]
    public float Weight;
}

/// <summary>
/// The blend shapes of the meshes at and under an entity: a model's root, or one of its nodes.
/// A shape's weight is set on every mesh there that has it, and read from the first.
/// </summary>
/// <example>
/// <code>
/// BlendShapes face = world.BlendShapes(character);
/// face[Addresses.Hero.BlendShapes.Smile] = 0.75f;
/// face[Addresses.Hero.BlendShapes.Blink] = blinking ? 1f : 0f;
/// </code>
/// </example>
public readonly struct BlendShapes
{
    /// <summary>The name the engine knows the list of a node's weights by, and what a clip's curve setting a shape's weight names it after: <c>BlendShapes.Smile</c>.</summary>
    public const string List = "BlendShapes";

    /// <summary>The field a clip's curve sets the weight of the shape <paramref name="shape"/> by: <c>BlendShapes.Smile</c>.</summary>
    public static string FieldOf(string shape)
    {
        ArgumentException.ThrowIfNullOrEmpty(shape);
        return List + "." + shape;
    }

    /// <summary>The shape a clip's curve's field sets the weight of — <c>Smile</c> of <c>BlendShapes.Smile</c>, dots and all — or null for a field of anything else.</summary>
    public static string? ShapeOf(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Length > List.Length + 1 && field.StartsWith(List + ".", StringComparison.Ordinal) ? field[(List.Length + 1)..] : null;
    }

    private readonly World _world;

    internal BlendShapes(World world, ulong entity)
    {
        _world = world;
        Entity = entity;
    }

    /// <summary>The entity the shapes are at and under.</summary>
    public ulong Entity { get; }

    /// <summary>
    /// A shape's weight, by the key the build writes of it: looked for at the place the key says,
    /// and by its name where the mesh has another shape there, so the key of another model's shape
    /// of the same name sets that one, never another shape.
    /// </summary>
    /// <exception cref="ArgumentException">No mesh at or under the entity has the shape.</exception>
    public float this[BlendShapeKey shape]
    {
        get => Get(shape.Name, shape.Index);
        set => Set(shape.Name, shape.Index, value);
    }

    /// <summary>
    /// A shape's weight, by its name: for a model the build writes no keys of, as one a game
    /// downloads. A model in the game's assets has a key for each shape, which a build checks.
    /// </summary>
    /// <exception cref="ArgumentException">No mesh at or under the entity has the shape.</exception>
    public float this[string name]
    {
        get => Get(name, -1);
        set => Set(name, -1, value);
    }

    /// <summary>Whether a mesh at or under the entity has the shape.</summary>
    public bool Has(BlendShapeKey shape) => TryGet(shape.Name, shape.Index, out _);

    /// <summary>Whether a mesh at or under the entity has a shape called <paramref name="name"/>.</summary>
    public bool Has(string name) => TryGet(name, -1, out _);

    /// <summary>
    /// Sets a shape's weight where a mesh at or under the entity has it, and says whether one has:
    /// for a shape some of a game's models have and others do not.
    /// </summary>
    public bool TrySet(BlendShapeKey shape, float weight) => SetWhere(shape.Name, shape.Index, weight) > 0;

    /// <summary>The names of the shapes of the entity's own mesh, in their order: none where it carries no weights.</summary>
    public IReadOnlyList<string> Names => _world.BlendShapeNames(Entity);

    private float Get(string name, int hint)
    {
        ArgumentNullException.ThrowIfNull(name);
        return TryGet(name, hint, out float weight) ? weight : throw NotThere(name);
    }

    private void Set(string name, int hint, float weight)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (SetWhere(name, hint, weight) == 0)
        {
            throw NotThere(name);
        }
    }

    private unsafe bool TryGet(string name, int hint, out float weight)
    {
        ArgumentNullException.ThrowIfNull(name);
        float found;
        uint there;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_blend_shape_get(_world.Handle, Entity, name, hint, &found, &there),
            nameof(AbyssFfi.abyss_blend_shape_get));
        weight = found;
        return there != 0;
    }

    private unsafe uint SetWhere(string name, int hint, float weight)
    {
        ArgumentNullException.ThrowIfNull(name);
        uint set;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_blend_shape_set(_world.Handle, Entity, name, hint, weight, &set),
            nameof(AbyssFfi.abyss_blend_shape_set));
        return set;
    }

    private ArgumentException NotThere(string name) =>
        new($"No mesh at or under {_world.EntityName(Entity) ?? $"entity {Entity}"} has a blend shape called {name}.", nameof(name));
}

public sealed unsafe partial class World
{
    /// <summary>
    /// The blend shapes of the meshes at and under <paramref name="entity"/>, to set and read their
    /// weights by their keys: <c>world.BlendShapes(face)[Addresses.Face.BlendShapes.Smile] = 1f</c>.
    /// </summary>
    public BlendShapes BlendShapes(ulong entity)
    {
        ThrowIfDisposed();
        return new BlendShapes(this, entity);
    }

    /// <summary>
    /// The names of the blend shapes of the mesh a node carrying weights is drawn with, in their
    /// order, which its list's weights are in; none for an entity carrying none, or whose mesh is
    /// not there yet.
    /// </summary>
    public IReadOnlyList<string> BlendShapeNames(ulong entity)
    {
        ThrowIfDisposed();
        uint needed;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_blend_shape_names(_handle, entity, null, 0, &needed), nameof(AbyssFfi.abyss_blend_shape_names));
        if (needed == 0)
        {
            return [];
        }

        byte[] bytes = new byte[needed];
        fixed (byte* held = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_blend_shape_names(_handle, entity, held, needed, &needed), nameof(AbyssFfi.abyss_blend_shape_names));
        }

        return Encoding.UTF8.GetString(bytes, 0, bytes.Length - 1).Split('\0');
    }

    /// <summary>
    /// The weights each blend shape of the mesh a node carrying weights is drawn with reaches from
    /// and to, in the order of <see cref="BlendShapeNames"/>: 0 to 1 for a shape of its own, and -1
    /// to 1 for an FBX shape with in-betweens out to -1 and to 1. A script can go on past either.
    /// </summary>
    public IReadOnlyList<(float Low, float High)> BlendShapeRanges(ulong entity)
    {
        ThrowIfDisposed();
        uint needed;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_blend_shape_ranges(_handle, entity, null, 0, &needed), nameof(AbyssFfi.abyss_blend_shape_ranges));
        if (needed == 0)
        {
            return [];
        }

        float[] ends = new float[needed / sizeof(float)];
        fixed (float* held = ends)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_blend_shape_ranges(_handle, entity, (byte*)held, needed, &needed), nameof(AbyssFfi.abyss_blend_shape_ranges));
        }

        var ranges = new (float Low, float High)[ends.Length / 2];
        for (int at = 0; at < ranges.Length; at++)
        {
            ranges[at] = (ends[at * 2], ends[(at * 2) + 1]);
        }

        return ranges;
    }

    /// <summary>
    /// Shows the weights <paramref name="clip"/>'s curves give the blend shapes of the meshes under
    /// the animator <paramref name="entity"/> <paramref name="time"/> seconds in, in what is drawn
    /// alone, as the Animation window's playhead shows them: their lists, which a scene saves, stay
    /// as they are. Shown until <see cref="EndBlendShapePose"/>, or a list changing. False where the
    /// clip sets no shape.
    /// </summary>
    public bool PoseBlendShapes(ulong entity, ClipId clip, float time)
    {
        ThrowIfDisposed();
        uint shown;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_blend_shapes_pose(_handle, entity, clip.Value, time, &shown), nameof(AbyssFfi.abyss_blend_shapes_pose));
        return shown != 0;
    }

    /// <summary>Lets go of what <see cref="PoseBlendShapes"/> showed under <paramref name="entity"/>: each mesh drawn with its list's weights again.</summary>
    public void EndBlendShapePose(ulong entity)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_blend_shapes_pose_end(_handle, entity), nameof(AbyssFfi.abyss_blend_shapes_pose_end));
    }

    /// <summary>The engine's lists, registered as a world is made so that a scene finds them by name.</summary>
    private void RegisterEngineLists() => BlendShapeWeight.Register(this);
}
