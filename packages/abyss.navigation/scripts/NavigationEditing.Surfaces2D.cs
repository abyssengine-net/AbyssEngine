using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core;

namespace Abyss.Navigation;

/// <remarks>
/// <para>
/// Navigation in 2D in the editor: a <see cref="NavMeshSurface2D"/> baked by Bake on its menu in the
/// Inspector, or with every other by the Navigation window, which lists them too; its navmesh, its
/// agents, obstacles and links drawn in the Scene on the XY plane, as the 3D ones are on the floor.
/// </para>
/// <para>
/// <b>A bake in 2D</b> takes the floor from the Tilemaps the surface collects: every cell painted,
/// rows of them joined into rectangles. Where a Tilemap's tiles are met by a collider that stands
/// still, the outline Physics 2D meets them by is cut out of the floor, so walls are as their tiles'
/// shapes draw them; so are the outlines of the other colliders that stand still
/// (<see cref="IStaticGeometry2D"/>). Recast takes what it cuts out as convex shapes, so each outline is
/// cut along its corners' heights into slabs, a slab joined with the one above it along the same two sides.
/// </para>
/// </remarks>
public sealed partial class NavigationEditing
{
    /// <summary>How far below and above the floor what a bake in 2D cuts out reaches, in Recast's space.</summary>
    private const float CutReach = 1f;

    private readonly List<(ulong Entity, NavMeshSurface2D Surface)> _surfaces2D = [];
    private readonly Dictionary<ulong, (int Version, float Depth)> _drawn2D = [];

    /// <summary>Bakes the navmesh of the surface in 2D on <paramref name="entity"/>, which names its file after; said in the log where it cannot.</summary>
    /// <returns>Whether it was baked.</returns>
    internal static bool Bake2D(World world, ulong entity, ref NavMeshSurface2D surface)
    {
        string name = Named2D(world, entity);
        NavAgentType3D agent = world.Settings<NavigationSettings>().AgentType(surface.AgentType);
        string? path = PathFor(world, entity, surface.Baked, out string? why);
        if (path is null)
        {
            Log.Warning($"Navigation: {name} was not baked: {why}");
            return false;
        }

        Gathered2D gathered = Gather2D(world, entity, surface);
        if (gathered.Triangles.Length == 0)
        {
            string what = gathered.Tilemaps > 0 ? "its Tilemaps have no tile painted" : "it collects no Tilemap on its layers, and its Size is nothing";
            Log.Warning($"Navigation: {name} was not baked: {what}.");
            return false;
        }

        byte[] data;
        int polygons;
        try
        {
            data = NavMesh3D.BakeOutlines(gathered.Vertices, gathered.Triangles, [], gathered.Cuts, gathered.Links, agent.Bake());
            using NavMesh3D baked = NavMesh3D.Load(data);
            polygons = baked.Polygons;
        }
        catch (Exception refused) when (refused is InvalidOperationException or ArgumentException or InvalidDataException)
        {
            Log.Warning($"Navigation: {name} was not baked: {refused.Message}");
            return false;
        }

        surface.Baked = world.SaveAssetFile(path, NavMeshFile.Write(agent, data));
        if (world.Services.TryGet(out Navigation2D? navigation))
        {
            navigation.Forget(entity);
        }

        string from = gathered.Tilemaps switch
        {
            0 => "its Size",
            1 => "a Tilemap",
            int many => $"{many} Tilemaps",
        };
        string links = gathered.Links.Length > 0 ? $" and {gathered.Links.Select(link => link.Id).Distinct().Count()} links" : string.Empty;
        Log.Info($"Navigation: {name} baked for {agent.Name}, {polygons} polygons from {from}{links}, in {path}.");
        return true;
    }

    /// <summary>Has the surface in 2D on <paramref name="entity"/> name no bake.</summary>
    internal static void Clear2D(World world, ulong entity, ref NavMeshSurface2D surface) => surface.Baked = FileRef.None;

