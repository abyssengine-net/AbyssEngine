using System.Numerics;

namespace Abyss.Navigation;

/// <summary>
/// How a navmesh is baked: the agent it is for — how wide, how tall, the step it climbs and the slope
/// it walks — and how finely the scene is sampled, which is worked out from the agent where it is not
/// said.
/// </summary>
public struct NavMeshBake3D
{
    /// <summary>How far from a wall the agent keeps, in meters.</summary>
    public float AgentRadius = 0.5f;

    /// <summary>How tall the agent is: the room it needs above the floor, in meters.</summary>
    public float AgentHeight = 2f;

    /// <summary>The tallest step it walks up, in meters.</summary>
    public float AgentClimb = 0.4f;

    /// <summary>The steepest slope it walks, in degrees.</summary>
    public float AgentSlope = 45f;

    /// <summary>How wide a cell of the scene is sampled, in meters; 0 for a third of the agent's radius.</summary>
    public float CellSize = 0f;

    /// <summary>How tall a cell is, in meters; 0 for half its width.</summary>
    public float CellHeight = 0f;

    /// <summary>The smallest island of floor kept, in square meters: smaller ones, a table's top, are left out.</summary>
    public float MinRegionArea = 2f;

    /// <summary>Starts as most engines' first agent: half a meter wide each way, two meters tall.</summary>
    public NavMeshBake3D()
    {
    }

    /// <summary>The cells' width, as said or worked out.</summary>
    internal readonly float Cell => CellSize > 0f ? CellSize : MathF.Max(AgentRadius / 3f, 0.05f);

    /// <summary>The settings as the shim takes them: the rest as Recast's own demo starts them.</summary>
    internal readonly Recast.Bake Native()
    {
        float cell = Cell;
        float regions = MathF.Sqrt(MathF.Max(MinRegionArea, 0f)) / cell;
        return new Recast.Bake
        {
            CellSize = cell,
            CellHeight = CellHeight > 0f ? CellHeight : cell / 2f,
            AgentHeight = AgentHeight,
            AgentRadius = AgentRadius,
            AgentClimb = AgentClimb,
            AgentSlope = AgentSlope,
            RegionMinSize = regions,
            RegionMergeSize = MathF.Max(regions, 20f),
            EdgeMaxLength = 12f,
            EdgeMaxError = 1.3f,
            DetailSampleDistance = 6f,
            DetailSampleMaxError = 1f,
            VerticesPerPolygon = 6,
            Partition = 0,
        };
    }
}

/// <summary>A path along a navmesh: the corners to walk, the start first and the end last.</summary>
/// <param name="Corners">Its corners, empty where no path was found.</param>
/// <param name="Partial">Whether the end could not be reached, and the path ends where it gets closest.</param>
public sealed record NavPath3D(IReadOnlyList<Vector3> Corners, bool Partial)
{
    /// <summary>No path: an end was not on the navmesh.</summary>
    public static NavPath3D None { get; } = new([], false);

    /// <summary>Whether a path was found, all the way or part of it.</summary>
    public bool Found => Corners.Count > 0;
}

/// <summary>
/// A way across that a navmesh is baked with, a link: from <paramref name="Start"/> to
/// <paramref name="End"/>, in world space, a gap to jump or a ledge to drop off, which a path crosses as
/// it would a floor of its <paramref name="Area"/>.
/// </summary>
/// <param name="Start">Where it starts, on or near the navmesh.</param>
/// <param name="End">Where it ends.</param>
/// <param name="Radius">How far across from each end the navmesh is looked for, in meters.</param>
/// <param name="Area">The area it counts as, by its place: Walkable, or one of the project's own.</param>
/// <param name="BothWays">Whether it is crossed from its end too.</param>
/// <param name="Id">What says which link it is.</param>
public readonly record struct NavMeshBakeLink3D(Vector3 Start, Vector3 End, float Radius, int Area = NavigationSettings.Walkable, bool BothWays = true, uint Id = 0);

/// <summary>
/// A box a navmesh is baked with that makes the floor within it an area: <paramref name="Size"/>
/// across, about <paramref name="Center"/>, turned by <paramref name="Rotation"/>, in world space.
/// </summary>
/// <param name="Center">Its middle.</param>
/// <param name="Size">How big it is along each of its own axes.</param>
/// <param name="Rotation">How it is turned.</param>
/// <param name="Area">The area the floor within it is, by its place: Not Walkable cuts it out.</param>
public readonly record struct NavMeshBakeVolume3D(Vector3 Center, Vector3 Size, Quaternion Rotation, int Area);

