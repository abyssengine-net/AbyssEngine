using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>What a <see cref="SceneMarker"/> marks.</summary>
public enum MarkerKind : uint
{
    /// <summary>A directional light, shining one way everywhere, as the sun does.</summary>
    DirectionalLight = 0,

    /// <summary>A point light.</summary>
    PointLight = 1,

    /// <summary>A spot light.</summary>
    SpotLight = 2,

    /// <summary>A camera.</summary>
    Camera = 3,

    /// <summary>An Audio Source, its distances in <see cref="SceneMarker.Near"/> and <see cref="SceneMarker.Far"/>.</summary>
    AudioSource = 4,

    /// <summary>A UI Panel, its rectangle in <see cref="SceneMarker.Area"/>: left, bottom, right, top in its own space.</summary>
    UiPanel = 5,

    /// <summary>
    /// A Particle Plane, its rectangle in <see cref="SceneMarker.Area"/>: its least X and Z, then its
    /// most, in its own XZ plane; all nought for one that goes on for ever.
    /// </summary>
    ParticlePlane = 6,

    /// <summary>
    /// A Particle Emitter, the shape its particles come from in <see cref="SceneMarker.Shape"/> and
    /// its numbers in <see cref="SceneMarker.Area"/>, in the emitter's own units.
    /// </summary>
    ParticleEmitter = 7,

    /// <summary>A Trail, where its entity is, drawn flat or not as <see cref="SceneMarker.Flat"/> says.</summary>
    Trail = 8,

    /// <summary>A Line, where its entity is, drawn flat or not as <see cref="SceneMarker.Flat"/> says.</summary>
    Line = 9,

    /// <summary>
    /// A Particle Force Field, its shape in <see cref="SceneMarker.Shape"/> - a sphere, a hemisphere,
    /// a cylinder or a box - and its Start Range, End Range and Length in <see cref="SceneMarker.Area"/>,
    /// in its own units.
    /// </summary>
    ParticleForceField = 10,

    /// <summary>
    /// A Point Light 2D, its radius in <see cref="SceneMarker.Range"/> and its inner radius, outer
    /// angle and inner angle, in degrees, in <see cref="SceneMarker.Area"/>; it shines in the world's
    /// XY plane, about its entity's up.
    /// </summary>
    PointLight2D = 11,

    /// <summary>A Global Light 2D.</summary>
    GlobalLight2D = 12,

    /// <summary>
    /// A Camera Bounds 2D, its box in <see cref="SceneMarker.Area"/> about where it is: left, bottom,
    /// right, top, in world units, its entity's scale with it, turned nowhere.
    /// </summary>
    CameraBounds2D = 13,

    /// <summary>
    /// A Fog Volume: a box a unit across about where it is, turned as its entity is, its size its
    /// entity's scale in the world, <see cref="SceneMarker.Scale"/>.
    /// </summary>
    FogVolume = 14,

    /// <summary>
    /// A Camera Shot, where it would put a camera: while the game is edited, as play starts it, and
    /// while it plays, where it is. Its field of view is <see cref="SceneMarker.Angle"/>, as wide as
    /// <see cref="SceneMarker.Aspect"/> says; a Third Person shot's distance is
    /// <see cref="SceneMarker.Range"/> and its pivot the first three of <see cref="SceneMarker.Area"/>,
    /// and a Range of zero is no Third Person.
    /// </summary>
    CameraShot = 15,

    /// <summary>A Spline, where its entity is; its curve is among what the engine draws with its gizmos.</summary>
    Spline = 16,
}

/// <summary>
/// The shape a Particle Emitter a <see cref="SceneMarker"/> marks sends its particles out from,
/// each with its numbers in <see cref="SceneMarker.Area"/> in the order given here.
/// </summary>
public enum MarkerShape : uint
{
    /// <summary>A cone: its angle in degrees, its radius and its thickness.</summary>
    Cone = 0,

    /// <summary>A sphere: its radius and its thickness.</summary>
    Sphere = 1,

