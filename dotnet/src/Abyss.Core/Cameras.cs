using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Cameras, as a game moves them from its code beyond what their components say: shaken for a hit
/// or a boss's slam, turned to face the way a player spawned, or drawing into a render texture.
/// </summary>
/// <remarks>
/// A camera with a Camera Follow 2D follows its Target while the game plays, kept inside the Camera
/// Bounds 2D box the target is in; a shake moves it about where it follows. See
/// <c>abyss_core::camera_follow</c>. A camera with a Camera Director shows the live Camera Shot, at a
/// First Person target's eyes, turned by its Look Control or toward a Look At Target; a shake moves it
/// about where its shot puts it. See <c>abyss_core::camera_shots</c>.
/// </remarks>
/// <param name="world">The world they are in.</param>
public readonly unsafe struct WorldCameras(World world)
{
    /// <summary>
    /// Shakes <paramref name="camera"/> around its position by at most <paramref name="strength"/> units,
    /// fading over <paramref name="seconds"/>; a Pixel Perfect Camera shakes by whole art pixels. A camera
    /// with a perspective projection, a 3D one, turns about its own axes by at most
    /// <paramref name="strength"/> degrees instead, and moves by at most a fiftieth of it in units. A
    /// stronger shake replaces the current one, and a weaker one does nothing. It moves the camera only
    /// during play.
    /// </summary>
    /// <param name="camera">The camera's entity.</param>
    /// <param name="strength">The largest offset at the start, in units; a 3D camera's largest turn, in degrees.</param>
    /// <param name="seconds">How long it lasts.</param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.MalformedEntityId"/> for bits that are not an entity,
    /// <see cref="AbyssStatus.EntityNotFound"/> for a removed entity, and
    /// <see cref="AbyssStatus.InvalidCameraEffect"/> for an entity that is not a camera, or an invalid
    /// strength or duration.
    /// </exception>
    public void Shake(ulong camera, float strength, float seconds = 0.4f)
    {
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_camera_shake(world.CheckedHandle, camera, strength, seconds));
    }

    /// <summary>
    /// Has <paramref name="camera"/> draw into a render texture in place of the screen, or into the
    /// screen again for null: over its Target Texture, which this takes away. The texture is one made
    /// by <see cref="World.CreateRenderTexture"/> or loaded from a <c>.rtex</c> file; a material, a UI
    /// image or a sprite shows it as any image.
    /// </summary>
    /// <param name="camera">The camera's entity.</param>
    /// <param name="texture">The render texture, or null for the screen.</param>
    /// <param name="everyFrame">
    /// Whether it draws at every frame. Otherwise it draws once it has the texture, again as the
    /// editor plays the game or stops it, and again for <see cref="Redraw"/>, and the texture keeps
    /// the picture between.
    /// </param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.MalformedEntityId"/> for bits that are not an entity,
    /// <see cref="AbyssStatus.EntityNotFound"/> for a removed entity, and
    /// <see cref="AbyssStatus.InvalidImage"/> for an entity that is not a camera, or an image that is no
    /// render texture.
    /// </exception>
    public void SetTexture(ulong camera, ImageId? texture, bool everyFrame = true)
    {
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_camera_set_texture(world.CheckedHandle, camera, texture?.Value ?? 0, everyFrame ? 1u : 0u));
    }

    /// <summary>
    /// Has <paramref name="camera"/>, drawing into its render texture only when asked - its Target
    /// Texture's Every Frame off, or <see cref="SetTexture"/> told so - draw it again from the next
    /// frame: a photo taken, or a picture of a scene that has finished loading. A camera drawing at
    /// every frame, or into the screen, draws as it did.
    /// </summary>
    /// <param name="camera">The camera's entity.</param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.MalformedEntityId"/> for bits that are not an entity,
    /// <see cref="AbyssStatus.EntityNotFound"/> for a removed entity, and
    /// <see cref="AbyssStatus.InvalidImage"/> for an entity that is not a camera.
    /// </exception>
    public void Redraw(ulong camera)
    {
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_redraw(world.CheckedHandle, camera));
    }

    /// <summary>
    /// The shot the camera with a Camera Director on <paramref name="director"/> shows now, or blends to: the active
    /// Camera Shot of the highest Priority, and of those the one made active last. Zero where it shows none, has no Camera
    /// Director, or the game does not play.
    /// </summary>
    /// <param name="director">The camera's entity.</param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.MalformedEntityId"/> for bits that are not an entity, and
    /// <see cref="AbyssStatus.EntityNotFound"/> for a removed entity.
    /// </exception>
    public ulong LiveShot(ulong director)
    {
        ulong shot;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_live_shot(world.CheckedHandle, director, &shot));
        return shot;
    }

    /// <summary>
    /// Which way the Look Control on <paramref name="shot"/> looks: what the player has turned it to, or a Look At
    /// Target has.
    /// </summary>
    /// <param name="shot">The shot's entity.</param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.MalformedEntityId"/> for bits that are not an entity,
    /// <see cref="AbyssStatus.EntityNotFound"/> for a removed entity, and
    /// <see cref="AbyssStatus.InvalidCameraEffect"/> for one with no Look Control.
    /// </exception>
    public LookAngles Look(ulong shot)
    {
        LookAngles look;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_look(world.CheckedHandle, shot, (float*)&look));
        return look;
    }

    /// <summary>
    /// Turns the Look Control on <paramref name="shot"/> to <paramref name="look"/> at once, its pitch kept inside its
    /// limits: facing a player the way they spawned, or kicking the view up for a gun's recoil.
    /// </summary>
    /// <param name="shot">The shot's entity.</param>
    /// <param name="look">Which way it looks.</param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.MalformedEntityId"/> for bits that are not an entity,
    /// <see cref="AbyssStatus.EntityNotFound"/> for a removed entity, and
    /// <see cref="AbyssStatus.InvalidCameraEffect"/> for one with no Look Control, or an angle that is not a number.
    /// </exception>
    public void SetLook(ulong shot, LookAngles look)
    {
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_look(world.CheckedHandle, shot, look.Yaw, look.Pitch));
    }

    /// <summary>
    /// Has <paramref name="shot"/> follow <paramref name="target"/>: the Target of its First Person and of its Third
    /// Person, whichever it has, as for a player spawned while the game plays. A Third Person view starts behind a new
    /// target, rather than catching up with it from the last.
    /// </summary>
    /// <param name="shot">The shot's entity.</param>
    /// <param name="target">The entity to follow, or zero for none.</param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.MalformedEntityId"/> for bits that are not an entity,
    /// <see cref="AbyssStatus.EntityNotFound"/> for a removed shot or target, and
    /// <see cref="AbyssStatus.InvalidCameraEffect"/> for a shot with neither First Person nor Third Person.
    /// </exception>
    public void SetTarget(ulong shot, ulong target)
    {
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_target(world.CheckedHandle, shot, target));
    }

    /// <summary>
    /// Has the Look At Target on <paramref name="shot"/> turn toward <paramref name="target"/>: what a Third Person
    /// shot locks on to, such as the enemy nearest the player.
    /// </summary>
    /// <param name="shot">The shot's entity.</param>
    /// <param name="target">The entity to turn toward, or zero for none.</param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.MalformedEntityId"/> for bits that are not an entity,
    /// <see cref="AbyssStatus.EntityNotFound"/> for a removed shot or target, and
    /// <see cref="AbyssStatus.InvalidCameraEffect"/> for a shot with no Look At Target.
    /// </exception>
    public void SetLookAtTarget(ulong shot, ulong target)
    {
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_set_look_at_target(world.CheckedHandle, shot, target));
    }

    /// <summary>
    /// Has every camera with a Camera Director look through <paramref name="shot"/> while the game is edited, as it
    /// would as play starts, from the next frame until another shot or zero is named: what the editor does for the
    /// shot it has selected. Nothing a scene saves is written, and while the game plays it does nothing.
    /// </summary>
    /// <param name="shot">The shot's entity, or zero for none. An entity with no Camera Shot counts as none.</param>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.MalformedEntityId"/> for bits that are not an entity.</exception>
    public void LookThrough(ulong shot)
    {
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_camera_look_through(world.CheckedHandle, shot));
    }
}

