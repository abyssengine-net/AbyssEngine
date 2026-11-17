using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>Up to four corners.</summary>
[InlineArray(4)]
public struct FenceCorners
{
    private Vector2 _first;
}

/// <summary>A fence: how many corners it has, and where they are.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Fence
{
    public int Count;
    public FenceCorners Corners;
}

/// <summary>Two points anywhere in its entity's own units: what a joint's anchors are.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Peg
{
    public Vector3 At;
    public Vector3 Other;
}

/// <summary>A rail: one point that slides along its entity's own Y.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Rail
{
    public Vector3 At;
}

/// <summary>
/// A component edited in the Scene view by the handles its plugin says it has: its dots where its
/// entity's transform puts them, the one under the pointer, a place on a line, a dot added there and
/// dragged on, one deleted with Ctrl, Escape's way back, and when it stops; and its points, each moved
/// by a handle of the Move tool's of its own.
/// </summary>
public sealed class SceneEditingTests : IDisposable
{
    private static readonly Vector2 Size = new(400f, 300f);

    private readonly World _world = World.Create();
    private readonly Schedule _plugins;
    private readonly ComponentType<Fence> _fence;
    private readonly ComponentType<Peg> _peg;
    private readonly ComponentType<Rail> _rail;
    private readonly ulong _entity;
    private readonly WorldOverlay _overlay;
    private readonly FlyCamera _camera;

    public SceneEditingTests()
    {
        _fence = _world.RegisterComponent<Fence>([new ComponentFieldSpec("Count", 0, FieldKind.I32, 1), new ComponentFieldSpec("Corners", 4, FieldKind.F32, 8)], "Fence");
        _plugins = new Schedule(_world);
        _plugins.EditInScene<Fence>("Edit Fence", Said, Edited);
        _peg = _world.RegisterComponent<Peg>([new ComponentFieldSpec("At", 0, FieldKind.F32, 3), new ComponentFieldSpec("Other", 12, FieldKind.F32, 3)], "Peg");
        _plugins.EditInScene<Peg>("Edit Peg", static (World _, ulong _, in Peg peg, SceneEditHandles handles) =>
        {
            handles.Point(peg.At);
            handles.Point(peg.Other);
        }, static (World _, ulong _, ref Peg peg, in SceneEdit edit) =>
        {
            if (edit.Kind == SceneEditKind.PointMoved && edit.Index == 0)
            {
                peg.At = edit.Point;
            }
            else if (edit.Kind == SceneEditKind.PointMoved)
            {
                peg.Other = edit.Point;
            }
        });

        // Twice as long along its X, and turned a quarter anticlockwise: its X is the world's Y.
        CommandBuffer commands = _world.CreateCommandBuffer();
        _rail = _world.RegisterComponent<Rail>([new ComponentFieldSpec("At", 0, FieldKind.F32, 3)], "Rail");
        _plugins.EditInScene<Rail>("Edit Rail", static (World _, ulong _, in Rail rail, SceneEditHandles handles) => handles.Slide(rail.At, Vector3.UnitY), static (World _, ulong _, ref Rail rail, in SceneEdit edit) =>
        {
            if (edit.Kind == SceneEditKind.PointMoved)
            {
                rail.At = edit.Point;
            }
        });

        SpawnBatch batch = commands.Spawn(_world.CreateArchetype([_world.Transform().Id, _fence.Id, _peg.Id, _rail.Id]), 1);
        Transform placed = Transform.Identity;
        placed.ScaleX = 2f;
        placed.Rotation = System.Runtime.Intrinsics.Vector128.Create(0f, 0f, MathF.Sin(MathF.PI / 4f), MathF.Cos(MathF.PI / 4f));
        batch.GetSpan<Transform>(0)[0] = placed;
        _entity = batch.Entities[0];
        _world.Apply(commands);
        Write(new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f));
        _world.RunBevyFrame();

