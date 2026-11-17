using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Navigation.Tests;

/// <summary>
/// Navigation in 2D: a Nav Mesh Surface 2D baked from the Tilemaps under it, every cell painted floor
/// but the walls a collider meets, cut out as their outline is; the rectangle of its Size where it
/// collects no Tilemap, less the colliders that stand still; a path around a wall; an agent walking it
/// and turning its up the way it walks; an obstacle cut out once still; a link across a gap; the
/// window listing the surfaces in 2D and baking them; and what the Scene draws of them.
/// </summary>
public sealed partial class NavigationTests
{
    /// <summary>
    /// A floor twenty units by ten and a wall across it with a gap at its top: where the wall's
    /// Tilemap is met by a collider, a path from one side to the other goes up through the gap, and
    /// the wall's cells are off the navmesh; where it is not, its cells are floor, and the path straight.
    /// </summary>
    [Fact]
    public void ATilemapIsBakedAsItsCellsLessTheWallsAColliderMeets()
    {
        var statics = new Outlines2D();
        _world.Services.Add<IStaticGeometry2D>(statics);
        (ulong level, ulong walls) = Level2D();
        statics.Meeting.Add(walls);

        NavMeshSurface2D surface = Surface2D(level, new NavMeshSurface2D());
        Assert.True(NavigationEditing.Bake2D(_world, level, ref surface));
        Write(level, _surface2D, surface);
        Assert.Equal("scenes/Level/Level.abynav", _world.SceneLoader.Database.PathOf(surface.Baked.Id));
        Run();

        Navigation2D navigation = _world.Navigation2D();
        Assert.Equal([(level, 0)], navigation.Surfaces);
        NavPath2D around = navigation.FindPath(new Vector2(-5f, -3f), new Vector2(5f, -3f));
        Assert.True(around.Found && !around.Partial);
        Assert.True(around.Corners.Max(corner => corner.Y) > 2.4f, $"through the gap: {string.Join(", ", around.Corners)}");
        Assert.True(navigation.ClosestPoint(new Vector2(0.5f, -3f), out Vector2 moved));
        Assert.True(Vector2.Distance(moved, new Vector2(0.5f, -3f)) > 0.9f, $"the wall is off the navmesh: {moved}");
        Assert.True(navigation.ClosestPoint(new Vector2(11f, 0f), out Vector2 edge));
        Assert.InRange(edge.X, 9.2f, 9.6f);
        Assert.True(navigation.Raycast(new Vector2(-5f, -3f), new Vector2(5f, -3f), out Vector2 hit));
        Assert.InRange(hit.X, -1f, -0.4f);

        // Its Tilemap met by nothing, the wall is floor.
        statics.Meeting.Clear();
        Assert.True(NavigationEditing.Bake2D(_world, level, ref surface));
        Run();
        Assert.Equal(2, navigation.FindPath(new Vector2(-5f, -3f), new Vector2(5f, -3f)).Corners.Count);
    }

    /// <summary>
    /// A surface collecting no Tilemap is the rectangle of its Size about its entity, less the outline
    /// of each collider that stands still among what it collects; one sized nothing is not baked.
    /// </summary>
    [Fact]
    public void ASurfaceWithNoTilemapIsItsSizeLessTheColliders()
    {
        var statics = new Outlines2D();
        statics.Cuts.Add([new(98f, -1f), new(102f, -1f), new(102f, 1f), new(98f, 1f)]);
        _world.Services.Add<IStaticGeometry2D>(statics);
        ulong yard = Entity("Yard", new Vector3(100f, 0f, 0f));
        ulong post = Entity("Post", new Vector3(100f, 0f, 0f), yard);

        NavMeshSurface2D surface = Surface2D(yard, new NavMeshSurface2D { Size = new Vector2(10f, 6f) });
        Assert.True(NavigationEditing.Bake2D(_world, yard, ref surface));
        Write(yard, _surface2D, surface);
        Run();
        Assert.Contains(post, statics.Asked);

        Navigation2D navigation = _world.Navigation2D();
        NavPath2D around = navigation.FindPath(new Vector2(96f, 0f), new Vector2(104f, 0f));
        Assert.True(around.Found);
        Assert.True(around.Corners.Max(corner => MathF.Abs(corner.Y)) > 1.4f, $"around the post: {string.Join(", ", around.Corners)}");
        Assert.False(navigation.ClosestPoint(new Vector2(100f, 6f), out _), "nothing beyond its Size");

        // Mirrored, its floor still faces up.
        Transform mirrored = _world.ReadTransform(yard)!.Value;
        mirrored.ScaleX = -1f;
        _world.WriteTransform(yard, mirrored);
        _world.RunBevyFrame();
        Assert.True(NavigationEditing.Bake2D(_world, yard, ref surface));
        Run();
        Assert.True(navigation.FindPath(new Vector2(96f, 0f), new Vector2(104f, 0f)).Found);

        NavMeshSurface2D nothing = surface with { Size = Vector2.Zero, Baked = FileRef.None };
        Assert.False(NavigationEditing.Bake2D(_world, yard, ref nothing));
        Assert.True(nothing.Baked.IsNone);
    }