    /// <summary>
    /// What <paramref name="surface"/> on <paramref name="entity"/> is baked from, in Recast's space: the
    /// floor's triangles, three corners' indices each - the cells painted on the Tilemaps it collects,
    /// or the rectangle of its Size where it collects none - what is cut out of it, and the ways across
    /// of its <see cref="NavMeshLink2D"/>s.
    /// </summary>
    internal static Gathered2D Gather2D(World world, ulong entity, in NavMeshSurface2D surface)
    {
        List<ulong> collected = Collected(world, entity, surface.Layers, surface.Collect == NavMeshCollect2D.Scene);
        ComponentId global = world.GlobalTransform().Id;
        world.Services.TryGet(out IStaticGeometry2D? statics);
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var cuts = new List<Recast.Volume>();
        int tilemaps = 0;
        if (world.ComponentByName("Tilemap") is { } tilemap)
        {
            foreach (ulong one in collected.Where(one => world.ComponentsOf(one).Contains(tilemap)))
            {
                IReadOnlyList<PlacedTile> tiles = world.Tilemaps.Tiles(one);
                tilemaps++;
                Vector2 size = world.Tilemaps.TileSize(one);
                GlobalTransform placed = Placed(world, one, global);
                foreach ((Vector2 min, Vector2 max) in Rectangles(tiles.Where(tile => !tile.Tile.IsNone).Select(tile => (tile.X, tile.Y))))
                {
                    Floor(vertices, triangles, placed, min * size, max * size);
                }

                if (statics?.MeetsTiles(world, one) == true)
                {
                    IEnumerable<IReadOnlyList<Vector2>> loops = world.Tilemaps.Outlines(one, out _).Where(line => line.Closed && !line.OneWay).Select(line => line.Points);
                    foreach (Vector2[] slab in Slabs(loops))
                    {
                        cuts.Add(Cut([.. slab.Select(corner => On(placed, corner))]));
                    }
                }
            }
        }

        if (tilemaps == 0)
        {
            Vector2 half = Vector2.Abs(surface.Size) / 2f;
            if (half.X > 0f && half.Y > 0f)
            {
                Floor(vertices, triangles, Placed(world, entity, global), -half, half);
            }
        }

        foreach (Vector2[] outline in statics?.StaticOutlines(world, collected) ?? [])
        {
            cuts.Add(Cut(outline));
        }

        var links = new List<NavMeshBakeLink3D>();
        uint linked = 0;
        float radius = MathF.Max(world.Settings<NavigationSettings>().AgentType(surface.AgentType).Radius, 0.1f);
        ComponentId link = world.Component<NavMeshLink2D>().Id;
        foreach (ulong one in collected.Where(one => world.ComponentsOf(one).Contains(link)))
        {
            NavMeshLink2D across = Read<NavMeshLink2D>(world, one);
            if (across.Area == NavigationSettings.NotWalkable)
            {
                continue;
            }

            GlobalTransform placed = Placed(world, one, global);
            uint id = linked++;
            Vector3 start = Plane2D.ToRecast(On(placed, across.Start));
            Vector3 end = Plane2D.ToRecast(On(placed, across.End));
            links.AddRange(Widths(start, end, across.Width, radius, Plane2D.ToRecast(Navigation2D.Flat(placed.AxisX)))
                .Select(ends => new NavMeshBakeLink3D(ends.Start, ends.End, radius, across.Area, across.BothWays, id)));
        }

        return new Gathered2D([.. vertices], [.. triangles], [.. cuts], [.. links], tilemaps);
    }

    /// <summary>What a surface in 2D is baked from; see <see cref="Gather2D"/>.</summary>
    internal sealed record Gathered2D(Vector3[] Vertices, int[] Triangles, Recast.Volume[] Cuts, NavMeshBakeLink3D[] Links, int Tilemaps);

