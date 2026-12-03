using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Cameras, as a game moves them from its code beyond what their components say: shaken for a hit
/// or a boss's slam, or drawing into a render texture.
/// </summary>
/// <remarks>
/// A camera with a Camera Follow 2D follows its Target while the game plays, kept inside the Camera
/// Bounds 2D box the target is in; a shake moves it about where it follows. See
/// <c>abyss_core::camera_follow</c>.
/// </remarks>
/// <param name="world">The world they are in.</param>
public readonly unsafe struct WorldCameras(World world)
{
    /// <summary>
    /// Shakes <paramref name="camera"/> around its position by at most <paramref name="strength"/> units,
    /// fading over <paramref name="seconds"/>; a Pixel Perfect Camera shakes by whole art pixels. A
    /// stronger shake replaces the current one, and a weaker one does nothing. It moves the camera only
    /// during play.
    /// </summary>
    /// <param name="camera">The camera's entity.</param>
    /// <param name="strength">The largest offset at the start, in units.</param>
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
}

public sealed partial class World
{
    /// <summary>Cameras, as a game shakes them and points them at render textures; see <see cref="WorldCameras"/>.</summary>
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