    /// <summary>A sphere's upper half: its radius and its thickness.</summary>
    Hemisphere = 2,

    /// <summary>A box: its width, its height and its depth.</summary>
    Box = 3,

    /// <summary>A circle in the XY plane: its radius, its thickness and its arc in degrees.</summary>
    Circle = 4,

    /// <summary>A line along X: its length.</summary>
    Edge = 5,

    /// <summary>A Particle Force Field's cylinder, standing along its Y.</summary>
    Cylinder = 6,
}

/// <summary>How a camera a <see cref="SceneMarker"/> marks projects.</summary>
public enum MarkerProjection : uint
{
    /// <summary>Not a camera, or one projecting some way of its own.</summary>
    Other = 0,

    /// <summary>With perspective: what is further away is smaller.</summary>
    Perspective = 1,

    /// <summary>Orthographically: what is further away is the same size.</summary>
    Orthographic = 2,

    /// <summary>
    /// Orthographically, as a Pixel Perfect Camera: what it sees is the engine's own, from its
    /// Reference Resolution, so nothing drags it.
    /// </summary>
    Pixel = 3,
}

/// <summary>
/// One light or camera, as the editor's Scene panel marks it: where it is, which way it faces, and
/// what it is.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::gizmo::SceneMarker</c> is, 120 bytes.</remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct SceneMarker
{
    /// <summary>The entity, packed as the engine packs one.</summary>
    public ulong Entity { get; init; }

    /// <summary>What it is.</summary>
    public MarkerKind Kind { get; init; }

    /// <summary>How a camera projects.</summary>
    public MarkerProjection Projection { get; init; }

    /// <summary>A light's color, in sRGB, as a person picks it: red, green, blue and alpha.</summary>
    public Color Color { get; init; }

    /// <summary>Where it is, in world space.</summary>
    public Vector3 Position { get; init; }

    /// <summary>How far a point or spot light reaches, or a Third Person shot is from its pivot, in world units.</summary>
    public float Range { get; init; }

    /// <summary>Which way it is turned. A light shines, and a camera looks, along its -Z.</summary>
    public Quaternion Rotation { get; init; }

    /// <summary>
    /// A spot light's outer angle, from its middle to its edge, or a perspective camera's field of
    /// view or a Camera Shot's, from the top of what it sees to the bottom; in radians.
    /// </summary>
    public float Angle { get; init; }

    /// <summary>A perspective camera's width over its height, or a Camera Shot's.</summary>
    public float Aspect { get; init; }

    /// <summary>How far in front of a camera its near plane is, in world units; how near an Audio Source is heard whole.</summary>
    public float Near { get; init; }

    /// <summary>How far in front of a camera its far plane is, in world units; how far an Audio Source falls off to.</summary>
    public float Far { get; init; }

    /// <summary>
    /// What an orthographic camera sees, in its own space, in world units: left, bottom, right and
    /// top, as X, Y, Z and W; a Particle Emitter's shape's numbers, as <see cref="MarkerShape"/> says;
    /// a Third Person shot's pivot in the world, as X, Y and Z.
    /// </summary>
    public Vector4 Area { get; init; }

    /// <summary>How big it is along its own X, Y and Z, as its entity's scale says in the world.</summary>
    public Vector3 Scale { get; init; }

    /// <summary>A Particle Emitter's shape.</summary>
    public MarkerShape Shape { get; init; }

    /// <summary>Whether a Particle Emitter is drawn flat, its shape in its XY plane.</summary>
    public bool Flat
    {
        get => _flat != 0;
        init => _flat = value ? 1u : 0u;
    }

    private readonly uint _flat;

    /// <summary>Nothing; the layout's padding.</summary>
    private readonly uint _reserved;
}

