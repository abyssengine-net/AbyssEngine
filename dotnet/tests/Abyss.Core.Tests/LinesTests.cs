using System.Numerics;
using System.Text;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Lines from C#: a Line's points set all at once and one by its place through <c>world.Lines</c>,
/// and read; and its points edited in the Scene view by the engine itself, as JSON, dots flat and
/// points picked one at a time in 3D.
/// </summary>
public sealed class LinesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-lines-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public LinesTests() => Directory.CreateDirectory(_root);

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
    /// A Line's points set all at once and one by its place are what it reads back, into a span too
    /// short as many as it holds, all counted; a place past its last, an entity with no Line and an id
    /// that packs no entity are refused, and an entity with no Line has none.
    /// </summary>
    [Fact]
    public void CodeSetsALinesPointsAndReadsThem()
    {
        (World world, ulong line, ulong rock) = Made("""{ "Line": {} }""");
        Assert.Equal([Vector3.Zero, Vector3.UnitX], world.Lines.Points(line));

        world.Lines.SetPoints(line, [new Vector3(1f, 2f, 3f), new Vector3(4f, 5f, 6f), new Vector3(7f, 8f, 9f)]);
        world.Lines.SetPoint(line, 2, new Vector3(0f, 0f, -1f));
        Assert.Equal([new Vector3(1f, 2f, 3f), new Vector3(4f, 5f, 6f), new Vector3(0f, 0f, -1f)], world.Lines.Points(line));
        Span<Vector3> one = [new Vector3(9f)];
        Assert.Equal(3, world.Lines.Points(line, one));
        Assert.Equal(new Vector3(1f, 2f, 3f), one[0]);

        Assert.Equal(AbyssStatus.LinePointOutOfRange, Assert.Throws<AbyssException>(() => world.Lines.SetPoint(line, 3, Vector3.One)).Status);
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Lines.SetPoint(line, -1, Vector3.One));
        Assert.Equal(AbyssStatus.ComponentNotPresent, Assert.Throws<AbyssException>(() => world.Lines.SetPoints(rock, [Vector3.One])).Status);
        Assert.Empty(world.Lines.Points(rock));
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Lines.Points(0UL)).Status);
    }

    /// <summary>
    /// The engine edits a Line's points itself, its button Edit Points, as its <c>points</c> choice:
    /// flat, a dot each on its XY plane and a line between each two, round back to its first with
    /// Loop, deletable while more than two; in 3D picked one at a time, a point each and a line in 3D
    /// between each two; in World Space in the world's units. Drawn along a spline, none.
    /// </summary>
    [Fact]
    public void TheEngineSaysALinesHandles()
    {
        (World world, ulong line, _) = Made("""{ "Line": { "flat": true, "points": [[0.0,0.0,0.5],[1.0,0.0,0.5],[1.0,1.0,0.5]] } }""");
        SceneEditable editable = Assert.Single(world.EditableInScene, each => each.Button == "Edit Points");
        Assert.Equal(World.LinePoints, editable.Choice);
        byte[] bytes = world.SceneEditBytes(line, editable.Component)!;
        Assert.Equal([new Vector3(0f, 0f, 0.5f), new Vector3(1f, 0f, 0.5f), new Vector3(1f, 1f, 0.5f)], World.LinePointsOf(bytes));

        var handles = new SceneEditHandles();
        Assert.True(world.SceneHandles(line, editable.Component, bytes, handles));
        Assert.Equal([Vector2.Zero, Vector2.UnitX, Vector2.One], handles.Dots);
        Assert.Equal(2, handles.Lines.Count);
        Assert.True(handles.Deletable && !handles.PickOne && !handles.InWorld);

        (World round, ulong ring, _) = Made("""{ "Line": { "flat": true, "looping": true, "world_space": true, "points": [[0.0,0.0,0.0],[1.0,0.0,0.0],[1.0,1.0,0.0]] } }""");
        Assert.True(round.SceneHandles(ring, editable.Component, round.SceneEditBytes(ring, editable.Component)!, handles));
        Assert.Equal(3, handles.Lines.Count);
        Assert.True(handles.InWorld);

        (World deep, ulong rope, _) = Made("""{ "Line": { "world_space": true } }""");
        Assert.True(deep.SceneHandles(rope, editable.Component, deep.SceneEditBytes(rope, editable.Component)!, handles));
        Assert.True(handles.PickOne && !handles.Deletable && handles.InWorld);
        Assert.Equal([Vector3.Zero, Vector3.UnitX], handles.Points);
        Assert.Equal([(Vector3.Zero, Vector3.UnitX)], handles.Spans);
        Assert.Empty(handles.Dots);

        (World railed, ulong rail, _) = Made("""{ "Line": { "along_spline": true, "smoothness": 8 }, "Spline": {} }""");
        Assert.False(railed.SceneHandles(rail, editable.Component, railed.SceneEditBytes(rail, editable.Component)!, new SceneEditHandles()), "drawn along its Spline, not its points");
    }

    /// <summary>
    /// What an edit makes of a Line's points, nothing written: a dot dragged keeps its Z, one added on
    /// a line takes the middle of its ends' Z, a point moved or added is where it is said to be, and one
    /// deleted goes where more than two are left; an edit of a point that is not there is none.
    /// </summary>
    [Fact]
    public void TheEngineSaysWhatAnEditMakesOfALinesPoints()
    {
        (World world, ulong line, _) = Made("""{ "Line": { "points": [[0.0,0.0,0.0],[2.0,0.0,2.0],[2.0,2.0,4.0]] } }""");
        ComponentId component = Assert.Single(world.EditableInScene, each => each.Button == "Edit Points").Component;
        byte[] from = world.SceneEditBytes(line, component)!;
        List<Vector3>? Edited(SceneEdit edit) => world.SceneEdited(line, component, from, edit) is { } after ? World.LinePointsOf(after) : null;

        Assert.Equal(new Vector3(5f, 6f, 2f), Edited(new SceneEdit(SceneEditKind.Moved, 1, new Vector2(5f, 6f), false, false))![1]);
        Assert.Equal(new Vector3(1f, 1f, 1f), Edited(new SceneEdit(SceneEditKind.Added, 0, new Vector2(1f, 1f), false, false))![1]);
        Assert.Equal(new Vector3(7f, 8f, 9f), Edited(new SceneEdit(SceneEditKind.PointMoved, 2, default, false, false) { Point = new Vector3(7f, 8f, 9f) })![2]);
        List<Vector3> grown = Edited(new SceneEdit(SceneEditKind.PointAdded, 1, default, false, false) { Point = new Vector3(3f, 3f, 3f) })!;
        Assert.Equal((4, new Vector3(3f, 3f, 3f)), (grown.Count, grown[2]));
        Assert.Equal([Vector3.Zero, new Vector3(2f, 2f, 4f)], Edited(new SceneEdit(SceneEditKind.PointDeleted, 1, default, false, false)));
        Assert.Null(Edited(new SceneEdit(SceneEditKind.Moved, 3, Vector2.One, false, false)));

        byte[] two = Encoding.UTF8.GetBytes(World.LinePointsWritten([Vector3.Zero, Vector3.One]));
        Assert.Null(world.SceneEdited(line, component, two, new SceneEdit(SceneEditKind.Deleted, 0, default, false, false)));
    }

    /// <summary>A world with assets holding a Line made from <paramref name="components"/>, and an entity beside it with none.</summary>
    private (World World, ulong Line, ulong Rock) Made(string components)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Line", "transform": {}, "components": {{components}} },
                { "name": "Rock", "transform": {} }
              ]
            }
            """), world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        world.RunBevyFrame();
        return (world, loaded.Entities[0], loaded.Entities[1]);
    }
}
