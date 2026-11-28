using System.Numerics;
using Abyss.Core;
using Abyss.Navigation;

[assembly: AbyssPlugin<NavigationPlugin>]
[assembly: AbyssPlugin<NavigationAgentsPlugin>]

namespace Abyss.Navigation;

/// <summary>
/// The navmeshes a world's surfaces were baked as, loaded as each <see cref="NavMeshSurface3D"/> appears
/// and let go of as it goes, and asked for a path, the closest point or a straight walk on the one of
/// an agent type: <c>world.Navigation3D().FindPath(from, to)</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Of an agent type</b>, as Project Settings > Navigation lists them, the first by default. Where
/// several surfaces are baked for it, a question is asked of the first whose navmesh the start is on.
/// </para>
/// <para>
/// <b>Safe from systems running in parallel</b>: each navmesh is asked one question at a time.
/// </para>
/// </remarks>
public sealed partial class Navigation3D : IDisposable
{
    private readonly NavigationCore _core = new("Nav Mesh Surface 3D");

    /// <summary>Moves on whenever a navmesh is loaded or let go of: what something drawing them follows.</summary>
    public int Version => _core.Version;

    /// <summary>The surfaces whose navmeshes are loaded, with the agent type each is for.</summary>
    public IReadOnlyList<(ulong Surface, int AgentType)> Surfaces => _core.Surfaces;

    /// <summary>
    /// A path on the navmesh of <paramref name="agentType"/> from <paramref name="from"/> to
    /// <paramref name="to"/>, crossing only the areas <paramref name="areaMask"/> ticks;
    /// <see cref="NavPath3D.None"/> where none is loaded or either end is not on one.
    /// </summary>
    public NavPath3D FindPath(Vector3 from, Vector3 to, int agentType = 0, int areaMask = NavMesh3D.EveryArea)
    {
        NavPath3D path = NavPath3D.None;
        _core.Ask(agentType, from, navmesh => (path = navmesh.FindPath(from, to, areaMask)).Found);
        return path;
    }

    /// <summary>The point of the navmesh of <paramref name="agentType"/> closest to <paramref name="point"/>.</summary>
    /// <returns>Whether one is that close.</returns>
    public bool ClosestPoint(Vector3 point, out Vector3 closest, int agentType = 0)
    {
        Vector3 near = point;
        bool found = _core.Ask(agentType, point, navmesh => navmesh.ClosestPoint(point, out near));
        closest = near;
        return found;
    }

    /// <summary>
    /// Walks straight on the navmesh of <paramref name="agentType"/> from <paramref name="from"/>
    /// toward <paramref name="to"/>: where a wall stops it, in <paramref name="hit"/>.
    /// </summary>
    /// <returns>Whether something stops it short.</returns>
    public bool Raycast(Vector3 from, Vector3 to, out Vector3 hit, int agentType = 0)
    {
        Vector3 at = to;
        bool stopped = _core.Ask(agentType, from, navmesh => navmesh.Raycast(from, to, out at));
        hit = stopped ? at : to;
        return stopped;
    }

    /// <summary>
    /// Has <paramref name="use"/> read the navmesh <paramref name="surface"/> was baked as, with it held
    /// so nothing lets go of it meanwhile.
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
            ReadOnlySpan<NavMeshSurface3D> held = chunk.GetReadOnlySpan<NavMeshSurface3D>(0);
            for (int at = 0; at < held.Length; at++)
            {
                surfaces.Add(new SurfaceRow(entities[at], held[at].AgentType, held[at].Baked));
            }
        }

        _core.Follow(world, surfaces);
    }
}

/// <summary>A world's navmeshes; see <see cref="Navigation3D"/> and <see cref="Navigation2D"/>.</summary>
public static class NavigationWorld
{
    /// <summary>The world's navmeshes, which the Navigation package keeps among its services.</summary>
    /// <exception cref="InvalidOperationException">The package's plugin is not built in this world.</exception>
    public static Navigation3D Navigation3D(this World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Services.Get<Navigation3D>();
    }