    /// <summary>
    /// The cells, as few rectangles as rows make them: each row's runs of cells side by side, a run
    /// joined with the same run in the rows above it. Each from its lowest corner to its highest, in cells.
    /// </summary>
    internal static List<(Vector2 Min, Vector2 Max)> Rectangles(IEnumerable<(int X, int Y)> cells)
    {
        var made = new List<(Vector2 Min, Vector2 Max)>();
        var open = new Dictionary<(int From, int To), (int Bottom, int Top)>();
        foreach (IGrouping<int, int> row in cells.Distinct().GroupBy(cell => cell.Y, cell => cell.X).OrderBy(row => row.Key))
        {
            var next = new Dictionary<(int From, int To), (int Bottom, int Top)>();
            int[] xs = [.. row.Order()];
            for (int first = 0, last = 0; first < xs.Length; first = last + 1)
            {
                for (last = first; last + 1 < xs.Length && xs[last + 1] == xs[last] + 1; last++)
                {
                }

                (int, int) run = (xs[first], xs[last]);
                next[run] = open.TryGetValue(run, out (int Bottom, int Top) below) && below.Top == row.Key - 1 ? (below.Bottom, row.Key) : (row.Key, row.Key);
            }

            foreach (((int from, int to), (int bottom, int top)) in open)
            {
                if (!next.TryGetValue((from, to), out (int Bottom, int Top) going) || going.Bottom != bottom)
                {
                    made.Add((new Vector2(from, bottom), new Vector2(to + 1, top + 1)));
                }
            }

            open = next;
        }

        made.AddRange(open.Select(pair => (new Vector2(pair.Key.From, pair.Value.Bottom), new Vector2(pair.Key.To + 1, pair.Value.Top + 1))));
        return made;
    }

    /// <summary>
    /// What <paramref name="loops"/> enclose, as convex pieces: cut at each corner's height into slabs,
    /// each slab's sides paired from the left, inside between each pair, and a piece joined with the one
    /// above it between the same two sides. Each piece four corners, counter-clockwise: its bottom left,
    /// bottom right, top right and top left, two the same where it comes to a point.
    /// </summary>
    internal static List<Vector2[]> Slabs(IEnumerable<IReadOnlyList<Vector2>> loops)
    {
        var sides = new List<(Vector2 Low, Vector2 High)>();
        var heights = new SortedSet<float>();
        foreach (IReadOnlyList<Vector2> loop in loops)
        {
            for (int at = 0; at < loop.Count; at++)
            {
                (Vector2 a, Vector2 b) = (loop[at], loop[(at + 1) % loop.Count]);
                heights.Add(a.Y);
                if (a.Y != b.Y)
                {
                    sides.Add(a.Y < b.Y ? (a, b) : (b, a));
                }
            }
        }

        sides.Sort((a, b) => a.Low.Y.CompareTo(b.Low.Y));
        float[] levels = [.. heights];
        var pieces = new List<Vector2[]>();
        var open = new Dictionary<(int Left, int Right), int>();
        var crossing = new List<int>();
        int coming = 0;
        for (int level = 0; level + 1 < levels.Length; level++)
        {
            (float low, float high) = (levels[level], levels[level + 1]);
            float middle = (low + high) / 2f;
            while (coming < sides.Count && sides[coming].Low.Y < middle)
            {
                crossing.Add(coming++);
            }

            crossing.RemoveAll(side => sides[side].High.Y < middle);
            crossing.Sort((a, b) => XAt(sides[a], middle).CompareTo(XAt(sides[b], middle)));
            var next = new Dictionary<(int Left, int Right), int>();
            for (int at = 0; at + 1 < crossing.Count; at += 2)
            {
                (int left, int right) = (crossing[at], crossing[at + 1]);
                var top = (Left: new Vector2(XAt(sides[left], high), high), Right: new Vector2(XAt(sides[right], high), high));
                if (open.TryGetValue((left, right), out int piece))
                {
                    (pieces[piece][2], pieces[piece][3]) = (top.Right, top.Left);
                }
                else
                {
                    piece = pieces.Count;
                    pieces.Add([new Vector2(XAt(sides[left], low), low), new Vector2(XAt(sides[right], low), low), top.Right, top.Left]);
                }

                next[(left, right)] = piece;
            }

            open = next;
        }

        return pieces;
    }