        _overlay = new WorldOverlay(_world);
        _camera = new FlyCamera();
        _camera.Place(new Vector3(0f, 0f, 10f), Quaternion.Identity);
    }

    public void Dispose()
    {
        _plugins.Dispose();
        _world.Dispose();
    }

    [Fact]
    public void ADotIsWhereItsEntityPutsItAndThePointerFindsIt()
    {
        var editing = new SceneEditing();
        Assert.Empty(editing.Shapes(_overlay, Placed()));
        editing.Start(new SceneEditable(_fence.Id, "Edit Fence"), "Fence", [_entity]);
        SceneEditShape shape = Assert.Single(editing.Shapes(_overlay, Placed()));
        Assert.Equal(3, shape.Handles.Dots.Count);

        // Its corner at (1, 0) is two along the world's Y.
        AssertNear(new Vector3(0f, 2f, 0f), shape.World.Point(new Vector3(shape.Handles.Dots[1], 0f)));
        Vector2 corner = Screen(new Vector3(0f, 2f, 0f));
        Vector2? back = SceneEditing.PointerOn(shape.World, corner, _camera, Size);
        Assert.True(Vector2.Distance(new Vector2(1f, 0f), back!.Value) < 1e-3f, $"{back}");

        Assert.Equal(new SceneEditSpot(_entity, false, 1, new Vector2(1f, 0f), false), editing.Point([shape], _camera, Size, corner + new Vector2(2f, 1f), ctrl: false));

        // Halfway along its first line, a place to add one.
        SceneEditSpot along = editing.Point([shape], _camera, Size, Screen(new Vector3(0f, 1f, 0f)), ctrl: false)!.Value;
        Assert.True(along.Line);
        Assert.Equal(0, along.Index);
        Assert.True(Vector2.Distance(new Vector2(0.5f, 0f), along.At) < 1e-3f, $"{along.At}");

        // With Ctrl, the dot to delete, and no line.
        Assert.Equal(new SceneEditSpot(_entity, false, 1, new Vector2(1f, 0f), true), editing.Point([shape], _camera, Size, corner, ctrl: true));
        Assert.Null(editing.Point([shape], _camera, Size, Screen(new Vector3(0f, 1f, 0f)), ctrl: true));
        Assert.Null(editing.Point([shape], _camera, Size, Screen(new Vector3(5f, 5f, 0f)), ctrl: false));
    }

    [Fact]
    public void ADotIsAddedOnALineDraggedDeletedAndPutBack()
    {
        var editing = new SceneEditing();
        editing.Start(new SceneEditable(_fence.Id, "Edit Fence"), "Fence", [_entity]);
        IReadOnlyList<SceneEditShape> shapes = editing.Shapes(_overlay, Placed());
        byte[] before = _overlay.SceneEditBytes(_entity, _fence.Id)!;

        // Pressed halfway along the first line: a dot added there, the second of four, and held.
        Vector2 middle = Screen(new Vector3(0f, 1f, 0f));
        SceneEditSpot spot = editing.Point(shapes, _camera, Size, middle, ctrl: false)!.Value;
        SceneEditChange added = Assert.IsType<SceneEditChange>(editing.Press(spot, _overlay, shapes, middle, _camera, Size, false, false));
        Assert.Equal((_entity, _fence.Id, "edit Fence"), (added.Entity, added.Component, added.Name));
        Assert.Equal(before, added.Before);
        Assert.Equal(4, Read(added.After).Count);
        Assert.True(editing.Dragging);
        Assert.Equal(1, editing.Held!.Value.Index);

        // Dragged a world unit to the left, which is out along its Y: drawn as the drag makes it.
        SceneEditChange dragged = Assert.IsType<SceneEditChange>(editing.DragTo(_overlay, Screen(new Vector3(-1f, 1f, 0f)), _camera, Size, false, false));
        Fence moved = Read(dragged.After);
        Assert.True(Vector2.Distance(new Vector2(0.5f, 1f), moved.Corners[1]) < 1e-3f, $"{moved.Corners[1]}");
        Assert.Equal(before, dragged.Before);
        Assert.Equal(4, Assert.Single(editing.Shapes(_overlay, Placed())).Handles.Dots.Count);

        // Escape's way back is to what the press found.
        SceneEditChange back = Assert.IsType<SceneEditChange>(editing.Before);
        Assert.Equal(before, back.Before);
        Assert.Equal(before, back.After);
        editing.End();
        Assert.False(editing.Dragging);
        Assert.Null(editing.Before);

        // A dot pressed with Ctrl is deleted, and nothing is held.
        Vector2 corner = Screen(new Vector3(0f, 2f, 0f));
        SceneEditSpot doomed = editing.Point(shapes, _camera, Size, corner, ctrl: true)!.Value;
        SceneEditChange deleted = Assert.IsType<SceneEditChange>(editing.Press(doomed, _overlay, shapes, corner, _camera, Size, false, false));
        Fence left = Read(deleted.After);
        Assert.Equal(2, left.Count);
        Assert.Equal(new Vector2(0f, 1f), left.Corners[1]);
        Assert.False(editing.Dragging);

        // Two corners are as few as it has: with Ctrl, no dot to delete.
        Write(new Vector2(0f, 0f), new Vector2(1f, 0f));
        IReadOnlyList<SceneEditShape> pair = editing.Shapes(_overlay, Placed());
        Assert.Null(editing.Point(pair, _camera, Size, corner, ctrl: true));
    }

    /// <summary>A dot pressed off its middle is dragged by how far the pointer goes, not to the pointer.</summary>
    [Fact]
    public void ADotDraggedKeepsWhereItWasPressed()
    {
        var editing = new SceneEditing();
        editing.Start(new SceneEditable(_fence.Id, "Edit Fence"), "Fence", [_entity]);
        IReadOnlyList<SceneEditShape> shapes = editing.Shapes(_overlay, Placed());
        var off = new Vector2(3f, -2f);

        Vector2 pressed = Screen(new Vector3(0f, 2f, 0f)) + off;
        SceneEditSpot spot = editing.Point(shapes, _camera, Size, pressed, ctrl: false)!.Value;
        Assert.Null(editing.Press(spot, _overlay, shapes, pressed, _camera, Size, false, false));
        Assert.True(editing.Dragging);

        // The world's (-1, 2) is its own (1, 1): turned back a quarter, and half as far along its X.
        SceneEditChange dragged = Assert.IsType<SceneEditChange>(editing.DragTo(_overlay, Screen(new Vector3(-1f, 2f, 0f)) + off, _camera, Size, false, false));
        Vector2 corner = Read(dragged.After).Corners[1];
        Assert.True(Vector2.Distance(new Vector2(1f, 1f), corner) < 1e-3f, $"{corner}");
        Assert.Equal(3, Read(dragged.After).Count);
    }

    /// <summary>
    /// A point has a Move handle of its own where its entity puts it, turned as the world is or, Local,
    /// as its entity is: its arrow under the pointer is taken, not with Ctrl; dragged, the point goes
    /// along it, said in its entity's own units, and snapped it lands on the step in the world.
    /// </summary>
    [Fact]
    public void APointIsMovedByAMoveHandleOfItsOwn()
    {
        _world.WriteComponent(_entity, _peg.Id, 0, MemoryMarshal.AsBytes<Peg>([new Peg { At = new Vector3(1f, 0f, 0f), Other = new Vector3(0f, 3f, 0f) }]));
        var editing = new SceneEditing();
        editing.Start(new SceneEditable(_peg.Id, "Edit Peg"), "Peg", [_entity]);
        IReadOnlyList<SceneEditShape> shapes = editing.Shapes(_overlay, Placed());
        SceneEditShape shape = Assert.Single(shapes);
        Assert.Equal([new Vector3(1f, 0f, 0f), new Vector3(0f, 3f, 0f)], shape.Handles.Points);
        Assert.Empty(shape.Handles.Dots);

        // Its own X twice as long and turned to the world's Y: the first point is two up.
        Vector3 at = shape.World.Point(shape.Handles.Points[0]);
        AssertNear(new Vector3(0f, 2f, 0f), at);
        float handle = SceneLens.Across(_camera, at, Size, SceneGizmos.HandlePixels);
        Vector2 onX = Screen(at + (Vector3.UnitX * handle * 0.5f));
        Assert.Null(editing.Point(shapes, _camera, Size, onX, ctrl: true));
        SceneEditSpot spot = editing.Point(shapes, _camera, Size, onX, ctrl: false)!.Value;
        Assert.Equal((_entity, 0, HandlePart.X), (spot.Entity, spot.Index, spot.Part));
        Assert.NotEmpty(editing.PointStrokes(shapes, _camera, Size, false));

        Assert.Null(editing.Press(spot, _overlay, shapes, onX, _camera, Size, false, false));
        Assert.True(editing.Dragging);
        Assert.Equal((0, HandlePart.X), (editing.Held!.Value.Index, editing.Held.Value.Part));

        // Along the world's X, which is its own -Y; its other point left where it was.
        SceneEditChange moved = Assert.IsType<SceneEditChange>(editing.DragTo(_overlay, onX + new Vector2(40f, 0f), _camera, Size, false, false));
        Peg peg = MemoryMarshal.Read<Peg>(moved.After);
        Assert.True(peg.At.Y < -0.1f, $"{peg.At}");
        Assert.Equal((1f, 0f), (peg.At.X, peg.At.Z), new PairWithin(1e-4f));
        Assert.Equal(new Vector3(0f, 3f, 0f), peg.Other);
        Assert.Equal(_overlay.SceneEditBytes(_entity, _peg.Id), moved.Before);

        // Drawn where the drag has taken it, before the world is told.
        Assert.Equal(peg.At, Assert.Single(editing.Shapes(_overlay, Placed())).Handles.Points[0]);

        SceneEditChange snapped = Assert.IsType<SceneEditChange>(editing.DragTo(_overlay, onX + new Vector2(37f, 0f), _camera, Size, false, false, SnapSteps.Default));
        float x = shape.World.Point(MemoryMarshal.Read<Peg>(snapped.After).At).X;
        Assert.Equal(SnapSteps.Land(x, 0.25f), x, 4);
        Assert.True(x >= 0.25f, $"{x}");
        editing.End();
        Assert.False(editing.Dragging);

        // Local, its handle turned as its entity is: its X arrow along the world's Y.
        editing.Space = PivotRotation.Local;
        Vector2 onOwnX = Screen(at + (Vector3.UnitY * handle * 0.5f));
        Assert.Equal(HandlePart.X, editing.Point(shapes, _camera, Size, onOwnX, ctrl: false)!.Value.Part);
        editing.PointNowhere();
        Assert.Null(editing.Hover);
    }

    /// <summary>
    /// A point that slides is taken as a dot is, not with Ctrl, and drawn by no handle; dragged, it goes
    /// along its line alone, wherever the pointer goes, from where it was taken; snapped, it lands on
    /// the move step along its line in its entity's own units.
    /// </summary>
    [Fact]
    public void APointThatSlidesGoesAlongItsLineAlone()
    {
        _world.WriteComponent(_entity, _rail.Id, 0, MemoryMarshal.AsBytes<Rail>([new Rail { At = new Vector3(0.5f, 0.3f, 0f) }]));
        var editing = new SceneEditing();
        editing.Start(new SceneEditable(_rail.Id, "Edit Rail"), "Rail", [_entity]);
        IReadOnlyList<SceneEditShape> shapes = editing.Shapes(_overlay, Placed());
        SceneEditShape shape = Assert.Single(shapes);
        Assert.Equal([Vector3.UnitY], shape.Handles.Ways);
        Assert.Empty(editing.PointStrokes(shapes, _camera, Size, false));

        // Its own (0.5, 0.3) is the world's (-0.3, 1); its own Y the world's -X.
        Vector3 at = shape.World.Point(shape.Handles.Points[0]);
        AssertNear(new Vector3(-0.3f, 1f, 0f), at);
        Vector2 dot = Screen(at) + new Vector2(3f, 0f);
        Assert.Null(editing.Point(shapes, _camera, Size, dot, ctrl: true));
        SceneEditSpot spot = editing.Point(shapes, _camera, Size, dot, ctrl: false)!.Value;
        Assert.Equal((0, true, HandlePart.None), (spot.Index, spot.Slides, spot.Part));

        Assert.Null(editing.Press(spot, _overlay, shapes, dot, _camera, Size, false, false));
        Assert.True(editing.Held!.Value.Slides);

        // Where it was taken, off its middle, it is where it was: nothing jumps.
        Rail still = MemoryMarshal.Read<Rail>(Assert.IsType<SceneEditChange>(editing.DragTo(_overlay, dot, _camera, Size, false, false)).After);
        Assert.True(Vector3.Distance(new Vector3(0.5f, 0.3f, 0f), still.At) < 1e-4f, $"{still.At}");

        // Taken a world unit left and one up: along its line alone, about a unit along its own Y, where the
        // pointer meets a plane through the line facing the camera.
        SceneEditChange slid = Assert.IsType<SceneEditChange>(editing.DragTo(_overlay, Screen(at + new Vector3(-1f, 1f, 0f)) + new Vector2(3f, 0f), _camera, Size, false, false));
        Rail rail = MemoryMarshal.Read<Rail>(slid.After);
        Assert.Equal((0.5f, 0f), (rail.At.X, rail.At.Z));
        Assert.InRange(rail.At.Y, 1.2f, 1.32f);

        SceneEditChange snapped = Assert.IsType<SceneEditChange>(editing.DragTo(_overlay, Screen(at + new Vector3(-1.1f, 0f, 0f)), _camera, Size, false, false, SnapSteps.Default));
        rail = MemoryMarshal.Read<Rail>(snapped.After);
        Assert.Equal((0.5f, 1.5f, 0f), (rail.At.X, rail.At.Y, rail.At.Z));
        editing.End();
        Assert.False(editing.Dragging);
    }

    [Fact]
    public void EditingStopsAsSomethingElseIsPickedAndItsButtonTurnsItOnAndOff()
    {
        var editing = new SceneEditing();
        var fence = new SceneEditable(_fence.Id, "Edit Fence");
        editing.Toggle(fence, "Fence", [_entity]);
        Assert.True(editing.IsEditing(_fence.Id));
        Assert.Equal("Fence", editing.Title);
        Assert.True(editing.Keep([_entity]));
        Assert.False(editing.Keep([_entity, 7ul]));
        Assert.Null(editing.Editing);

        editing.Toggle(fence, "Fence", [_entity]);
        editing.Toggle(fence, "Fence", [_entity]);
        Assert.Null(editing.Editing);
        Assert.Equal(string.Empty, editing.Title);
    }

    /// <summary>Its corners and the lines round them, a dot deletable while there are more than two.</summary>
    private static void Said(World world, ulong entity, in Fence fence, SceneEditHandles handles)
    {
        handles.Deletable = fence.Count > 2;
        for (int at = 0; at < fence.Count; at++)
        {
            handles.Dot(fence.Corners[at]);
        }

        for (int at = 0; fence.Count < 4 && at < fence.Count; at++)
        {
            handles.Line(fence.Corners[at], fence.Corners[(at + 1) % fence.Count]);
        }
    }

    private static void Edited(World world, ulong entity, ref Fence fence, in SceneEdit edit)
    {
        Span<Vector2> corners = fence.Corners;
        switch (edit.Kind)
        {
            case SceneEditKind.Moved:
                corners[edit.Index] = edit.At;
                break;
            case SceneEditKind.Added:
                corners[(edit.Index + 1)..fence.Count].CopyTo(corners[(edit.Index + 2)..]);
                corners[edit.Index + 1] = edit.At;
                fence.Count++;
                break;
            case SceneEditKind.Deleted:
                corners[(edit.Index + 1)..fence.Count].CopyTo(corners[edit.Index..]);
                fence.Count--;
                break;
        }
    }

    private void Write(params Vector2[] corners)
    {
        var fence = new Fence { Count = corners.Length };
        corners.CopyTo((Span<Vector2>)fence.Corners);
        _world.WriteComponent(_entity, _fence.Id, 0, MemoryMarshal.AsBytes<Fence>([fence]));
    }

    private static Fence Read(byte[] bytes) => MemoryMarshal.Read<Fence>(bytes);

    private IReadOnlyList<HandlePlacement> Placed() => _overlay.Placements([_entity]);

    private Vector2 Screen(Vector3 point) => SceneLens.ToScreen(_camera, point, Size)!.Value;

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-4f, $"expected {expected}, got {actual}");

    /// <summary>Two pairs of numbers the same within a distance each.</summary>
    private sealed class PairWithin(float within) : IEqualityComparer<(float, float)>
    {
        public bool Equals((float, float) a, (float, float) b) => MathF.Abs(a.Item1 - b.Item1) <= within && MathF.Abs(a.Item2 - b.Item2) <= within;

        public int GetHashCode((float, float) pair) => 0;
    }
}
