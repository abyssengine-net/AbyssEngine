using System.Numerics;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>A path along a navmesh in 2D: the corners to walk, the start first and the end last.</summary>
/// <param name="Corners">Its corners, empty where no path was found.</param>
/// <param name="Partial">Whether the end could not be reached, and the path ends where it gets closest.</param>
public sealed record NavPath2D(IReadOnlyList<Vector2> Corners, bool Partial)
{
    /// <summary>No path: an end was not on the navmesh.</summary>
    public static NavPath2D None { get; } = new([], false);

    /// <summary>Whether a path was found, all the way or part of it.</summary>
    public bool Found => Corners.Count > 0;
}

/// <summary>
/// The plane a game seen from above walks, as Recast has it: a navmesh's floor is level, at height 0,
/// a point's X along X and its Y along −Z, so what turns counter-clockwise in 2D still does seen from
/// Recast's up.
/// </summary>
internal static class Plane2D
{
    /// <summary>A point of the plane in Recast's space.</summary>
    public static Vector3 ToRecast(Vector2 point) => new(point.X, 0f, -point.Y);

    /// <summary>A point of Recast's space on the plane, its height left out.</summary>
    public static Vector2 FromRecast(Vector3 point) => new(point.X, -point.Z);
}

/// <summary>
/// The navmeshes a world's surfaces in 2D were baked as, loaded as each <see cref="NavMeshSurface2D"/>
/// appears and let go of as it goes, and asked for a path, the closest point or a straight walk on the one
/// of an agent type: <c>world.Navigation2D().FindPath(from, to)</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Of an agent type</b>, as Project Settings ▸ Navigation lists them, the first by default. Where
/// several surfaces are baked for it, a question is asked of the first whose navmesh the start is on.
/// </para>
/// <para>
/// <b>Safe from systems running in parallel</b>: each navmesh is asked one question at a time.
/// </para>
/// </remarks>
public sealed partial class Navigation2D : IDisposable
{
    private readonly NavigationCore _core = new("Nav Mesh Surface 2D");

    /// <summary>Moves on whenever a navmesh is loaded or let go of: what something drawing them follows.</summary>
    public int Version => _core.Version;

    /// <summary>The surfaces whose navmeshes are loaded, with the agent type each is for.</summary>
    public IReadOnlyList<(ulong Surface, int AgentType)> Surfaces => _core.Surfaces;

    /// <summary>
    /// A path on the navmesh of <paramref name="agentType"/> from <paramref name="from"/> to
    /// <paramref name="to"/>, crossing only the areas <paramref name="areaMask"/> ticks;
    /// <see cref="NavPath2D.None"/> where none is loaded or either end is not on one.
    /// </summary>
    public NavPath2D FindPath(Vector2 from, Vector2 to, int agentType = 0, int areaMask = NavMesh3D.EveryArea)
    {
        NavPath3D path = NavPath3D.None;
        _core.Ask(agentType, Plane2D.ToRecast(from), navmesh => (path = navmesh.FindPath(Plane2D.ToRecast(from), Plane2D.ToRecast(to), areaMask)).Found);
        return path.Found ? new NavPath2D([.. path.Corners.Select(Plane2D.FromRecast)], path.Partial) : NavPath2D.None;
    }

    /// <summary>The point of the navmesh of <paramref name="agentType"/> closest to <paramref name="point"/>.</summary>
    /// <returns>Whether one is that close.</returns>
    public bool ClosestPoint(Vector2 point, out Vector2 closest, int agentType = 0)
    {
        Vector3 near = Plane2D.ToRecast(point);
        bool found = _core.Ask(agentType, near, navmesh => navmesh.ClosestPoint(Plane2D.ToRecast(point), out near));
        closest = found ? Plane2D.FromRecast(near) : point;
        return found;
    }

    /// <summary>
    /// Walks straight on the navmesh of <paramref name="agentType"/> from <paramref name="from"/>
    /// toward <paramref name="to"/>: where a wall stops it, in <paramref name="hit"/>.
    /// </summary>
    /// <returns>Whether something stops it short.</returns>
    public bool Raycast(Vector2 from, Vector2 to, out Vector2 hit, int agentType = 0)
    {
        Vector3 at = Plane2D.ToRecast(to);
        bool stopped = _core.Ask(agentType, Plane2D.ToRecast(from), navmesh => navmesh.Raycast(Plane2D.ToRecast(from), Plane2D.ToRecast(to), out at));
        hit = stopped ? Plane2D.FromRecast(at) : to;
        return stopped;
    }

    /// <summary>
    /// Has <paramref name="use"/> read the navmesh <paramref name="surface"/> was baked as, with it held
    /// so nothing lets go of it meanwhile. It is in Recast's space: a point's X along X and its Y along −Z.
    /// </summary>
    /// <returns>Whether one is loaded for it.</returns>
    public bool With(ulong surface, Action<NavMesh3D> use)
    {
        ArgumentNullException.ThrowIfNull(use);
        return _core.With(surface, use);
    }

    /// <summary>Has the navmesh of <paramref name="surface"/> read again as it is next seen: what a bake does.</summary>
    public void Forget(ulong surface) => _core.Forget(surface);

    /// <summary>Lets go of every navmesh.</summary>
    public void Dispose() => _core.Dispose();

    /// <summary>
    /// Follows the surfaces as they are now: each one baked loaded where it is not, or where it names
    /// another bake now, and each one gone, or no longer baked, let go of. What the plugin's system does.
    /// </summary>
    internal void Follow(World world, ChunkCollection chunks)
    {
        var surfaces = new List<SurfaceRow>();
        foreach (Chunk chunk in chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshSurface2D> held = chunk.GetReadOnlySpan<NavMeshSurface2D>(0);
            for (int at = 0; at < held.Length; at++)
            {
                surfaces.Add(new SurfaceRow(entities[at], held[at].AgentType, held[at].Baked));
            }
        }

        _core.Follow(world, surfaces);
    }
}
