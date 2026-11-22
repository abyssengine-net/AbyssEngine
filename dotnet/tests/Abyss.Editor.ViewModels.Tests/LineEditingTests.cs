using System.Numerics;
using System.Text;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A Line's points edited in the Scene view, Edit Points on: flat, its dots dragged, added on the
/// line between two and deleted with Ctrl; in 3D, picked one at a time, the one picked moved by a Move
/// handle of its own, a point added on the line between two and picked, and one deleted with Ctrl;
/// each change written as its points choice.
/// </summary>
public sealed class LineEditingTests : IDisposable
{
    private static readonly Vector2 Size = new(400f, 300f);

    private readonly World _world = World.Create(new WorldSetup { Assets = new AssetSetup() });
    private readonly WorldOverlay _overlay;
    private readonly FlyCamera _camera = new();

    public LineEditingTests()
    {
        _overlay = new WorldOverlay(_world);
        _camera.Place(new Vector3(0f, 0f, 10f), Quaternion.Identity);
    }

    public void Dispose() => _world.Dispose();

    /// <summary>
    /// Flat: a dot a point, on its entity's plane where its transform puts it; a press halfway along
    /// a line adds a point there, written as its points choice, and drags it on; a dot pressed with Ctrl
    /// is deleted, as long as more than two are left. In World Space, its dots are where its points are
    /// in the world, wherever its entity is.
    /// </summary>
    [Fact]
    public void AFlatLinesDotsAreDraggedAddedAndDeleted()
    {
        ulong line = Made("""{ "flat": true, "points": [[-1.0,0.0,0.0],[0.0,1.0,0.0],[1.0,0.0,0.0]] }""", 0f);
        SceneEditable editable = Editable();
        Assert.Equal(("Edit Points", World.LinePoints), (editable.Button, editable.Choice));
        var editing = new SceneEditing();
        editing.Start(editable, "Line", [line]);
        IReadOnlyList<SceneEditShape> shapes = editing.Shapes(_overlay, _overlay.Placements([line]));
        SceneEditShape shape = Assert.Single(shapes);
        Assert.Equal((3, 2, true, false), (shape.Handles.Dots.Count, shape.Handles.Lines.Count, shape.Handles.Deletable, shape.Handles.PickOne));
        string before = Encoding.UTF8.GetString(_overlay.SceneEditBytes(line, editable.Component)!);

        Vector2 middle = Screen(new Vector3(-0.5f, 0.5f, 0f));
        SceneEditSpot along = editing.Point(shapes, _camera, Size, middle, ctrl: false)!.Value;
        Assert.True(along.Line && !along.Span);
        ChoiceChange added = Assert.IsType<ChoiceChange>(editing.Press(along, _overlay, shapes, middle, _camera, Size, false, false));
        Assert.Equal((line, editable.Component, World.LinePoints, "edit Line", before), (added.Entity, added.Component, added.Path, added.Name, added.Before));
        List<Vector3> grown = Points(added.After);
        Assert.Equal(4, grown.Count);
        AssertNear(new Vector3(-0.5f, 0.5f, 0f), grown[1]);

        ChoiceChange dragged = Assert.IsType<ChoiceChange>(editing.DragTo(_overlay, Screen(new Vector3(-0.5f, 2f, 0f)), _camera, Size, false, false));
        AssertNear(new Vector3(-0.5f, 2f, 0f), Points(dragged.After)[1]);
        Assert.Equal(before, Assert.IsType<ChoiceChange>(editing.Before).After);
        editing.End();

        Vector2 top = Screen(new Vector3(0f, 1f, 0f));
        SceneEditSpot doomed = editing.Point(shapes, _camera, Size, top, ctrl: true)!.Value;
        ChoiceChange deleted = Assert.IsType<ChoiceChange>(editing.Press(doomed, _overlay, shapes, top, _camera, Size, false, false));
        Assert.Equal([new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f)], Points(deleted.After));
        _world.SetChoice(line, editable.Component, World.LinePoints, deleted.After);
        Assert.Null(editing.Point(editing.Shapes(_overlay, _overlay.Placements([line])), _camera, Size, Screen(new Vector3(1f, 0f, 0f)), ctrl: true));

