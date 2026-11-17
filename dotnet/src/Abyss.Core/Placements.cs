using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Where something is in the world, as Bevy's <c>GlobalTransform</c> holds it: three axes, scaled and
/// turned as it is, and where its origin is.
/// </summary>
/// <remarks>Laid out as the twelve numbers <c>abyss_core::handle::Placement</c> carries one in, 48 bytes.</remarks>
/// <param name="X">Where its X axis points, as long as it is scaled along it.</param>
/// <param name="Y">Where its Y axis points.</param>
/// <param name="Z">Where its Z axis points.</param>
/// <param name="Translation">Where its origin is.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Affine(Vector3 X, Vector3 Y, Vector3 Z, Vector3 Translation)
{
    /// <summary>The world's own axes, at its origin.</summary>
    public static Affine Identity { get; } = new(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero);

    /// <summary>Where a point in its space is in the world's.</summary>
    public Vector3 Point(Vector3 point) => (X * point.X) + (Y * point.Y) + (Z * point.Z) + Translation;

    /// <summary>Which way, and how far, a direction in its space goes in the world's: a point with no translation.</summary>
    public Vector3 Direction(Vector3 direction) => (X * direction.X) + (Y * direction.Y) + (Z * direction.Z);

    /// <summary>The same as a matrix, for <see cref="Vector3.Transform(Vector3, Matrix4x4)"/>: its rows are the axes and the translation.</summary>
    public Matrix4x4 Matrix => new(
        X.X, X.Y, X.Z, 0f,
        Y.X, Y.Y, Y.Z, 0f,
        Z.X, Z.Y, Z.Z, 0f,
        Translation.X, Translation.Y, Translation.Z, 1f);
}

/// <summary>What a picked entity's sprite is, as the Rect tool stretches it.</summary>
[Flags]
public enum PlacedSprite : uint
{
    /// <summary>It has no sprite.</summary>
    None = 0,

    /// <summary>It has a sprite.</summary>
    Sprite = 1,

    /// <summary>Its sprite is drawn Sliced, Tiled or Scaled, across its size, so it is stretched by its size rather than its scale.</summary>
    SizedDraw = 2,

    /// <summary>Its sprite is given a size, rather than drawn at its image's.</summary>
    SizeGiven = 4,

    /// <summary>It draws a slice of an image cut into them, whose own pivot it is placed by.</summary>
    Slice = 8,
}

/// <summary>
/// One picked entity, as the editor's move, rotate, scale and rect handles move it: its own
/// transform, where it is in the world and where its parent is, the box round what it and what is
/// under it draw, and the box round what it draws itself, with what its sprite is.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::handle::Placement</c> is, 224 bytes.</remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct HandlePlacement
{
    /// <summary>The entity, packed as the engine packs one.</summary>
    public ulong Entity { get; init; }

    // After the entity, where the engine lays them out.
    private readonly uint _underPicked;
    private readonly uint _bounded;

    /// <summary>
    /// Whether something else picked is above it in the hierarchy, so a handle moves it by moving
    /// that: only the topmost of what is picked is moved, so nothing is moved twice.
    /// </summary>
    public bool UnderPicked
    {
        get => _underPicked != 0;
        init => _underPicked = value ? 1u : 0u;
    }

    /// <summary>Whether it, or anything under it, draws: <see cref="Low"/> and <see cref="High"/> say where.</summary>
    public bool Bounded
    {
        get => _bounded != 0;
        init => _bounded = value ? 1u : 0u;
    }

    /// <summary>Where it is from its parent.</summary>
    public Vector3 Translation { get; init; }

    /// <summary>How it is turned from its parent.</summary>
    public Quaternion Rotation { get; init; }

    /// <summary>How it is scaled.</summary>
    public Vector3 Scale { get; init; }

    /// <summary>Where it is in the world.</summary>
    public Affine World { get; init; }

    /// <summary>Where its parent is in the world: the world's own axes for one with none.</summary>
    public Affine Parent { get; init; }

    /// <summary>The low corner of the box, in the world, round what it and what is under it draw.</summary>
    public Vector3 Low { get; init; }

    /// <summary>The high corner.</summary>
    public Vector3 High { get; init; }

    private readonly uint _ownDrawn;

    /// <summary>
    /// Whether it draws itself, as the outline does: <see cref="OwnCenter"/> and
    /// <see cref="OwnHalf"/> say where, in its own space.
    /// </summary>
    public bool DrawsItself
    {
        get => _ownDrawn != 0;
        init => _ownDrawn = value ? 1u : 0u;
    }

    /// <summary>What its sprite is; <see cref="PlacedSprite.None"/> for an entity with no sprite.</summary>
    public PlacedSprite Sprite { get; init; }

    /// <summary>The middle of the box round what it draws itself, in its own space: a mesh's box, a sprite's rectangle.</summary>
    public Vector3 OwnCenter { get; init; }

    /// <summary>Half the box's size, each way.</summary>
    public Vector3 OwnHalf { get; init; }

    /// <summary>Its sprite's pivot, Bevy's <c>Anchor</c>: from zero at its middle to a half at an edge, up being up.</summary>
    public Vector2 Anchor { get; init; }

    /// <summary>The size its sprite is drawn at: the size it is given, or its image's.</summary>
    public Vector2 SpriteSize { get; init; }
}