/// <summary>
/// One joint of a skin, as the editor's Scene panel draws a skin's bones: where it is, how it is
/// turned, and the joint its bone starts from.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::gizmo::SceneBone</c> is, 48 bytes.</remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct SceneBone
{
    /// <summary>The joint, packed as the engine packs an entity.</summary>
    public ulong Entity { get; init; }

    /// <summary>
    /// The joint its bone starts from: the nearest above it that is a joint of a skin too, packed
    /// the same way; zero for one with none.
    /// </summary>
    public ulong Parent { get; init; }

    /// <summary>Where it is, in world space.</summary>
    public Vector3 Position { get; init; }

    /// <summary>Which way it is turned.</summary>
    public Quaternion Rotation { get; init; }

    /// <summary>Nothing; the layout's padding.</summary>
    private readonly uint _reserved;
}

/// <summary>
/// How a camera sees: where it is, which way it is turned, how wide it sees and how near, and how
/// big the view it draws into is; for an orthographic camera, how tall a piece of the world it sees
/// in place of how wide an angle.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::gizmo::Lens</c> is, 48 bytes.</remarks>
/// <param name="Position">Where the camera is, in world space.</param>
/// <param name="Rotation">Which way it is turned; it looks along its -Z.</param>
/// <param name="FieldOfView">Its field of view, from the top of the view to the bottom, in radians; zero for an orthographic camera.</param>
/// <param name="Near">How far along where it looks its near plane is, in world units: in front of it for a perspective camera, anywhere for an orthographic one.</param>
/// <param name="Width">How wide the view is.</param>
/// <param name="Height">How tall.</param>
/// <param name="HalfHeight">For an orthographic camera, half of how much of the world its view shows from its top to its bottom, in world units; zero for a perspective one.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Lens(
    Vector3 Position,
    Quaternion Rotation,
    float FieldOfView,
    float Near,
    float Width,
    float Height,
    float HalfHeight = 0f);

/// <summary>
/// How a camera projects: the editor's Scene panel's, and a game's own through
/// <see cref="World.SetProjection(ulong, in SceneProjection)"/> -
/// <c>SceneProjection.Perspective(70f, 0.05f, 600f)</c>.
/// </summary>
/// <remarks>Laid out as <c>abyss_core::render::SceneProjection</c> is, 16 bytes.</remarks>
/// <param name="FieldOfView">Its field of view, from the top of the view to the bottom, in radians; zero for an orthographic projection.</param>
/// <param name="Near">How far along where it looks its near plane is, in world units: in front of it in perspective, anywhere orthographic, behind it included.</param>
/// <param name="Far">How far its far plane is, which what is beyond is culled by.</param>
/// <param name="Across">For an orthographic projection, how much of the world its view shows across its shorter side, in world units.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct SceneProjection(float FieldOfView, float Near, float Far, float Across)
{
    /// <summary>A perspective projection, its field of view from the top of the view to the bottom in degrees.</summary>
    public static SceneProjection Perspective(float degrees, float near = 0.1f, float far = 1000f) =>
        new(degrees * (MathF.PI / 180f), near, far, 0f);

    /// <summary>Its field of view in degrees, from the top of the view to the bottom; zero for an orthographic projection.</summary>
    public float FieldOfViewDegrees => FieldOfView * (180f / MathF.PI);
}

/// <summary>One edge of an outline, on the screen.</summary>
/// <remarks>Laid out as <c>abyss_core::gizmo::OutlineEdge</c> is, 28 bytes.</remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct OutlineEdge
{
    /// <summary>Where it starts, from the view's top-left corner, down being down, in the lens's units.</summary>
    public readonly Vector2 From;

    /// <summary>Where it ends.</summary>
    public readonly Vector2 To;

    /// <summary>Which way is out of the shape it goes round, of length one.</summary>
    public readonly Vector2 Outward;

    private readonly uint _child;

    /// <summary>Whether it is an edge of what is under what is picked, rather than of what is picked.</summary>
    public bool Child => _child != 0;
}

public sealed unsafe partial class World
{
    /// <summary>How many lights and cameras are asked for at first; a world with more is asked again, for all of them.</summary>
    private const int FirstMarkers = 32;

