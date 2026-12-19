using System.Numerics;
using System.Text;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A Spline's knots edited in the Scene view, Edit Spline on: in 2D its knots and its handles' ends
/// dragged as dots, a knot added on its curve and deleted with Ctrl, which does not take a handle; in
/// 3D picked one at a time, a knot added on its curve and picked; each change written as its knots
/// choice.
/// </summary>
public sealed class SplineEditingTests : IDisposable
{
    private static readonly Vector2 Size = new(400f, 300f);

    // From the first knot, cornered, to the second, whose In handle's end is at (-1, 2): the curve's
    // middle, (p0 + 3 c0 + 3 c1 + p1) / 8 with p0 = c0 = (-2, 0), c1 = (-1, 2) and p1 = (0, 2).
    private static readonly Vector3 Middle = new(-1.375f, 1f, 0f);

    private readonly World _world = World.Create(new WorldSetup { Assets = new AssetSetup() });
    private readonly WorldOverlay _overlay;
    private readonly FlyCamera _camera = new();

    public SplineEditingTests()
    {
        _overlay = new WorldOverlay(_world);
        _camera.Place(new Vector3(0f, 0f, 10f), Quaternion.Identity);
    }

    public void Dispose() => _world.Dispose();

    /// <summary>
    /// In 2D: a dot a knot and one at each end of the Mirrored knot's handle, the curve as lines; a press
    /// on the curve adds an Auto knot there, written as its knots choice, and drags it on; a handle's end
    /// dragged turns the other end with it; Ctrl finds no handle's end, and a knot pressed with it is
    /// deleted.
    /// </summary>
    [Fact]
    public void A2DSplinesKnotsAndHandlesAreDraggedAddedAndDeleted()
    {
        ulong spline = Made();
        SceneEditable editable = Editable();
        Assert.Equal(("Edit Spline", World.SplineKnots), (editable.Button, editable.Choice));
        var editing = new SceneEditing { TwoD = true };
        editing.Start(editable, "Spline", [spline]);
        IReadOnlyList<SceneEditShape> shapes = editing.Shapes(_overlay, _overlay.Placements([spline]));
        SceneEditShape shape = Assert.Single(shapes);
        Assert.Equal((5, 2 * World.SplineSteps, true, false), (shape.Handles.Dots.Count, shape.Handles.Lines.Count, shape.Handles.Deletable, shape.Handles.PickOne));
        string before = Encoding.UTF8.GetString(_overlay.SceneEditBytes(spline, editable.Component)!);

        Vector2 middle = Screen(Middle);
        SceneEditSpot along = editing.Point(shapes, _camera, Size, middle, ctrl: false)!.Value;
        Assert.True(along.Line);
        ChoiceChange added = Assert.IsType<ChoiceChange>(editing.Press(along, _overlay, shapes, middle, _camera, Size, false, false));
        Assert.Equal((spline, editable.Component, World.SplineKnots, "edit Spline", before), (added.Entity, added.Component, added.Path, added.Name, added.Before));
        List<SplineKnot> grown = Knots(added.After);
        Assert.Equal(4, grown.Count);
        Assert.Equal(KnotMode.Auto, grown[1].Mode);
        AssertNear(Middle, grown[1].Position);

        ChoiceChange dragged = Assert.IsType<ChoiceChange>(editing.DragTo(_overlay, Screen(new Vector3(-1.375f, 3f, 0f)), _camera, Size, false, false));
        AssertNear(new Vector3(-1.375f, 3f, 0f), Knots(dragged.After)[1].Position);
        editing.End();

        Vector2 tip = Screen(new Vector3(1f, 2f, 0f));
        SceneEditSpot end = editing.Point(shapes, _camera, Size, tip, ctrl: false)!.Value;
        Assert.Equal((false, 4), (end.Line, end.Index));
        Assert.Null(editing.Press(end, _overlay, shapes, tip, _camera, Size, false, false));
        ChoiceChange turned = Assert.IsType<ChoiceChange>(editing.DragTo(_overlay, Screen(new Vector3(1f, 3f, 0f)), _camera, Size, false, false));
        SplineKnot mirrored = Knots(turned.After)[1];
        AssertNear(new Vector3(1f, 1f, 0f), mirrored.HandleOut);
        AssertNear(new Vector3(-1f, -1f, 0f), mirrored.HandleIn);
        editing.End();

        Assert.Null(editing.Point(shapes, _camera, Size, tip, ctrl: true));
        Vector2 top = Screen(new Vector3(0f, 2f, 0f));
        SceneEditSpot doomed = editing.Point(shapes, _camera, Size, top, ctrl: true)!.Value;
        ChoiceChange deleted = Assert.IsType<ChoiceChange>(editing.Press(doomed, _overlay, shapes, top, _camera, Size, false, false));
        Assert.Equal([new Vector3(-2f, 0f, 0f), new Vector3(2f, 0f, 0f)], Knots(deleted.After).Select(knot => knot.Position));
    }