    /// <summary>
    /// An agent in 2D sent across the level walks up through the gap, never into the wall, its depth
    /// kept and its up turned the way it walks; at its destination it stops, arrived; as the game stops
    /// it is let go of.
    /// </summary>
    [Fact]
    public void AnAgent2DWalksAroundTheWallToItsDestination()
    {
        Baked2D();
        (Schedule playing, NavigationAgentsPlugin plugin) = Playing();
        using (playing)
        {
            ulong walker = Agent2D("Walker", new Vector3(-5f, -3f, 2f), new NavMeshAgent2D { Destination = new Vector2(5f, -3f), HasDestination = true, UpdateRotation = true });
            Assert.True(Play(playing, 900, () =>
            {
                Vector3 at = Where(walker);
                Assert.False(at.X is > -0.2f and < 1.2f && at.Y < 2.8f, $"{at} is in the wall");
                return Agent2DOf(walker).Arrived;
            }));

            Assert.InRange(Vector2.Distance(new Vector2(Where(walker).X, Where(walker).Y), new Vector2(5f, -3f)), 0f, 0.35f);
            Assert.Equal(2f, Where(walker).Z, 4);
            Assert.True(Agent2DOf(walker).OnNavMesh);
            Vector3 up = Up(walker);
            Assert.True(up.X > 0.3f && up.Y < 0f, $"its up {up}, not the way it last walked, down to the right");
            Assert.Equal(1, _world.Navigation2D().Walking);

            plugin.Stopping(_world);
            Assert.Equal(0, _world.Navigation2D().Walking);
        }
    }

    /// <summary>An agent in 2D whose Target names an entity walks to it, through the gap, and to where it is next as it moves on.</summary>
    [Fact]
    public void AnAgent2DFollowsItsTarget()
    {
        Baked2D();
        (Schedule playing, _) = Playing();
        using (playing)
        {
            ulong player = Entity("Player", new Vector3(5f, -3f, 0f));
            ulong follower = Agent2D("Follower", new Vector3(-5f, -3f, 0f), new NavMeshAgent2D { Target = new EntityRef(player), StoppingDistance = 1f });
            Assert.True(Play(playing, 900, () => Agent2DOf(follower).Arrived));
            Assert.InRange(Vector2.Distance(new Vector2(Where(follower).X, Where(follower).Y), new Vector2(5f, -3f)), 0f, 1.3f);

            Transform moved = _world.ReadTransform(player)!.Value;
            (moved.TranslationX, moved.TranslationY) = (5f, 3f);
            _world.WriteTransform(player, moved);
            Assert.True(Play(playing, 900, () => Agent2DOf(follower).Arrived && Where(follower).Y > 1f));
            Assert.InRange(Vector2.Distance(new Vector2(Where(follower).X, Where(follower).Y), new Vector2(5f, 3f)), 0f, 1.3f);
        }
    }