    /// <summary>The world's navmeshes in 2D, which the Navigation package keeps among its services.</summary>
    /// <exception cref="InvalidOperationException">The package's plugin is not built in this world.</exception>
    public static Navigation2D Navigation2D(this World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Services.Get<Navigation2D>();
    }

    /// <summary>The world's 3D and 2D navmeshes, made and kept among its services the first time a plugin asks.</summary>
    internal static (Navigation3D Navigation3D, Navigation2D Navigation2D) Kept(World world)
    {
        if (!world.Services.TryGet(out Navigation3D? navigation3D))
        {
            navigation3D = new Navigation3D();
            world.Services.Add(navigation3D);
        }

        if (!world.Services.TryGet(out Navigation2D? navigation2D))
        {
            navigation2D = new Navigation2D();
            world.Services.Add(navigation2D);
        }

        return (navigation3D, navigation2D);
    }
}

/// <summary>
/// Keeps a world's navmeshes (<see cref="Navigation3D"/>, <see cref="Navigation2D"/>) as its surfaces
/// are, while the game is edited and as it plays: a surface's bake loaded as it appears, and let go of
/// as it goes.
/// </summary>
[ExecuteAlways]
public sealed class NavigationPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;
        (Navigation3D navigation3D, Navigation2D navigation2D) = NavigationWorld.Kept(world);

        // Alone, as a navmesh is read with the world: its file, and the name of a surface whose is not read.
        SystemId follow = schedule.Add("NavMesh surfaces", [world.Component<NavMeshSurface3D>().Read()], context => navigation3D.Follow(world, context.Chunks));
        schedule.RunAlone(follow);
        SystemId follow2D = schedule.Add("NavMesh surfaces 2D", [world.Component<NavMeshSurface2D>().Read()], context => navigation2D.Follow(world, context.Chunks));
        schedule.RunAlone(follow2D);
    }
}

/// <summary>
/// Walks a world's agents and stands its obstacles while the game plays (<see cref="NavMeshAgent3D"/>,
/// <see cref="NavMeshObstacle3D"/>, and their 2D twins), never while it is edited; and lets go of them as
/// the game stops, the navmeshes read again as they were baked, so what obstacles cut into them goes
/// with them.
/// </summary>
public sealed class NavigationAgentsPlugin : IPlugin
{
    private Navigation3D? _navigation3D;
    private Navigation2D? _navigation2D;
    private Query? _obstacles;
    private Query? _obstacles2D;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;
        (Navigation3D navigation3D, Navigation2D navigation2D) = NavigationWorld.Kept(world);
        (_navigation3D, _navigation2D) = (navigation3D, navigation2D);

        _obstacles?.Dispose();
        _obstacles2D?.Dispose();
        Query obstacles = world.CreateQuery(world.Component<NavMeshObstacle3D>().Read(), world.GlobalTransform().Read());
        Query obstacles2D = world.CreateQuery(world.Component<NavMeshObstacle2D>().Read(), world.GlobalTransform().Read());
        (_obstacles, _obstacles2D) = (obstacles, obstacles2D);

        // Alone, as it moves Detour's crowds and reads where each agent's target is with the world.
        SystemId walking = schedule.Add(
            "NavMesh agents",
            [world.Component<NavMeshAgent3D>().Write(), world.Transform().Write(), world.GlobalTransform().Read()],
            context => navigation3D.Walk(world, context.Chunks, obstacles.Resolve(), context.DeltaTime));
        schedule.RunAlone(walking);
        SystemId walking2D = schedule.Add(
            "NavMesh agents 2D",
            [world.Component<NavMeshAgent2D>().Write(), world.Transform().Write(), world.GlobalTransform().Read()],
            context => navigation2D.Walk(world, context.Chunks, obstacles2D.Resolve(), context.DeltaTime));
        schedule.RunAlone(walking2D);
    }

    /// <inheritdoc/>
    public void Stopping(World world)
    {
        _navigation3D?.Stop();
        _navigation2D?.Stop();
        _obstacles?.Dispose();
        _obstacles2D?.Dispose();
        (_obstacles, _obstacles2D) = (null, null);
    }
}