    /// <summary>
    /// In 3D its knots and its handles' ends are picked one at a time; a press on its curve adds a knot
    /// there and picks that knot, wherever along the curve it was pressed; Ctrl deletes a knot and
    /// finds no handle's end.
    /// </summary>
    [Fact]
    public void A3DSplinesKnotsArePickedOneAtATime()
    {
        ulong spline = Made();
        var editing = new SceneEditing();
        editing.Start(Editable(), "Spline", [spline]);
        IReadOnlyList<SceneEditShape> shapes = editing.Shapes(_overlay, _overlay.Placements([spline]));
        SceneEditShape shape = Assert.Single(shapes);
        Assert.Equal((5, 2 * World.SplineSteps, true), (shape.Handles.Points.Count, shape.Handles.Spans.Count, shape.Handles.PickOne));

        Vector2 top = Screen(new Vector3(0f, 2f, 0f));
        SceneEditSpot knot = editing.Point(shapes, _camera, Size, top, ctrl: false)!.Value;
        Assert.Equal((true, 1), (knot.Picks, knot.Index));
        Assert.Null(editing.Press(knot, _overlay, shapes, top, _camera, Size, false, false));
        Assert.Equal((spline, 1), editing.Chosen);

        Vector2 middle = Screen(Middle);
        SceneEditSpot place = editing.Point(shapes, _camera, Size, middle, ctrl: false)!.Value;
        Assert.True(place.Span);
        ChoiceChange added = Assert.IsType<ChoiceChange>(editing.Press(place, _overlay, shapes, middle, _camera, Size, false, false));
        Assert.Equal(4, Knots(added.After).Count);
        AssertNear(Middle, Knots(added.After)[1].Position);
        Assert.Equal((spline, 1), editing.Chosen);

        Assert.Null(editing.Point(shapes, _camera, Size, Screen(new Vector3(1f, 2f, 0f)), ctrl: true));
        SceneEditSpot doomed = editing.Point(shapes, _camera, Size, Screen(new Vector3(2f, 0f, 0f)), ctrl: true)!.Value;
        Assert.True(doomed.Picks && doomed.Deletes);
        ChoiceChange deleted = Assert.IsType<ChoiceChange>(editing.Press(doomed, _overlay, shapes, top, _camera, Size, false, false));
        Assert.Equal([new Vector3(-2f, 0f, 0f), new Vector3(0f, 2f, 0f)], Knots(deleted.After).Select(knot => knot.Position));
        Assert.Null(editing.Chosen);
    }

    /// <summary>
    /// A Spline from a Corner knot to a Mirrored one, its handle a unit along X, and on to a Corner knot:
    /// its frame run.
    /// </summary>
    private ulong Made()
    {
        SceneLoad loaded = SceneFile.Apply(_world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [ { "name": "Spline", "transform": {}, "components": { "Spline": { "knots": [
                { "position": [-2.0, 0.0, 0.0], "mode": "Corner", "handle_in": [0.0, 0.0, 0.0], "handle_out": [0.0, 0.0, 0.0] },
                { "position": [0.0, 2.0, 0.0], "mode": "Mirrored", "handle_in": [0.0, 0.0, 0.0], "handle_out": [1.0, 0.0, 0.0] },
                { "position": [2.0, 0.0, 0.0], "mode": "Corner", "handle_in": [0.0, 0.0, 0.0], "handle_out": [0.0, 0.0, 0.0] }
              ] } } } ]
            }
            """), _world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        _world.RunBevyFrame();
        return Assert.Single(loaded.Entities);
    }

    /// <summary>What edits a Spline's knots, as the world says.</summary>
    private SceneEditable Editable() => Assert.Single(_overlay.EditableInScene(), each => each.Button == "Edit Spline");

    private static List<SplineKnot> Knots(string json) => World.SplineKnotsOf(Encoding.UTF8.GetBytes(json))!;

    private Vector2 Screen(Vector3 point) => SceneLens.ToScreen(_camera, point, Size)!.Value;

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-2f, $"expected {expected}, got {actual}");
}