    /// <summary>An obstacle in 2D that carves is cut out once it has stood still, turned as its entity is; the cut goes as the game stops.</summary>
    [Fact]
    public void ACarvingObstacle2DIsCutOutOnceStill()
    {
        Baked2D();
        (Schedule playing, NavigationAgentsPlugin plugin) = Playing();
        using (playing)
        {
            // Four units along its X, turned an eighth about Z: up to the right.
            ulong gate = Entity("Gate", new Vector3(-5f, -2f, 0f));
            Transform turned = _world.ReadTransform(gate)!.Value;
            Quaternion eighth = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4f);
            turned.Rotation = System.Runtime.Intrinsics.Vector128.Create(eighth.X, eighth.Y, eighth.Z, eighth.W);
            _world.WriteTransform(gate, turned);
            _world.AddComponent(gate, _obstacle2D.Id);
            Write(gate, _obstacle2D, new NavMeshObstacle2D { Carve = true, Size = new Vector2(4f, 1f) });

            Navigation2D navigation = _world.Navigation2D();
            Play(playing, 10);
            Assert.Equal(0, navigation.Carved);
            Play(playing, 40);
            Assert.Equal(1, navigation.Carved);

            Vector2 along = new Vector2(-5f, -2f) + (new Vector2(1f, 1f) * 1.2f);
            Vector2 across = new Vector2(-5f, -2f) + (new Vector2(1f, -1f) * 1.2f);
            Assert.True(navigation.ClosestPoint(along, out Vector2 moved));
            Assert.True(Vector2.Distance(moved, along) > 0.6f, $"the gate is cut out up to the right: {moved}");
            Assert.True(navigation.ClosestPoint(across, out Vector2 kept));
            Assert.InRange(Vector2.Distance(kept, across), 0f, 0.1f);

            plugin.Stopping(_world);
            Assert.Equal(0, navigation.Carved);
        }
    }

    /// <summary>Two floors with a gap between, a link in 2D across it: a path crosses it, and an agent sent over walks across it to the far side.</summary>
    [Fact]
    public void AnAgent2DCrossesALinkOverAGap()
    {
        ulong level = Entity("Islands", Vector3.Zero);
        Tilemap("Left", level, Cells(-10, -2, -3, 3));
        Tilemap("Right", level, Cells(2, 10, -3, 3));
        ulong bridge = Entity("Bridge", Vector3.Zero, level);
        _world.AddComponent(bridge, _link2D.Id);
        Write(bridge, _link2D, new NavMeshLink2D { Start = new Vector2(-2.8f, 0f), End = new Vector2(2.8f, 0f) });

        NavMeshSurface2D surface = Surface2D(level, new NavMeshSurface2D());
        Assert.True(NavigationEditing.Bake2D(_world, level, ref surface));
        Write(level, _surface2D, surface);
        Run();
        NavPath2D across = _world.Navigation2D().FindPath(new Vector2(-6f, 0f), new Vector2(6f, 0f));
        Assert.True(across.Found && !across.Partial, "across the link");

        (Schedule playing, _) = Playing();
        using (playing)
        {
            ulong walker = Agent2D("Walker", new Vector3(-6f, 0f, 0f), new NavMeshAgent2D { Destination = new Vector2(6f, 0f), HasDestination = true });
            bool linked = false;
            Assert.True(Play(playing, 900, () =>
            {
                linked |= Agent2DOf(walker).OnLink;
                return Agent2DOf(walker).Arrived;
            }));
            Assert.True(linked, "it was on the link");
            Assert.InRange(Where(walker).X, 5.6f, 6.4f);
        }
    }

    /// <summary>
    /// The window lists a surface in 2D beside those in 3D, and Bake All bakes it; a picked surface's
    /// navmesh is drawn in front of it on the XY plane; a picked agent in 2D as a circle with the path
    /// it would take; a picked obstacle as its box, and a picked link as its line and rings.
    /// </summary>
    [Fact]
    public void TheWindowAndTheSceneShowTheSurfacesIn2D()
    {
        var statics = new Outlines2D();
        _world.Services.Add<IStaticGeometry2D>(statics);
        (ulong level, ulong walls) = Level2D();
        statics.Meeting.Add(walls);
        Surface2D(level, new NavMeshSurface2D());
        using var editing = new Schedule(_world) { DrawsGizmos = true };
        editing.AddPlugin(new NavigationEditing());

        RunBoth(editing);
        EditorWindowItem window = Assert.Single(_world.EditorWindows);
        byte[] state = MemoryMarshal.AsBytes<NavigationView>([new NavigationView()]).ToArray();
        var ui = new Drawn();
        Assert.True(_world.DrawEditorWindow(window, ui, state));
        Assert.Equal($"row Level   Humanoid · not baked Warning {level}", ui.Said[2]);
        ui.Commands["Bake All"](_world);
        Assert.False(Read2D(level).Baked.IsNone);

        _world.Select([level], new ulong[1]);
        RunBoth(editing);
        ui = new Drawn();
        Assert.True(_world.DrawEditorWindow(window, ui, state));
        Assert.Matches(@"^row Level   Humanoid · \d+ polygons Check " + level + "$", ui.Said[2]);
        Assert.Equal("command Bake Selected", ui.Said[4]);

        ulong walker = Agent2D("Walker", new Vector3(-5f, -3f, 0f), new NavMeshAgent2D { Destination = new Vector2(5f, -3f), HasDestination = true });
        _world.Select([walker], new ulong[1]);
        List<GizmoSegment> lines = [];
        RunBoth(editing);
        editing.Drawn(lines);
        Assert.Equal(24, lines.Count(line => line.FromColor == NavigationEditing.AgentColor));
        List<GizmoSegment> path = [.. lines.Where(line => line.FromColor == NavigationEditing.PathColor)];
        Assert.True(path.Count > 16 + 2, "the path it would take, through the gap, and its end");
        Assert.Contains(path, line => line.From.Y > 2.4f);
        Assert.All(path, line => Assert.Equal(NavigationEditing.Lift, line.From.Z, 4));

        ulong crate = Entity("Crate", new Vector3(-6f, 0f, 0f));
        _world.AddComponent(crate, _obstacle2D.Id);
        Write(crate, _obstacle2D, new NavMeshObstacle2D { Carve = true });
        ulong bridge = Entity("Bridge", new Vector3(6f, 0f, 0f));
        _world.AddComponent(bridge, _link2D.Id);
        Write(bridge, _link2D, new NavMeshLink2D { BothWays = false });
        _world.Select([crate, bridge], new ulong[2]);
        RunBoth(editing);
        editing.Drawn(lines);
        Assert.Equal(4, lines.Count(line => line.FromColor == NavigationEditing.CarveColor));
        Assert.Equal(1 + 16 + 16 + 2, lines.Count(line => line.FromColor == NavigationEditing.LinkColor));
    }

    /// <summary>A loop with a hole in it is cut into slabs that cover it and leave the hole out, a slab joined with the one above it along the same sides.</summary>
    [Fact]
    public void AnOutlineIsCutIntoConvexSlabs()
    {
        // A square ring: four by four, a hole two by two in its middle, wound as Physics 2D winds them.
        Vector2[] outer = [new(0f, 0f), new(4f, 0f), new(4f, 4f), new(0f, 4f)];
        Vector2[] hole = [new(1f, 1f), new(1f, 3f), new(3f, 3f), new(3f, 1f)];
        List<Vector2[]> slabs = NavigationEditing.Slabs([outer, hole]);

        Assert.Equal(4, slabs.Count);
        Assert.Equal(12f, slabs.Sum(Area2D), 4);
        Assert.All(slabs, slab => Assert.True(Area2D(slab) > 0f, "counter-clockwise"));
        Assert.DoesNotContain(slabs, slab => Inside(slab, new Vector2(2f, 2f)));
        Assert.Contains(slabs, slab => Inside(slab, new Vector2(0.5f, 2f)));

        // Two walls apart, one taller: the taller is one slab from its bottom to its top, though the other's corners cut across it.
        Assert.Equal(2, NavigationEditing.Slabs([[new(0f, 0f), new(1f, 0f), new(1f, 3f), new(0f, 3f)], [new(2f, 1f), new(3f, 1f), new(3f, 2f), new(2f, 2f)]]).Count);

        // A slanted side: a triangle is one slab come to a point.
        Vector2[] wedge = Assert.Single(NavigationEditing.Slabs([[new(0f, 0f), new(2f, 0f), new(0f, 2f)]]));
        Assert.Equal(2f, Area2D(wedge), 4);
    }

    /// <summary>Cells are joined along each row and up the rows above where they span the same.</summary>
    [Fact]
    public void CellsAreJoinedIntoRectangles()
    {
        // An L: a row of three, a column of two over its left end, and a cell apart.
        List<(Vector2 Min, Vector2 Max)> joined = NavigationEditing.Rectangles([(0, 0), (1, 0), (2, 0), (0, 1), (0, 2), (5, 5)]);
        Assert.Equal(3, joined.Count);
        Assert.Contains((new Vector2(0f, 0f), new Vector2(3f, 1f)), joined);
        Assert.Contains((new Vector2(0f, 1f), new Vector2(1f, 3f)), joined);
        Assert.Contains((new Vector2(5f, 5f), new Vector2(6f, 6f)), joined);

        // A block of four rows, one rectangle.
        Assert.Equal([(new Vector2(-2f, -2f), new Vector2(2f, 2f))], NavigationEditing.Rectangles(Cells(-2, 2, -2, 2)));
    }

    /// <summary>Colliders as a physics package gives them: the outlines it is told of, and the Tilemaps it meets.</summary>
    private sealed class Outlines2D : IStaticGeometry2D
    {
        public List<Vector2[]> Cuts { get; } = [];

        public HashSet<ulong> Meeting { get; } = [];

        public List<ulong> Asked { get; } = [];

        public IReadOnlyList<Vector2[]> StaticOutlines(World world, IReadOnlyCollection<ulong> entities)
        {
            Asked.AddRange(entities);
            return Cuts;
        }

        public bool MeetsTiles(World world, ulong entity) => Meeting.Contains(entity);
    }

    /// <summary>
    /// The level: a Level entity, a floor Tilemap under it twenty units by ten about its middle, and
    /// a wall Tilemap a cell wide at x 0 from its bottom to y 3, leaving a gap of two at the top.
    /// </summary>
    private (ulong Level, ulong Walls) Level2D()
    {
        ulong level = Entity("Level", Vector3.Zero);
        Tilemap("Floor", level, Cells(-10, 10, -5, 5));
        ulong walls = Tilemap("Walls", level, Cells(0, 1, -5, 3));
        return (level, walls);
    }

    /// <summary>The level with its surface baked and loaded, its walls met.</summary>
    private ulong Baked2D()
    {
        var statics = new Outlines2D();
        _world.Services.Add<IStaticGeometry2D>(statics);
        (ulong level, ulong walls) = Level2D();
        statics.Meeting.Add(walls);
        NavMeshSurface2D surface = Surface2D(level, new NavMeshSurface2D());
        Assert.True(NavigationEditing.Bake2D(_world, level, ref surface));
        Write(level, _surface2D, surface);
        Run();
        return level;
    }

    /// <summary>Every cell from <paramref name="left"/> up to <paramref name="right"/>, and from <paramref name="bottom"/> up to <paramref name="top"/>.</summary>
    private static List<(int X, int Y)> Cells(int left, int right, int bottom, int top) =>
        [.. Enumerable.Range(left, right - left).SelectMany(x => Enumerable.Range(bottom, top - bottom).Select(y => (x, y)))];

    /// <summary>A Tilemap of a unit's tiles under <paramref name="parent"/>, the cells given painted.</summary>
    private ulong Tilemap(string name, ulong parent, IEnumerable<(int X, int Y)> cells)
    {
        ulong map = Entity(name, Vector3.Zero, parent);
        _world.AddComponent(map, _world.ComponentByName("Tilemap")!.Value);
        _world.RunBevyFrame();
        _world.Tilemaps.SetTiles(map, [.. cells.Select(cell => new PlacedTile(cell.X, cell.Y, new Tile(1)))]);
        _world.RunBevyFrame();
        return map;
    }

    private NavMeshSurface2D Surface2D(ulong entity, NavMeshSurface2D surface)
    {
        _world.AddComponent(entity, _surface2D.Id);
        Write(entity, _surface2D, surface);
        return surface;
    }

    private NavMeshSurface2D Read2D(ulong entity)
    {
        Span<byte> bytes = stackalloc byte[ComponentType<NavMeshSurface2D>.Size];
        _world.ReadComponent(entity, _surface2D.Id, bytes);
        return MemoryMarshal.Read<NavMeshSurface2D>(bytes);
    }

    private ulong Agent2D(string name, Vector3 at, NavMeshAgent2D agent)
    {
        ulong entity = Entity(name, at);
        _world.AddComponent(entity, _agent2D.Id);
        Write(entity, _agent2D, agent);
        return entity;
    }

    private NavMeshAgent2D Agent2DOf(ulong entity)
    {
        Span<byte> bytes = stackalloc byte[ComponentType<NavMeshAgent2D>.Size];
        _world.ReadComponent(entity, _agent2D.Id, bytes);
        return MemoryMarshal.Read<NavMeshAgent2D>(bytes);
    }

    /// <summary>Where an entity's +Y points.</summary>
    private Vector3 Up(ulong entity)
    {
        Transform placed = _world.ReadTransform(entity)!.Value;
        return Vector3.Transform(Vector3.UnitY, new Quaternion(placed.RotationX, placed.RotationY, placed.RotationZ, placed.RotationW));
    }

    private static float Area2D(Vector2[] outline)
    {
        float twice = 0f;
        for (int at = 0; at < outline.Length; at++)
        {
            (Vector2 a, Vector2 b) = (outline[at], outline[(at + 1) % outline.Length]);
            twice += (a.X * b.Y) - (b.X * a.Y);
        }

        return twice / 2f;
    }

    /// <summary>Whether a point is inside a convex outline wound counter-clockwise.</summary>
    private static bool Inside(Vector2[] convex, Vector2 point)
    {
        for (int at = 0; at < convex.Length; at++)
        {
            (Vector2 a, Vector2 b) = (convex[at], convex[(at + 1) % convex.Length]);
            if (((b.X - a.X) * (point.Y - a.Y)) - ((b.Y - a.Y) * (point.X - a.X)) < 0f)
            {
                return false;
            }
        }

        return true;
    }
}
