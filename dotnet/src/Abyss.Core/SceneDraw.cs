using System.Numerics;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// How the editor's Scene panel draws the scene. The Game view, and a game on its own, draw as the
/// game says, whichever this is.
/// </summary>
/// <remarks>Numbered as <c>abyss_core::scene_draw</c> numbers them.</remarks>
public enum SceneDraw : uint
{
    /// <summary>As the game draws it.</summary>
    Shaded = 0,

    /// <summary>Every edge of every triangle, and nothing else, every edge showing through.</summary>
    Wireframe = 1,

    /// <summary>As the game draws it, with every edge over it.</summary>
    ShadedWireframe = 2,
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Has the Scene panel's camera draw the scene as <paramref name="draw"/> says, and says how it
    /// is drawn: as asked, or shaded where the GPU draws no lines, before the renderer has its
    /// device, and in a world with no renderer.
    /// </summary>
    /// <remarks>
    /// Asked again the same, the world writes nothing, so the editor asks at every frame: a draw
    /// asked for before the renderer had its device is drawn once it has. See
    /// <c>abyss_core::scene_draw</c>.
    /// </remarks>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public SceneDraw SetSceneDraw(SceneDraw draw)
    {
        ThrowIfDisposed();

        uint drawn;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_world_set_scene_draw(_handle, (uint)draw, &drawn));

        return (SceneDraw)drawn;
    }

    /// <summary>
    /// Has the Scene panel draw its grid, or not: lines across the ground a unit apart, every tenth
    /// stronger, fading out, at a tenth, ten or a hundred units apart as the camera is closer to or
    /// further from the ground, hidden by what stands on it; upright on the XY plane for the 2D view.
    /// </summary>
    /// <remarks>
    /// Seen by the Scene panel's camera alone, never a game's, and made the first time it is asked
    /// for; asked again the same, the world writes nothing, so the editor asks at every frame.
    /// Nothing in a world with no renderer. See <c>abyss_core::scene_grid</c>.
    /// </remarks>
    /// <param name="shown">Whether it is drawn.</param>
    /// <param name="upright">Whether it stands on the XY plane, for the 2D view, rather than lies on the ground.</param>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public void SetSceneGrid(bool shown, bool upright)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_world_set_scene_grid(_handle, shown ? 1u : 0u, upright ? 1u : 0u));
    }

    /// <summary>
    /// Draws <paramref name="triangles"/> (three corners each) in <paramref name="fill"/> and
    /// <paramref name="lines"/> (two corners each) in <paramref name="lineColor"/> in the Scene panel under
    /// <paramref name="name"/>, replacing what was drawn under that name: how a plugin shows what it
    /// computed, such as a navmesh's floor and edges.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is drawn in the world, like the grid: hidden by what is in front, unlit and blended, with the
    /// triangles pulled slightly toward the camera so a floor drawn on the scene's floor shows over it;
    /// lines are not, so raise them where they lie on a surface. Colors are sRGB red, green, blue and
    /// alpha, as the editor's interface uses.
    /// </para>
    /// <para>
    /// It belongs to the engine: only the Scene panel's camera sees it, never a game's; it is never saved,
    /// restored by Stop, selected or listed. Corners past the last whole triangle or line are ignored. It
    /// does nothing in a world without a renderer; see <c>abyss_core::scene_drawing</c>. Engine thread.
    /// Releasing or reloading a game's scripts removes everything drawn, and the rebuilt plugins draw
    /// again.
    /// </para>
    /// </remarks>
    /// <exception cref="AbyssException">In a game's executable, which is built without editor-only features (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public void DrawInScene(string name, ReadOnlySpan<Vector3> triangles, Vector4 fill, ReadOnlySpan<Vector3> lines, Vector4 lineColor)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ThrowIfDisposed();
        fixed (Vector3* corners = triangles)
        fixed (Vector3* edges = lines)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_set_scene_drawing(_handle, name, (float*)corners, (uint)triangles.Length, (float*)&fill, (float*)edges, (uint)lines.Length, (float*)&lineColor));
        }

        _sceneDrawings.Add(name);
    }

    /// <summary>
    /// Draws like <see cref="DrawInScene"/>, but flat, for a 2D game: <paramref name="triangles"/> and
    /// <paramref name="lines"/> on the XY plane at <paramref name="depth"/> along Z, over the scene's 2D
    /// content (sprites and Tilemaps) and under its gizmos, such as a 2D navmesh over the floor it was
    /// baked from.
    /// </summary>
    /// <remarks>
    /// The Scene panel's 2D camera draws a scene's sprites over everything in the world, so a drawing in
    /// the world would sit under the floor it shows. A flat drawing is drawn by that camera after all the
    /// scene's 2D content, whatever its sorting layers and orders, transparent where its colors are;
    /// <paramref name="depth"/> orders it among other flat drawings and keeps it in the camera's range. It
    /// shares names with <see cref="DrawInScene"/>, so one replaces the other, and
    /// <see cref="ForgetSceneDrawing"/> removes either. Engine thread.
    /// </remarks>
    /// <exception cref="AbyssException">In a game's executable (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public void DrawInScene2D(string name, ReadOnlySpan<Vector2> triangles, Vector4 fill, ReadOnlySpan<Vector2> lines, Vector4 lineColor, float depth)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ThrowIfDisposed();
        fixed (Vector2* corners = triangles)
        fixed (Vector2* edges = lines)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_set_scene_drawing_2d(_handle, name, (float*)corners, (uint)triangles.Length, (float*)&fill, (float*)edges, (uint)lines.Length, (float*)&lineColor, depth));
        }

        _sceneDrawings.Add(name);
    }

    /// <summary>Takes away what was drawn in the Scene panel under <paramref name="name"/>; nothing where nothing was. Engine thread.</summary>
    /// <exception cref="AbyssException">In a game's executable (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public void ForgetSceneDrawing(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_world_forget_scene_drawing(_handle, name));
        _sceneDrawings.Remove(name);
    }

    /// <summary>The names drawn under in the Scene panel (<see cref="DrawInScene"/>), taken away as the scripts that drew them go.</summary>
    private readonly HashSet<string> _sceneDrawings = [];

    /// <summary>Takes away everything drawn in the Scene panel: what letting go of a game's scripts does.</summary>
    private void ForgetSceneDrawings()
    {
        foreach (string name in _sceneDrawings.ToList())
        {
            ForgetSceneDrawing(name);
        }
    }

    /// <summary>
    /// Has the Scene panel lit by the scene's own lights, its 2D lights and its sky's light included, as
    /// the game is, or by the editor's own lights, its 2D art drawn as it is: a dark level worked on in
    /// the light. A game's cameras are lit whatever it says.
    /// </summary>
    /// <remarks>Asked again the same, the world writes nothing, so the editor asks at every frame. See <c>abyss_core::scene_lighting</c>.</remarks>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public void SetSceneLighting(bool shown)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_world_set_scene_lighting(_handle, shown ? 1u : 0u));
    }

    /// <summary>
    /// Has the Scene panel draw the sky the game's camera draws behind the scene - its Sky or its
    /// Skybox, of the camera drawn first - or its clear color. An orthographic view leaves a Skybox
    /// out, which only a perspective shows.
    /// </summary>
    /// <remarks>Asked again the same, the world writes nothing, so the editor asks at every frame. See <c>abyss_core::scene_sky</c>.</remarks>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public void SetSceneSky(bool shown)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_world_set_scene_sky(_handle, shown ? 1u : 0u));
    }
}