        ulong far = Made("""{ "flat": true, "world_space": true, "points": [[0.0,0.0,0.0],[1.0,0.0,0.0]] }""", 5f);
        editing.Start(editable, "Line", [far]);
        SceneEditShape world = Assert.Single(editing.Shapes(_overlay, _overlay.Placements([far])));
        AssertNear(new Vector3(1f, 0f, 0f), world.World.Point(new Vector3(world.Handles.Dots[1], 0f)));
    }

    /// <summary>
    /// In 3D its points are picked one at a time: a dot each and no Move handle until one is picked;
    /// picked, its own handle drags it, written as its points choice. A press on the line between two
    /// adds a point there and picks it; a dot pressed with Ctrl is deleted, and nothing is picked then.
    /// </summary>
    [Fact]
    public void A3DLinesPointsArePickedOneAtATime()
    {
        ulong line = Made("""{ "points": [[-1.0,0.0,0.0],[0.0,1.0,0.0],[1.0,0.0,0.0]] }""", 0f);
        SceneEditable editable = Editable();
        var editing = new SceneEditing();
        editing.Start(editable, "Line", [line]);
        IReadOnlyList<SceneEditShape> shapes = editing.Shapes(_overlay, _overlay.Placements([line]));
        SceneEditShape shape = Assert.Single(shapes);
        Assert.Equal((3, 2, true), (shape.Handles.Points.Count, shape.Handles.Spans.Count, shape.Handles.PickOne));
        Assert.Empty(editing.PointStrokes(shapes, _camera, Size, false));

        Vector2 top = Screen(new Vector3(0f, 1f, 0f));
        SceneEditSpot dot = editing.Point(shapes, _camera, Size, top, ctrl: false)!.Value;
        Assert.Equal((true, false, 1), (dot.Picks, dot.Deletes, dot.Index));
        Assert.Null(editing.Press(dot, _overlay, shapes, top, _camera, Size, false, false));
        Assert.Equal((line, 1), editing.Chosen);
        Assert.NotEmpty(editing.PointStrokes(shapes, _camera, Size, false));

        // Its handle's X arrow, dragged along the world's X.
        float handle = SceneLens.Across(_camera, new Vector3(0f, 1f, 0f), Size, SceneGizmos.HandlePixels);
        Vector2 onX = Screen(new Vector3(handle * 0.5f, 1f, 0f));
        SceneEditSpot arrow = editing.Point(shapes, _camera, Size, onX, ctrl: false)!.Value;
        Assert.Equal((1, HandlePart.X), (arrow.Index, arrow.Part));
        Assert.Null(editing.Press(arrow, _overlay, shapes, onX, _camera, Size, false, false));
        ChoiceChange moved = Assert.IsType<ChoiceChange>(editing.DragTo(_overlay, onX + new Vector2(40f, 0f), _camera, Size, false, false));
        Vector3 there = Points(moved.After)[1];
        Assert.True(there.X > 0.1f && MathF.Abs(there.Y - 1f) < 1e-4f, $"{there}");
        editing.End();

        // Halfway along its first line, a point added and picked.
        Vector2 middle = Screen(new Vector3(-0.5f, 0.5f, 0f));
        SceneEditSpot place = editing.Point(shapes, _camera, Size, middle, ctrl: false)!.Value;
        Assert.True(place.Span);
        AssertNear(new Vector3(-0.5f, 0.5f, 0f), place.Place);
        ChoiceChange added = Assert.IsType<ChoiceChange>(editing.Press(place, _overlay, shapes, middle, _camera, Size, false, false));
        Assert.Equal(4, Points(added.After).Count);
        AssertNear(new Vector3(-0.5f, 0.5f, 0f), Points(added.After)[1]);
        Assert.Equal((line, 1), editing.Chosen);

        // With Ctrl, any of its dots deleted, the one picked too, and nothing picked after.
        SceneEditSpot doomed = editing.Point(shapes, _camera, Size, Screen(new Vector3(1f, 0f, 0f)), ctrl: true)!.Value;
        Assert.True(doomed.Picks && doomed.Deletes);
        ChoiceChange deleted = Assert.IsType<ChoiceChange>(editing.Press(doomed, _overlay, shapes, top, _camera, Size, false, false));
        Assert.Equal([new Vector3(-1f, 0f, 0f), new Vector3(0f, 1f, 0f)], Points(deleted.After));
        Assert.Null(editing.Chosen);
    }

    /// <summary>A Line made from <paramref name="line"/>, its entity <paramref name="x"/> along X, its frame run.</summary>
    private ulong Made(string line, float x)
    {
        SceneLoad loaded = SceneFile.Apply(_world, SceneJson.Parse($$"""
            {
              "abyssScene": 14,
              "assets": [],
              "entities": [ { "name": "Line", "transform": { "translation.x": {{x.ToString(System.Globalization.CultureInfo.InvariantCulture)}} }, "components": { "Line": {{line}} } } ]
            }
            """), _world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        _world.RunBevyFrame();
        return Assert.Single(loaded.Entities);
    }

    /// <summary>What edits a Line's points, as the world says.</summary>
    private SceneEditable Editable() => Assert.Single(_overlay.EditableInScene(), each => each.Button == "Edit Points");

    private static List<Vector3> Points(string json) => World.LinePointsOf(Encoding.UTF8.GetBytes(json))!;

    private Vector2 Screen(Vector3 point) => SceneLens.ToScreen(_camera, point, Size)!.Value;

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-3f, $"expected {expected}, got {actual}");
}
