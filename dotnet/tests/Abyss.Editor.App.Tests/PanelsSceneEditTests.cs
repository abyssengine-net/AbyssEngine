using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>A slab: how long it is, and where its middle is, edited in the Scene view by a dot at each end.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Slab
{
    /// <summary>How long and high it is.</summary>
    public Vector2 Size;

    /// <summary>Where its middle is.</summary>
    public Vector2 Offset;
}

/// <summary>A pin: one point anywhere in its entity's own units, moved in the Scene view by a handle of its own.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Pin
{
    /// <summary>Where it is.</summary>
    public Vector3 At;
}

/// <summary>A rod: where its end is, which slides along its entity's own X.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Rod
{
    /// <summary>Where its end is.</summary>
    public Vector3 End;
}

public sealed partial class PanelsTests
{
    /// <summary>
    /// A component's point that slides is drawn as a dot, with no handle; dragged, with Ctrl held, it goes
    /// along its line alone and lands on the move step, one entry to undo.
    /// </summary>
    [Fact]
    public void AComponentsPointThatSlidesIsDraggedAlongItsLine()
    {
        using World world = Painting();
        ComponentType<Rod> rod = world.RegisterComponent<Rod>([new ComponentFieldSpec("End", 0, FieldKind.F32, 3)], "Rod");
        using var plugins = new Schedule(world);
        plugins.EditInScene(
            "Edit Rod",
            static (World _, ulong _, in Rod rod, SceneEditHandles handles) => handles.Slide(rod.End, Vector3.UnitX),
            static (World _, ulong _, ref Rod rod, in SceneEdit edit) =>
            {
                if (edit.Kind == SceneEditKind.PointMoved)
                {
                    rod.End = edit.Point;
                }
            });

        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        // Made where the Scene view looks: the origin.
        editor.Scene.Camera.LookAt(Vector3.Zero, Quaternion.Identity, FlyCamera.DefaultSize, instant: true);
        ulong made = Made(editor);
        editor.Select(made);
        world.AddComponent(made, rod.Id);
        world.WriteComponent(made, rod.Id, 0, MemoryMarshal.AsBytes<Rod>([new Rod { End = new Vector3(0.1f, 0.2f, 0f) }]));
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, panels);
        int done = editor.History.Count;
        Rod Now() => MemoryMarshal.Read<Rod>(world.SceneEditBytes(made, rod.Id));

        (_, Vector2 low, Vector2 high) = panels.IconButtons[$"edit-in-scene-{rod.Id.Value}"];
        Click(gui, panels, (low + high) / 2f);
        Settle(gui, panels);
        Assert.Equal((1, 0), (panels.EditDotsDrawn, panels.EditPointStrokes));