/// <summary>A transform to give an entity, as the editor's handles ask for one.</summary>
/// <remarks>Laid out as <c>abyss_core::handle::Placed</c> is, 48 bytes.</remarks>
/// <param name="Entity">The entity, packed as the engine packs one.</param>
/// <param name="Translation">Where it is to be from its parent.</param>
/// <param name="Rotation">How it is to be turned.</param>
/// <param name="Scale">How it is to be scaled.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Placed(ulong Entity, Vector3 Translation, Quaternion Rotation, Vector3 Scale);

public sealed unsafe partial class World
{
    /// <summary>
    /// Each of <paramref name="picked"/> that the editor's move, rotate and scale handles can move,
    /// in the order given and once each: what it takes to draw a handle where it goes and to move
    /// each by what it did. Not the engine's own camera and light, nor an entity with no
    /// transform or that is not there. See <c>abyss_core::handle</c>.
    /// </summary>
    public HandlePlacement[] Placements(ReadOnlySpan<ulong> picked)
    {
        ThrowIfDisposed();

        if (picked.IsEmpty)
        {
            return [];
        }

        var rows = new HandlePlacement[picked.Length];
        uint written;
        uint total;

        fixed (ulong* entities = picked)
        {
            fixed (HandlePlacement* buffer = rows)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_world_placements(_handle, entities, (uint)picked.Length, buffer, (uint)rows.Length, &written, &total),
                    nameof(AbyssFfi.abyss_world_placements));
            }
        }

        return written == rows.Length ? rows : rows[..(int)written];
    }

    /// <summary>
    /// Gives each entity its transform, and works out at once where it and what is under it are in
    /// the world, as Bevy's propagation will after the frame's own work: so what is drawn over the
    /// scene this frame, the outline of what is picked, is where the scene is drawn. All of them or
    /// none. See <c>abyss_core::handle</c>.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.EntityNotFound"/> for an entity that is not there,
    /// <see cref="AbyssStatus.ComponentNotPresent"/> for one with no transform, and
    /// <see cref="AbyssStatus.InvalidPlacement"/> for the engine's own or a transform with a number that
    /// is not one. Nothing is written then.
    /// </exception>
    public void SetTransforms(ReadOnlySpan<Placed> moves)
    {
        ThrowIfDisposed();

        fixed (Placed* rows = moves)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_place(_handle, rows, (uint)moves.Length),
                nameof(AbyssFfi.abyss_world_place));
        }
    }
}
