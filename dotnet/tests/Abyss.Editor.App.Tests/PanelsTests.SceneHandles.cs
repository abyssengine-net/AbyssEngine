using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Scene panel's picking and handles: a click and a rectangle picking, the keys editing what is
/// picked, the tools and the handles, how the scene is drawn, snapping, the rect tool and lights'
/// dots.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A click of the left button in the Scene panel's view picks what is drawn under the pointer:
    /// the cube in front of the camera; with Shift, the one beside it too. The right button, which
    /// flies, picks nothing; a click on nothing lets go. A drag of more than six pixels is no click
    /// but a rectangle; see <see cref="ARectangleDraggedInTheSceneViewPicksWhatIsSeenInIt"/>.
    /// </summary>
    [Fact]
    public void AClickInTheSceneViewPicksWhatIsDrawnUnderThePointer()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        ulong ahead = Made(editor);
        ulong aside = Made(editor);
        world.WriteTransform(ahead, Transform.Identity with { TranslationZ = -5f });
        world.WriteTransform(aside, Transform.Identity with { TranslationX = 2f, TranslationZ = -5f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Deselect();
        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);

        var panels = new Panels(editor);
        Settle(gui, panels);
        (Vector2 middle, Vector2 corner, Vector2 size) = View(panels);

        Click(gui, panels, middle.X, middle.Y);
        Settle(gui, panels);
        editor.Show();
        Assert.Equal([ahead], editor.Hierarchy.PickedIds);

        // Two across and ten ahead, in a view a quarter of a turn high.
        float across = 0.2f / MathF.Tan(MathF.PI / 8f) / (size.X / size.Y);
        var beside = new Vector2(middle.X + (across * size.X / 2f), middle.Y);
        ClickAt(gui, panels, beside, Key.ShiftLeft);
        editor.Show();
        Assert.Equal([ahead, aside], editor.Hierarchy.PickedIds);

        // Low down, clear of the tools along the top.
        Vector2 nothing = corner + new Vector2(20f, size.Y - 20f);
        Frame(gui, panels, GuiInputProbe.At(nothing.X, nothing.Y));
        Frame(gui, panels, GuiInputProbe.At(nothing.X, nothing.Y, MouseButtons.Right, MouseButtons.Right, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(nothing.X, nothing.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Right));
        Settle(gui, panels);
        editor.Show();
        Assert.Equal([ahead, aside], editor.Hierarchy.PickedIds);

        Click(gui, panels, nothing.X, nothing.Y);
        Settle(gui, panels);
        editor.Show();
        Assert.Empty(editor.Hierarchy.PickedIds);
    }

    /// <summary>
    /// A drag of the left button from nothing in the Scene panel's view is a rectangle, which picks
    /// what is seen in it as it is dragged: a cube it covers part of, and not one hidden behind that
    /// cube. Drawn in the accent where it is dragged, and nowhere else, and gone once let go of. With
    /// Shift it adds what it covers, with Ctrl it takes it away; Escape during it puts back what was
    /// picked, and a drag no further than a click goes is a click.
    /// </summary>
    [Fact]
    public void ARectangleDraggedInTheSceneViewPicksWhatIsSeenInIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        ulong ahead = Made(editor);
        ulong aside = Made(editor);
        ulong behind = Made(editor);
        world.WriteTransform(ahead, Transform.Identity with { TranslationZ = -5f });
        world.WriteTransform(aside, Transform.Identity with { TranslationX = 2f, TranslationZ = -5f });
        world.WriteTransform(behind, Transform.Identity with { TranslationZ = -9f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Deselect();
        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);

        var panels = new Panels(editor);
        Settle(gui, panels);
        (Vector2 middle, _, Vector2 size) = View(panels);

        // Pixels across for each unit across a unit ahead: the cube ahead is about 30 either side of
        // the middle, the one beside it from about 90 to 150 right of it, and the one behind smaller
        // than the one ahead, behind it.
        float unit = size.Y / 2f / MathF.Tan(MathF.PI / 8f);
        Assert.InRange(0.5f / 9.5f * unit, 20f, 45f);
        Vector2 aboveLeft = middle + new Vector2(-60f, -60f);
        Vector2 overAhead = middle + new Vector2(20f, 20f);
        Vector2 pastAside = middle + new Vector2((2.5f / 9.5f * unit) + 20f, 20f);
        uint edge = ImGui.ColorConvertFloat4ToU32(Panels.BoxEdge);

        DragBox(gui, panels, aboveLeft, overAhead, letGo: false);
        editor.Show();
        Assert.Equal([ahead], editor.Hierarchy.PickedIds);
        // A line a pixel wide is drawn as a strip, its corners half a pixel either side of it.
        (Vector2, Vector2) drawn = (aboveLeft - new Vector2(2f), overAhead + new Vector2(2f));
        Assert.True(PaintedIn(edge, drawn) >= 4, "no rectangle where it is dragged");
        Assert.Equal(Painted(edge), PaintedIn(edge, drawn));

        Frame(gui, panels, GuiInputProbe.At(overAhead.X, overAhead.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), []);
        Settle(gui, panels);
        editor.Show();
        Assert.Equal([ahead], editor.Hierarchy.PickedIds);
        Assert.Equal(0, Painted(edge));

        // Over both, the one looked at before still looked at; never the one behind.
        DragBox(gui, panels, aboveLeft, pastAside);
        editor.Show();
        Assert.Equal([aside, ahead], editor.Hierarchy.PickedIds);

        // Ctrl takes away what it covers; Shift adds, the one looked at still last.
        DragBox(gui, panels, aboveLeft, overAhead, letGo: true, GuiInputProbe.Shortcut);
        editor.Show();
        Assert.Equal([aside], editor.Hierarchy.PickedIds);

        DragBox(gui, panels, aboveLeft, overAhead, letGo: true, Key.ShiftLeft);
        editor.Show();
        Assert.Equal([ahead, aside], editor.Hierarchy.PickedIds);

        // Escape puts back what was picked at the press, and letting go after does nothing more.
        editor.Hierarchy.Deselect();
        DragBox(gui, panels, aboveLeft, pastAside, letGo: false);
        editor.Show();
        Assert.Equal([ahead, aside], editor.Hierarchy.PickedIds);
        Frame(gui, panels, GuiInputProbe.At(pastAside.X, pastAside.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, true)]);
        Frame(gui, panels, GuiInputProbe.At(overAhead.X, overAhead.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, false)]);
        Frame(gui, panels, GuiInputProbe.At(overAhead.X, overAhead.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), []);
        Settle(gui, panels);
        editor.Show();
        Assert.Empty(editor.Hierarchy.PickedIds);
        Assert.Equal(0, Painted(edge));

        // Six pixels is still a click: on nothing, it lets go.
        editor.Hierarchy.Reveal(ahead);
        DragBox(gui, panels, aboveLeft, aboveLeft + new Vector2(4f, 3f));
        editor.Show();
        Assert.Empty(editor.Hierarchy.PickedIds);
    }

    /// <summary>
    /// What is picked in the Scene panel is edited from it while it has the keyboard, as from the
    /// hierarchy: Ctrl+D duplicates it, Delete deletes it, Ctrl+C and Ctrl+V copy and paste it, and
    /// Ctrl+A picks everything; Delete too with the hierarchy closed, which acts on its keys only as
    /// its rows are drawn.
    /// </summary>
    [Fact]
    public void TheSceneViewsKeysEditWhatIsPicked()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        ulong ahead = Made(editor);
        ulong aside = Made(editor);
        world.WriteTransform(ahead, Transform.Identity with { TranslationZ = -5f });
        world.WriteTransform(aside, Transform.Identity with { TranslationX = 2f, TranslationZ = -5f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Deselect();
        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);

        var panels = new Panels(editor);
        Settle(gui, panels);
        bool Holds(ulong entity) => editor.Hierarchy.Entities.Any(row => row.Id == entity);
        void Shown()
        {
            editor.Refresh();
            editor.Show();
            Settle(gui, panels);
        }

        Vector2 middle = View(panels).Middle;
        Click(gui, panels, middle.X, middle.Y);
        Shown();
        Assert.Equal([ahead], editor.Hierarchy.PickedIds);

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.D);
        Shown();
        ulong copy = editor.Hierarchy.SelectedId;
        Assert.NotEqual(ahead, copy);
        Assert.True(Holds(copy), "Ctrl+D made no copy");

        Keys(gui, panels, DeleteKeys);
        Shown();
        Assert.False(Holds(copy), "Delete left the copy");
        Assert.True(Holds(ahead));

        editor.Hierarchy.Reveal(aside);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.C);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.V);
        Shown();
        ulong pasted = editor.Hierarchy.SelectedId;
        Assert.NotEqual(aside, pasted);
        Assert.True(Holds(pasted), "Ctrl+V pasted nothing");

        // Not while a press in the view holds it: a rectangle with Shift over nothing, and Delete.
        (_, Vector2 corner, Vector2 size) = View(panels);
        Vector2 low = corner + new Vector2(20f, size.Y - 20f);
        DragBox(gui, panels, low, low + new Vector2(40f, -40f), letGo: false, Key.ShiftLeft);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(low.X + 40f, low.Y - 40f, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [Key.ShiftLeft]), [.. DeleteKeys.Select(key => new KeyEvent(key, true))]);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(low.X + 40f, low.Y - 40f, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [Key.ShiftLeft]), [.. DeleteKeys.Reverse().Select(key => new KeyEvent(key, false))]);
        Frame(gui, panels, GuiInputProbe.At(low.X + 40f, low.Y - 40f, MouseButtons.None, MouseButtons.None, MouseButtons.Left), [new KeyEvent(Key.ShiftLeft, false)]);
        Shown();
        Assert.True(Holds(pasted), "Delete acted while the view was pressed");

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
        Assert.Contains(ahead, editor.Hierarchy.PickedIds);
        Assert.Contains(aside, editor.Hierarchy.PickedIds);

        panels.Close(Panels.Hierarchy);
        Settle(gui, panels);
        middle = View(panels).Middle;
        Click(gui, panels, middle.X, middle.Y);
        Shown();
        Assert.Equal([ahead], editor.Hierarchy.PickedIds);
        Keys(gui, panels, DeleteKeys);
        Shown();
        Assert.False(Holds(ahead), "Delete did nothing with the hierarchy closed");
    }

    /// <summary>
    /// Presses the left button at <paramref name="from"/> after a rest, with <paramref name="held"/>
    /// down, moves to <paramref name="to"/> with it held, and lets go there unless
    /// <paramref name="letGo"/> is false; the keys come up after.
    /// </summary>
    private static void DragBox(GuiRuntime gui, Panels panels, Vector2 from, Vector2 to, bool letGo = true, params Key[] held)
    {
        for (int frame = 0; frame < 30; frame++)
        {
            KeyEvent[] down = frame == 0 ? [.. held.Select(key => new KeyEvent(key, true))] : [];
            Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(from.X, from.Y), held), down);
        }

        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(from.X, from.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), held), []);

        for (int step = 1; step <= 10; step++)
        {
            Vector2 at = Vector2.Lerp(from, to, step / 10f);
            Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), held), []);
        }

        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(to.X, to.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), held), []);

        if (!letGo)
        {
            return;
        }

        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(to.X, to.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), held), []);
        Frame(gui, panels, GuiInputProbe.At(to.X, to.Y), [.. held.Select(key => new KeyEvent(key, false))]);
        for (int frame = 0; frame < 4; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(to.X, to.Y), []);
        }
    }

    /// <summary>
    /// The Gizmos button, the shapes between the lighting and the bones, takes the icons and the shapes of what is
    /// picked out of the Scene panel while it is off, and a click where an icon was no longer picks what it marks;
    /// what is picked stays picked. Switched on again, the icons are back.
    /// </summary>
    [Fact]
    public void TheGizmosButtonHidesTheIconsAndTheShapes()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        ulong light = Made(editor, NewEntity.PointLight);
        world.WriteTransform(light, Transform.Identity with { TranslationX = 3f, TranslationZ = -5f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Deselect();
        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);

        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, panels);
        (_, Vector2 corner, _) = View(panels);
        Assert.True(panels.ToolButtons["Lighting"].Max.X <= panels.ToolButtons["Gizmos"].Min.X, "after the lighting");
        Assert.True(panels.ToolButtons["Gizmos"].Max.X <= panels.ToolButtons["Bones"].Min.X, "before the bones");
        Assert.Equal(Icons.Shapes, panels.IconButtons["Gizmos"].Icon);

        (_, Vector2 at, _) = Assert.Single(Assert.IsType<(int, int, int, IReadOnlyList<(ulong, Vector2, Vector4)>)>(panels.Overlaid).Item4);
        Click(gui, panels, corner.X + at.X, corner.Y + at.Y);
        Settle(gui, panels);
        editor.Show();
        Settle(gui, panels);
        Assert.Equal([light], editor.Hierarchy.PickedIds);
        Assert.True(Assert.IsType<(int, int, int, IReadOnlyList<(ulong, Vector2, Vector4)>)>(panels.Overlaid).Item3 > 0, "the light's reach is drawn");

        Click(gui, panels, Center(panels.ToolButtons["Gizmos"]));
        Settle(gui, panels);
        Assert.False(editor.Scene.Gizmos);
        var hidden = Assert.IsType<(int, int, int, IReadOnlyList<(ulong, Vector2, Vector4)>)>(panels.Overlaid);
        Assert.Equal((0, 0), (hidden.Item3, hidden.Item4.Count));
        Assert.Equal([light], editor.Hierarchy.PickedIds);

        editor.Hierarchy.Deselect();
        Settle(gui, panels);
        Click(gui, panels, corner.X + at.X, corner.Y + at.Y);
        Settle(gui, panels);
        editor.Show();
        Settle(gui, panels);
        Assert.Empty(editor.Hierarchy.PickedIds);

        Click(gui, panels, Center(panels.ToolButtons["Gizmos"]));
        Settle(gui, panels);
        Assert.True(editor.Scene.Gizmos);
        Assert.Single(Assert.IsType<(int, int, int, IReadOnlyList<(ulong, Vector2, Vector4)>)>(panels.Overlaid).Item4);
    }

    /// <summary>
    /// The Scene panel draws an icon where each light is, white for Bevy's white light, and nothing
    /// for the engine's own camera and light; outlines a cube picked, and draws no shape for it; and
    /// a click on the light's icon picks the light, whose reach is then drawn and which has no outline.
    /// </summary>
    [Fact]
    public void TheSceneViewMarksItsLightsAndOutlinesWhatIsPicked()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        ulong cube = Made(editor);
        ulong light = Made(editor, NewEntity.PointLight);
        world.WriteTransform(cube, Transform.Identity with { TranslationZ = -5f });
        world.WriteTransform(light, Transform.Identity with { TranslationX = 3f, TranslationZ = -5f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Deselect();
        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);

        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, panels);
        (Vector2 middle, Vector2 corner, _) = View(panels);

        var drawn = Assert.IsType<(int, int, int, IReadOnlyList<(ulong, Vector2, Vector4)>)>(panels.Overlaid);
        Assert.Equal((0, 0, 0), (drawn.Item1, drawn.Item2, drawn.Item3));
        (ulong marked, Vector2 at, Vector4 color) = Assert.Single(drawn.Item4);
        Assert.Equal((light, Vector4.One), (marked, color));
        Assert.True(at.X > middle.X - corner.X, $"the light is right of the middle, at {at}");

        Click(gui, panels, middle.X, middle.Y);
        Settle(gui, panels);
        editor.Show();
        Settle(gui, panels);
        Assert.Equal([cube], editor.Hierarchy.PickedIds);
        drawn = Assert.IsType<(int, int, int, IReadOnlyList<(ulong, Vector2, Vector4)>)>(panels.Overlaid);
        Assert.True(drawn.Item1 >= 4, $"{drawn.Item1} edges round the cube");
        Assert.Equal((0, 0), (drawn.Item2, drawn.Item3));

        Click(gui, panels, corner.X + at.X, corner.Y + at.Y);
        Settle(gui, panels);
        editor.Show();
        Settle(gui, panels);
        Assert.Equal([light], editor.Hierarchy.PickedIds);
        drawn = Assert.IsType<(int, int, int, IReadOnlyList<(ulong, Vector2, Vector4)>)>(panels.Overlaid);
        Assert.Equal((0, 0), (drawn.Item1, drawn.Item2));
        Assert.True(drawn.Item3 > 0, "the light's reach is drawn");
    }

    /// <summary>An editor over a world with a cube five ahead of the Scene panel's camera, picked.</summary>
    private static (EditorViewModel Editor, ulong Cube) PickedCube(World world)
    {
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        ulong cube = Made(editor);
        world.WriteTransform(cube, Transform.Identity with { TranslationZ = -5f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);
        return (editor, cube);
    }

    /// <summary>
    /// With something picked the Scene panel draws the Move handle on it, and its tools in a row
    /// along its top: W, E, R and T choose Move, Rotate, Scale and Rect, and so do the tools'
    /// buttons; Z and X, and the buttons beside them, put the handle at the pivot and turn it as the
    /// world is, and back; and while the camera flies, E is the camera's.
    /// </summary>
    [Fact]
    public void TheKeysAndTheToolsChooseTheHandle()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, _) = PickedCube(world);
        SceneHandles handles = editor.Scene.Handles;

        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, panels);

        var drawn = Assert.IsType<(HandleFrame, SceneTool, IReadOnlyList<HandleStroke>, HandlePart)>(panels.HandleDrawn);
        Assert.Equal(SceneTool.Move, drawn.Item2);
        Assert.Equal(new Vector3(0f, 0f, -5f), drawn.Item1.Position);
        Assert.NotEmpty(drawn.Item3);
        Assert.Equal(["2D", "Bones", "Gizmos", "Grid", "Lighting", "Move", "Pivot", "Rect", "Rotate", "Scale", "Shaded", "ShadedWireframe", "Sky", "Snap", "SnapSteps", "Space", "Wireframe"], panels.ToolButtons.Keys.Order());

        // The tool in use is lit, and no other.
        uint lit = ImGui.GetColorU32(ImGuiCol.ButtonActive);
        Assert.True(PaintedIn(lit, panels.ToolButtons["Move"]) >= 4, "Move is not lit");
        Assert.Equal(0, PaintedIn(lit, panels.ToolButtons["Rotate"]) + PaintedIn(lit, panels.ToolButtons["Scale"]) + PaintedIn(lit, panels.ToolButtons["Rect"]));
        Assert.True(panels.ToolButtons["Rect"].Min.X > panels.ToolButtons["Scale"].Max.X, "Rect is after Scale");
        Assert.True(panels.ToolButtons["Pivot"].Min.X > panels.ToolButtons["Rect"].Max.X, "Rect is before the line");

        foreach ((Key key, SceneTool tool) in new[] { (Key.E, SceneTool.Rotate), (Key.R, SceneTool.Scale), (Key.T, SceneTool.Rect), (Key.W, SceneTool.Move) })
        {
            Press(gui, panels, key);
            Assert.Equal(tool, handles.Tool);
            Assert.Equal(tool, Assert.IsType<(HandleFrame, SceneTool, IReadOnlyList<HandleStroke>, HandlePart)>(panels.HandleDrawn).Item2);
            Assert.True(PaintedIn(lit, panels.ToolButtons[tool.ToString()]) >= 4, $"{tool} is not lit");
        }

        Press(gui, panels, Key.Z);
        Press(gui, panels, Key.X);
        Assert.Equal((PivotMode.Pivot, PivotRotation.Global), (handles.Pivot, handles.Space));

        foreach ((string name, Func<bool> done) in new (string, Func<bool>)[]
        {
            ("Rotate", () => handles.Tool == SceneTool.Rotate),
            ("Scale", () => handles.Tool == SceneTool.Scale),
            ("Rect", () => handles.Tool == SceneTool.Rect),
            ("Pivot", () => handles.Pivot == PivotMode.Center),
            ("Space", () => handles.Space == PivotRotation.Local),
            ("Move", () => handles.Tool == SceneTool.Move),
        })
        {
            (Vector2 min, Vector2 max) = panels.ToolButtons[name];
            Click(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
            Settle(gui, panels);
            Assert.True(done(), $"{name} did not do what it says");
        }

        // A click on a tool picks nothing under it.
        Assert.Single(editor.Hierarchy.PickedIds);

        Vector2 middle = StartFlying(gui, panels);
        Frame(gui, panels, Holding(middle, false, Key.E), [new KeyEvent(Key.E, true)]);
        Frame(gui, panels, Holding(middle), [new KeyEvent(Key.E, false)]);
        Assert.Equal(SceneTool.Move, handles.Tool);
    }

    /// <summary>
    /// The Scene panel's row ends with how the scene is drawn - Wireframe, Shaded Wireframe and
    /// Shaded, at its right end, in a line with the tools - the way it is drawn lit, and a click on
    /// one asks the world for it. Where the GPU draws no lines, a wireframe asked for is drawn
    /// shaded: Shaded is lit, the two wireframes do nothing, and Shaded is asked for again with a
    /// click.
    /// </summary>
    [Fact]
    public void TheRowSaysHowTheSceneIsDrawn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        var sketch = new Sketched([]);
        var panels = new Panels(editor) { Overlay = sketch };
        Settle(gui, panels);

        string[] names = ["Space", "Wireframe", "ShadedWireframe", "Shaded"];
        (Vector2 Min, Vector2 Max)[] row = [.. names.Select(name => panels.ToolButtons[name])];
        Assert.All(row.Zip(row.Skip(1)), pair => Assert.True(pair.Second.Min.X > pair.First.Max.X, $"{pair.First} then {pair.Second}"));
        Assert.All(row, button => Assert.Equal(row[0].Min.Y, button.Min.Y));

        // At the right end: the last as far from the panel's edge as Move is from the other, and
        // well apart from Local.
        (_, Vector2 corner, Vector2 size) = View(panels);
        Assert.Equal(panels.ToolButtons["Move"].Min.X - corner.X, corner.X + size.X - row[^1].Max.X, 1f);
        Assert.True(row[1].Min.X - row[0].Max.X > 100f, "the ways of drawing are beside Local");
        Assert.All(sketch.Asked, asked => Assert.Equal(SceneDraw.Shaded, asked));

        uint lit = ImGui.GetColorU32(ImGuiCol.ButtonActive);
        void LitAlone(string name)
        {
            foreach (string each in names[1..])
            {
                Assert.True((PaintedIn(lit, panels.ToolButtons[each]) >= 4) == (each == name), $"{each} lit, {name} drawn");
            }
        }

        void ClickOn(string name)
        {
            (Vector2 min, Vector2 max) = panels.ToolButtons[name];
            Click(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
            Settle(gui, panels);
        }

        LitAlone("Shaded");
        foreach ((string name, SceneDraw way) in new[] { ("Wireframe", SceneDraw.Wireframe), ("ShadedWireframe", SceneDraw.ShadedWireframe), ("Shaded", SceneDraw.Shaded) })
        {
            ClickOn(name);
            Assert.Equal((way, way, way), (editor.Scene.Draw, sketch.Asked[^1], editor.Scene.Drawn));
            LitAlone(name);
        }

        // A GPU that draws no lines.
        sketch.Lines = false;
        ClickOn("Wireframe");
        Assert.Equal((SceneDraw.Wireframe, SceneDraw.Shaded), (editor.Scene.Draw, editor.Scene.Drawn));
        Assert.True(editor.Scene.LinesRefused);
        LitAlone("Shaded");

        ClickOn("ShadedWireframe");
        Assert.Equal(SceneDraw.Wireframe, editor.Scene.Draw);

        ClickOn("Shaded");
        Assert.Equal(SceneDraw.Shaded, editor.Scene.Draw);
        Assert.False(editor.Scene.LinesRefused);
    }

    /// <summary>
    /// How the Scene panel draws is kept with the layout, by name, and nothing is written for
    /// shaded; a number where the name goes is no way the file writes it, and is shaded, even read
    /// into an editor drawing a wireframe.
    /// </summary>
    [Fact]
    public void HowTheSceneIsDrawnIsKeptWithTheLayout()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            EditorViewModel editor = Editor();
            var first = new Panels(editor) { Overlay = new Sketched([]) };

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, first))
            {
                Settle(gui, first);
                (Vector2 min, Vector2 max) = first.ToolButtons["ShadedWireframe"];
                Click(gui, first, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
                Settle(gui, first);
                Assert.Equal(SceneDraw.ShadedWireframe, editor.Scene.Draw);
            }

            Assert.Contains("SceneDraw=ShadedWireframe", File.ReadAllLines(file));

            EditorViewModel after = Editor();
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, new Panels(after)))
            {
                Assert.Equal(SceneDraw.ShadedWireframe, after.Scene.Draw);
            }

            // Read into the editor still drawing it, a layout that says no way is shaded.
            File.WriteAllLines(file, [.. File.ReadAllLines(file).Select(line => line.StartsWith("SceneDraw=", StringComparison.Ordinal) ? "SceneDraw=1" : line)]);
            Assert.Equal(SceneDraw.ShadedWireframe, editor.Scene.Draw);
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, new Panels(editor)))
            {
                Assert.Equal(SceneDraw.Shaded, editor.Scene.Draw);
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>
    /// The X arrow pressed and dragged moves the cube along X, as the frames go, and picks nothing;
    /// the whole drag is one entry, Ctrl+Z puts the cube back; and Escape, while the arrow is held,
    /// puts it back at once and leaves nothing to undo.
    /// </summary>
    [Fact]
    public void AnArrowDraggedMovesWhatIsPicked()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, ulong cube) = PickedCube(world);
        int made = editor.History.Count;

        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, panels);
        Vector2 middle = View(panels).Middle;

        // Along the X arrow, which goes right from the cube's middle; its Z points at the camera.
        Vector2 onArrow = middle + new Vector2(40f, 0f);
        Frame(gui, panels, GuiInputProbe.At(onArrow.X, onArrow.Y));
        Frame(gui, panels, GuiInputProbe.At(onArrow.X, onArrow.Y));
        Assert.Equal(HandlePart.X, editor.Scene.Handles.Hover);

        // Pressed and let go at once where it was taken: nothing moves, nothing is remembered, nothing
        // picked.
        Frame(gui, panels, GuiInputProbe.At(onArrow.X, onArrow.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(onArrow.X, onArrow.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        editor.Show();
        Assert.Equal((made, 0f), (editor.History.Count, world.ReadTransform(cube)!.Value.TranslationX));
        Assert.Equal([cube], editor.Hierarchy.PickedIds);

        Frame(gui, panels, GuiInputProbe.At(onArrow.X, onArrow.Y));
        Frame(gui, panels, GuiInputProbe.At(onArrow.X, onArrow.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Assert.Equal(HandlePart.X, editor.Scene.Handles.Held);

        for (int step = 1; step <= 6; step++)
        {
            Frame(gui, panels, GuiInputProbe.At(onArrow.X + (step * 10f), onArrow.Y + 3f, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
            Assert.True(world.ReadTransform(cube)!.Value.TranslationX > 0f, $"moved at frame {step}");
        }

        Frame(gui, panels, GuiInputProbe.At(onArrow.X + 60f, onArrow.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        editor.Show();

        Transform moved = world.ReadTransform(cube)!.Value;
        Assert.True(moved.TranslationX > 0.5f, $"{moved.TranslationX}");
        Assert.Equal((0f, -5f), (moved.TranslationY, moved.TranslationZ));
        Assert.False(editor.Scene.Handles.Dragging);
        Assert.Equal([cube], editor.Hierarchy.PickedIds);
        Assert.Equal(made + 1, editor.History.Count);
        Assert.Equal("Undo move Cube", editor.History.UndoName);

        Chord(gui, panels, Key.Z);
        Assert.Equal(0f, world.ReadTransform(cube)!.Value.TranslationX);

        // Again, and Escape while it is held.
        Frame(gui, panels, GuiInputProbe.At(onArrow.X, onArrow.Y));
        Frame(gui, panels, GuiInputProbe.At(onArrow.X, onArrow.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(onArrow.X + 40f, onArrow.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Assert.True(world.ReadTransform(cube)!.Value.TranslationX > 0f);

        Frame(gui, panels, GuiInputProbe.At(onArrow.X + 40f, onArrow.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, true)]);
        Frame(gui, panels, GuiInputProbe.At(onArrow.X + 80f, onArrow.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, false)]);
        Frame(gui, panels, GuiInputProbe.At(onArrow.X + 80f, onArrow.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        editor.Show();

        Assert.Equal(0f, world.ReadTransform(cube)!.Value.TranslationX);
        Assert.Equal(made, editor.History.Count);
        Assert.Equal([cube], editor.Hierarchy.PickedIds);
    }

    /// <summary>
    /// The X arrow dragged with Ctrl held lands the cube on a quarter of a meter's multiples as it
    /// goes; the magnet after Local snaps it without Ctrl, Ctrl then letting it go free, and is kept
    /// with the layout; and the arrow beside the magnet opens the steps, a step typed there what a
    /// drag lands on next.
    /// </summary>
    [Fact]
    public void CtrlOrTheMagnetSnapsAnArrowDraggedToItsSteps()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            using World world = Painting();
            (EditorViewModel editor, ulong cube) = PickedCube(world);
            var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };

            using (GuiRuntime gui = Remembering(world, file, panels))
            {
                Settle(gui, panels);
                Vector2 onArrow = View(panels).Middle + new Vector2(40f, 0f);

                // Each X the cube is at as the arrow is dragged, Ctrl held or not; put back after.
                float[] Dragged(bool ctrl)
                {
                    Key[] held = ctrl ? [GuiInputProbe.Shortcut] : [];
                    InputState At(float x, MouseButtons down, MouseButtons pressed, MouseButtons up) =>
                        GuiInputProbe.Held(GuiInputProbe.At(x, onArrow.Y, down, pressed, up), held);

                    var xs = new List<float>();
                    Frame(gui, panels, At(onArrow.X, MouseButtons.None, MouseButtons.None, MouseButtons.None), ctrl ? [new KeyEvent(GuiInputProbe.Shortcut, true)] : []);
                    Frame(gui, panels, At(onArrow.X, MouseButtons.None, MouseButtons.None, MouseButtons.None), []);
                    Frame(gui, panels, At(onArrow.X, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), []);
                    Assert.Equal(HandlePart.X, editor.Scene.Handles.Held);
                    for (int step = 1; step <= 6; step++)
                    {
                        Frame(gui, panels, At(onArrow.X + (step * 11f), MouseButtons.Left, MouseButtons.None, MouseButtons.None), []);
                        xs.Add(world.ReadTransform(cube)!.Value.TranslationX);
                    }

                    Frame(gui, panels, At(onArrow.X + 66f, MouseButtons.None, MouseButtons.None, MouseButtons.Left), []);
                    Frame(gui, panels, GuiInputProbe.At(onArrow.X, onArrow.Y), ctrl ? [new KeyEvent(GuiInputProbe.Shortcut, false)] : []);
                    Settle(gui, panels);
                    editor.Show();
                    Chord(gui, panels, Key.Z);
                    Assert.Equal(0f, world.ReadTransform(cube)!.Value.TranslationX);
                    return [.. xs];
                }

                static bool Landed(float x, float step) => SnapSteps.Land(x, step) == x;

                float[] snapped = Dragged(ctrl: true);
                Assert.All(snapped, x => Assert.True(Landed(x, 0.25f), $"{x} in {string.Join(", ", snapped)}"));
                Assert.True(snapped[^1] >= 0.5f, $"{snapped[^1]}");
                float[] free = Dragged(ctrl: false);
                Assert.Contains(free, x => !Landed(x, 0.25f));

                // The magnet, after Local and before the grid, its steps' arrow beside it.
                (Vector2 magnetMin, Vector2 magnetMax) = panels.ToolButtons["Snap"];
                Assert.True(magnetMin.X > panels.ToolButtons["Space"].Max.X, "the magnet is not after Local");
                Assert.True(panels.ToolButtons["SnapSteps"].Min.X >= magnetMax.X - 0.5f && panels.ToolButtons["SnapSteps"].Min.X - magnetMax.X < 2f, "the arrow is not beside the magnet");
                Assert.True(panels.ToolButtons["SnapSteps"].Max.X < panels.ToolButtons["Grid"].Min.X, "the arrow is not before the grid");
                Assert.Equal(Icons.Magnet, panels.IconButtons["Snap"].Icon);

                Click(gui, panels, Center(panels.ToolButtons["Snap"]));
                Settle(gui, panels);
                Assert.True(editor.Scene.Snap);
                float[] magnet = Dragged(ctrl: false);
                Assert.All(magnet, x => Assert.True(Landed(x, 0.25f), $"{x} in {string.Join(", ", magnet)}"));
                Assert.Contains(Dragged(ctrl: true), x => !Landed(x, 0.25f));

                // A step typed in the menu, Ctrl and a click making its box one to type in.
                Click(gui, panels, Center(panels.ToolButtons["SnapSteps"]));
                Settle(gui, panels);
                Vector2 box = Center(panels.ToolButtons["SnapMove"]);
                Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(box.X, box.Y), GuiInputProbe.Shortcut), [new KeyEvent(GuiInputProbe.Shortcut, true)]);
                Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(box.X, box.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), GuiInputProbe.Shortcut), []);
                Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(box.X, box.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), GuiInputProbe.Shortcut), []);
                Frame(gui, panels, GuiInputProbe.At(box.X, box.Y), [new KeyEvent(GuiInputProbe.Shortcut, false)]);
                Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
                Type(gui, panels, "0.4");
                Keys(gui, panels, Key.Enter);
                Assert.Equal(SnapSteps.Default with { Move = 0.4f }, editor.Scene.Snapping.Steps);

                // Shut by a click on the row's empty middle, and a drag lands on the new step.
                Vector2 empty = Center(panels.ToolButtons["SnapSteps"]) + new Vector2(40f, 0f);
                Click(gui, panels, empty);
                Settle(gui, panels);
                float[] wider = Dragged(ctrl: false);
                Assert.All(wider, x => Assert.True(Landed(x, 0.4f), $"{x} in {string.Join(", ", wider)}"));

                // The Rect tool's inside, the magnet on, lands the cube on the step across the view.
                Press(gui, panels, Key.T);
                (_, Vector2 corner, Vector2 size) = View(panels);
                Vector2 inside = corner + SceneLens.ToScreen(editor.Scene.Camera, new Vector3(0.25f, -0.2f, -5f), size)!.Value;
                Frame(gui, panels, GuiInputProbe.At(inside.X, inside.Y));
                Frame(gui, panels, GuiInputProbe.At(inside.X, inside.Y));
                Assert.Equal(HandlePart.RectInside, editor.Scene.Handles.Hover);
                Frame(gui, panels, GuiInputProbe.At(inside.X, inside.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
                for (int step = 1; step <= 8; step++)
                {
                    Frame(gui, panels, GuiInputProbe.At(inside.X + (step * 7f), inside.Y - (step * 5f), MouseButtons.Left, MouseButtons.None, MouseButtons.None));
                    Transform carried = world.ReadTransform(cube)!.Value;
                    Assert.True(Landed(carried.TranslationX, 0.4f) && Landed(carried.TranslationY, 0.4f), $"({carried.TranslationX}, {carried.TranslationY}) at {step}");
                }

                Assert.True(world.ReadTransform(cube)!.Value.TranslationX >= 0.4f, $"{world.ReadTransform(cube)!.Value.TranslationX}");
                Frame(gui, panels, GuiInputProbe.At(inside.X + 56f, inside.Y - 40f, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
                Settle(gui, panels);
            }

            Assert.Contains("SceneSnap", File.ReadAllLines(file));
            EditorViewModel after = Editor();
            using (World again = Painting())
            using (GuiRuntime gui = Remembering(again, file, new Panels(after)))
            {
                Assert.True(after.Scene.Snap);
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>
    /// The Rect tool on the cube: its rectangle is drawn round it, facing the camera; the cursor over
    /// a corner says which way it resizes, and the corner dragged stretches the cube across, not
    /// deeper, as one entry to undo; Escape while it is held puts it back and leaves nothing to undo.
    /// Its inside pressed and let go without moving is a click, which picks what is under it, and
    /// dragged moves the cube.
    /// </summary>
    [Fact]
    public void TheRectToolResizesAndMovesWhatIsPicked()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, ulong cube) = PickedCube(world);
        int made = editor.History.Count;

        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, panels);
        Press(gui, panels, Key.T);
        Assert.Equal(SceneTool.Rect, editor.Scene.Handles.Tool);
        var drawn = Assert.IsType<(HandleFrame, SceneTool, IReadOnlyList<HandleStroke>, HandlePart)>(panels.HandleDrawn);
        Assert.Equal(11, drawn.Item3.Count);

        (Vector2 middle, Vector2 corner, Vector2 size) = View(panels);
        FlyCamera camera = editor.Scene.Camera;
        Vector2 topRight = corner + SceneLens.ToScreen(camera, new Vector3(0.5f, 0.5f, -5f), size)!.Value;
        Assert.True(Vector2.Distance(topRight, drawn.Item3[0].Points[2] + corner) < 0.01f, "the outline goes round the cube");

        Frame(gui, panels, GuiInputProbe.At(topRight.X, topRight.Y));
        Frame(gui, panels, GuiInputProbe.At(topRight.X, topRight.Y));
        Assert.Equal(HandlePart.RectTopRight, editor.Scene.Handles.Hover);
        Assert.Equal(ImGuiMouseCursor.ResizeNESW, ImGui.GetMouseCursor());

        Frame(gui, panels, GuiInputProbe.At(topRight.X, topRight.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Assert.Equal(HandlePart.RectTopRight, editor.Scene.Handles.Held);
        for (int step = 1; step <= 4; step++)
        {
            Frame(gui, panels, GuiInputProbe.At(topRight.X + (step * 5f), topRight.Y - (step * 5f), MouseButtons.Left, MouseButtons.None, MouseButtons.None));
            Assert.Equal(ImGuiMouseCursor.ResizeNESW, ImGui.GetMouseCursor());
        }

        Frame(gui, panels, GuiInputProbe.At(topRight.X + 20f, topRight.Y - 20f, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        editor.Show();

        Transform grown = world.ReadTransform(cube)!.Value;
        Assert.True(grown.ScaleX > 1.2f && grown.ScaleY > 1.2f, $"{grown.ScaleX} {grown.ScaleY}");
        Assert.Equal(grown.ScaleX, grown.ScaleY, 3);
        Assert.Equal(1f, grown.ScaleZ);
        Assert.True(grown.TranslationX > 0f && grown.TranslationY > 0f);
        Assert.Equal(-5f, grown.TranslationZ, 4);
        Assert.Equal(made + 1, editor.History.Count);
        Assert.Equal("Undo resize Cube", editor.History.UndoName);
        Assert.Equal([cube], editor.Hierarchy.PickedIds);

        Chord(gui, panels, Key.Z);
        Assert.Equal((1f, 0f), (world.ReadTransform(cube)!.Value.ScaleX, world.ReadTransform(cube)!.Value.TranslationX));
        Settle(gui, panels);

        // Again, and Escape while it is held.
        Frame(gui, panels, GuiInputProbe.At(topRight.X, topRight.Y));
        Frame(gui, panels, GuiInputProbe.At(topRight.X, topRight.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(topRight.X + 30f, topRight.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Assert.True(world.ReadTransform(cube)!.Value.ScaleX > 1f);
        Frame(gui, panels, GuiInputProbe.At(topRight.X + 30f, topRight.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, true)]);
        Frame(gui, panels, GuiInputProbe.At(topRight.X + 60f, topRight.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, false)]);
        Frame(gui, panels, GuiInputProbe.At(topRight.X + 60f, topRight.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        editor.Show();
        Assert.Equal(1f, world.ReadTransform(cube)!.Value.ScaleX);
        Assert.Equal(made, editor.History.Count);

        // With a second cube beside it picked too, one rectangle round both; its inside pressed over
        // the first and let go where it was is a click, which picks the first alone.
        ulong aside = Made(editor);
        world.WriteTransform(aside, Transform.Identity with { TranslationX = 2f, TranslationZ = -5f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == cube));
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == aside), toggle: true);
        editor.Show();
        Settle(gui, panels);
        Assert.Equal([cube, aside], editor.Hierarchy.PickedIds);
        made = editor.History.Count;

        Vector2 inside = corner + SceneLens.ToScreen(camera, new Vector3(0.25f, -0.2f, -5f), size)!.Value;
        Frame(gui, panels, GuiInputProbe.At(inside.X, inside.Y));
        Frame(gui, panels, GuiInputProbe.At(inside.X, inside.Y));
        Assert.Equal(HandlePart.RectInside, editor.Scene.Handles.Hover);
        Assert.Equal(ImGuiMouseCursor.ResizeAll, ImGui.GetMouseCursor());
        Frame(gui, panels, GuiInputProbe.At(inside.X, inside.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Assert.Equal(HandlePart.RectInside, editor.Scene.Handles.Held);
        Frame(gui, panels, GuiInputProbe.At(inside.X + 2f, inside.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(inside.X + 2f, inside.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        editor.Show();
        Assert.Equal(0f, world.ReadTransform(cube)!.Value.TranslationX);
        Assert.Equal(made, editor.History.Count);
        Assert.Equal([cube], editor.Hierarchy.PickedIds);

        // Dragged, the cube moves across the view.
        DragView(gui, panels, inside, inside + new Vector2(40f, 0f), MouseButtons.Left);
        editor.Show();
        Transform moved = world.ReadTransform(cube)!.Value;
        Assert.True(moved.TranslationX > 0.3f, $"{moved.TranslationX}");
        Assert.Equal(0f, moved.TranslationY, 4);
        Assert.Equal((-5f, 1f), (moved.TranslationZ, moved.ScaleX));
        Assert.Equal(made + 1, editor.History.Count);
        Assert.Equal("Undo move Cube", editor.History.UndoName);
        Assert.Equal([cube], editor.Hierarchy.PickedIds);

        // With Ctrl, the inside is a click as anywhere else, which takes the cube away from what is picked.
        Vector2 now = inside + new Vector2(40f, 0f);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(now.X, now.Y), GuiInputProbe.Shortcut), [new KeyEvent(GuiInputProbe.Shortcut, true)]);
        Assert.Equal(HandlePart.RectInside, editor.Scene.Handles.Hover);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(now.X, now.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), GuiInputProbe.Shortcut), []);
        Assert.False(editor.Scene.Handles.Dragging);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(now.X, now.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), GuiInputProbe.Shortcut), []);
        Frame(gui, panels, GuiInputProbe.At(now.X, now.Y), [new KeyEvent(GuiInputProbe.Shortcut, false)]);
        Settle(gui, panels);
        editor.Show();
        Assert.Empty(editor.Hierarchy.PickedIds);
    }

    /// <summary>
    /// A point light picked has dots on its reach; one dragged out changes its reach as the
    /// frames go, as one entry to undo, and picks nothing; and Escape while it is held puts it back
    /// and leaves nothing to undo.
    /// </summary>
    [Fact]
    public void APointLightsDotIsDraggedToChangeItsReach()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        ulong light = Made(editor, NewEntity.PointLight);
        world.WriteTransform(light, Transform.Identity with { TranslationZ = -5f });
        ComponentLayout bulb = world.LayoutOf("PointLight");
        world.WriteComponent(light, bulb.Id, bulb["range"].Offset, BitConverter.GetBytes(2f));
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);
        int made = editor.History.Count;

        var overlay = new WorldOverlay(world);
        var panels = new Panels(editor) { Overlay = overlay };
        Settle(gui, panels);
        Assert.True(panels.DotsDrawn >= 4, $"{panels.DotsDrawn} dots");

        (_, Vector2 corner, Vector2 size) = View(panels);
        Vector2 dot = corner + SceneLens.ToScreen(editor.Scene.Camera, new Vector3(2f, 0f, -5f), size)!.Value;
        double Reach() => overlay.Field(light, "PointLight", "range")!.Value.Value.Number;

        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y));
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y));
        Assert.Equal(ShapeDotKind.Reach, editor.Scene.Shapes.Hover?.Kind);

        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (int step = 1; step <= 4; step++)
        {
            Frame(gui, panels, GuiInputProbe.At(dot.X + (step * 10f), dot.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Frame(gui, panels, GuiInputProbe.At(dot.X + 40f, dot.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        editor.Show();

        double reached = Reach();
        Assert.True(reached > 2.3, $"{reached}");
        Assert.Equal(made + 1, editor.History.Count);
        Assert.Equal("Undo PointLight.range", editor.History.UndoName);
        Assert.Equal([light], editor.Hierarchy.PickedIds);

        // Again, out from where it is now, and Escape while it is held.
        Vector2 now = corner + SceneLens.ToScreen(editor.Scene.Camera, new Vector3((float)reached, 0f, -5f), size)!.Value;
        Frame(gui, panels, GuiInputProbe.At(now.X, now.Y));
        Frame(gui, panels, GuiInputProbe.At(now.X, now.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(now.X + 30f, now.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Assert.True(Reach() > reached);
        Frame(gui, panels, GuiInputProbe.At(now.X + 30f, now.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, true)]);
        Frame(gui, panels, GuiInputProbe.At(now.X + 40f, now.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, false)]);
        Frame(gui, panels, GuiInputProbe.At(now.X + 40f, now.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);

        Assert.Equal(reached, Reach());
        Assert.Equal(made + 1, editor.History.Count);
        Assert.Equal([light], editor.Hierarchy.PickedIds);
    }

    /// <summary>
    /// A dot pressed and let go where it was taken changes nothing and leaves nothing to undo, a point
    /// light's reach or a spot light's angle; nor does one let go of with Escape before it has moved.
    /// </summary>
    [Fact]
    public void ADotPressedAndLetGoChangesNothing()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, ulong bulb, WorldOverlay overlay, Panels panels) = Lit(world, gui, NewEntity.PointLight, new Immediately(world), Quaternion.Identity);
        int made = editor.History.Count;

        Vector2 dot = DotAt(editor, panels, overlay, bulb, ShapeDotKind.Reach);
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y));
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y));
        Assert.Equal(ShapeDotKind.Reach, editor.Scene.Shapes.Hover?.Kind);
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Assert.True(editor.Scene.Shapes.Dragging);
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Equal((made, 2.0), (editor.History.Count, overlay.Field(bulb, "PointLight", "range")!.Value.Value));

        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y));
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Assert.True(editor.Scene.Shapes.Dragging);
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, true)]);
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, false)]);
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.False(editor.Scene.Shapes.Dragging);
        Assert.Equal(made, editor.History.Count);
    }

    /// <summary>So too a dot round a spot light's circle, which writes its two angles.</summary>
    [Fact]
    public void ASpotLightsDotPressedAndLetGoChangesNothing()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        // Wide, so the dots round its circle are past the ends of the arrows along its own axes.
        (EditorViewModel editor, ulong spot, WorldOverlay overlay, Panels panels) =
            Lit(world, gui, NewEntity.SpotLight, new Immediately(world), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4f));
        int made = editor.History.Count;
        Vector2 rim = DotAt(editor, panels, overlay, spot, ShapeDotKind.Angle);

        Frame(gui, panels, GuiInputProbe.At(rim.X, rim.Y));
        Frame(gui, panels, GuiInputProbe.At(rim.X, rim.Y));
        Assert.Equal(ShapeDotKind.Angle, editor.Scene.Shapes.Hover?.Kind);
        Frame(gui, panels, GuiInputProbe.At(rim.X, rim.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Assert.True(editor.Scene.Shapes.Dragging);
        Frame(gui, panels, GuiInputProbe.At(rim.X, rim.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Equal(made, editor.History.Count);
        Assert.Equal(1.0, overlay.Field(spot, "SpotLight", "outer_angle")!.Value.Value.Number, 6);
    }

    /// <summary>A dot under a part of the handle is left to the handle.</summary>
    [Fact]
    public void ADotUnderTheHandleIsLeftToIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, ulong bulb, WorldOverlay overlay, Panels panels) = Lit(world, gui, NewEntity.PointLight, new Immediately(world), Quaternion.Identity);

        // Half a handle out, the reach's dot to the right is on the X arrow.
        (_, _, Vector2 size) = View(panels);
        float half = SceneLens.Across(editor.Scene.Camera, new Vector3(0f, 0f, -5f), size, SceneGizmos.HandlePixels) / 2f;
        ComponentLayout layout = world.LayoutOf("PointLight");
        world.WriteComponent(bulb, layout.Id, layout["range"].Offset, BitConverter.GetBytes(half));
        world.RunBevyFrame();
        Settle(gui, panels);

        Vector2 dot = DotAt(editor, panels, overlay, bulb, ShapeDotKind.Reach);
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y));
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y));
        Assert.Equal(HandlePart.X, editor.Scene.Handles.Hover);
        Assert.Null(editor.Scene.Shapes.Hover);
    }

    /// <summary>
    /// A light's dot inside the Rect tool's rectangle is the dot's: picked with a cube larger than its
    /// reach, the light has its reach dragged out, and the cube is left where it is.
    /// </summary>
    [Fact]
    public void ADotInsideTheRectangleIsTakenBeforeIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, ulong bulb, WorldOverlay overlay, Panels panels) = Lit(world, gui, NewEntity.PointLight, new Immediately(world), Quaternion.Identity);
        ulong cube = Made(editor);
        world.WriteTransform(cube, Transform.Identity with { TranslationZ = -5f, ScaleX = 6f, ScaleY = 6f, ScaleZ = 6f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == cube));
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == bulb), toggle: true);
        editor.Show();
        Press(gui, panels, Key.T);
        Settle(gui, panels);

        Vector2 dot = DotAt(editor, panels, overlay, bulb, ShapeDotKind.Reach);
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y));
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y));
        Assert.Equal(HandlePart.RectInside, editor.Scene.Handles.Hover);
        Assert.Equal(ShapeDotKind.Reach, editor.Scene.Shapes.Hover?.Kind);
        Assert.NotEqual(ImGuiMouseCursor.ResizeAll, ImGui.GetMouseCursor());

        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Assert.False(editor.Scene.Handles.Dragging);
        for (int step = 1; step <= 4; step++)
        {
            Frame(gui, panels, GuiInputProbe.At(dot.X + (step * 10f), dot.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Frame(gui, panels, GuiInputProbe.At(dot.X + 40f, dot.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        editor.Show();

        Assert.True(overlay.Field(bulb, "PointLight", "range")!.Value.Value.Number > 2.3);
        Assert.Equal((0f, 6f), (world.ReadTransform(cube)!.Value.TranslationX, world.ReadTransform(cube)!.Value.ScaleX));
        Assert.Equal([cube, bulb], editor.Hierarchy.PickedIds);
    }

    /// <summary>
    /// A dot held is drawn yellow; and its light's shape is drawn where the dot has taken it, though
    /// the world has not yet done what was posted to it.
    /// </summary>
    [Fact]
    public void ADotHeldIsYellowAndItsShapeGoesWithIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var later = new Later(world);
        (EditorViewModel editor, ulong bulb, WorldOverlay overlay, Panels panels) = Lit(world, gui, NewEntity.PointLight, later, Quaternion.Identity);
        (_, Vector2 corner, Vector2 size) = View(panels);

        Vector2 dot = DotAt(editor, panels, overlay, bulb, ShapeDotKind.Reach);
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y));
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        later.Holding = true;
        for (int step = 1; step <= 4; step++)
        {
            Frame(gui, panels, GuiInputProbe.At(dot.X + (step * 10f), dot.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Assert.Equal(2.0, overlay.Field(bulb, "PointLight", "range")!.Value.Value);
        float reach = editor.Scene.Shapes.Shaped(Assert.Single(overlay.Markers())).Range;
        Assert.True(reach > 2.3f, $"{reach}");

        Vector2 held = corner + SceneLens.ToScreen(editor.Scene.Camera, new Vector3(reach, 0f, -5f), size)!.Value;
        Vector2 near = new(6f, 6f);
        Assert.True(PaintedIn(ImGui.ColorConvertFloat4ToU32(SceneHandles.SelectedColor), (held - near, held + near)) >= 4, "the dot held is not yellow");

        Vector2 edge = new(12f, 12f);
        Assert.True(PaintedIn(ImGui.ColorConvertFloat4ToU32(SceneGizmos.LightColor), (held - edge, held + edge)) >= 2, "the reach is not drawn where the dot is");

        later.Holding = false;
        later.Run();
        Frame(gui, panels, GuiInputProbe.At(dot.X + 40f, dot.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Equal(reach, (float)overlay.Field(bulb, "PointLight", "range")!.Value.Value, 4);
    }
}