/// <summary>
/// A navmesh: the floors an agent walks, baked from a scene's triangles (<see cref="Bake(ReadOnlySpan{Vector3}, ReadOnlySpan{int}, in NavMeshBake3D)"/>)
/// and loaded from what the bake made (<see cref="Load"/>), asked for a path between two points, the
/// closest point of it to one, or how far a straight walk gets.
/// </summary>
/// <remarks>
/// <para>
/// <b>Each end is found on it within <see cref="SearchExtents"/></b>: a point a meter above the floor,
/// where a character's middle is, finds the floor under it.
/// </para>
/// <para>
/// <b>Areas</b>, by their place in Project Settings ▸ Navigation (<see cref="NavigationSettings"/>): a
/// path costs each meter of a floor its area's cost (<see cref="SetAreaCosts"/>), and crosses only the
/// areas its mask ticks, a bit each but Not Walkable's: Walkable the lowest.
/// </para>
/// <para>
/// <b>One thread at a time</b>: a navmesh's search keeps its working state, so two systems that run
/// together ask two navmeshes, or one after the other.
/// </para>
/// </remarks>
public sealed unsafe class NavMesh3D : IDisposable
{
    /// <summary>The most corners a path is found with by <see cref="FindPath(Vector3, Vector3, int)"/>.</summary>
    public const int MaxCorners = 256;

    /// <summary>A mask of every area.</summary>
    public const int EveryArea = -1;

    /// <summary>The most areas there are, Walkable's and Not Walkable's places among them: what Recast numbers a floor's in.</summary>
    private const int MaxAreas = 64;

    private nint _handle;

    private NavMesh3D(nint handle) => _handle = handle;

    /// <summary>Frees the navmesh if nobody did.</summary>
    ~NavMesh3D() => Recast.Destroy(_handle);

    /// <summary>How far each way a point is looked for on the navmesh: a box half this size about it.</summary>
    public Vector3 SearchExtents { get; set; } = new(2f, 4f, 2f);

    /// <summary>How many polygons it is made of.</summary>
    public int Polygons
    {
        get
        {
            ObjectDisposedException.ThrowIf(_handle == 0, this);
            return Recast.Polygons(_handle, null, null);
        }
    }

    /// <summary>The box it fills.</summary>
    public (Vector3 Min, Vector3 Max) Bounds
    {
        get
        {
            ObjectDisposedException.ThrowIf(_handle == 0, this);
            Vector3 min;
            Vector3 max;
            Recast.Polygons(_handle, (float*)&min, (float*)&max);
            return (min, max);
        }
    }

    /// <summary>
    /// Bakes a navmesh from a scene's triangles, in world space — <paramref name="vertices"/> their
    /// corners, <paramref name="triangles"/> three corners each, counter-clockwise seen from the side
    /// they face — for the agent <paramref name="settings"/> says: what <see cref="Load"/> reads.
    /// </summary>
    /// <exception cref="ArgumentException">The triangles are not three corners each.</exception>
    /// <exception cref="InvalidOperationException">Nothing is walkable for the agent, or the bake failed, saying why.</exception>
    public static byte[] Bake(ReadOnlySpan<Vector3> vertices, ReadOnlySpan<int> triangles, in NavMeshBake3D settings) =>
        Bake(vertices, triangles, [], [], [], settings);

    /// <summary>
    /// Bakes a navmesh as <see cref="Bake(ReadOnlySpan{Vector3}, ReadOnlySpan{int}, in NavMeshBake3D)"/>
    /// does, each triangle's floor of the area <paramref name="areas"/> says by its place — Walkable for
    /// all where it is empty, Not Walkable a wall however flat — the floor within each of
    /// <paramref name="volumes"/> its area, a later one's where they meet and Not Walkable's over all,
    /// and with <paramref name="links"/>, ways across that a path crosses as it does a floor.
    /// </summary>
    /// <exception cref="ArgumentException">The triangles are not three corners each, or not one area each.</exception>
    /// <exception cref="InvalidOperationException">Nothing is walkable for the agent, or the bake failed, saying why.</exception>
    public static byte[] Bake(
        ReadOnlySpan<Vector3> vertices,
        ReadOnlySpan<int> triangles,
        ReadOnlySpan<byte> areas,
        ReadOnlySpan<NavMeshBakeVolume3D> volumes,
        ReadOnlySpan<NavMeshBakeLink3D> links,
        in NavMeshBake3D settings)
    {
        var boxes = new Recast.Volume[volumes.Length];
        for (int at = 0; at < volumes.Length; at++)
        {
            boxes[at] = Box(volumes[at]);
        }

        return BakeOutlines(vertices, triangles, areas, boxes, links, settings);
    }

