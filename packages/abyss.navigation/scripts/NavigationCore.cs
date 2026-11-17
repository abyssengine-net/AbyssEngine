using System.Numerics;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>A surface as the core follows it: its entity, the agent type it is baked for, and the bake it names.</summary>
internal readonly record struct SurfaceRow(ulong Entity, int AgentType, FileRef Baked);

/// <summary>
/// The navmeshes a world's surfaces of one kind were baked as, and its agents and obstacles on them
/// while the game plays, all in Recast's space: the core of <see cref="Navigation3D"/> and
/// <see cref="Navigation2D"/>, each of which tells it what its components say there and writes back
/// what walking did.
/// </summary>
/// <remarks>
/// <b>Safe from systems running in parallel</b>: each navmesh is asked one question at a time.
/// </remarks>
internal sealed partial class NavigationCore(string surfaceName) : IDisposable
{
    private readonly Lock _gate = new();
    private readonly Dictionary<ulong, Loaded> _loaded = [];
    private readonly HashSet<ulong> _seen = [];
    private readonly HashSet<(ulong, FileRef)> _failed = [];
    private float[] _costs = [];

    /// <summary>Moves on whenever a navmesh is loaded or let go of: what something drawing them follows.</summary>
    public int Version { get; private set; }

    /// <summary>The surfaces whose navmeshes are loaded, with the agent type each is for.</summary>
    public IReadOnlyList<(ulong Surface, int AgentType)> Surfaces
    {
        get
        {
            lock (_gate)
            {
                return [.. _loaded.Select(pair => (pair.Key, pair.Value.AgentType))];
            }
        }
    }

    /// <summary>
    /// Has <paramref name="use"/> read the navmesh <paramref name="surface"/> was baked as, with it held
    /// so nothing lets go of it meanwhile.
    /// </summary>
    /// <returns>Whether one is loaded for it.</returns>
    public bool With(ulong surface, Action<NavMesh3D> use)
    {
        lock (_gate)
        {
            if (!_loaded.TryGetValue(surface, out Loaded? loaded))
            {
                return false;
            }

            use(loaded.NavMesh);
            return true;
        }
    }

    /// <summary>Has the navmesh of <paramref name="surface"/> read again as it is next seen: what a bake does.</summary>
    public void Forget(ulong surface)
    {
        lock (_gate)
        {
            if (_loaded.Remove(surface, out Loaded? loaded))
            {
                Drop(loaded);
                loaded.NavMesh.Dispose();
                Version++;
            }
        }
    }

    /// <summary>Lets go of every navmesh.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            foreach (Loaded loaded in _loaded.Values)
            {
                loaded.NavMesh.Dispose();
            }

            _loaded.Clear();
            _walkers.Clear();
            _blockers.Clear();
            Version++;
        }
    }

    /// <summary>
    /// Follows the surfaces as they are now: each one baked loaded where it is not, or where it names
    /// another bake now, and each one gone, or no longer baked, let go of.
    /// </summary>
    public void Follow(World world, IEnumerable<SurfaceRow> surfaces)
    {
        lock (_gate)
        {
            _seen.Clear();

            // What a meter of each area costs, as Project Settings ▸ Navigation says now.
            float[] costs = world.Settings<NavigationSettings>().AreaCosts();
            if (!costs.AsSpan().SequenceEqual(_costs))
            {
                _costs = costs;
                foreach (Loaded each in _loaded.Values)
                {
                    each.NavMesh.SetAreaCosts(costs);
                }
            }

            foreach (SurfaceRow surface in surfaces)
            {
                Keep(world, surface);
            }

            foreach (ulong gone in _loaded.Keys.Where(surface => !_seen.Contains(surface)).ToList())
            {
                _loaded.Remove(gone, out Loaded? loaded);
                Drop(loaded!);
                loaded!.NavMesh.Dispose();
                Version++;
            }
        }
    }

    /// <summary>
    /// Asks <paramref name="ask"/> of each navmesh of <paramref name="agentType"/> that <paramref name="at"/>
    /// is on, until one answers.
    /// </summary>
    public bool Ask(int agentType, Vector3 at, Func<NavMesh3D, bool> ask)
    {
        lock (_gate)
        {
            foreach (Loaded loaded in _loaded.Values)
            {
                if (loaded.AgentType == agentType && loaded.NavMesh.ClosestPoint(at, out _) && ask(loaded.NavMesh))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private void Keep(World world, SurfaceRow surface)
    {
        if (surface.Baked.IsNone)
        {
            return;
        }

        if (_loaded.TryGetValue(surface.Entity, out Loaded? loaded) && loaded.Baked == surface.Baked)
        {
            loaded.AgentType = surface.AgentType;
            _seen.Add(surface.Entity);
            return;
        }

        if (loaded is not null)
        {
            _loaded.Remove(surface.Entity);
            Drop(loaded);
            loaded.NavMesh.Dispose();
            Version++;
        }

        try
        {
            NavMesh3D navmesh = NavMeshFile.Read(world.ReadFile(surface.Baked));
            navmesh.SetAreaCosts(_costs);
            _loaded[surface.Entity] = new Loaded(surface.Baked, navmesh) { AgentType = surface.AgentType };
            _seen.Add(surface.Entity);
            Version++;
        }
        catch (Exception refused) when (refused is KeyNotFoundException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            // Said once a surface: tried again as it names another bake, or as the editor bakes it.
            _loaded.Remove(surface.Entity);
            if (_failed.Add((surface.Entity, surface.Baked)))
            {
                Log.Warning($"Navigation: {world.EntityName(surface.Entity) ?? $"a {surfaceName}"}'s navmesh could not be read: {refused.Message}");
            }
        }
    }

    /// <summary>A surface's navmesh, as it was read: the file it was read from.</summary>
    private sealed class Loaded(FileRef baked, NavMesh3D navmesh)
    {
        private readonly (Vector3 Min, Vector3 Max) _bounds = navmesh.Bounds;

        public FileRef Baked { get; } = baked;

        public NavMesh3D NavMesh { get; } = navmesh;

        public int AgentType { get; set; }

        /// <summary>Whether something <paramref name="reach"/> any way from <paramref name="center"/> touches the box the navmesh fills.</summary>
        public bool Holds(Vector3 center, float reach) =>
            Vector3.Clamp(center, _bounds.Min - new Vector3(reach), _bounds.Max + new Vector3(reach)) == center;
    }
}