        (_, Vector2 corner, Vector2 size) = View(panels);
        Vector2 end = corner + SceneLens.ToScreen(editor.Scene.Camera, new Vector3(0.1f, 0.2f, 0f), size)!.Value;
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y));
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y));
        Assert.True(editor.Scene.Editing.Hover?.Slides);
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(end.X + 50f, end.Y - 40f, MouseButtons.Left, MouseButtons.None, MouseButtons.None), GuiInputProbe.Shortcut), [new KeyEvent(GuiInputProbe.Shortcut, true)]);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(end.X + 90f, end.Y - 40f, MouseButtons.Left, MouseButtons.None, MouseButtons.None), GuiInputProbe.Shortcut), []);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(end.X + 90f, end.Y - 40f, MouseButtons.None, MouseButtons.None, MouseButtons.Left), GuiInputProbe.Shortcut), []);
        Frame(gui, panels, GuiInputProbe.At(end.X + 90f, end.Y - 40f), [new KeyEvent(GuiInputProbe.Shortcut, false)]);
        Settle(gui, panels);

        Rod slid = Now();
        Assert.Equal((0.2f, 0f), (slid.End.Y, slid.End.Z));
        Assert.Equal(SnapSteps.Land(slid.End.X, 0.25f), slid.End.X);
        Assert.True(slid.End.X >= 0.5f, $"{slid.End}");
        Assert.Equal(done + 1, editor.History.Count);
        Assert.Equal("Undo edit Rod", editor.History.UndoName);
    }

    /// <summary>
    /// A component's point, edited in the Scene view, has a Move handle of its own drawn on it, no
    /// tool's; its arrow dragged moves the point along it as one entry to undo, and with Ctrl held it
    /// lands on the move step.
    /// </summary>
    [Fact]
    public void AComponentsPointIsMovedByAHandleOfItsOwn()
    {
        using World world = Painting();
        ComponentType<Pin> pin = world.RegisterComponent<Pin>([new ComponentFieldSpec("At", 0, FieldKind.F32, 3)], "Pin");
        using var plugins = new Schedule(world);
        plugins.EditInScene(
            "Edit Pin",
            static (World _, ulong _, in Pin pin, SceneEditHandles handles) => handles.Point(pin.At),
            static (World _, ulong _, ref Pin pin, in SceneEdit edit) =>
            {
                if (edit.Kind == SceneEditKind.PointMoved)
                {
                    pin.At = edit.Point;
                }
            });

        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        ulong made = Made(editor);
        editor.Select(made);
        world.AddComponent(made, pin.Id);
        world.WriteComponent(made, pin.Id, 0, MemoryMarshal.AsBytes<Pin>([new Pin { At = new Vector3(0.1f, 0f, 0f) }]));
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, panels);
        int done = editor.History.Count;
        Pin Now() => MemoryMarshal.Read<Pin>(world.SceneEditBytes(made, pin.Id));

        (_, Vector2 low, Vector2 high) = panels.IconButtons[$"edit-in-scene-{pin.Id.Value}"];
        Assert.Equal(0, panels.EditPointStrokes);
        Click(gui, panels, (low + high) / 2f);
        Settle(gui, panels);
        Assert.True(editor.Scene.Editing.IsEditing(pin.Id));
        Assert.True(panels.EditPointStrokes > 0, "its handle is drawn");
        Assert.Null(panels.HandleDrawn);

        // Along its X arrow, right of it, dragged a hundred pixels on.
        (_, Vector2 corner, Vector2 size) = View(panels);
        Vector2 arrow = corner + SceneLens.ToScreen(editor.Scene.Camera, new Vector3(0.1f, 0f, 0f), size)!.Value + new Vector2(30f, 0f);
        Frame(gui, panels, GuiInputProbe.At(arrow.X, arrow.Y));
        Frame(gui, panels, GuiInputProbe.At(arrow.X, arrow.Y));
        Assert.Equal(HandlePart.X, editor.Scene.Editing.Hover?.Part);
        Frame(gui, panels, GuiInputProbe.At(arrow.X, arrow.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (int step = 1; step <= 4; step++)
        {
            Frame(gui, panels, GuiInputProbe.At(arrow.X + (step * 25f), arrow.Y + 2f, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Frame(gui, panels, GuiInputProbe.At(arrow.X + 100f, arrow.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Pin moved = Now();
        Assert.True(moved.At.X > 0.5f, $"{moved.At}");
        Assert.Equal((0f, 0f), (moved.At.Y, moved.At.Z));
        Assert.Equal(done + 1, editor.History.Count);
        Assert.Equal("Undo edit Pin", editor.History.UndoName);
        Assert.Equal([made], editor.Hierarchy.PickedIds);
        editor.History.Undo.Execute(null);
        Settle(gui, panels);
        Assert.Equal(new Vector3(0.1f, 0f, 0f), Now().At);

        // Ctrl held once it is taken: on the quarter meters.
        Frame(gui, panels, GuiInputProbe.At(arrow.X, arrow.Y));
        Frame(gui, panels, GuiInputProbe.At(arrow.X, arrow.Y));
        Frame(gui, panels, GuiInputProbe.At(arrow.X, arrow.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(arrow.X + 50f, arrow.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), GuiInputProbe.Shortcut), [new KeyEvent(GuiInputProbe.Shortcut, true)]);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(arrow.X + 63f, arrow.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), GuiInputProbe.Shortcut), []);
        Assert.Equal(SnapSteps.Land(Now().At.X, 0.25f), Now().At.X);
        Assert.True(Now().At.X >= 0.25f, $"{Now().At}");
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(arrow.X + 63f, arrow.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), GuiInputProbe.Shortcut), []);
        Frame(gui, panels, GuiInputProbe.At(arrow.X + 63f, arrow.Y), [new KeyEvent(GuiInputProbe.Shortcut, false)]);
        Settle(gui, panels);
        Assert.Equal(done + 1, editor.History.Count);

        // Its handle turned as the Scene row says.
        Assert.Equal(PivotRotation.Local, editor.Scene.Editing.Space);
        editor.Scene.Handles.ToggleSpace();
        Settle(gui, panels);
        Assert.Equal(PivotRotation.Global, editor.Scene.Editing.Space);
    }

    /// <summary>
    /// A component a plugin edits in the Scene view has its button at the top of its section, a
    /// polygon's dots; on, its dots are drawn on what is picked and no tool's handle is; an end
    /// dragged changes it as the plugin says, as one entry to undo, picking nothing; undone it is as it
    /// was; Escape stops it, and so does something else picked.
    /// </summary>
    [Fact]
    public void AComponentAPluginEditsInTheSceneIsEditedByItsDots()
    {
        using World world = Painting();
        ComponentType<Slab> slab = world.RegisterComponent<Slab>([new ComponentFieldSpec("Size", 0, FieldKind.F32, 2), new ComponentFieldSpec("Offset", 8, FieldKind.F32, 2)], "Slab");
        using var plugins = new Schedule(world);
        plugins.EditInScene(
            "Edit Slab",
            static (World _, ulong _, in Slab slab, SceneEditHandles handles) =>
            {
                handles.Color = new Vector4(0.57f, 0.96f, 0.55f, 1f);
                handles.Deletable = true;
                handles.Dot(slab.Offset + new Vector2(slab.Size.X / 2f, 0f));
                handles.Dot(slab.Offset - new Vector2(slab.Size.X / 2f, 0f));
            },
            static (World _, ulong _, ref Slab slab, in SceneEdit edit) =>
            {
                if (edit.Kind == SceneEditKind.Deleted)
                {
                    slab.Size.X = 0f;
                    return;
                }

                if (edit.Kind != SceneEditKind.Moved)
                {
                    return;
                }

                float far = slab.Offset.X - ((edit.Index == 0 ? 1f : -1f) * slab.Size.X / 2f);
                slab.Size.X = MathF.Abs(edit.At.X - far);
                slab.Offset.X = (edit.At.X + far) / 2f;
            });

        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        // Made where the Scene view looks: the origin.
        editor.Scene.Camera.LookAt(Vector3.Zero, Quaternion.Identity, FlyCamera.DefaultSize, instant: true);
        ulong made = Made(editor);
        ulong other = Made(editor);
        editor.Select(made);
        world.AddComponent(made, slab.Id);
        world.WriteComponent(made, slab.Id, 0, MemoryMarshal.AsBytes<Slab>([new Slab { Size = new Vector2(2f, 1f) }]));
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Scene.Camera.Place(new Vector3(0f, 0f, 5f), Quaternion.Identity);
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, panels);
        int done = editor.History.Count;
        Slab Now() => MemoryMarshal.Read<Slab>(world.SceneEditBytes(made, slab.Id));

        (_, Vector2 corner, Vector2 size) = View(panels);
        Vector2 At(float x) => corner + SceneLens.ToScreen(editor.Scene.Camera, new Vector3(x, 0f, 0f), size)!.Value;
        Vector2 arrow = At(0f) + new Vector2(30f, 0f);
        Frame(gui, panels, GuiInputProbe.At(arrow.X, arrow.Y));
        Frame(gui, panels, GuiInputProbe.At(arrow.X, arrow.Y));
        Assert.Equal(HandlePart.X, editor.Scene.Handles.Hover);

        (string icon, Vector2 low, Vector2 high) = panels.IconButtons[$"edit-in-scene-{slab.Id.Value}"];
        Assert.Equal(Icons.Polygon, icon);
        Assert.Equal(0, panels.EditDotsDrawn);
        Assert.NotNull(panels.HandleDrawn);
        Click(gui, panels, (low + high) / 2f);
        Settle(gui, panels);
        Assert.True(editor.Scene.Editing.IsEditing(slab.Id));
        Assert.Equal(2, panels.EditDotsDrawn);
        Assert.Null(panels.HandleDrawn);

        // The Move tool's arrow is no handle while it is edited.
        Frame(gui, panels, GuiInputProbe.At(arrow.X, arrow.Y));
        Frame(gui, panels, GuiInputProbe.At(arrow.X, arrow.Y));
        Assert.Equal(HandlePart.None, editor.Scene.Handles.Hover);

        // The right end, at x 1, dragged to x 2: the left staying at -1.
        Vector2 end = At(1f);
        Vector2 further = At(2f);
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y));
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y));
        Assert.Equal(new SceneEditSpot(made, false, 0, new Vector2(1f, 0f), false), editor.Scene.Editing.Hover);
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (int step = 1; step <= 4; step++)
        {
            Vector2 on = Vector2.Lerp(end, further, step / 4f);
            Frame(gui, panels, GuiInputProbe.At(on.X, on.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Frame(gui, panels, GuiInputProbe.At(further.X, further.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);

        Slab stretched = Now();
        Assert.InRange(stretched.Size.X, 2.99f, 3.01f);
        Assert.InRange(stretched.Offset.X, 0.49f, 0.51f);
        Assert.Equal(done + 1, editor.History.Count);
        Assert.Equal("Undo edit Slab", editor.History.UndoName);
        Assert.Equal([made], editor.Hierarchy.PickedIds);
        Assert.True(editor.Scene.Editing.IsEditing(slab.Id));

        editor.History.Undo.Execute(null);
        Settle(gui, panels);
        Assert.Equal(new Vector2(2f, 1f), Now().Size);
        int undone = editor.History.Count;

        // Escape while an end is held puts it back, and leaves nothing to undo.
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y));
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(further.X, further.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Assert.True(Now().Size.X > 2.5f, $"{Now().Size}");
        Frame(gui, panels, GuiInputProbe.At(further.X, further.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, true)]);
        Frame(gui, panels, GuiInputProbe.At(further.X, further.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, false)]);
        Frame(gui, panels, GuiInputProbe.At(further.X, further.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Equal(new Vector2(2f, 1f), Now().Size);
        Assert.Equal(undone, editor.History.Count);
        Assert.True(editor.Scene.Editing.IsEditing(slab.Id));

        // Ctrl and a click on an end deletes it, as the plugin says: done at once, one entry.
        Vector2 left = At(-1f);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(left.X, left.Y), GuiInputProbe.Shortcut), [new KeyEvent(GuiInputProbe.Shortcut, true)]);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(left.X, left.Y), GuiInputProbe.Shortcut));
        Assert.True(editor.Scene.Editing.Hover?.Deletes);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(left.X, left.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), GuiInputProbe.Shortcut));
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(left.X, left.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), GuiInputProbe.Shortcut));
        Settle(gui, panels);
        Assert.Equal(0f, Now().Size.X);
        Assert.Equal(undone + 1, editor.History.Count);
        editor.History.Undo.Execute(null);
        Settle(gui, panels);

        // A tool chosen stops it.
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y), [new KeyEvent(Key.W, true)]);
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y), [new KeyEvent(Key.W, false)]);
        Assert.Null(editor.Scene.Editing.Editing);
        (_, low, high) = panels.IconButtons[$"edit-in-scene-{slab.Id.Value}"];
        Click(gui, panels, (low + high) / 2f);
        Assert.True(editor.Scene.Editing.IsEditing(slab.Id));

        // An end pressed and let go where it was changes nothing and leaves nothing to undo, nor does
        // Escape before it has moved; and the Scene view has the keyboard after.
        int still = editor.History.Count;
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y));
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Equal(still, editor.History.Count);
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, true)]);
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, false)]);
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Equal(still, editor.History.Count);
        Assert.Equal(new Vector2(2f, 1f), Now().Size);
        Assert.True(editor.Scene.Editing.IsEditing(slab.Id));

        // Escape in the Scene view stops it; on again, something else picked stops it too.
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y), [new KeyEvent(Key.Escape, true)]);
        Frame(gui, panels, GuiInputProbe.At(end.X, end.Y), [new KeyEvent(Key.Escape, false)]);
        Settle(gui, panels);
        Assert.Null(editor.Scene.Editing.Editing);
        Assert.Equal(0, panels.EditDotsDrawn);

        (_, low, high) = panels.IconButtons[$"edit-in-scene-{slab.Id.Value}"];
        Click(gui, panels, (low + high) / 2f);
        Assert.True(editor.Scene.Editing.IsEditing(slab.Id));
        editor.Select(other);
        Settle(gui, panels);
        Assert.Null(editor.Scene.Editing.Editing);

        // And what it edits taken off what is picked.
        editor.Select(made);
        editor.Refresh();
        editor.Show();
        Settle(gui, panels);
        (_, low, high) = panels.IconButtons[$"edit-in-scene-{slab.Id.Value}"];
        Click(gui, panels, (low + high) / 2f);
        Assert.True(editor.Scene.Editing.IsEditing(slab.Id));
        world.RemoveComponent(made, slab.Id);
        Settle(gui, panels);
        Assert.Null(editor.Scene.Editing.Editing);
    }
}
