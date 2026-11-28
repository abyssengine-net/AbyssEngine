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
            AbyssFfi.abyss_world_set_scene_draw(_handle, (uint)draw, &drawn),
            nameof(AbyssFfi.abyss_world_set_scene_draw));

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
            AbyssFfi.abyss_world_set_scene_grid(_handle, shown ? 1u : 0u, upright ? 1u : 0u),
            nameof(AbyssFfi.abyss_world_set_scene_grid));
    }

    /// <summary>
    /// Draws <paramref name="triangles"/> - three corners each - in <paramref name="fill"/>, and
    /// <paramref name="lines"/> - two corners each - in <paramref name="lineColor"/>, in the Scene
    /// panel under <paramref name="name"/>, replacing what was drawn under it: what a plugin shows of
    /// what it works out, a navmesh's floor and its edges.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>In the world</b>, as the grid is: hidden by what is in front of it, unlit and blended, the
    /// triangles drawn a little toward the camera so a floor drawn on the scene's floor shows over it;
    /// lines are not, so lift them where they lie on something. Colors are sRGB, red, green, blue and
    /// alpha, as the editor's interface draws in.
    /// </para>
    /// <para>
    /// <b>The engine's</b>: seen by the Scene panel's camera alone, never a game's, never saved with a
    /// scene, put back by Stop, picked or listed. Corners past the last whole triangle or line are left
    /// out. Nothing in a world with no renderer. See <c>abyss_core::scene_drawing</c>. Engine thread.
    /// </para>
    /// <para>
    /// <b>Gone with the scripts that drew it</b>: letting go of a game's scripts, or loading them
    /// again, takes away everything drawn, as the plugins built again draw what they show anew.
    /// </para>
    /// </remarks>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public void DrawInScene(string name, ReadOnlySpan<Vector3> triangles, Vector4 fill, ReadOnlySpan<Vector3> lines, Vector4 lineColor)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ThrowIfDisposed();
        fixed (Vector3* corners = triangles)
        fixed (Vector3* edges = lines)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_set_scene_drawing(_handle, name, (float*)corners, (uint)triangles.Length, (float*)&fill, (float*)edges, (uint)lines.Length, (float*)&lineColor),
                nameof(AbyssFfi.abyss_world_set_scene_drawing));
        }

        _sceneDrawings.Add(name);
    }

    /// <summary>
    /// Draws as <see cref="DrawInScene"/> does, but flat, for a game in 2D: <paramref name="triangles"/>
    /// and <paramref name="lines"/> on the XY plane at <paramref name="depth"/> along Z, over what the
    /// scene draws in 2D - its sprites and Tilemaps - and under its gizmos: a navmesh in 2D over the
    /// floor it was baked from.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Over the scene's 2D</b>: the Scene panel's 2D camera draws a scene's sprites over
    /// everything in the world, so a drawing in the world would lie under the floor it shows. A flat
    /// drawing is drawn by that camera after everything a scene draws in 2D, whatever its sorting
    /// layers and orders, see-through where its colors are; <paramref name="depth"/> orders it among
    /// other flat drawings and keeps it in the camera's view.
    /// </para>
    /// <para>
    /// <b>Under the same names</b> as <see cref="DrawInScene"/>: one replaces the other, and
    /// <see cref="ForgetSceneDrawing"/> takes either away. Engine thread.
    /// </para>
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
                AbyssFfi.abyss_world_set_scene_drawing_2d(_handle, name, (float*)corners, (uint)triangles.Length, (float*)&fill, (float*)edges, (uint)lines.Length, (float*)&lineColor, depth),
                nameof(AbyssFfi.abyss_world_set_scene_drawing_2d));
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
            AbyssFfi.abyss_world_forget_scene_drawing(_handle, name),
            nameof(AbyssFfi.abyss_world_forget_scene_drawing));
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
            AbyssFfi.abyss_world_set_scene_lighting(_handle, shown ? 1u : 0u),
            nameof(AbyssFfi.abyss_world_set_scene_lighting));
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
            AbyssFfi.abyss_world_set_scene_sky(_handle, shown ? 1u : 0u),
            nameof(AbyssFfi.abyss_world_set_scene_sky));
    }
}
