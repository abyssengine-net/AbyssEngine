using System.Globalization;
using System.Numerics;
using System.Text;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Splines from C#: a Spline read along through <c>world.Splines</c> in the world's units, its ends
/// stopping an open one and a closed one going round, its knots set and read; and its knots edited
/// in the Scene view by the engine itself, as JSON, dots in 2D and points picked one at a time in 3D.
/// </summary>
public sealed class SplinesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-splines-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public SplinesTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A straight Spline on an entity moved and scaled is read in the world: its length twice its
    /// knots', a place along it and its way, its ends stopping a distance past them, and the distance
    /// nearest a point beside it. Knots set from code are read back and measured at once, with no
    /// frame between; a mode that is none, an entity with no Spline and an id that packs no entity
    /// are refused, and an entity with no Spline has no knots.
    /// </summary>
    [Fact]
    public void CodeReadsASplineAlongAndSetsItsKnots()
    {
        (World world, ulong spline, ulong rock) = Made(
            $$"""{ "Spline": { "knots": [{{Knot(0f, 0f, 0f)}}, {{Knot(4f, 0f, 0f)}}] } }""",
            """{ "translation.x": 1.0, "scale.x": 2.0, "scale.y": 2.0, "scale.z": 2.0 }""");

        Assert.Equal(8f, world.Splines.Length(spline), 3);
        SplinePoint at = world.Splines.At(spline, 2f);
        AssertNear(new Vector3(3f, 0f, 0f), at.Position);
        AssertNear(Vector3.UnitX, at.Direction);
        AssertNear(new Vector3(1f, 0f, 0f), world.Splines.At(spline, -1f).Position);
        AssertNear(new Vector3(9f, 0f, 0f), world.Splines.At(spline, 100f).Position);
        Assert.Equal(4f, world.Splines.Nearest(spline, new Vector3(5f, 3f, 0f)), 3);

        SplineKnot[] corners =
        [
            new(Vector3.Zero, KnotMode.Corner, default, default),
            new(new Vector3(0f, 2f, 0f), KnotMode.Corner, default, default),
            new(new Vector3(4f, 2f, 0f), KnotMode.Corner, default, default),
        ];
        world.Splines.SetKnots(spline, corners);
        Assert.Equal(corners, world.Splines.Knots(spline));
        Assert.Equal(12f, world.Splines.Length(spline), 3);
        Span<SplineKnot> one = [default];
        Assert.Equal(3, world.Splines.Knots(spline, one));
        Assert.Equal(corners[0], one[0]);

        SplineKnot wrong = new(Vector3.Zero, (KnotMode)7, default, default);
        Assert.Equal(AbyssStatus.UnknownKnotMode, Assert.Throws<AbyssException>(() => world.Splines.SetKnots(spline, [wrong, wrong])).Status);
        Assert.Equal(corners, world.Splines.Knots(spline));
        Assert.Equal(AbyssStatus.ComponentNotPresent, Assert.Throws<AbyssException>(() => world.Splines.At(rock, 0f)).Status);
        Assert.Equal(AbyssStatus.ComponentNotPresent, Assert.Throws<AbyssException>(() => world.Splines.SetKnots(rock, corners)).Status);
        Assert.Empty(world.Splines.Knots(rock));
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Splines.Length(0UL)).Status);
    }

    /// <summary>
    /// A closed Spline goes from its last knot back to its first: a square of Corner knots is as long as
    /// its four sides, and a distance past its length or before its start goes round to the place as far
    /// along, headed the way the curve goes there.
    /// </summary>
    [Fact]
    public void AClosedSplineGoesRound()
    {
        (World world, ulong spline, _) = Made(
            $$"""{ "Spline": { "closed": true, "knots": [{{Knot(0f, 0f, 0f, "Corner")}}, {{Knot(1f, 0f, 0f, "Corner")}}, {{Knot(1f, 1f, 0f, "Corner")}}, {{Knot(0f, 1f, 0f, "Corner")}}] } }""",
            "{}");

        Assert.Equal(4f, world.Splines.Length(spline), 3);
        AssertNear(new Vector3(1f, 0.5f, 0f), world.Splines.At(spline, 5.5f).Position);
        SplinePoint back = world.Splines.At(spline, -0.5f);
        AssertNear(new Vector3(0f, 0.5f, 0f), back.Position);
        AssertNear(-Vector3.UnitY, back.Direction);
        Assert.Equal(3.5f, world.Splines.Nearest(spline, new Vector3(-1f, 0.5f, 0f)), 3);
    }

    /// <summary>
    /// The engine edits a Spline's knots itself, its button Edit Spline, as its <c>knots</c> choice. In
    /// 2D a dot each on its XY plane, then a dot at the end of each handle a Mirrored or Broken knot has,
    /// which Ctrl does not delete, and its curve as lines between; in 3D picked one at a time, a point
    /// each in the same order, and its curve as spans. Knots are deletable while more than two.
    /// </summary>
    [Fact]
    public void TheEngineSaysASplinesHandles()
    {
        (World world, ulong spline, _) = Made(
            $$"""{ "Spline": { "knots": [{{Knot(0f, 0f, 0.5f)}}, {{Knot(2f, 0f, 0.5f, "Mirrored", outX: 1f)}}, {{Knot(4f, 0f, 0.5f, "Corner")}}] } }""",
            "{}");
        SceneEditable editable = Assert.Single(world.EditableInScene, each => each.Button == "Edit Spline");
        Assert.Equal(World.SplineKnots, editable.Choice);
        byte[] bytes = world.SceneEditBytes(spline, editable.Component)!;
        Assert.Equal(3, World.SplineKnotsOf(bytes)!.Count);

        var flat = new SceneEditHandles { TwoD = true };
        Assert.True(world.SceneHandles(spline, editable.Component, bytes, flat));
        Assert.Equal([Vector2.Zero, new Vector2(2f, 0f), new Vector2(4f, 0f), new Vector2(1f, 0f), new Vector2(3f, 0f)], flat.Dots);
        Assert.Equal([true, true, true, false, false], Enumerable.Range(0, 5).Select(flat.DeletesDot));
        Assert.Equal(2 * World.SplineSteps, flat.Lines.Count);
        Assert.False(flat.PickOne || flat.InWorld);

        var deep = new SceneEditHandles();
        Assert.True(world.SceneHandles(spline, editable.Component, bytes, deep));
        Assert.True(deep.PickOne);
        Assert.Equal([new Vector3(0f, 0f, 0.5f), new Vector3(2f, 0f, 0.5f), new Vector3(4f, 0f, 0.5f), new Vector3(1f, 0f, 0.5f), new Vector3(3f, 0f, 0.5f)], deep.Points);
        Assert.Equal([true, true, true, false, false], Enumerable.Range(0, 5).Select(deep.DeletesPoint));
        Assert.Equal(2 * World.SplineSteps, deep.Spans.Count);
        Assert.Empty(deep.Dots);

        byte[] two = Encoding.UTF8.GetBytes(World.SplineKnotsWritten([new SplineKnot(Vector3.Zero), new SplineKnot(Vector3.One)]));
        Assert.True(world.SceneHandles(spline, editable.Component, two, deep));
        Assert.False(deep.DeletesPoint(0));
        Assert.Equal(2, deep.Points.Count);
    }

    /// <summary>
    /// What an edit makes of a Spline's knots, nothing written: a knot dragged in 2D keeps its Z; a
    /// Mirrored knot's handle dragged by either end turns the other with it; a knot added on its curve
    /// goes between the knots of that span, an Auto one where it was pressed; a knot moved in 3D is
    /// where it is said to be; one deleted goes where more than two are left; an edit of a knot that is
    /// not there is none.
    /// </summary>
    [Fact]
    public void TheEngineSaysWhatAnEditMakesOfASplinesKnots()
    {
        (World world, ulong spline, _) = Made(
            $$"""{ "Spline": { "knots": [{{Knot(0f, 0f, 1f)}}, {{Knot(2f, 0f, 1f, "Mirrored", outX: 1f)}}, {{Knot(4f, 0f, 1f)}}] } }""",
            "{}");
        ComponentId component = Assert.Single(world.EditableInScene, each => each.Button == "Edit Spline").Component;
        byte[] from = world.SceneEditBytes(spline, component)!;
        List<SplineKnot>? Edited(SceneEdit edit) => world.SceneEdited(spline, component, from, edit) is { } after ? World.SplineKnotsOf(after) : null;

        Assert.Equal(new Vector3(5f, 6f, 1f), Edited(new SceneEdit(SceneEditKind.Moved, 0, new Vector2(5f, 6f), false, false))![0].Position);
        SplineKnot turned = Edited(new SceneEdit(SceneEditKind.Moved, 4, new Vector2(3f, 1f), false, false))![1];
        Assert.Equal((new Vector3(-1f, -1f, 0f), new Vector3(1f, 1f, 0f)), (turned.HandleIn, turned.HandleOut));
        SplineKnot back = Edited(new SceneEdit(SceneEditKind.Moved, 3, new Vector2(1f, 1f), false, false))![1];
        Assert.Equal((new Vector3(-1f, 1f, 0f), new Vector3(1f, -1f, 0f)), (back.HandleIn, back.HandleOut));

        List<SplineKnot> added = Edited(new SceneEdit(SceneEditKind.Added, World.SplineSteps + 2, new Vector2(3f, 0f), false, false))!;
        Assert.Equal(4, added.Count);
        Assert.Equal(new SplineKnot(new Vector3(3f, 0f, 1f)), added[2]);
        List<SplineKnot> placed = Edited(new SceneEdit(SceneEditKind.PointAdded, 3, default, false, false) { Point = new Vector3(1f, 2f, 3f) })!;
        Assert.Equal((4, new SplineKnot(new Vector3(1f, 2f, 3f))), (placed.Count, placed[1]));
        Assert.Equal(new Vector3(7f, 8f, 9f), Edited(new SceneEdit(SceneEditKind.PointMoved, 2, default, false, false) { Point = new Vector3(7f, 8f, 9f) })![2].Position);
        Assert.Equal([new Vector3(0f, 0f, 1f), new Vector3(4f, 0f, 1f)], Edited(new SceneEdit(SceneEditKind.Deleted, 1, default, false, false))!.Select(knot => knot.Position));

        Assert.Null(Edited(new SceneEdit(SceneEditKind.Moved, 9, Vector2.One, false, false)));
        Assert.Null(Edited(new SceneEdit(SceneEditKind.Deleted, 3, default, false, false)));
        byte[] two = Encoding.UTF8.GetBytes(World.SplineKnotsWritten([new SplineKnot(Vector3.Zero), new SplineKnot(Vector3.One)]));
        Assert.Null(world.SceneEdited(spline, component, two, new SceneEdit(SceneEditKind.Deleted, 0, default, false, false)));
    }

    /// <summary>
    /// A knot's handles with its mode applied, as the curve is drawn with them: an Auto knot between two
    /// points along the way from the one before to the one after, a third of the way to each; a Mirrored
    /// knot's In is its Out turned round; a Broken knot's are as set; a Corner knot has none.
    /// </summary>
    [Fact]
    public void AKnotsHandlesFollowItsMode()
    {
        (Vector3 In, Vector3 Out)[] smooth = World.SplineHandles(
            [new SplineKnot(Vector3.Zero), new SplineKnot(new Vector3(3f, 0f, 0f)), new SplineKnot(new Vector3(3f, 3f, 0f))], closed: false);
        Vector3 way = Vector3.Normalize(new Vector3(1f, 1f, 0f));
        AssertNear(-way, smooth[1].In);
        AssertNear(way, smooth[1].Out);

        Vector3 handle = new(1f, 2f, 0f);
        (Vector3 In, Vector3 Out)[] set = World.SplineHandles(
        [
            new SplineKnot(Vector3.Zero, KnotMode.Mirrored, Vector3.One, handle),
            new SplineKnot(Vector3.UnitX, KnotMode.Broken, Vector3.UnitY, handle),
            new SplineKnot(new Vector3(2f, 0f, 0f), KnotMode.Corner, Vector3.One, handle),
        ], closed: false);
        Assert.Equal((-handle, handle), set[0]);
        Assert.Equal((Vector3.UnitY, handle), set[1]);
        Assert.Equal((Vector3.Zero, Vector3.Zero), set[2]);
    }

    /// <summary>
    /// A Spline's knots written as the engine reads them are read back as they were, every bit; a
    /// knot's missing handles are none; anything else - a list of numbers, a mode that is none, a
    /// position that is not three numbers, an object - is no knots.
    /// </summary>
    [Fact]
    public void KnotsAreWrittenAndReadAsJson()
    {
        SplineKnot[] knots =
        [
            new(new Vector3(0.1f, -2.5f, 1e-7f), KnotMode.Broken, new Vector3(1f / 3f, 0f, 0f), new Vector3(0f, float.MaxValue, 0f)),
            new(new Vector3(3f, 0f, 0f)),
        ];
        Assert.Equal(knots, World.SplineKnotsOf(Encoding.UTF8.GetBytes(World.SplineKnotsWritten(knots))));
        Assert.Equal([new SplineKnot(Vector3.One)], World.SplineKnotsOf("""[{ "position": [1.0, 1.0, 1.0] }]"""u8));

        Assert.Null(World.SplineKnotsOf("[1, 2]"u8));
        Assert.Null(World.SplineKnotsOf("""[{ "position": [0.0, 0.0, 0.0], "mode": "Wavy" }]"""u8));
        Assert.Null(World.SplineKnotsOf("""[{ "position": [0.0, 0.0] }]"""u8));
        Assert.Null(World.SplineKnotsOf("{}"u8));
        Assert.Null(World.SplineKnotsOf("not json"u8));
    }

    /// <summary>
    /// A Spline Follower names its spline by its id in a file, an entity field of the engine's, and as
    /// the game's frames run it is put where its Distance is along it, a Speed of 0 holding it there; a
    /// tween of its Distance, by its key in <c>Fields</c>, takes it along.
    /// </summary>
    [Fact]
    public void AFollowerIsPutAlongItsSplineAndATweenMovesIt()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": {{SceneDocument.CurrentVersion}},
              "assets": [],
              "entities": [
                { "id": 1, "name": "Track", "transform": {}, "components": { "Spline": { "knots": [{{Knot(0f, 0f, 0f, "Corner")}}, {{Knot(4f, 0f, 0f, "Corner")}}, {{Knot(4f, 4f, 0f, "Corner")}}] } } },
                { "id": 2, "name": "Cart", "transform": {}, "components": { "SplineFollower": { "spline": { "entity": 1 }, "speed": 0.0, "distance": 6.0, "end": "PingPong", "face_along": "Right" } } }
              ]
            }
            """), world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        ulong cart = loaded.Named["Cart"];
        Assert.Contains(world.HintsOf(world.ComponentByName("SplineFollower")!.Value), hint => hint is { Field: "spline", Entity: true });

        world.RunBevyFrame();
        Assert.True(world.TryRead(cart, out Transform there));
        AssertNear(new Vector3(4f, 2f, 0f), there.Translation);
        AssertNear(Vector3.UnitY, Vector3.Transform(Vector3.UnitX, there.Rotation));

        TweenId back = world.Tween(cart, Fields.SplineFollower.Distance, to: 2f, seconds: 0.05f);
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && world.StateOf(back) != TweenState.Done)
        {
            world.RunBevyFrame();
            Thread.Sleep(2);
        }

        world.RunBevyFrame();
        Assert.True(world.TryRead(cart, out Transform moved));
        AssertNear(new Vector3(2f, 0f, 0f), moved.Translation);
    }

    /// <summary>One knot as a scene file writes it.</summary>
    private static string Knot(float x, float y, float z, string mode = "Auto", float outX = 0f)
    {
        static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        return $$"""{ "position": [{{Number(x)}}, {{Number(y)}}, {{Number(z)}}], "mode": "{{mode}}", "handle_in": [0.0, 0.0, 0.0], "handle_out": [{{Number(outX)}}, 0.0, 0.0] }""";
    }

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-3f, $"expected {expected}, got {actual}");

    /// <summary>
    /// A world with assets holding a Spline made from <paramref name="components"/>, its transform
    /// <paramref name="transform"/>, its frame run, and an entity beside it with none.
    /// </summary>
    private (World World, ulong Spline, ulong Rock) Made(string components, string transform)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Spline", "transform": {{transform}}, "components": {{components}} },
                { "name": "Rock", "transform": {} }
              ]
            }
            """), world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        world.RunBevyFrame();
        return (world, loaded.Entities[0], loaded.Entities[1]);
    }
}