    private static float XAt((Vector2 Low, Vector2 High) side, float y) =>
        side.Low.X + ((side.High.X - side.Low.X) * (y - side.Low.Y) / (side.High.Y - side.Low.Y));

    /// <summary>A rectangle of floor, in an entity's own units, as two triangles in Recast's space, counter-clockwise seen from above there however the entity is turned or mirrored.</summary>
    private static void Floor(List<Vector3> vertices, List<int> triangles, in GlobalTransform placed, Vector2 min, Vector2 max)
    {
        int first = vertices.Count;
        Vector2 x = Navigation2D.Flat(placed.AxisX);
        Vector2 y = Navigation2D.Flat(placed.AxisY);
        Vector2[] corners = [new(min.X, min.Y), new(max.X, min.Y), new(max.X, max.Y), new(min.X, max.Y)];
        if ((x.X * y.Y) - (x.Y * y.X) < 0f)
        {
            Array.Reverse(corners);
        }

        foreach (Vector2 corner in corners)
        {
            vertices.Add(Plane2D.ToRecast(On(placed, corner)));
        }

        triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
    }

    /// <summary>What a bake in 2D cuts out of the floor: a convex outline in the world, reaching above and below the floor.</summary>
    private static Recast.Volume Cut(ReadOnlySpan<Vector2> outline)
    {
        Span<Vector2> seen = stackalloc Vector2[outline.Length];
        for (int at = 0; at < outline.Length; at++)
        {
            Vector3 there = Plane2D.ToRecast(outline[at]);
            seen[at] = new Vector2(there.X, there.Z);
        }

        return NavMesh3D.Prism(seen, -CutReach, CutReach, NavigationSettings.NotWalkable);
    }

    /// <summary>A point in an entity's own units on the world's XY plane, where its GlobalTransform puts it.</summary>
    private static Vector2 On(in GlobalTransform placed, Vector2 point) =>
        (Navigation2D.Flat(placed.AxisX) * point.X) + (Navigation2D.Flat(placed.AxisY) * point.Y) + Navigation2D.Flat(placed.Translation);

    /// <summary>Every surface in 2D of the world, with its entity, as they are now.</summary>
    internal static List<(ulong Entity, NavMeshSurface2D Surface)> SurfacesOf2D(World world)
    {
        var found = new List<(ulong, NavMeshSurface2D)>();
        using Query query = world.CreateQuery(world.Component<NavMeshSurface2D>().Read());
        foreach (Chunk chunk in query.Resolve())
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshSurface2D> surfaces = chunk.GetReadOnlySpan<NavMeshSurface2D>(0);
            for (int at = 0; at < entities.Length; at++)
            {
                found.Add((entities[at], surfaces[at]));
            }
        }

