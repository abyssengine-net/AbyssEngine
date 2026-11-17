using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>The world's agents and obstacles in 2D while the game plays; see <see cref="NavMeshAgent2D"/> and <see cref="NavMeshObstacle2D"/>.</summary>
public sealed partial class Navigation2D
{
    // How fast an agent's own movement must be, in units a second, for it to turn to face it.
    private const float Turning = 0.05f;

    // How far an obstacle reaches below and above the floor in Recast's space: anything it cuts lies in it.
    private const float Reach = 1f;

    private readonly List<AgentRow> _rows = [];
    private readonly List<ObstacleRow> _obstacleRows = [];

    /// <summary>How many agents walk a navmesh while the game plays.</summary>
    public int Walking => _core.Walking;

    /// <summary>How many obstacles are cut out of a navmesh while the game plays.</summary>
    public int Carved => _core.Carved;

    /// <summary>
    /// The corners of the path the agent on <paramref name="agent"/> walks while the game plays, from
    /// where it is to where it was sent, into <paramref name="corners"/>.
    /// </summary>
    /// <returns>How many; none where it walks nowhere, or the game is not playing.</returns>
    public int PathOf(ulong agent, Span<Vector2> corners)
    {
        Span<Vector3> found = stackalloc Vector3[Math.Min(corners.Length, NavMesh3D.MaxCorners)];
        int count = _core.PathOf(agent, found);
        for (int at = 0; at < count; at++)
        {
            corners[at] = Plane2D.FromRecast(found[at]);
        }

        return count;
    }

    /// <summary>
    /// A frame of the agents and obstacles: each obstacle cut into, or steered around on, the navmeshes
    /// it stands on; each agent put on the navmesh of its type, sent where its fields say, and moved on
    /// by <paramref name="seconds"/> with the others; and what each then does written back into it and
    /// its Transform. What the agents' plugin's system does while the game plays.
    /// </summary>
    internal void Walk(World world, ChunkCollection agents, ChunkCollection obstacles, float seconds)
    {
        NavigationSettings settings = world.Settings<NavigationSettings>();
        ComponentId global = world.GlobalTransform().Id;

        _obstacleRows.Clear();
        foreach (Chunk chunk in obstacles)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshObstacle2D> held = chunk.GetReadOnlySpan<NavMeshObstacle2D>(0);
            ReadOnlySpan<GlobalTransform> placed = chunk.GetReadOnlySpan<GlobalTransform>(1);
            for (int at = 0; at < entities.Length; at++)
            {
                _obstacleRows.Add(Obstacle(entities[at], held[at], placed[at]));
            }
        }