/// <summary>Which way a view looks, in degrees, as a Look Control holds it.</summary>
/// <param name="Yaw">Which way it faces about the up axis: 0 along -Z, more to the left.</param>
/// <param name="Pitch">How far up it looks: 0 level, more up.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct LookAngles(float Yaw, float Pitch)
{
    /// <summary>The way it faces along the ground, a unit long: where a player walking forward goes.</summary>
    public Vector3 Forward
    {
        get
        {
            (float sin, float cos) = MathF.SinCos(Yaw * (MathF.PI / 180f));
            return new Vector3(-sin, 0f, -cos);
        }
    }

    /// <summary>The way to its right along the ground, a unit long.</summary>
    public Vector3 Right
    {
        get
        {
            (float sin, float cos) = MathF.SinCos(Yaw * (MathF.PI / 180f));
            return new Vector3(cos, 0f, -sin);
        }
    }

    /// <summary>The turn of something facing this way about the up axis alone: a player's body turned with its view.</summary>
    public Quaternion Facing => Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw * (MathF.PI / 180f));
}

public sealed partial class World
{
    /// <summary>Cameras, as a game shakes them, turns their shots and points them at render textures; see <see cref="WorldCameras"/>.</summary>
    public WorldCameras Cameras => new(this);
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Has the engine's camera project as the Scene panel asks: in perspective, or orthographic for
    /// a field of view of zero. Writes nothing where it projects so already, so it may be asked
    /// every frame.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.NoRenderer"/> where nothing renders, and
    /// <see cref="AbyssStatus.InvalidProjection"/> for a projection that projects nothing.
    /// </exception>
    public void SetCameraProjection(in SceneProjection projection)
    {
        ThrowIfDisposed();

        fixed (SceneProjection* asked = &projection)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_render_set_projection(_handle, asked));
        }
    }

    /// <summary>
    /// Has a camera of the game's - a scene's camera, an entity with a <c>Camera3d</c> or
    /// <c>Camera2d</c> - project as <paramref name="projection"/> says: its field of view, where it
    /// stops drawing near and far, or orthographic for a field of view of zero.
    /// <c>world.SetProjection(camera, SceneProjection.Perspective(70f, 0.05f, 600f))</c>. Writes
    /// nothing where it projects so already, so it may be asked every frame.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidProjection"/> for an entity that is no camera, or a projection
    /// that projects nothing: a field of view not between 0 and 180 degrees, a perspective near
    /// plane at or behind the camera, a far plane no further than the near one.
    /// </exception>
    public void SetProjection(ulong camera, in SceneProjection projection)
    {
        ThrowIfDisposed();

        fixed (SceneProjection* asked = &projection)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_camera_set_projection(_handle, camera, asked));
        }
    }

    /// <summary>How a camera of the game's projects; see <see cref="SetProjection(ulong, in SceneProjection)"/>.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidProjection"/> for an entity that is no camera.</exception>
    public SceneProjection ProjectionOf(ulong camera)
    {
        ThrowIfDisposed();

        SceneProjection projection;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_camera_projection(_handle, camera, &projection));
        return projection;
    }

    /// <summary>
    /// Confines the engine's camera to a rectangle of the window, or fills the window: what puts the
    /// game in the space an editor's panels leave rather than behind them. The interface still draws
    /// over the whole window.
    /// </summary>
    /// <param name="rect">
    /// Where the game is drawn, in physical pixels (a caller laying out in logical ones converts with
    /// <see cref="WindowSize"/>'s scale), or null to fill the window. One with no pixels is refused.
    /// </param>
    public void SetCameraViewport((uint X, uint Y, uint Width, uint Height)? rect)
    {
        ThrowIfDisposed();

        (uint x, uint y, uint width, uint height) = rect ?? (0u, 0u, 0u, 0u);

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_render_set_viewport(
                _handle,
                x,
                y,
                width,
                height,
                rect is null ? 0u : 1u));
    }
}