    /// <summary>
    /// Bakes a navmesh as <see cref="Bake(ReadOnlySpan{Vector3}, ReadOnlySpan{int}, ReadOnlySpan{byte}, ReadOnlySpan{NavMeshBakeVolume3D}, ReadOnlySpan{NavMeshBakeLink3D}, in NavMeshBake3D)"/>
    /// does, each of <paramref name="outlines"/> as the shim takes it, an outline seen from above (<see cref="Prism"/>).
    /// </summary>
    internal static byte[] BakeOutlines(
        ReadOnlySpan<Vector3> vertices,
        ReadOnlySpan<int> triangles,
        ReadOnlySpan<byte> areas,
        ReadOnlySpan<Recast.Volume> outlines,
        ReadOnlySpan<NavMeshBakeLink3D> links,
        in NavMeshBake3D settings)
    {
        if (triangles.Length % 3 != 0)
        {
            throw new ArgumentException($"{triangles.Length} corners are not triangles of three.", nameof(triangles));
        }

        if (areas.Length != 0 && areas.Length != triangles.Length / 3)
        {
            throw new ArgumentException($"{areas.Length} areas are not one for each of {triangles.Length / 3} triangles.", nameof(areas));
        }

        byte[] floors = new byte[areas.Length];
        for (int at = 0; at < areas.Length; at++)
        {
            floors[at] = RecastArea(areas[at]);
        }

        // Not Walkable last, so nothing else gives back a floor it cut out.
        byte cut = RecastArea(NavigationSettings.NotWalkable);
        Recast.Volume[] boxes = [.. outlines.ToArray()
            .Select((volume, at) => (Volume: volume, At: at))
            .OrderBy(pair => pair.Volume.Area == cut ? 1 : 0)
            .ThenBy(pair => pair.At)
            .Select(pair => pair.Volume)
            .Where(box => box.PointCount >= 3)];
        Recast.Link[] joined = [.. links.ToArray().Select(link => new Recast.Link
        {
            Start = link.Start,
            End = link.End,
            Radius = link.Radius,
            Area = RecastArea(link.Area),
            BothWays = link.BothWays ? 1 : 0,
            Id = link.Id,
        })];

        Recast.Bake native = settings.Native();
        byte* data = null;
        int size = 0;
        int baked;
        fixed (Vector3* corners = vertices)
        fixed (int* indices = triangles)
        fixed (byte* kinds = floors)
        fixed (Recast.Volume* within = boxes)
        fixed (Recast.Link* across = joined)
        {
            baked = Recast.BakeMesh((float*)corners, vertices.Length, indices, triangles.Length / 3, floors.Length > 0 ? kinds : null, within, boxes.Length, across, joined.Length, &native, &data, &size);
        }

        if (baked == 0)
        {
            throw new InvalidOperationException(Recast.Error());
        }

        try
        {
            return new ReadOnlySpan<byte>(data, size).ToArray();
        }
        finally
        {
            Recast.Free(data);
        }
    }

    /// <summary>A navmesh made of what a bake made.</summary>
    /// <exception cref="InvalidDataException">The bytes are no navmesh, or one of another version of Detour.</exception>
    public static NavMesh3D Load(ReadOnlySpan<byte> data)
    {
        nint handle;
        fixed (byte* bytes = data)
        {
            handle = Recast.Load(bytes, data.Length);
        }

        return handle != 0 ? new NavMesh3D(handle) : throw new InvalidDataException(Recast.Error());
    }