        _rows.Clear();
        foreach (Chunk chunk in agents)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<NavMeshAgent2D> held = chunk.GetReadOnlySpan<NavMeshAgent2D>(0);
            ReadOnlySpan<Transform> transforms = chunk.GetReadOnlySpan<Transform>(1);
            ReadOnlySpan<GlobalTransform> placed = chunk.GetReadOnlySpan<GlobalTransform>(2);
            for (int at = 0; at < entities.Length; at++)
            {
                _rows.Add(Row(world, entities[at], held[at], transforms[at], placed[at], settings, global));
            }
        }

        Span<AgentRow> rows = CollectionsMarshal.AsSpan(_rows);
        _core.Walk(rows, CollectionsMarshal.AsSpan(_obstacleRows), seconds);

        int next = 0;
        foreach (Chunk chunk in agents)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            Span<NavMeshAgent2D> held = chunk.GetSpan<NavMeshAgent2D>(0);
            Span<Transform> transforms = chunk.GetSpan<Transform>(1);
            ReadOnlySpan<GlobalTransform> placed = chunk.GetReadOnlySpan<GlobalTransform>(2);
            for (int at = 0; at < entities.Length; at++)
            {
                ref readonly AgentRow row = ref rows[next++];
                ref NavMeshAgent2D agent = ref held[at];
                (agent.Velocity, agent.RemainingDistance, agent.Arrived, agent.OnNavMesh) = (Plane2D.FromRecast(row.Velocity), row.RemainingDistance, row.Arrived, row.OnNavMesh);
                (agent.OnLink, agent.LinkProgress, agent.LinkStart, agent.LinkEnd) = (row.OnLink, row.LinkProgress, Plane2D.FromRecast(row.LinkStart), Plane2D.FromRecast(row.LinkEnd));
                if (row.Placed)
                {
                    Place(world, entities[at], ref transforms[at], placed[at], agent, Plane2D.FromRecast(row.PlacedAt), Plane2D.FromRecast(row.Facing), seconds, global);
                }
            }
        }
    }

    /// <summary>
    /// Lets go of every agent and obstacle as the game stops, and of every navmesh with them, which
    /// are read again from their files as they were baked: what obstacles cut into them goes.
    /// </summary>
    internal void Stop() => _core.Stop();

    /// <summary>An agent as the core walks it: its fields, where its GlobalTransform and its Transform put it, and where it is sent.</summary>
    private static AgentRow Row(World world, ulong entity, in NavMeshAgent2D agent, in Transform transform, in GlobalTransform placed, in NavigationSettings settings, ComponentId global)
    {
        NavAgentType3D type = settings.AgentType(agent.AgentType);

        // Where its Transform puts it now matters only to one the game's code moves across links.
        Matrix4x4 parent = !agent.AutoTraverse && world.ParentOf(entity) is { } above && Navigation3D.GlobalOf(world, above, global) is { } held
            ? Navigation3D.Matrix(held)
            : Matrix4x4.Identity;
        Vector3 now = Vector3.Transform(new Vector3(transform.TranslationX, transform.TranslationY, transform.TranslationZ), parent);
        return new AgentRow
        {
            Entity = entity,
            AgentType = agent.AgentType,
            Type = type,
            Walks = NavigationCore.Walks(type, agent.Speed, agent.Acceleration, agent.Priority, (int)agent.Avoidance, agent.AreaMask),
            Feet = Plane2D.ToRecast(Flat(placed.Translation)),
            Now = Plane2D.ToRecast(new Vector2(now.X, now.Y)),
            Goal = agent.Stopped ? null : GoalOf(world, agent, global),
            Stopped = agent.Stopped,
            UpdatePosition = agent.UpdatePosition,
            UpdateRotation = agent.UpdateRotation,
            AutoBraking = agent.AutoBraking,
            AutoTraverse = agent.AutoTraverse,
            StoppingDistance = agent.StoppingDistance,
            Speed = agent.Speed,
            OnLink = agent.OnLink,
            Velocity = Plane2D.ToRecast(agent.Velocity),
            RemainingDistance = agent.RemainingDistance,
            Arrived = agent.Arrived,
            OnNavMesh = agent.OnNavMesh,
            LinkProgress = agent.LinkProgress,
            LinkStart = Plane2D.ToRecast(agent.LinkStart),
            LinkEnd = Plane2D.ToRecast(agent.LinkEnd),
        };
    }

    /// <summary>
    /// An obstacle as the core stands it: its shape where its entity's GlobalTransform puts it, scaled
    /// and turned as the entity is, reaching above and below the floor.
    /// </summary>
    private static ObstacleRow Obstacle(ulong entity, in NavMeshObstacle2D obstacle, in GlobalTransform placed)
    {
        Vector2 x = Flat(placed.AxisX);
        Vector2 y = Flat(placed.AxisY);
        Vector2 center = Flat(placed.Translation) + (x * obstacle.Center.X) + (y * obstacle.Center.Y);
        bool circle = obstacle.Shape == NavMeshObstacleShape2D.Circle;
        Vector2 half = circle
            ? new Vector2(MathF.Abs(obstacle.Radius) * MathF.Max(x.Length(), y.Length()))
            : new Vector2(MathF.Abs(obstacle.Size.X) * x.Length(), MathF.Abs(obstacle.Size.Y) * y.Length()) / 2f;
        return new ObstacleRow
        {
            Entity = entity,
            Center = Plane2D.ToRecast(center) + new Vector3(0f, Reach / 2f, 0f),
            Half = new Vector3(half.X, Reach, half.Y),

            // Its X turned on the plane is turned about up in Recast's space by as much, as Detour takes it.
            Yaw = MathF.Atan2(x.Y, x.X),
            Cylinder = circle,
            Carve = obstacle.Carve,
            MoveThreshold = obstacle.MoveThreshold,
            TimeToStationary = obstacle.TimeToStationary,
            CarveOnlyStationary = obstacle.CarveOnlyStationary,
        };
    }

    /// <summary>
    /// An agent's entity put where it walks, <paramref name="feet"/>, its depth kept, and turned about Z
    /// so its up points along <paramref name="moving"/>, in its parent's units.
    /// </summary>
    private static void Place(World world, ulong entity, ref Transform transform, in GlobalTransform placed, in NavMeshAgent2D agent, Vector2 feet, Vector2 moving, float seconds, ComponentId global)
    {
        Matrix4x4 parent = world.ParentOf(entity) is { } above && Navigation3D.GlobalOf(world, above, global) is { } held ? Navigation3D.Matrix(held) : Matrix4x4.Identity;
        Matrix4x4.Invert(parent, out Matrix4x4 local);

        if (agent.UpdatePosition)
        {
            Vector3 there = Vector3.Transform(new Vector3(feet.X, feet.Y, placed.Translation.AsVector3().Z), local);
            (transform.TranslationX, transform.TranslationY, transform.TranslationZ) = (there.X, there.Y, there.Z);
        }

        if (agent.UpdateRotation && moving.Length() > Turning)
        {
            Vector2 up = Flat(placed.AxisY);
            float now = up.LengthSquared() > 0f ? MathF.Atan2(-up.X, up.Y) : 0f;
            float wanted = MathF.Atan2(-moving.X, moving.Y);
            float turn = MathF.IEEERemainder(wanted - now, MathF.Tau);
            float most = MathF.Max(agent.AngularSpeed, 0f) * MathF.PI / 180f * seconds;
            float angle = now + Math.Clamp(turn, -most, most);
            Quaternion inWorld = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle);
            Quaternion turned = Quaternion.Normalize(Quaternion.Inverse(Navigation3D.RotationOf(parent)) * inWorld);
            transform.Rotation = Vector128.Create(turned.X, turned.Y, turned.Z, turned.W);
        }
    }

    /// <summary>Where an agent is sent, in Recast's space: its target's entity where it names one that is there, else its destination where it has one.</summary>
    private static Vector3? GoalOf(World world, in NavMeshAgent2D agent, ComponentId global)
    {
        if (!agent.Target.IsNone && Navigation3D.GlobalOf(world, agent.Target.Entity, global) is { } target)
        {
            return Plane2D.ToRecast(Flat(target.Translation));
        }

        return agent.HasDestination ? Plane2D.ToRecast(agent.Destination) : null;
    }

    /// <summary>A point or an axis of a GlobalTransform on the plane: its X and Y.</summary>
    internal static Vector2 Flat(Vector128<float> held) => new(held.GetElement(0), held.GetElement(1));
}