        return found;
    }

    private static void Write2D(World world, ulong entity, in NavMeshSurface2D surface) =>
        world.WriteComponent(entity, world.Component<NavMeshSurface2D>().Id, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<NavMeshSurface2D>(in surface)));

    private static string Named2D(World world, ulong entity) => world.EntityName(entity) is { Length: > 0 } name ? name : "a Nav Mesh Surface 2D";

    private void Build2D(Schedule schedule)
    {
        World world = schedule.World;
        schedule.ChoicesInEditor<NavMeshSurface2D>(nameof(NavMeshSurface2D.AgentType), AgentTypeNames);
        schedule.ChoicesInEditor<NavMeshAgent2D>(nameof(NavMeshAgent2D.AgentType), AgentTypeNames);
        schedule.ChoicesInEditor<NavMeshLink2D>(nameof(NavMeshLink2D.Area), AreaNames);
        schedule.MaskInEditor<NavMeshAgent2D>(nameof(NavMeshAgent2D.AreaMask), MaskNames);
        schedule.ComponentMenu<NavMeshSurface2D>("Bake", static (World world, ulong entity, ref NavMeshSurface2D surface) => Bake2D(world, entity, ref surface));
        schedule.ComponentMenu<NavMeshSurface2D>("Clear", Clear2D);
        schedule.EditInScene(
            EditLink,
            static (World _, ulong _, in NavMeshLink2D link, SceneEditHandles handles) =>
            {
                handles.Color = LinkColor;
                handles.Dot(link.Start);
                handles.Dot(link.End);
            },
            static (World _, ulong _, ref NavMeshLink2D link, in SceneEdit edit) =>
            {
                if (edit.Kind != SceneEditKind.Moved)
                {
                    return;
                }

                if (edit.Index == 0)
                {
                    link.Start = edit.At;
                }
                else if (edit.Index == 1)
                {
                    link.End = edit.At;
                }
            });

        // Alone, as it draws with the world.
        ComponentType<GlobalTransform> global = world.GlobalTransform();
        SystemId drawing = schedule.Add("NavMesh drawing 2D", [world.Component<NavMeshSurface2D>().Read(), global.Read()], context => Show2D(world, context));
        schedule.RunAlone(drawing);

        // Drawn as gizmos, the Scene panel's alone, again each frame as agents walk.
        schedule.Add("NavMesh agent drawing 2D", [world.Component<NavMeshAgent2D>().Read(), global.Read()], context => ShowAgents2D(world, context));
        schedule.Add("NavMesh obstacle drawing 2D", [world.Component<NavMeshObstacle2D>().Read(), global.Read()], ShowObstacles2D);
        schedule.Add("NavMesh link drawing 2D", [world.Component<NavMeshLink2D>().Read(), global.Read()], context => ShowLinks2D(world, context));
    }

    /// <summary>
    /// Draws each surface in 2D's navmesh flat on the XY plane, over the game's 2D, while it is picked
    /// or the window is open with Show Nav Mesh on, as <see cref="Show"/> draws those in 3D; and keeps
    /// the surfaces for the window.
    /// </summary>
    private void Show2D(World world, SystemContext context)
    {
        _surfaces2D.Clear();
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshSurface2D> surfaces = chunk.GetReadOnlySpan<NavMeshSurface2D>(0);
            for (int at = 0; at < entities.Length; at++)
            {
                _surfaces2D.Add((entities[at], surfaces[at]));
            }
        }

        bool all = _showAll && _frames - _windowDrawnAt <= 2;
        world.Services.TryGet(out Navigation2D? navigation);
        ComponentId global = world.GlobalTransform().Id;
        HashSet<ulong> shown = [];
        foreach ((ulong entity, _) in _surfaces2D)
        {
            if (navigation is null || !(all || context.Selection.IsSelected(entity)))
            {
                continue;
            }

            shown.Add(entity);
            float depth = Placed(world, entity, global).Translation.GetElement(2) + Lift;
            if (_drawn2D.TryGetValue(entity, out (int Version, float Depth) drawn) && drawn == (navigation.Version, depth))
            {
                continue;
            }

            _drawn2D[entity] = (navigation.Version, depth);
            if (!navigation.With(entity, navmesh => DrawNavMesh(world, entity, navmesh, depth)))
            {
                Forget(world, entity);
            }
        }

        foreach (ulong gone in _drawn2D.Keys.Where(entity => !shown.Contains(entity)).ToList())
        {
            _drawn2D.Remove(gone);
            Forget(world, gone);
        }
    }

    /// <summary>
    /// Draws each agent in 2D picked, or every one while the window is open with Show Agents: its size,
    /// as a circle about it; and, while the game plays, the path it walks and the corner it heads for,
    /// or, while it is edited, the path it would take to where it is sent.
    /// </summary>
    private void ShowAgents2D(World world, SystemContext context)
    {
        bool all = _showAgents && _frames - _windowDrawnAt <= 2;
        world.Services.TryGet(out Navigation2D? navigation);
        NavigationSettings settings = world.Settings<NavigationSettings>();
        ComponentId global = world.GlobalTransform().Id;
        Span<Vector2> corners = stackalloc Vector2[NavMesh3D.MaxCorners];
        Span<Vector3> drawn = stackalloc Vector3[NavMesh3D.MaxCorners];
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshAgent2D> agents = chunk.GetReadOnlySpan<NavMeshAgent2D>(0);
            ReadOnlySpan<GlobalTransform> placed = chunk.GetReadOnlySpan<GlobalTransform>(1);
            for (int at = 0; at < entities.Length; at++)
            {
                if (!all && !context.Selection.IsSelected(entities[at]))
                {
                    continue;
                }

                NavMeshAgent2D agent = agents[at];
                NavAgentType3D type = settings.AgentType(agent.AgentType);
                Vector2 feet = Navigation2D.Flat(placed[at].Translation);
                float depth = placed[at].Translation.GetElement(2) + Lift;
                context.Gizmos.Circle(new Vector3(feet, depth), Quaternion.Identity, type.Radius, AgentColor, 24);
                if (navigation is null)
                {
                    continue;
                }

                // Playing, the path it walks; edited, the one it would take, where it is sent.
                int count = navigation.PathOf(entities[at], corners);
                if (count > 0)
                {
                    corners[0] = feet;
                    context.Gizmos.Circle(new Vector3(corners[Math.Min(1, count - 1)], depth), Quaternion.Identity, type.Radius / 3f, PathColor, 12);
                }
                else if (Goal2D(world, agent, global) is { } goal)
                {
                    NavPath2D path = navigation.FindPath(feet, goal, agent.AgentType);
                    count = Math.Min(path.Corners.Count, corners.Length);
                    for (int corner = 0; corner < count; corner++)
                    {
                        corners[corner] = path.Corners[corner];
                    }
                }

                if (count > 1)
                {
                    for (int corner = 0; corner < count; corner++)
                    {
                        drawn[corner] = new Vector3(corners[corner], depth);
                    }

                    context.Gizmos.Linestrip(drawn[..count], PathColor);
                    context.Gizmos.Circle(drawn[count - 1], Quaternion.Identity, type.Radius, PathColor, 16);
                }
            }
        }
    }

    /// <summary>
    /// Draws each obstacle in 2D picked, or every one while the window is open with Show Agents: its
    /// shape where its entity puts it, orange where it is cut out of the navmesh.
    /// </summary>
    private void ShowObstacles2D(SystemContext context)
    {
        bool all = _showAgents && _frames - _windowDrawnAt <= 2;
        Span<Vector3> corners = stackalloc Vector3[4];
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshObstacle2D> obstacles = chunk.GetReadOnlySpan<NavMeshObstacle2D>(0);
            ReadOnlySpan<GlobalTransform> placed = chunk.GetReadOnlySpan<GlobalTransform>(1);
            for (int at = 0; at < entities.Length; at++)
            {
                if (!all && !context.Selection.IsSelected(entities[at]))
                {
                    continue;
                }

                NavMeshObstacle2D obstacle = obstacles[at];
                Vector4 color = obstacle.Carve ? CarveColor : ObstacleColor;
                float depth = placed[at].Translation.GetElement(2) + Lift;
                if (obstacle.Shape == NavMeshObstacleShape2D.Box)
                {
                    Vector2 half = obstacle.Size / 2f;
                    corners[0] = new Vector3(On(placed[at], obstacle.Center + new Vector2(-half.X, -half.Y)), depth);
                    corners[1] = new Vector3(On(placed[at], obstacle.Center + new Vector2(half.X, -half.Y)), depth);
                    corners[2] = new Vector3(On(placed[at], obstacle.Center + new Vector2(half.X, half.Y)), depth);
                    corners[3] = new Vector3(On(placed[at], obstacle.Center + new Vector2(-half.X, half.Y)), depth);
                    context.Gizmos.Lineloop(corners, color);
                    continue;
                }

                float radius = MathF.Abs(obstacle.Radius) * MathF.Max(Navigation2D.Flat(placed[at].AxisX).Length(), Navigation2D.Flat(placed[at].AxisY).Length());
                context.Gizmos.Circle(new Vector3(On(placed[at], obstacle.Center), depth), Quaternion.Identity, radius, color, 24);
            }
        }
    }

    /// <summary>
    /// Draws each link in 2D picked, or every one while the window is open with Show Nav Mesh: a line
    /// from its start to its end, a ring at each end the first agent type wide, a line across each as
    /// wide as it is, and an arrowhead at its end where it goes one way.
    /// </summary>
    private void ShowLinks2D(World world, SystemContext context)
    {
        bool all = _showAll && _frames - _windowDrawnAt <= 2;
        NavigationSettings settings = world.Settings<NavigationSettings>();
        float radius = MathF.Max(settings.AgentType(0).Radius, 0.1f);
        foreach (Chunk chunk in context.Chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshLink2D> links = chunk.GetReadOnlySpan<NavMeshLink2D>(0);
            ReadOnlySpan<GlobalTransform> placed = chunk.GetReadOnlySpan<GlobalTransform>(1);
            for (int at = 0; at < entities.Length; at++)
            {
                if (!all && !context.Selection.IsSelected(entities[at]))
                {
                    continue;
                }

                NavMeshLink2D link = links[at];
                float depth = placed[at].Translation.GetElement(2) + Lift;
                Vector2 start = On(placed[at], link.Start);
                Vector2 end = On(placed[at], link.End);
                Vector4 color = link.Area >= 2 ? ColorOf(settings, link.Area) : LinkColor;
                context.Gizmos.Line(new Vector3(start, depth), new Vector3(end, depth), color);
                context.Gizmos.Circle(new Vector3(start, depth), Quaternion.Identity, radius, color, 16);
                context.Gizmos.Circle(new Vector3(end, depth), Quaternion.Identity, radius, color, 16);

                Vector2 way = (end - start).LengthSquared() > 1e-6f ? Vector2.Normalize(end - start) : Vector2.UnitY;
                Vector2 across = new(-way.Y, way.X);
                if (link.Width > 0f)
                {
                    Vector2 half = across * (link.Width / 2f);
                    context.Gizmos.Line(new Vector3(start - half, depth), new Vector3(start + half, depth), color);
                    context.Gizmos.Line(new Vector3(end - half, depth), new Vector3(end + half, depth), color);
                }

                if (!link.BothWays)
                {
                    Vector2 back = -way * (radius * 0.8f);
                    context.Gizmos.Line(new Vector3(end, depth), new Vector3(end + back + (across * radius * 0.5f), depth), color);
                    context.Gizmos.Line(new Vector3(end, depth), new Vector3(end + back - (across * radius * 0.5f), depth), color);
                }
            }
        }
    }

    /// <summary>Where an agent in 2D is sent, as its fields say while the game is edited: its target where it names one that is there, else its destination.</summary>
    private static Vector2? Goal2D(World world, in NavMeshAgent2D agent, ComponentId global)
    {
        if (!agent.Target.IsNone && Navigation3D.GlobalOf(world, agent.Target.Entity, global) is { } target)
        {
            return Navigation2D.Flat(target.Translation);
        }

        return agent.HasDestination ? agent.Destination : null;
    }
}
