using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Scene panel's camera: orbited, panned, zoomed, moved by the keys, orthographic, 2D, the
/// grid, lights and bones buttons, the orientation gizmo, framing, flying and its speed, and
/// letting go of it.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>One frame with the pointer somewhere, keys going down or coming up, and the mouse's raw motion.</summary>
    private static void Frame(GuiRuntime gui, Panels panels, in InputState input, KeyEvent[] keys, Vector2 motion = default)
    {
        gui.BeginFrame(1f / 60f, Width, Height, input, default, keys);
        panels.Draw(false, motion);
        gui.EndFrame();
    }

    /// <summary>The middle of the Scene panel's view, and the view's corner and size.</summary>
    private static (Vector2 Middle, Vector2 Corner, Vector2 Size) View(Panels panels)
    {
        (_, float x, float y, float width, float height) = Assert.IsType<(uint, float, float, float, float)>(panels.Scene);
        return (new Vector2(x + (width / 2f), y + (height / 2f)), new Vector2(x, y), new Vector2(width, height));
    }

    /// <summary>
    /// The right button held down with the pointer at a point, from the frame it went down if
    /// <paramref name="pressed"/>, and keys held with it: a key the engine does not say is held
    /// the interface lets go of.
    /// </summary>
    private static InputState Holding(Vector2 at, bool pressed = false, params Key[] keys) =>
        GuiInputProbe.Held(
            GuiInputProbe.At(at.X, at.Y, MouseButtons.Right, pressed ? MouseButtons.Right : MouseButtons.None, MouseButtons.None),
            keys);

    /// <summary>The right button pressed in the middle of the view, which is where flying starts.</summary>
    private static Vector2 StartFlying(GuiRuntime gui, Panels panels)
    {
        Vector2 middle = View(panels).Middle;

        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y));
        Frame(gui, panels, Holding(middle, pressed: true), []);
        return middle;
    }

    /// <summary>Where the camera looks.</summary>
    private static Vector3 Looking(FlyCamera camera) => Vector3.Transform(-Vector3.UnitZ, camera.Rotation);

    /// <summary>
    /// A drag in the Scene panel's view with <paramref name="button"/>, from one point to another a
    /// few pixels a frame, <paramref name="held"/> pressed before it and let go of after.
    /// </summary>
    private static void DragView(GuiRuntime gui, Panels panels, Vector2 from, Vector2 to, MouseButtons button, params Key[] held)
    {
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(from.X, from.Y), held), [.. held.Select(key => new KeyEvent(key, true))]);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(from.X, from.Y, button, button, MouseButtons.None), held), []);

        const int Steps = 6;
        for (int step = 1; step <= Steps; step++)
        {
            Vector2 at = Vector2.Lerp(from, to, step / (float)Steps);
            Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(at.X, at.Y, button, MouseButtons.None, MouseButtons.None), held), []);
        }

        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(to.X, to.Y, MouseButtons.None, MouseButtons.None, button), held), []);
        Frame(gui, panels, GuiInputProbe.At(to.X, to.Y), [.. held.Select(key => new KeyEvent(key, false))]);
        Settle(gui, panels);
    }

    /// <summary>
    /// The mouse moves the Scene panel's camera about its pivot: the wheel rolled forward over the
    /// view zooms in, the middle button dragged pans, Alt and the left button dragged orbit,
    /// picking nothing, and Alt and the right button dragged zoom, without flying.
    /// </summary>
    [Fact]
    public void TheMouseOrbitsPansAndZoomsTheSceneCamera()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        editor.Hierarchy.Deselect();
        var panels = new Panels(editor);
        Settle(gui, panels);

        FlyCamera camera = editor.Scene.Camera;
        camera.LookAt(new Vector3(0f, 0f, -5f), Quaternion.Identity, 4f, instant: true);
        Vector2 middle = View(panels).Middle;

        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y));
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(middle.X, middle.Y), 2f));
        Settle(gui, panels);
        Assert.InRange(camera.Size, 3.5f, 3.9f);
        Assert.True(Vector3.Distance(new Vector3(0f, 0f, -5f), camera.Pivot) < 1e-3f, $"the pivot moved to {camera.Pivot}");

        DragView(gui, panels, middle, middle + new Vector2(60f, 0f), MouseButtons.Middle);
        Assert.True(camera.Pivot.X < -0.1f, $"a pan right left the pivot at {camera.Pivot}");
        Assert.Equal(Quaternion.Identity, camera.Rotation);

        Vector3 pivot = camera.Pivot;
        DragView(gui, panels, middle, middle + new Vector2(60f, 0f), MouseButtons.Left, Key.AltLeft);
        Assert.True(Looking(camera).X > 0.05f, $"an orbit right looks along {Looking(camera)}");
        Assert.True(Vector3.Distance(pivot, camera.Pivot) < 1e-3f, $"the pivot moved to {camera.Pivot}");
        Assert.Empty(editor.Hierarchy.PickedIds);

        float size = camera.Size;
        DragView(gui, panels, middle, middle + new Vector2(0f, 40f), MouseButtons.Right, Key.AltLeft);
        Assert.True(camera.Size < size, $"a zoom drag down left the size at {camera.Size}");
        Assert.False(camera.Flying);
        Assert.True(Vector3.Distance(pivot, camera.Pivot) < 1e-3f, $"the pivot moved to {camera.Pivot}");
    }

    /// <summary>
    /// The arrow keys move the Scene panel's camera while the panel has the keyboard, forward on
    /// Up, as W does flying; while the hierarchy has it, they move what is picked there instead.
    /// </summary>
    [Fact]
    public void TheArrowKeysMoveTheSceneCameraWhileThePanelHasTheKeyboard()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        editor.Hierarchy.Deselect();
        var panels = new Panels(editor);
        Settle(gui, panels);

        FlyCamera camera = editor.Scene.Camera;
        camera.LookAt(Vector3.Zero, Quaternion.Identity, 4f, instant: true);
        Vector2 middle = View(panels).Middle;
        Click(gui, panels, middle);

        Vector3 from = camera.Position;
        HoldArrowUp(gui, panels, middle);
        Assert.True(camera.Position.Z < from.Z - 1f, $"Up moved the camera from {from} to {camera.Position}");
        Assert.True(Math.Abs(camera.Position.X - from.X) < 1e-3f, $"Up moved the camera sideways to {camera.Position}");

        const ulong first = 2;
        Click(gui, panels, Middle(panels, first));
        from = camera.Position;
        HoldArrowUp(gui, panels, Middle(panels, first));
        Assert.Equal(from, camera.Position);

        static void HoldArrowUp(GuiRuntime gui, Panels panels, Vector2 at)
        {
            Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(at.X, at.Y), Key.ArrowUp), [new KeyEvent(Key.ArrowUp, true)]);
            for (int frame = 0; frame < 30; frame++)
            {
                Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(at.X, at.Y), Key.ArrowUp), []);
            }

            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y), [new KeyEvent(Key.ArrowUp, false)]);
            Settle(gui, panels);
        }
    }

    /// <summary>
    /// The keypad's 5 switches the Scene panel's camera to orthographic, eased over half a second,
    /// and back; orthographic, the right button dragged orbits it round its pivot rather than flying
    /// it, and the up arrow moves it up.
    /// </summary>
    [Fact]
    public void TheKeypadsFiveSwitchesTheSceneCameraToOrthographic()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        editor.Hierarchy.Deselect();
        var panels = new Panels(editor);
        Settle(gui, panels);

        FlyCamera camera = editor.Scene.Camera;
        camera.LookAt(new Vector3(0f, 0f, -5f), Quaternion.Identity, 4f, instant: true);

        Press(gui, panels, Key.Numpad5);
        Assert.True(camera.Orthographic);
        for (int frame = 0; frame < 40; frame++)
        {
            Frame(gui, panels, default);
        }

        Assert.True(camera.Flat, "not drawn orthographic after half a second");

        Vector2 middle = View(panels).Middle;
        DragView(gui, panels, middle, middle + new Vector2(60f, 0f), MouseButtons.Right);
        Assert.True(Looking(camera).X > 0.05f, $"the right button looks along {Looking(camera)}");
        Assert.False(camera.Flying);
        Assert.True(Vector3.Distance(new Vector3(0f, 0f, -5f), camera.Pivot) < 1e-3f, $"the pivot moved to {camera.Pivot}");

        camera.LookAt(new Vector3(0f, 0f, -5f), Quaternion.Identity, 4f, instant: true);
        Click(gui, panels, middle);
        Vector3 from = camera.Position;
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(middle.X, middle.Y), Key.ArrowUp), [new KeyEvent(Key.ArrowUp, true)]);
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(middle.X, middle.Y), Key.ArrowUp), []);
        }

        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y), [new KeyEvent(Key.ArrowUp, false)]);
        Assert.True(camera.Position.Y > from.Y + 1f, $"up moved the camera from {from} to {camera.Position}");
        Assert.True(Math.Abs(camera.Position.Z - from.Z) < 1e-3f, $"up moved the camera along Z to {camera.Position}");

        Press(gui, panels, Key.Numpad5);
        Assert.False(camera.Orthographic);
    }

    /// <summary>
    /// Going orthographic, the Scene panel's camera focuses on what the middle of its view shows: a
    /// cube forty units ahead, far past where the pivot was, keeps its size as the perspective goes,
    /// the pivot at its near face.
    /// </summary>
    [Fact]
    public void GoingOrthographicFocusesOnWhatTheViewShows()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        ulong cube = Made(editor);
        world.WriteTransform(cube, Transform.Identity with { TranslationZ = -40f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Deselect();

        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, panels);
        FlyCamera camera = editor.Scene.Camera;
        camera.LookAt(new Vector3(0f, 0f, -10f), Quaternion.Identity, 4f, instant: true);
        Settle(gui, panels);

        Press(gui, panels, Key.Numpad5);
        Assert.True(camera.Orthographic);
        Assert.True(Math.Abs(camera.TargetPivot.Z - -39.5f) < 1e-2f, $"focused on {camera.TargetPivot}, not the cube's near face");

        // Framed with F, flown back and to one side, the cube small and beside the middle: found
        // all the same, where the pivot F left would be far too near.
        Press(gui, panels, Key.Numpad5);
        for (int frame = 0; frame < 40; frame++)
        {
            Frame(gui, panels, default);
        }

        editor.Hierarchy.PickInScene([cube]);
        Press(gui, panels, Key.F);
        for (int frame = 0; frame < 40; frame++)
        {
            Frame(gui, panels, default);
        }

        float framed = camera.Size;
        camera.Begin();
        camera.Key(FlyAxis.Backward, true);
        camera.Fly(1.2f, false);
        camera.Key(FlyAxis.Backward, false);
        camera.Key(FlyAxis.Right, true);
        camera.Fly(0.15f, false);
        camera.End();
        (Vector3 origin, Vector3 direction) = SceneLens.Ray(camera, View(panels).Size / 2f, View(panels).Size);
        Assert.Null(new WorldOverlay(world).Nearest(origin, direction));
        Settle(gui, panels);
        float depth = Vector3.Dot(new Vector3(0f, 0f, -39.5f) - camera.Position, camera.Forward);

        Press(gui, panels, Key.Numpad5);
        Assert.True(camera.Orthographic);
        Assert.True(Math.Abs(camera.TargetSize - (depth * MathF.Sin(SceneLens.FieldOfView / 2f))) < 0.05f, $"sized {camera.TargetSize} where F left {framed}, not as the cube is seen");
    }

    /// <summary>
    /// The 2D button in the Scene panel's row, after Local and before how it draws, takes its
    /// camera into its 2D view, looking along -Z, orthographic, the gizmo hidden - a right-click
    /// where it was opens no menu - the right button panning and the wheel zooming toward the
    /// pointer; 2 brings it back out and in again; and the layout keeps it, a new editor opening
    /// in it.
    /// </summary>
    [Fact]
    public void TheTwoDButtonTakesTheSceneIntoItsTwoDView()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            EditorViewModel editor = Editor();
            editor.Hierarchy.Deselect();
            var panels = new Panels(editor) { Overlay = new Sketched([]) };
            FlyCamera camera = editor.Scene.Camera;

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, panels))
            {
                Settle(gui, panels);
                camera.LookAt(Vector3.Zero, Quaternion.CreateFromYawPitchRoll(0.6f, -0.5f, 0f), 4f, instant: true);
                Settle(gui, panels);

                (Vector2 min, Vector2 max) = panels.ToolButtons["2D"];
                Assert.True(min.X > panels.ToolButtons["Space"].Max.X, "2D is not after Local");
                Assert.True(max.X < panels.ToolButtons["Wireframe"].Min.X, "2D is not before how it draws");
                Click(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
                for (int frame = 0; frame < 40; frame++)
                {
                    Frame(gui, panels, default);
                }

                Assert.True(camera.TwoD);
                Assert.True(camera.Flat);
                Assert.True(Vector3.Distance(-Vector3.UnitZ, Looking(camera)) < 1e-3f, $"2D looks along {Looking(camera)}");

                (Vector2 middle, Vector2 corner, Vector2 size) = View(panels);
                RightClick(gui, panels, corner + SceneOrientation.Corner(size) + new Vector2(SceneOrientation.Size / 2f));
                Assert.Empty(panels.OrientationItems);

                Vector3 pivot = camera.Pivot;
                DragView(gui, panels, middle, middle + new Vector2(60f, 0f), MouseButtons.Right);
                Assert.True(camera.Pivot.X < pivot.X - 0.1f, $"the right button did not pan: {camera.Pivot}");
                Assert.True(Vector3.Distance(-Vector3.UnitZ, Looking(camera)) < 1e-3f, $"the right button turned it to {Looking(camera)}");
                Assert.False(camera.Flying);

                pivot = camera.Pivot;
                DragView(gui, panels, middle, middle + new Vector2(0f, 40f), MouseButtons.Left, Key.AltLeft);
                Assert.True(camera.Pivot.Y > pivot.Y + 0.1f, $"Alt and the left button did not pan: {camera.Pivot}");
                Assert.True(Vector3.Distance(-Vector3.UnitZ, Looking(camera)) < 1e-3f, $"Alt and the left button turned it to {Looking(camera)}");

                pivot = camera.Pivot;
                Vector2 aside = middle + new Vector2(size.X / 4f, 0f);
                Frame(gui, panels, GuiInputProbe.At(aside.X, aside.Y));
                Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(aside.X, aside.Y), 2f));
                Settle(gui, panels);
                Assert.True(camera.Pivot.X > pivot.X + 0.01f, $"the wheel did not zoom toward the pointer: {camera.Pivot}");

                Press(gui, panels, Key.Digit2);
                Assert.False(camera.TwoD);
                Press(gui, panels, Key.Digit2);
                Assert.True(camera.TwoD);
            }

            Assert.Contains("Scene2D", File.ReadAllLines(file));

            EditorViewModel after = Editor();
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, new Panels(after)))
            {
                Assert.True(after.Scene.Camera.TwoD);
                Assert.True(after.Scene.Camera.Flat);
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
    /// The Grid button, after the magnet's arrow at the left of the row, has the world draw its grid while it is on,
    /// which it is to begin with, and none once it is switched off; kept with the layout while it is
    /// off.
    /// </summary>
    [Fact]
    public void TheGridButtonSwitchesTheWorldsGrid()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            EditorViewModel editor = Editor();
            var overlay = new Boned([]);
            var panels = new Panels(editor) { Overlay = overlay };

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, panels))
            {
                Settle(gui, panels);
                Assert.Equal((true, false), overlay.Gridded);
                Assert.True(panels.ToolButtons["Grid"].Min.X > panels.ToolButtons["SnapSteps"].Max.X && panels.ToolButtons["Grid"].Max.X < panels.ToolButtons["Sky"].Min.X, "after the magnet's arrow, at the left");

                Click(gui, panels, Center(panels.ToolButtons["Grid"]));
                Settle(gui, panels);
                Assert.False(editor.Scene.Grid);
                Assert.Equal((false, false), overlay.Gridded);
            }

            Assert.Contains("SceneNoGrid", File.ReadAllLines(file));

            EditorViewModel after = Editor();
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, new Panels(after)))
            {
                Assert.False(after.Scene.Grid);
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
    /// The Lighting button, the lightbulb in the row before the grid, has the Scene panel lit by the
    /// scene's own lights while it is on, which it is to begin with, and by the editor's once it is
    /// switched off; kept with the layout while it is off.
    /// </summary>
    [Fact]
    public void TheLightingButtonSwitchesTheScenePanelsLights()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            EditorViewModel editor = Editor();
            var overlay = new Boned([]);
            var panels = new Panels(editor) { Overlay = overlay };

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, panels))
            {
                Settle(gui, panels);
                Assert.True(overlay.Lit);
                Assert.True(panels.ToolButtons["Lighting"].Max.X <= panels.ToolButtons["Gizmos"].Min.X, "before the gizmos");
                Assert.Equal(Icons.Lightbulb, panels.IconButtons["Lighting"].Icon);

                Click(gui, panels, Center(panels.ToolButtons["Lighting"]));
                Settle(gui, panels);
                Assert.False(editor.Scene.Lighting);
                Assert.False(overlay.Lit);
            }

            Assert.Contains("SceneNoLighting", File.ReadAllLines(file));

            EditorViewModel after = Editor();
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, new Panels(after)))
            {
                Assert.False(after.Scene.Lighting);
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

    /// <summary>The Gizmos button's off is kept with the layout, a switch of its own.</summary>
    [Fact]
    public void TheGizmosSwitchIsKeptWithTheLayout()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            EditorViewModel editor = Editor();
            var panels = new Panels(editor) { Overlay = new Boned([]) };

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, panels))
            {
                Settle(gui, panels);
                Assert.True(editor.Scene.Gizmos);
                Click(gui, panels, Center(panels.ToolButtons["Gizmos"]));
                Settle(gui, panels);
                Assert.False(editor.Scene.Gizmos);
            }

            Assert.Contains("SceneNoGizmos", File.ReadAllLines(file));

            EditorViewModel after = Editor();
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, new Panels(after)))
            {
                Assert.False(after.Scene.Gizmos);
                Assert.True(after.Scene.Grid, "the grid's switch is its own");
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
    /// The Sky button, the cloud and sun before the Lighting, has the Scene panel draw the game's sky
    /// while it is on, which it is to begin with, and its clear color once it is switched off; kept
    /// with the layout while it is off.
    /// </summary>
    [Fact]
    public void TheSkyButtonSwitchesTheGamesSkyInTheScenePanel()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            EditorViewModel editor = Editor();
            var overlay = new Boned([]);
            var panels = new Panels(editor) { Overlay = overlay };

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, panels))
            {
                Settle(gui, panels);
                Assert.True(overlay.Skied);
                Assert.True(panels.ToolButtons["Sky"].Max.X <= panels.ToolButtons["Lighting"].Min.X, "before the lighting");
                Assert.Equal(Icons.CloudSun, panels.IconButtons["Sky"].Icon);

                Click(gui, panels, Center(panels.ToolButtons["Sky"]));
                Settle(gui, panels);
                Assert.False(editor.Scene.Sky);
                Assert.False(overlay.Skied);
            }

            Assert.Contains("SceneNoSky", File.ReadAllLines(file));

            EditorViewModel after = Editor();
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, new Panels(after)))
            {
                Assert.False(after.Scene.Sky);
                Assert.True(after.Scene.Lighting, "the lighting's switch is its own");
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
    /// The Bones button, in the row just before 2D, draws every skin's bones over the scene while it
    /// is on: a bone of twelve lines and a dot at each joint, and nothing while it is off. A bone
    /// under the pointer is lit, and a click on it picks the joint it starts from, whose bone and
    /// dot are then orange; a click on the dot of a joint no bone starts from picks that one; and a
    /// light's icon drawn over a bone is under the pointer before it. Kept with the layout.
    /// </summary>
    [Fact]
    public void TheBonesButtonDrawsTheSkinsBonesAndAClickOnOnePicksItsJoint()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            EditorViewModel editor = Editor();
            editor.Hierarchy.Deselect();
            var panels = new Panels(editor)
            {
                Overlay = new Boned(
                [
                    new SceneBone { Entity = 2, Position = Vector3.Zero, Rotation = Quaternion.Identity },
                    new SceneBone { Entity = 3, Parent = 2, Position = new Vector3(0f, 2f, 0f), Rotation = Quaternion.Identity },
                ],
                [new SceneMarker { Entity = 4, Kind = MarkerKind.PointLight, Position = new Vector3(0f, 1.5f, 0f), Rotation = Quaternion.Identity }]),
            };
            FlyCamera camera = editor.Scene.Camera;

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, panels))
            {
                camera.Place(new Vector3(0f, 1f, 6f), Quaternion.Identity);
                Settle(gui, panels);
                Assert.Equal(0, panels.BonesDrawn.Lines);
                Assert.Empty(panels.BonesDrawn.Dots);

                (Vector2 min, Vector2 max) = panels.ToolButtons["Bones"];
                Assert.True(min.X > panels.ToolButtons["Space"].Max.X, "Bones is not after Local");
                Assert.True(max.X <= panels.ToolButtons["2D"].Min.X, "Bones is not before 2D");
                Assert.True(panels.ToolButtons["2D"].Min.X - max.X < 4f, "Bones is not beside 2D");
                Assert.Equal(min.Y, panels.ToolButtons["2D"].Min.Y);
                Assert.Equal(Icons.Bone, panels.IconButtons["Bones"].Icon);

                Click(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
                Settle(gui, panels);
                Assert.True(editor.Scene.Bones);
                Assert.Equal(12, panels.BonesDrawn.Lines);
                Assert.Equal([2UL, 3UL], panels.BonesDrawn.Dots.Select(dot => dot.Joint));
                Assert.All(panels.BonesDrawn.Dots, dot => Assert.Equal(SceneBones.BoneColor, dot.Color));

                (_, Vector2 corner, Vector2 size) = View(panels);
                Vector2 middle = corner + SceneLens.ToScreen(camera, new Vector3(0f, 1f, 0f), size)!.Value;
                Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y));
                Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y));
                Assert.Equal(2UL, panels.BoneHover);
                Assert.Equal(SceneBones.HoverColor, panels.BonesDrawn.Dots[0].Color);

                Click(gui, panels, middle);
                Assert.Equal([2UL], editor.Hierarchy.PickedIds);
                Assert.Equal(SceneGizmos.PickedOutline, panels.BonesDrawn.Dots[0].Color);
                Assert.Equal(SceneBones.BoneColor, panels.BonesDrawn.Dots[1].Color);

                Vector2 tip = corner + SceneLens.ToScreen(camera, new Vector3(0f, 2f, 0f), size)!.Value;
                Click(gui, panels, tip);
                Assert.Equal([3UL], editor.Hierarchy.PickedIds);

                Vector2 aside = corner + SceneLens.ToScreen(camera, new Vector3(1f, 1f, 0f), size)!.Value;
                Frame(gui, panels, GuiInputProbe.At(aside.X, aside.Y));
                Frame(gui, panels, GuiInputProbe.At(aside.X, aside.Y));
                Assert.Equal(0UL, panels.BoneHover);

                Vector2 icon = corner + SceneLens.ToScreen(camera, new Vector3(0f, 1.5f, 0f), size)!.Value;
                Frame(gui, panels, GuiInputProbe.At(icon.X, icon.Y));
                Frame(gui, panels, GuiInputProbe.At(icon.X, icon.Y));
                Assert.Equal(0UL, panels.BoneHover);
                Click(gui, panels, icon);
                Assert.Equal([3UL], editor.Hierarchy.PickedIds);
            }

            Assert.Contains("SceneBones", File.ReadAllLines(file));

            EditorViewModel after = Editor();
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, new Panels(after)))
            {
                Assert.True(after.Scene.Bones);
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
    /// The orientation gizmo in the Scene panel's top-right corner: its red cone of X drawn there;
    /// a click on its Top cone turns the camera to look down, picking nothing in the scene under it;
    /// a click on the word under it makes it orthographic; a right-click lists the views, and Front
    /// chosen turns it to look from the front; and the lock locks the view's turning, the right
    /// button then panning rather than flying.
    /// </summary>
    [Fact]
    public void TheOrientationGizmoTurnsTheSceneCamera()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        editor.Hierarchy.Deselect();
        var panels = new Panels(editor);
        Settle(gui, panels);

        FlyCamera camera = editor.Scene.Camera;
        camera.LookAt(Vector3.Zero, Quaternion.CreateFromYawPitchRoll(0.6f, -0.5f, 0f), 4f, instant: true);
        SceneOrientation orientation = editor.Scene.Orientation;
        orientation.Settle(camera);
        Settle(gui, panels);

        (Vector2 middle, Vector2 corner, Vector2 size) = View(panels);
        Vector2 gizmo = corner + SceneOrientation.Corner(size);
        OrientationLayout layout = orientation.Lay(camera);
        OrientationCone ConeOf(OrientationPart part) => layout.Behind.Concat(layout.InFront).Single(cone => cone.Part == part);
        Vector2 On(OrientationPart part) => gizmo + (ConeOf(part).Outline.Aggregate(Vector2.Zero, (sum, point) => sum + point) / ConeOf(part).Outline.Length);

        OrientationCone right = ConeOf(OrientationPart.Right);
        uint red = ImGui.ColorConvertFloat4ToU32(right.Color with { W = right.Color.W * right.Shown });
        Assert.True(PaintedIn(red, (gizmo, gizmo + new Vector2(SceneOrientation.Size))) >= 3, "no red cone in the corner");

        Click(gui, panels, On(OrientationPart.Top));
        for (int frame = 0; frame < 40; frame++)
        {
            Frame(gui, panels, default);
        }

        Assert.True(Vector3.Distance(-Vector3.UnitY, Looking(camera)) < 1e-3f, $"the Top cone looks along {Looking(camera)}");
        Assert.False(camera.Orthographic);
        editor.Show();
        Assert.Empty(editor.Hierarchy.PickedIds);

        Click(gui, panels, gizmo + new Vector2(SceneOrientation.Size / 2f, 104f));
        Assert.True(camera.Orthographic, "the word did not switch to orthographic");

        RightClick(gui, panels, gizmo + new Vector2(SceneOrientation.Size / 2f));
        (Vector2 Min, Vector2 Max) front = panels.OrientationItems["Front"];
        Click(gui, panels, (front.Min + front.Max) / 2f);
        for (int frame = 0; frame < 40; frame++)
        {
            Frame(gui, panels, default);
        }

        Assert.True(Vector3.Distance(-Vector3.UnitZ, Looking(camera)) < 1e-3f, $"Front looks along {Looking(camera)}");

        Click(gui, panels, gizmo + new Vector2(SceneOrientation.Size - 16f, 17f));
        Assert.True(camera.RotationLocked, "the lock did not lock the view's turning");
        Press(gui, panels, Key.Numpad5);
        Assert.True(camera.Orthographic, "locked, the keypad's 5 switched the projection");
        Vector3 pivot = camera.Pivot;
        DragView(gui, panels, middle, middle + new Vector2(60f, 0f), MouseButtons.Right);
        Assert.True(Vector3.Distance(-Vector3.UnitZ, Looking(camera)) < 1e-3f, $"locked, the right button turned it to {Looking(camera)}");
        Assert.True(camera.Pivot.X < pivot.X - 0.1f, $"locked, the right button did not pan: {camera.Pivot}");
        Assert.False(camera.Flying);
    }

    /// <summary>
    /// F frames what is picked in the Scene panel, the camera eased to it over half a second: its
    /// pivot to the middle of the cube and its size to the sphere round it. A double-click on a
    /// row of the hierarchy picks it and frames it too.
    /// </summary>
    [Fact]
    public void FAndADoubleClickedRowFrameWhatIsPicked()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        ulong cube = Made(editor);
        world.WriteTransform(cube, Transform.Identity with { TranslationX = 3f, TranslationZ = -6f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        Assert.Equal([cube], editor.Hierarchy.PickedIds);

        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, panels);
        FlyCamera camera = editor.Scene.Camera;
        camera.LookAt(Vector3.Zero, Quaternion.Identity, 4f, instant: true);

        Press(gui, panels, Key.F);
        Assert.True(camera.Moving, "F did not start a move");
        for (int frame = 0; frame < 40; frame++)
        {
            Frame(gui, panels, default);
        }

        Assert.True(Vector3.Distance(new Vector3(3f, 0f, -6f), camera.Pivot) < 1e-2f, $"F framed {camera.Pivot}");
        Assert.InRange(camera.Size, 0.86f, 0.87f);

        editor.Hierarchy.Deselect();
        camera.LookAt(Vector3.Zero, Quaternion.Identity, 4f, instant: true);
        Settle(gui, panels);

        Vector2 row = Middle(panels, cube);
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(row.X, row.Y));
        }

        for (int click = 0; click < 2; click++)
        {
            Frame(gui, panels, GuiInputProbe.At(row.X, row.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
            Frame(gui, panels, GuiInputProbe.At(row.X, row.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        }

        for (int frame = 0; frame < 40; frame++)
        {
            Frame(gui, panels, default);
        }

        editor.Show();
        Assert.Equal([cube], editor.Hierarchy.PickedIds);
        Assert.True(Vector3.Distance(new Vector3(3f, 0f, -6f), camera.Pivot) < 1e-2f, $"the double-click framed {camera.Pivot}");

        // A double-click on the orientation gizmo's cube frames it too.
        camera.LookAt(Vector3.Zero, Quaternion.CreateFromYawPitchRoll(0.6f, -0.5f, 0f), 4f, instant: true);
        Settle(gui, panels);
        (_, Vector2 corner, Vector2 size) = View(panels);
        Vector2 cubeAt = corner + SceneOrientation.Corner(size) + new Vector2(SceneOrientation.Size / 2f);
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(cubeAt.X, cubeAt.Y));
        }

        for (int click = 0; click < 2; click++)
        {
            Frame(gui, panels, GuiInputProbe.At(cubeAt.X, cubeAt.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
            Frame(gui, panels, GuiInputProbe.At(cubeAt.X, cubeAt.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        }

        for (int frame = 0; frame < 40; frame++)
        {
            Frame(gui, panels, default);
        }

        Assert.True(Vector3.Distance(new Vector3(3f, 0f, -6f), camera.Pivot) < 1e-2f, $"the gizmo's cube framed {camera.Pivot}");
    }

    /// <summary>
    /// The Scene panel is its tools in a row along its top, and the scene under them with nothing
    /// over it but the orientation gizmo in its corner: no Frame button, no distance slider, no
    /// Scene menu, and not the tools.
    /// </summary>
    /// <remarks>
    /// The tools say Center or Pivot and Local or Global, none of which has an F, an m, a figure or a
    /// full stop in it, which a Frame button and a distance would.
    /// </remarks>
    [Fact]
    public void TheToolsAreARowAboveTheScene()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);

        (_, Vector2 corner, Vector2 size) = View(panels);

        // The gizmo says Front, with its F; it alone is over the scene.
        Vector2 gizmo = corner + SceneOrientation.Corner(size);
        foreach (char letter in "Fm0123456789.CL")
        {
            Assert.DoesNotContain(
                Places(letter.ToString()),
                place => place.TopLeft.X >= corner.X && place.TopLeft.X < corner.X + size.X &&
                    place.TopLeft.Y >= corner.Y && place.TopLeft.Y < corner.Y + size.Y &&
                    !(place.TopLeft.X >= gizmo.X && place.TopLeft.Y < gizmo.Y + SceneOrientation.Height));
        }

        // The panel's tabs, then the row, then the view: every tool between the Scene tab's letters
        // and the view, left to right in a line, and the view straight under them.
        float tab = Places("S")
            .Where(place => place.TopLeft.X > corner.X && place.TopLeft.X < corner.X + size.X && place.TopLeft.Y < corner.Y)
            .Max(place => place.BottomRight.Y);

        (Vector2 Min, Vector2 Max)[] row = [.. new[] { "Move", "Rotate", "Scale", "Pivot", "Space" }.Select(name => panels.ToolButtons[name])];
        Assert.All(row, button => Assert.InRange(button.Min.Y, tab, corner.Y));
        Assert.All(row, button => Assert.InRange(button.Max.Y, tab, corner.Y));
        Assert.All(row.Zip(row.Skip(1)), pair => Assert.True(pair.Second.Min.X > pair.First.Max.X, $"{pair.First} then {pair.Second}"));
        Assert.Equal(row[0].Min.Y, row[^1].Min.Y);
        Assert.InRange(row[0].Min.X - corner.X, 0f, 12f);
        Assert.InRange(corner.Y - row[0].Max.Y, 0f, 4f);
        Assert.InRange(corner.Y - tab, 0f, ImGui.GetFrameHeight() + row[0].Max.Y - row[0].Min.Y + 4f);

        // The row is the panel's color, as the scene would show through where the panel has none;
        // and a line parts the tools from where the handle is and how it is turned.
        // Across the panel and down to the view, and the line most of the row's height.
        uint panel = ImGui.GetColorU32(ImGuiCol.WindowBg);
        Vector2 top = new(corner.X, row[0].Min.Y - 2f);
        Vector2 end = new(corner.X + size.X, corner.Y);
        Assert.True(PaintedIn(panel, (top, top)) >= 1, "the row's background does not start at its corner");
        Assert.True(PaintedIn(panel, (end, end)) >= 1, "the row's background does not reach across the panel and down to the view");

        // And is not clipped a pixel in from either side, where the view would show as a line.
        Assert.True(
            ClipsIn(panel, (top, end)).Any(clip => clip.X <= corner.X && clip.Z >= corner.X + size.X),
            "the row's background is cut short of the panel's sides");

        uint line = ImGui.GetColorU32(ImGuiCol.Separator);
        float middle = (row[2].Min.Y + row[2].Max.Y) / 2f;
        Assert.True(PaintedIn(line, (new Vector2(row[2].Max.X, row[2].Min.Y), new Vector2(row[3].Min.X, middle - 4f))) >= 1, "no line after the tools, at the top");
        Assert.True(PaintedIn(line, (new Vector2(row[2].Max.X, middle + 4f), new Vector2(row[3].Min.X, row[3].Max.Y))) >= 1, "no line after the tools, at the bottom");
    }

    /// <summary>
    /// The right button held down in the view flies the camera: W moves it forward, faster the
    /// longer it is held, the mouse turns it, and letting go stops it - after which W and the mouse
    /// do nothing. A right button pressed anywhere else does not fly it.
    /// </summary>
    [Fact]
    public void HoldingTheRightButtonInTheViewFliesTheCamera()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        var panels = new Panels(editor);
        FlyCamera camera = editor.Scene.Camera;
        Settle(gui, panels);

        (float left, float right) = InspectorEdges(panels);
        Vector2 inspector = new((left + right) / 2f, Height - 60f);
        Frame(gui, panels, GuiInputProbe.At(inspector.X, inspector.Y));
        Frame(gui, panels, Holding(inspector, pressed: true), []);
        Assert.False(camera.Flying);
        Frame(gui, panels, GuiInputProbe.At(inspector.X, inspector.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Right), []);
        Settle(gui, panels);

        Vector2 middle = StartFlying(gui, panels);
        Assert.True(camera.Flying);

        Frame(gui, panels, Holding(middle, false, Key.W), [new KeyEvent(Key.W, true)]);
        for (int frame = 0; frame < 29; frame++)
        {
            Frame(gui, panels, Holding(middle, false, Key.W), []);
        }

        Assert.InRange(camera.Position.Z, -6f, -4.5f);
        Assert.Equal(0f, camera.Position.X);
        Assert.Equal(0f, camera.Position.Y);
        Assert.True(camera.FlySpeed > FlyCamera.StartingSpeed, $"the move is still at {camera.FlySpeed} meters a second");

        Frame(gui, panels, Holding(middle), [new KeyEvent(Key.W, false)], new Vector2(100f, 0f));
        Assert.True(Looking(camera).X > 0.25f, $"the mouse moved right and the camera looks along {Looking(camera)}");

        Vector3 stopped = camera.Position;
        Frame(gui, panels, Holding(middle), []);
        Assert.Equal(stopped, camera.Position);

        // W with Shift down, for one frame: five times a move's first 9 meters a second.
        Frame(gui, panels, Holding(middle, false, Key.ShiftLeft, Key.W), [new KeyEvent(Key.ShiftLeft, true), new KeyEvent(Key.W, true)]);
        Frame(gui, panels, Holding(middle), [new KeyEvent(Key.W, false), new KeyEvent(Key.ShiftLeft, false)]);
        Assert.InRange(Vector3.Distance(stopped, camera.Position), 0.74f, 0.76f);

        stopped = camera.Position;
        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Right), []);
        Assert.False(camera.Flying);

        Quaternion turned = camera.Rotation;
        InputState holdingW = GuiInputProbe.Held(GuiInputProbe.At(middle.X, middle.Y), Key.W);
        Frame(gui, panels, holdingW, [new KeyEvent(Key.W, true)], new Vector2(100f, 100f));
        for (int frame = 0; frame < 10; frame++)
        {
            Frame(gui, panels, holdingW, []);
        }

        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y), [new KeyEvent(Key.W, false)]);
        Assert.Equal(stopped, camera.Position);
        Assert.Equal(turned, camera.Rotation);
    }

    /// <summary>
    /// The wheel while flying changes the camera's speed and says it over the view: in the middle
    /// across, seven tenths of the way down, for half a second, fading over one. Not flying, the
    /// wheel leaves the speed alone.
    /// </summary>
    [Fact]
    public void TheWheelWhileFlyingChangesTheSpeedAndSaysIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        var panels = new Panels(editor);
        FlyCamera camera = editor.Scene.Camera;
        Settle(gui, panels);

        Vector2 middle = StartFlying(gui, panels);
        Frame(gui, panels, GuiInputProbe.Scrolled(Holding(middle), 1f), []);

        Assert.Equal("1.06x", camera.SpeedText);
        (Vector2 min, Vector2 max, string text, float alpha) = Assert.NotNull(panels.SpeedSaid);
        Assert.Equal("1.06x", text);
        Assert.Equal(1f, alpha);

        (_, Vector2 corner, Vector2 size) = View(panels);
        Assert.InRange((min.X + max.X) / 2f, middle.X - 1f, middle.X + 1f);
        Assert.Equal(MathF.Floor(corner.Y + 20f + ((size.Y - 20f - (max.Y - min.Y)) * 0.7f)), min.Y);
        Assert.Contains(Places("x"), place => place.TopLeft.X >= min.X && place.BottomRight.X <= max.X && place.TopLeft.Y >= min.Y && place.BottomRight.Y <= max.Y);

        for (int frame = 0; frame < 15; frame++)
        {
            Frame(gui, panels, Holding(middle), []);
        }

        Assert.Equal(1f, Assert.NotNull(panels.SpeedSaid).Alpha);

        for (int frame = 0; frame < 30; frame++)
        {
            Frame(gui, panels, Holding(middle), []);
        }

        Assert.InRange(Assert.NotNull(panels.SpeedSaid).Alpha, 0.6f, 0.9f);

        for (int frame = 0; frame < 50; frame++)
        {
            Frame(gui, panels, Holding(middle), []);
        }

        Assert.Null(panels.SpeedSaid);

        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Right), []);
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(middle.X, middle.Y), 1f), []);
        Assert.Equal("1.06x", camera.SpeedText);
        Assert.Null(panels.SpeedSaid);
    }

    /// <summary>
    /// A flying camera holds the wheel: the pointer strayed over the hierarchy, the wheel changes
    /// the camera's speed and does not scroll the hierarchy, which it scrolls when nothing flies.
    /// </summary>
    [Fact]
    public void TheWheelWhileFlyingScrollsNothingElse()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        var panels = new Panels(editor);
        Settle(gui, panels);

        float scene = SceneX(panels);
        Vector2 hierarchy = new(scene / 2f, Height / 3f);
        List<float> Rows() => [.. Places("R").Where(place => place.TopLeft.X < scene).Select(place => place.TopLeft.Y).Order()];

        List<float> before = Rows();
        Frame(gui, panels, GuiInputProbe.At(hierarchy.X, hierarchy.Y));
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(hierarchy.X, hierarchy.Y), -1f), []);
        Settle(gui, panels);
        Assert.NotEqual(before, Rows());

        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(hierarchy.X, hierarchy.Y), 1f), []);
        Settle(gui, panels);
        Assert.Equal(before, Rows());

        StartFlying(gui, panels);
        Frame(gui, panels, Holding(hierarchy), []);
        Frame(gui, panels, Holding(hierarchy), []);
        Frame(gui, panels, GuiInputProbe.Scrolled(Holding(hierarchy), -1f), []);
        Frame(gui, panels, Holding(hierarchy), []);

        Assert.Equal(before, Rows());
        Assert.Equal("0.95x", editor.Scene.Camera.SpeedText);
    }

    /// <summary>
    /// Escape lets go of the camera with the right button still down, and so does the view going
    /// away: the Game panel brought in front of it, W moves nothing.
    /// </summary>
    [Fact]
    public void EscapeOrTheViewGoingAwayLetsGoOfTheCamera()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        var panels = new Panels(editor);
        FlyCamera camera = editor.Scene.Camera;
        Settle(gui, panels);

        Vector2 middle = StartFlying(gui, panels);
        Frame(gui, panels, Holding(middle), [new KeyEvent(Key.Escape, true)]);
        Frame(gui, panels, Holding(middle), [new KeyEvent(Key.Escape, false)]);
        Assert.False(camera.Flying);

        Frame(gui, panels, Holding(middle, false, Key.W), [new KeyEvent(Key.W, true)]);
        Frame(gui, panels, Holding(middle, false, Key.W), []);
        Frame(gui, panels, Holding(middle), [new KeyEvent(Key.W, false)]);
        Assert.Equal(Vector3.Zero, camera.Position);
        Assert.False(camera.Flying);

        Frame(gui, panels, GuiInputProbe.At(middle.X, middle.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Right), []);
        StartFlying(gui, panels);
        Assert.True(camera.Flying);

        // Ctrl+2 brings the Game panel in front of the Scene panel's, with the button still down.
        KeyEvent[] game = [new(GuiInputProbe.Shortcut, true), new(Key.Digit2, true), new(Key.Digit2, false), new(GuiInputProbe.Shortcut, false)];
        Frame(gui, panels, Holding(middle), game);
        for (int frame = 0; frame < 4; frame++)
        {
            Frame(gui, panels, Holding(middle), []);
        }

        Assert.Null(panels.Scene);
        Assert.False(camera.Flying);
    }
}