    /// <summary>How many joints are asked for at first; a world with more is asked again, for all of them.</summary>
    private const int FirstBones = 128;

    /// <summary>
    /// Every light and camera the editor's Scene panel marks, by entity, a light before a camera on
    /// one that is both.
    /// </summary>
    /// <remarks>
    /// Not the engine's own camera and light, nor anything hidden or switched off. See
    /// <c>abyss_core::gizmo</c>.
    /// </remarks>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal SceneMarker[] SceneMarkers()
    {
        ThrowIfDisposed();

        Span<SceneMarker> first = stackalloc SceneMarker[FirstMarkers];
        uint written;
        uint total;
        fixed (SceneMarker* buffer = first)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_scene_markers(_handle, buffer, FirstMarkers, &written, &total));
        }

        if (total <= FirstMarkers)
        {
            return first[..(int)written].ToArray();
        }

        var markers = new SceneMarker[total];
        fixed (SceneMarker* buffer = markers)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_scene_markers(_handle, buffer, total, &written, &total));
        }

        return written == markers.Length ? markers : markers[..(int)written];
    }

    /// <summary>
    /// Every joint of every skin the editor's Scene panel draws the bones of, each once, however
    /// many skins share it, by entity.
    /// </summary>
    /// <remarks>
    /// Not the engine's own skins, nor one hidden or switched off. See <c>abyss_core::gizmo</c>.
    /// </remarks>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal SceneBone[] SceneBones()
    {
        ThrowIfDisposed();

        Span<SceneBone> first = stackalloc SceneBone[FirstBones];
        uint written;
        uint total;
        fixed (SceneBone* buffer = first)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_scene_bones(_handle, buffer, FirstBones, &written, &total));
        }

        if (total <= FirstBones)
        {
            return first[..(int)written].ToArray();
        }

        var bones = new SceneBone[total];
        fixed (SceneBone* buffer = bones)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_scene_bones(_handle, buffer, total, &written, &total));
        }

        return written == bones.Length ? bones : bones[..(int)written];
    }

    /// <summary>
    /// The outline of what <paramref name="picked"/> draws and of its descendants, as seen through
    /// <paramref name="lens"/>: around the screen shape of each group, through whatever is in front.
    /// Written into <paramref name="buffer"/>, which grows when too small, so a caller asking every frame
    /// allocates rarely.
    /// </summary>
    /// <remarks>
    /// The descendants are every entity below the selection that is not selected itself; their edges
    /// are marked (<see cref="OutlineEdge.Child"/>) to be drawn in a second color. What is not drawn is
    /// not outlined. See <c>abyss_core::gizmo</c>.
    /// </remarks>
    /// <param name="picked">The selected entities, packed as the engine packs them.</param>
    /// <param name="lens">How the view they are outlined in sees.</param>
    /// <param name="buffer">Where the edges are written; null is an empty buffer.</param>
    /// <returns>How many edges there are, from the start of <paramref name="buffer"/>.</returns>
    /// <exception cref="AbyssException">In a game's executable, which is built without editor-only features (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal int Outline(ReadOnlySpan<ulong> picked, in Lens lens, ref OutlineEdge[]? buffer)
    {
        ThrowIfDisposed();

        buffer ??= [];
        uint written;
        uint total;
        Lens seen = lens;

        fixed (ulong* entities = picked)
        {
            fixed (OutlineEdge* edges = buffer)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_world_outline(
                        _handle, entities, (uint)picked.Length, &seen, edges, (uint)buffer.Length, &written, &total));
            }

            if (total <= buffer.Length)
            {
                return (int)written;
            }

            buffer = new OutlineEdge[total];
            fixed (OutlineEdge* edges = buffer)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_world_outline(
                        _handle, entities, (uint)picked.Length, &seen, edges, (uint)buffer.Length, &written, &total));
            }
        }

        return (int)written;
    }
}
