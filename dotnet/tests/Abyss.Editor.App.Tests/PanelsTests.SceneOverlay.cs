using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// What is drawn over the Scene panel: a game's gizmos, lines as they were drawn, and nothing past
/// its top.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>With the Scene panel's gizmos switched off, no line a game's gizmos drew is drawn, and switched on, it is.</summary>
    [Fact]
    public void AGamesGizmosAreNotDrawnWithTheGizmosOff()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, _) = PickedCube(world);
        Color red = new(1f, 0f, 0f, 1f);
        var sketch = new Sketched([new GizmoSegment { From = new Vector3(-2f, -1f, -5f), To = new Vector3(2f, -1f, -5f), FromColor = red, ToColor = red, Width = 6f }]);

        editor.Scene.Gizmos = false;
        var panels = new Panels(editor) { Overlay = sketch };
        Settle(gui, panels);
        Assert.Equal(0, panels.GameGizmosDrawn);
        Assert.Equal(0, Painted(ImGui.ColorConvertFloat4ToU32(Panels.Drawn(red))));

        editor.Scene.Gizmos = true;
        Settle(gui, panels);
        Assert.Equal(1, panels.GameGizmosDrawn);
        Assert.True(Painted(ImGui.ColorConvertFloat4ToU32(Panels.Drawn(red))) > 0, "the line is not drawn");
    }

    /// <summary>
    /// What Bevy's gizmos draw is drawn in the Scene view: Bevy's own box round the cube, asked for
    /// with its <c>ShowAabbGizmo</c>, twelve lines in the box's color, with the cube's outline
    /// over them.
    /// </summary>
    [Fact]
    public void WhatAGamesGizmosDrewIsDrawnInTheScene()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, ulong cube) = PickedCube(world);

        // A cube drawn has a visibility of its own already; what a renderer works out of it is written by hand.
        foreach (string component in new[] { "Aabb", "ShowAabbGizmo" })
        {
            Assert.True(world.AddComponent(cube, world.ComponentByName(component)!.Value), component);
        }

        world.AddComponent(cube, world.ComponentByName("ViewVisibility")!.Value);
        ComponentLayout box = world.LayoutOf("Aabb");
        foreach (string half in new[] { "half_extents.x", "half_extents.y", "half_extents.z" })
        {
            world.WriteComponent(cube, box.Id, box[half].Offset, BitConverter.GetBytes(1f));
        }

        ComponentLayout seen = world.LayoutOf("ViewVisibility");
        world.WriteComponent(cube, seen.Id, seen.Fields[0].Offset, [1]);
        world.RunBevyFrame();

        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, panels);

        Assert.Equal(12, panels.GameGizmosDrawn);
        GizmoSegment[]? lines = null;
        world.GameGizmos(ref lines);
        (_, Vector2 corner, Vector2 size) = View(panels);
        Assert.True(PaintedIn(ImGui.ColorConvertFloat4ToU32(Panels.Drawn(lines![0].FromColor)), (corner, corner + size)) >= 24, "the box is not drawn");
        Assert.True(Painted(ImGui.ColorConvertFloat4ToU32(SceneGizmos.PickedOutline)) > 0, "the outline is not drawn");
    }

    /// <summary>
    /// Each line a game's gizmos drew is drawn where it is, a line whose ends differ in two halves,
    /// each end's color at its own end; one behind the camera is not drawn, and one passing it is
    /// drawn as far as it is in front; and what is picked is what the panel says is.
    /// </summary>
    [Fact]
    public void EachLineIsDrawnAsItWasDrawn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, ulong cube) = PickedCube(world);

        Color red = new(1f, 0f, 0f, 1f);
        Color blue = new(0f, 0f, 1f, 1f);
        Color green = new(0f, 1f, 0f, 1f);
        Color magenta = new(1f, 0f, 1f, 1f);
        var sketch = new Sketched(
        [
            new GizmoSegment { From = new Vector3(-2f, -1f, -5f), To = new Vector3(2f, -1f, -5f), FromColor = red, ToColor = blue, Width = 6f },
            new GizmoSegment { From = new Vector3(0f, 0f, 9f), To = new Vector3(1f, 0f, 9f), FromColor = green, ToColor = green, Width = 2f },
            new GizmoSegment { From = new Vector3(0f, 1f, 0f), To = new Vector3(0f, 1f, 9f), FromColor = green, ToColor = green, Width = 2f },
            new GizmoSegment { From = new Vector3(-2f, 1f, -5f), To = new Vector3(2f, 1f, -5f), FromColor = magenta, ToColor = magenta, Width = 6f },
        ]);

        var panels = new Panels(editor) { Overlay = sketch };
        Settle(gui, panels);

        Assert.Equal(3, panels.GameGizmosDrawn);
        Assert.Equal([cube], sketch.Picked);

        (Vector2 middle, Vector2 corner, Vector2 size) = View(panels);
        (Vector2, Vector2) left = (corner, new Vector2(middle.X - 4f, corner.Y + size.Y));
        (Vector2, Vector2) right = (new Vector2(middle.X + 4f, corner.Y), corner + size);
        Assert.True(PaintedIn(ImGui.ColorConvertFloat4ToU32(Panels.Drawn(red)), left) >= 2, "no red at the left");
        Assert.Equal(0, PaintedIn(ImGui.ColorConvertFloat4ToU32(Panels.Drawn(red)), right));
        Assert.True(PaintedIn(ImGui.ColorConvertFloat4ToU32(Panels.Drawn(blue)), right) >= 2, "no blue at the right");
        Assert.Equal(0, PaintedIn(ImGui.ColorConvertFloat4ToU32(Panels.Drawn(blue)), left));
        Assert.True(PaintedIn(ImGui.ColorConvertFloat4ToU32(Panels.Drawn(green)), (corner, corner + size)) >= 2, "the line passing the camera is not drawn");

        // As wide as it was drawn: the level line's vertices six pixels apart across it, and a pixel more each side.
        Assert.InRange(Across(ImGui.ColorConvertFloat4ToU32(Panels.Drawn(red))), 6f, 9f);
        Assert.InRange(Across(ImGui.ColorConvertFloat4ToU32(Panels.Drawn(magenta))), 6f, 9f);
    }

    /// <summary>
    /// What is drawn over the Scene panel's view stops at its top, as the scene does, and is not
    /// drawn over the row of tools above it: a game's line running up past the view, and the Move
    /// handle of something picked at the view's top edge, its arrow up through where the row is.
    /// </summary>
    /// <remarks>
    /// Measured by the clip rectangle the library hands the renderer with what drew them, which is
    /// what every pixel of it is drawn inside; the vertices themselves go on past the edge.
    /// </remarks>
    [Fact]
    public void WhatIsDrawnOverTheSceneStopsAtItsTop()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, ulong cube) = PickedCube(world);

        Color cyan = new(0f, 1f, 1f, 1f);
        var sketch = new Sketched([new GizmoSegment { From = new Vector3(0.5f, -1f, -5f), To = new Vector3(0.5f, 50f, -5f), FromColor = cyan, ToColor = cyan, Width = 3f }]);
        var panels = new Panels(editor) { Overlay = sketch };
        Settle(gui, panels);

        (_, Vector2 corner, Vector2 size) = View(panels);
        StopsAt(ImGui.ColorConvertFloat4ToU32(Panels.Drawn(cyan)), corner.Y, "the game's line");

        // The cube a little under the view's top, where its handle's arrow up is mostly above it.
        var shown = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, shown);
        FlyCamera camera = editor.Scene.Camera;
        float level = SceneLens.ToScreen(camera, new Vector3(0f, 0f, -5f), size)!.Value.Y;
        float up = SceneLens.ToScreen(camera, new Vector3(0f, 1f, -5f), size)!.Value.Y - level;
        world.WriteTransform(cube, Transform.Identity with { TranslationY = (20f - level) / up, TranslationZ = -5f });
        world.RunBevyFrame();
        Settle(gui, shown);

        Assert.NotNull(shown.HandleDrawn);
        StopsAt(ImGui.ColorConvertFloat4ToU32(SceneHandles.YColor), corner.Y, "the handle's Y arrow");

        static void StopsAt(uint color, float top, string what)
        {
            Assert.True(Highest(color) < top - 10f, $"{what} does not reach past the view's top, at {top}");
            List<float> clips = ClipTops(color);
            Assert.NotEmpty(clips);
            Assert.All(clips, clip => Assert.True(clip >= top - 0.01f, $"{what} is drawn from {clip}, above the view's top at {top}"));
        }
    }

    /// <summary>The highest of the last frame's vertices in <paramref name="color"/>.</summary>
    private static float Highest(uint color)
    {
        ImDrawDataPtr data = ImGui.GetDrawData();
        float top = float.MaxValue;

        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int vertex = 0; vertex < vertices.Size; vertex++)
            {
                if (vertices[vertex].col == color)
                {
                    top = MathF.Min(top, vertices[vertex].pos.Y);
                }
            }
        }

        return top;
    }

    /// <summary>The top of the clip rectangle of each of the last frame's commands that drew in <paramref name="color"/>.</summary>
    private static List<float> ClipTops(uint color)
    {
        var tops = new List<float>();
        ImDrawDataPtr data = ImGui.GetDrawData();

        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImDrawListPtr commands = data.CmdLists[list];
            for (int at = 0; at < commands.CmdBuffer.Size; at++)
            {
                ImDrawCmdPtr command = commands.CmdBuffer[at];
                for (uint element = 0; element < command.ElemCount; element++)
                {
                    int vertex = (int)command.VtxOffset + commands.IdxBuffer[(int)(command.IdxOffset + element)];
                    if (commands.VtxBuffer[vertex].col == color)
                    {
                        tops.Add(command.ClipRect.Y);
                        break;
                    }
                }
            }
        }

        return tops;
    }

    /// <summary>How opaque the last frame painted <paramref name="texture"/> inside a rectangle, at its faintest; 1 where it painted none there.</summary>
    private static float LeastPaintedAlpha(nint texture, Vector2 min, Vector2 max)
    {
        float least = 1f;
        ImDrawDataPtr data = ImGui.GetDrawData();
        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImDrawListPtr commands = data.CmdLists[list];
            for (int at = 0; at < commands.CmdBuffer.Size; at++)
            {
                ImDrawCmdPtr command = commands.CmdBuffer[at];
                if (command.GetTexID() != texture)
                {
                    continue;
                }

                for (uint element = 0; element < command.ElemCount; element++)
                {
                    ImDrawVertPtr vertex = commands.VtxBuffer[(int)command.VtxOffset + commands.IdxBuffer[(int)(command.IdxOffset + element)]];
                    if (vertex.pos.X >= min.X - 1f && vertex.pos.X <= max.X + 1f && vertex.pos.Y >= min.Y - 1f && vertex.pos.Y <= max.Y + 1f)
                    {
                        least = MathF.Min(least, (vertex.col >> 24) / 255f);
                    }
                }
            }
        }

        return least;
    }

    /// <summary>
    /// Where the last frame painted <paramref name="texture"/> - its corners, from its vertices - and
    /// what it was clipped to: left, top, right and bottom; null where it painted none.
    /// </summary>
    private static (Vector2 From, Vector2 To, Vector4 Clip)? PaintedImage(nint texture)
    {
        ImDrawDataPtr data = ImGui.GetDrawData();

        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImDrawListPtr commands = data.CmdLists[list];
            for (int at = 0; at < commands.CmdBuffer.Size; at++)
            {
                ImDrawCmdPtr command = commands.CmdBuffer[at];
                if (command.GetTexID() != texture || command.ElemCount == 0)
                {
                    continue;
                }

                var from = new Vector2(float.MaxValue);
                var to = new Vector2(float.MinValue);
                for (uint element = 0; element < command.ElemCount; element++)
                {
                    ImDrawVertPtr vertex = commands.VtxBuffer[(int)command.VtxOffset + commands.IdxBuffer[(int)(command.IdxOffset + element)]];
                    from = Vector2.Min(from, vertex.pos);
                    to = Vector2.Max(to, vertex.pos);
                }

                return (from, to, command.ClipRect);
            }
        }

        return null;
    }

    /// <summary>
    /// The clip rectangle of each of the last frame's commands that drew in <paramref name="color"/>
    /// inside <paramref name="place"/>: left, top, right and bottom.
    /// </summary>
    private static List<Vector4> ClipsIn(uint color, (Vector2 Min, Vector2 Max) place)
    {
        var clips = new List<Vector4>();
        ImDrawDataPtr data = ImGui.GetDrawData();

        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImDrawListPtr commands = data.CmdLists[list];
            for (int at = 0; at < commands.CmdBuffer.Size; at++)
            {
                ImDrawCmdPtr command = commands.CmdBuffer[at];
                for (uint element = 0; element < command.ElemCount; element++)
                {
                    ImDrawVertPtr vertex = commands.VtxBuffer[(int)command.VtxOffset + commands.IdxBuffer[(int)(command.IdxOffset + element)]];
                    if (vertex.col == color
                        && vertex.pos.X >= place.Min.X - 1f && vertex.pos.X <= place.Max.X + 1f
                        && vertex.pos.Y >= place.Min.Y - 1f && vertex.pos.Y <= place.Max.Y + 1f)
                    {
                        clips.Add(command.ClipRect);
                        break;
                    }
                }
            }
        }

        return clips;
    }

    /// <summary>A world with nothing in it but the joints of skins, and the lights and cameras of <paramref name="markers"/>.</summary>
    private sealed class Boned(SceneBone[] joints, SceneMarker[]? markers = null) : ISceneOverlay
    {
        /// <summary>What the grid was last asked to be: shown, and upright.</summary>
        public (bool Shown, bool Upright)? Gridded { get; private set; }

        public void Grid(bool shown, bool upright) => Gridded = (shown, upright);

        /// <summary>Whether the Scene panel was last asked to be lit by the scene's own lights; null before it was asked.</summary>
        public bool? Lit { get; private set; }

        public void Lighting(bool shown) => Lit = shown;

        /// <summary>Whether the Scene panel was last asked to draw the game's sky; null before it was asked.</summary>
        public bool? Skied { get; private set; }

        public void Sky(bool shown) => Skied = shown;

        public IReadOnlyList<SceneBone> Bones() => joints;

        public IReadOnlyList<SceneMarker> Markers() => markers ?? [];

        public ReadOnlySpan<OutlineEdge> Outline(IReadOnlyList<ulong> picked, Lens lens) => [];

        public IReadOnlyList<HandlePlacement> Placements(IReadOnlyList<ulong> picked) => [];

        public void Place(IReadOnlyList<Placed> moves)
        {
        }

        public FieldEdit? Field(ulong entity, string component, string field) => null;

        public (ComponentId Component, string Value)? Choice(ulong entity, string component) => null;

        public ReadOnlySpan<GizmoSegment> GameGizmos(IReadOnlyList<ulong> picked) => [];

        public SceneDraw Draw(SceneDraw wanted) => wanted;
    }

    /// <summary>A world that has drawn only some lines, and remembers what it was told is picked.</summary>
    private sealed class Sketched(GizmoSegment[] lines) : ISceneOverlay
    {
        public IReadOnlyList<ulong> Picked { get; private set; } = [];

        public IReadOnlyList<SceneMarker> Markers() => [];

        public ReadOnlySpan<OutlineEdge> Outline(IReadOnlyList<ulong> picked, Lens lens) => [];

        public IReadOnlyList<HandlePlacement> Placements(IReadOnlyList<ulong> picked) => [];

        public void Place(IReadOnlyList<Placed> moves)
        {
        }

        public FieldEdit? Field(ulong entity, string component, string field) => null;

        public (ComponentId Component, string Value)? Choice(ulong entity, string component) => null;

        public ReadOnlySpan<GizmoSegment> GameGizmos(IReadOnlyList<ulong> picked)
        {
            Picked = [.. picked];
            return lines;
        }

        /// <summary>Whether it draws lines, as a GPU that can does; it draws shaded where not.</summary>
        public bool Lines { get; set; } = true;

        /// <summary>Every way it was asked to draw, in turn.</summary>
        public List<SceneDraw> Asked { get; } = [];

        public SceneDraw Draw(SceneDraw wanted)
        {
            Asked.Add(wanted);
            return Lines ? wanted : SceneDraw.Shaded;
        }
    }

    /// <summary>
    /// A light of <paramref name="kind"/> made in the hierarchy and picked, five ahead of the Scene
    /// panel's camera and turned by <paramref name="turned"/>, reaching two, a spot light's outer angle a radian,
    /// with the panels drawn over it.
    /// </summary>
    private static (EditorViewModel Editor, ulong Light, WorldOverlay Overlay, Panels Panels) Lit(
        World world, GuiRuntime gui, NewEntity kind, IEngineGateway gateway, Quaternion turned)
    {
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(gateway)
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        ulong light = Made(editor, kind);
        world.WriteTransform(light, Transform.Identity with { TranslationZ = -5f, RotationX = turned.X, RotationY = turned.Y, RotationZ = turned.Z, RotationW = turned.W });
        ComponentLayout layout = world.LayoutOf(kind == NewEntity.SpotLight ? "SpotLight" : "PointLight");
        world.WriteComponent(light, layout.Id, layout["range"].Offset, BitConverter.GetBytes(2f));
        if (kind == NewEntity.SpotLight)
        {
            world.WriteComponent(light, layout.Id, layout["outer_angle"].Offset, BitConverter.GetBytes(1f));
        }

        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);

        var overlay = new WorldOverlay(world);
        var panels = new Panels(editor) { Overlay = overlay };
        Settle(gui, panels);
        return (editor, light, overlay, panels);
    }

    /// <summary>Where on the screen the first dot of <paramref name="kind"/> on <paramref name="light"/>'s shape is.</summary>
    private static Vector2 DotAt(EditorViewModel editor, Panels panels, WorldOverlay overlay, ulong light, ShapeDotKind kind)
    {
        (_, Vector2 corner, Vector2 size) = View(panels);
        SceneMarker marker = overlay.Markers().Single(each => each.Entity == light);
        ShapeDot dot = SceneShapeHandles.Dots(marker, editor.Scene.Camera).First(each => each.Kind == kind);
        return corner + SceneLens.ToScreen(editor.Scene.Camera, dot.At, size)!.Value;
    }

    /// <summary>A world to post to that does the work at once, or, while held, once the test says.</summary>
    private sealed class Later(World world) : IEngineGateway
    {
        private readonly Queue<Action<World>> _waiting = [];

        public bool Holding { get; set; }

        public void Post(Action<World> work)
        {
            if (Holding)
            {
                _waiting.Enqueue(work);
            }
            else
            {
                work(world);
            }
        }

        public void Run()
        {
            while (_waiting.TryDequeue(out Action<World>? work))
            {
                work(world);
            }
        }
    }

    /// <summary>A cube made in the hierarchy, named as made, once the capture after it has shown.</summary>
    private static ulong Made(EditorViewModel editor) => Made(editor, NewEntity.Cube);

    /// <summary>An entity of <paramref name="kind"/> made in the hierarchy, named as made, once the capture after it has shown.</summary>
    private static ulong Made(EditorViewModel editor, NewEntity kind)
    {
        Assert.True(editor.Hierarchy.Edits.Create(kind, null));
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Edits.EndRename(false);
        return editor.Hierarchy.SelectedId;
    }

    /// <summary>A world to post to that does the work at once, where the test can see it.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