    /// <summary>The point of the navmesh closest to <paramref name="point"/>, within <see cref="SearchExtents"/>.</summary>
    /// <returns>Whether one is that close.</returns>
    public bool ClosestPoint(Vector3 point, out Vector3 closest)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        Vector3 extents = SearchExtents;
        Vector3 found;
        bool near = Recast.ClosestPoint(_handle, (float*)&point, (float*)&extents, (float*)&found) != 0;
        closest = near ? found : point;
        return near;
    }

    /// <summary>
    /// A path from <paramref name="from"/> to <paramref name="to"/> along the navmesh, each end the
    /// closest point of it within <see cref="SearchExtents"/>, crossing only the areas
    /// <paramref name="areaMask"/> ticks: its corners, or <see cref="NavPath3D.None"/> where either end
    /// is not that close to it.
    /// </summary>
    public NavPath3D FindPath(Vector3 from, Vector3 to, int areaMask = EveryArea)
    {
        Span<Vector3> corners = stackalloc Vector3[MaxCorners];
        int count = FindPath(from, to, corners, out bool partial, areaMask);
        return count > 0 ? new NavPath3D(corners[..count].ToArray(), partial) : NavPath3D.None;
    }

    /// <summary>
    /// A path, as <see cref="FindPath(Vector3, Vector3, int)"/> finds it, into <paramref name="corners"/>,
    /// with nothing made: what a system asking every frame uses.
    /// </summary>
    /// <returns>How many corners it has, up to the room given; none where either end is not on the navmesh.</returns>
    public int FindPath(Vector3 from, Vector3 to, Span<Vector3> corners, out bool partial, int areaMask = EveryArea)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        partial = false;
        if (corners.Length < 2)
        {
            return 0;
        }

        Vector3 extents = SearchExtents;
        int cut;
        int count;
        fixed (Vector3* into = corners)
        {
            count = Recast.FindPath(_handle, (float*)&from, (float*)&to, (float*)&extents, Flags(areaMask), (float*)into, corners.Length, &cut);
        }

        partial = count > 0 && cut != 0;
        return Math.Max(count, 0);
    }

    /// <summary>
    /// Walks straight along the navmesh from <paramref name="from"/>, the closest point of it, toward
    /// <paramref name="to"/>: where a wall or the navmesh's edge stops it, in <paramref name="hit"/>.
    /// </summary>
    /// <returns>Whether something stops it short; false where it gets there, or where it does not start on the navmesh.</returns>
    public bool Raycast(Vector3 from, Vector3 to, out Vector3 hit)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        Vector3 extents = SearchExtents;
        Vector3 stopped;
        float t;
        int result = Recast.Raycast(_handle, (float*)&from, (float*)&to, (float*)&extents, (float*)&stopped, &t);
        hit = result == 1 ? stopped : to;
        return result == 1;
    }

    /// <summary>Its triangles, to draw: three corners each.</summary>
    public Vector3[] Triangles() => Triangles(out _);

    /// <summary>Its triangles, to draw, three corners each, and each one's area by its place in <paramref name="areas"/>.</summary>
    public Vector3[] Triangles(out byte[] areas)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        var corners = new Vector3[Recast.Triangles(_handle, null, null, 0)];
        areas = new byte[corners.Length / 3];
        fixed (Vector3* into = corners)
        fixed (byte* kinds = areas)
        {
            Recast.Triangles(_handle, (float*)into, kinds, corners.Length);
        }

        for (int at = 0; at < areas.Length; at++)
        {
            areas[at] = PlaceOf(areas[at]);
        }

        return corners;
    }

    /// <summary>
    /// Has a meter of each area cost what <paramref name="costs"/> says, by its place — Walkable's
    /// first — in every path found on it and by every agent walking it from now on; each one not said
    /// costs 1. What <see cref="NavigationSettings.AreaCosts"/> gives.
    /// </summary>
    public void SetAreaCosts(ReadOnlySpan<float> costs)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        Span<float> byArea = stackalloc float[MaxAreas];
        byArea.Fill(1f);
        for (int place = 0; place < Math.Min(costs.Length, MaxAreas); place++)
        {
            if (place != NavigationSettings.NotWalkable && float.IsFinite(costs[place]) && costs[place] > 0f)
            {
                byArea[RecastArea(place)] = costs[place];
            }
        }

        // A bake from before areas has every floor Recast's own walkable area, which is Walkable.
        byArea[63] = byArea[RecastArea(NavigationSettings.Walkable)];
        fixed (float* given = byArea)
        {
            Recast.Costs(_handle, given, MaxAreas);
        }
    }

    /// <summary>Whether a point of the navmesh is within <paramref name="extents"/> each way of <paramref name="point"/>.</summary>
    internal bool Near(Vector3 point, Vector3 extents)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        Vector3 found;
        return Recast.ClosestPoint(_handle, (float*)&point, (float*)&extents, (float*)&found) != 0;
    }

    /// <summary>The area Recast numbers a floor of place <paramref name="place"/> in: 0 for none, Not Walkable; 1 Walkable; the project's own as they are.</summary>
    internal static byte RecastArea(int place) => place switch
    {
        NavigationSettings.Walkable => 1,
        NavigationSettings.NotWalkable => 0,
        _ => (byte)Math.Clamp(place, 2, MaxAreas - 2),
    };

    /// <summary>The place of a floor Recast numbered <paramref name="area"/>; Recast's own walkable area, a bake's from before areas, is Walkable.</summary>
    internal static byte PlaceOf(byte area) => area switch
    {
        0 => NavigationSettings.NotWalkable,
        1 or 63 => NavigationSettings.Walkable,
        _ => area,
    };

    /// <summary>The flags of the polygons a mask of areas walks: its bits as Detour flags a polygon, Walkable's the lowest.</summary>
    internal static int Flags(int areaMask) => areaMask & 0xFFFF;

    /// <summary>A box as the shim takes it: seen from above, the outline its corners make, from its lowest to its highest.</summary>
    private static Recast.Volume Box(in NavMeshBakeVolume3D volume)
    {
        Vector3 half = Vector3.Abs(volume.Size) / 2f;
        Span<Vector3> corners = stackalloc Vector3[8];
        for (int at = 0; at < 8; at++)
        {
            var corner = new Vector3((at & 1) == 0 ? -half.X : half.X, (at & 2) == 0 ? -half.Y : half.Y, (at & 4) == 0 ? -half.Z : half.Z);
            corners[at] = volume.Center + Vector3.Transform(corner, volume.Rotation);
        }

        float low = float.MaxValue;
        float high = float.MinValue;
        Span<Vector2> seen = stackalloc Vector2[8];
        for (int at = 0; at < 8; at++)
        {
            (low, high) = (MathF.Min(low, corners[at].Y), MathF.Max(high, corners[at].Y));
            seen[at] = new Vector2(corners[at].X, corners[at].Z);
        }

        return Prism(seen, low, high, volume.Area);
    }

    /// <summary>
    /// An outline as the shim takes it, from <paramref name="minY"/> to <paramref name="maxY"/>: seen from
    /// above, the outline round <paramref name="corners"/>, X and Z, eight corners of it at most.
    /// </summary>
    internal static Recast.Volume Prism(ReadOnlySpan<Vector2> corners, float minY, float maxY, int area)
    {
        var box = new Recast.Volume { Area = RecastArea(area), MinY = minY, MaxY = maxY };

        // Andrew's monotone chain.
        Vector2[] sorted = [.. corners.ToArray().Distinct().OrderBy(point => point.X).ThenBy(point => point.Y)];
        var hull = new List<Vector2>();
        foreach (IEnumerable<Vector2> pass in new[] { sorted, Enumerable.Reverse(sorted) })
        {
            int start = hull.Count;
            foreach (Vector2 point in pass)
            {
                while (hull.Count >= start + 2 && Cross(hull[^2], hull[^1], point) <= 0f)
                {
                    hull.RemoveAt(hull.Count - 1);
                }

                hull.Add(point);
            }

            hull.RemoveAt(hull.Count - 1);
        }

        box.PointCount = Math.Min(hull.Count, 8);
        for (int at = 0; at < box.PointCount; at++)
        {
            box.Points[at * 3] = hull[at].X;
            box.Points[(at * 3) + 1] = box.MinY;
            box.Points[(at * 3) + 2] = hull[at].Y;
        }

        return box;
    }

    private static float Cross(Vector2 origin, Vector2 a, Vector2 b) =>
        ((a.X - origin.X) * (b.Y - origin.Y)) - ((a.Y - origin.Y) * (b.X - origin.X));

    /// <summary>Its outline, to draw: the edges no neighbor shares, two corners each.</summary>
    public Vector3[] Outline() => Edges(outline: true);

    /// <summary>The edges between its polygons, to draw: each once, two corners each.</summary>
    public Vector3[] InnerEdges() => Edges(outline: false);

    /// <summary>
    /// Moves it on by <paramref name="seconds"/>: the tiles an obstacle cut into or left built again,
    /// as many as Detour's tile cache builds at once, then its agents moved.
    /// </summary>
    /// <returns>Whether its tiles were being built again, so what draws it draws it again.</returns>
    internal bool Update(float seconds)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        return Recast.Update(_handle, seconds) != 0;
    }

    /// <summary>
    /// Cuts an obstacle into it: an upright cylinder, <paramref name="halfExtents"/> its radius and half
    /// its height, or a box that far each way from <paramref name="center"/>, turned
    /// <paramref name="yaw"/> radians about the up axis.
    /// </summary>
    /// <returns>The obstacle's number, or 0 where it could not be cut in now.</returns>
    internal uint AddObstacle(bool cylinder, Vector3 center, Vector3 halfExtents, float yaw)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        return Recast.AddObstacle(_handle, cylinder ? 1 : 0, (float*)&center, (float*)&halfExtents, yaw);
    }

    /// <summary>Takes an obstacle <see cref="AddObstacle"/> cut in out again.</summary>
    /// <returns>Whether it could be now.</returns>
    internal bool RemoveObstacle(uint obstacle)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        return Recast.RemoveObstacle(_handle, obstacle) != 0;
    }

    /// <summary>An agent put on it where it is closest to <paramref name="position"/>, walking as <paramref name="walks"/> says.</summary>
    /// <returns>Its number, or -1 where its crowd has no room.</returns>
    internal int AddAgent(Vector3 position, Recast.Agent walks)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        return Recast.AddAgent(_handle, (float*)&position, &walks);
    }

    internal void RemoveAgent(int agent)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        Recast.RemoveAgent(_handle, agent);
    }

    internal void SetAgent(int agent, Recast.Agent walks)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        Recast.SetAgent(_handle, agent, &walks);
    }

    /// <summary>Sends an agent to the point of it closest to <paramref name="target"/>.</summary>
    /// <returns>Whether one is within <see cref="SearchExtents"/>.</returns>
    internal bool MoveAgent(int agent, Vector3 target)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        Vector3 extents = SearchExtents;
        return Recast.MoveAgent(_handle, agent, (float*)&target, (float*)&extents) != 0;
    }

    internal void AgentVelocity(int agent, Vector3 velocity)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        Recast.AgentVelocity(_handle, agent, (float*)&velocity);
    }

    internal void StopAgent(int agent)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        Recast.StopAgent(_handle, agent);
    }

    /// <summary>Has an agent be where something else moved it.</summary>
    /// <returns>Whether a point of it is within <see cref="SearchExtents"/>.</returns>
    internal bool PlaceAgent(int agent, Vector3 position)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        Vector3 extents = SearchExtents;
        return Recast.PlaceAgent(_handle, agent, (float*)&position, (float*)&extents) != 0;
    }

    /// <summary>Has an agent crossing a link be at <paramref name="position"/>, moving at <paramref name="velocity"/>, where the others steer around it.</summary>
    internal void HoldAgent(int agent, Vector3 position, Vector3 velocity)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        Recast.HoldAgent(_handle, agent, (float*)&position, (float*)&velocity);
    }

    /// <summary>What an agent is doing.</summary>
    /// <returns>Whether it is an agent of its crowd.</returns>
    internal bool ReadAgent(int agent, out Recast.AgentState state)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        Recast.AgentState read;
        bool found = Recast.ReadAgent(_handle, agent, &read) != 0;
        state = read;
        return found;
    }

    /// <summary>The corners of the path an agent walks, from where it is to its end, into <paramref name="corners"/>.</summary>
    /// <returns>How many, up to the room given.</returns>
    internal int AgentPath(int agent, Span<Vector3> corners)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        fixed (Vector3* into = corners)
        {
            return Math.Min(Recast.AgentPath(_handle, agent, (float*)into, corners.Length), corners.Length);
        }
    }

    /// <summary>Frees it at once.</summary>
    public void Dispose()
    {
        Recast.Destroy(_handle);
        _handle = 0;
        GC.SuppressFinalize(this);
    }

    private Vector3[] Edges(bool outline)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        var corners = new Vector3[Recast.Edges(_handle, outline ? 1 : 0, null, 0)];
        fixed (Vector3* into = corners)
        {
            Recast.Edges(_handle, outline ? 1 : 0, (float*)into, corners.Length);
        }

        return corners;
    }
}
