using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Navigation;

/// <summary>The world's agents and obstacles while the game plays; see <see cref="NavMeshAgent3D"/> and <see cref="NavMeshObstacle3D"/>.</summary>
public sealed partial class Navigation3D
{
    // How fast an agent's own movement must be, in meters a second, for it to turn to face it.
    private const float Turning = 0.05f;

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
    public int PathOf(ulong agent, Span<Vector3> corners) => _core.PathOf(agent, corners);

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
            ReadOnlySpan<NavMeshObstacle3D> held = chunk.GetReadOnlySpan<NavMeshObstacle3D>(0);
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
            ReadOnlySpan<NavMeshAgent3D> held = chunk.GetReadOnlySpan<NavMeshAgent3D>(0);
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
            Span<NavMeshAgent3D> held = chunk.GetSpan<NavMeshAgent3D>(0);
            Span<Transform> transforms = chunk.GetSpan<Transform>(1);
            ReadOnlySpan<GlobalTransform> placed = chunk.GetReadOnlySpan<GlobalTransform>(2);
            for (int at = 0; at < entities.Length; at++)
            {
                ref readonly AgentRow row = ref rows[next++];
                ref NavMeshAgent3D agent = ref held[at];
                (agent.Velocity, agent.RemainingDistance, agent.Arrived, agent.OnNavMesh) = (row.Velocity, row.RemainingDistance, row.Arrived, row.OnNavMesh);
                (agent.OnLink, agent.LinkProgress, agent.LinkStart, agent.LinkEnd) = (row.OnLink, row.LinkProgress, row.LinkStart, row.LinkEnd);
                if (row.Placed)
                {
                    Place(world, entities[at], ref transforms[at], placed[at], agent, row.PlacedAt, row.Facing, seconds, global);
                }
            }
        }
    }

    /// <summary>
    /// Lets go of every agent and obstacle as the game stops, and of every navmesh with them, which
    /// are read again from their files as they were baked: what obstacles cut into them goes.
    /// </summary>
    internal void Stop() => _core.Stop();

    /// <summary>An agent as the core walks it: its fields, its feet where its GlobalTransform and its Transform put them, and where it is sent.</summary>
    private static AgentRow Row(World world, ulong entity, in NavMeshAgent3D agent, in Transform transform, in GlobalTransform placed, in NavigationSettings settings, ComponentId global)
    {
        NavAgentType3D type = settings.AgentType(agent.AgentType);
        Vector3 up = new(0f, agent.BaseOffset, 0f);

        // Where its Transform puts it now matters only to one the game's code moves across links.
        Matrix4x4 parent = !agent.AutoTraverse && world.ParentOf(entity) is { } above && GlobalOf(world, above, global) is { } held ? Matrix(held) : Matrix4x4.Identity;
        return new AgentRow
        {
            Entity = entity,
            AgentType = agent.AgentType,
            Type = type,
            Walks = NavigationCore.Walks(type, agent.Speed, agent.Acceleration, agent.Priority, (int)agent.Avoidance, agent.AreaMask),
            Feet = placed.Translation.AsVector3() - up,
            Now = Vector3.Transform(new Vector3(transform.TranslationX, transform.TranslationY, transform.TranslationZ), parent) - up,
            Goal = agent.Stopped ? null : GoalOf(world, agent, global),
            Stopped = agent.Stopped,
            UpdatePosition = agent.UpdatePosition,
            UpdateRotation = agent.UpdateRotation,
            AutoBraking = agent.AutoBraking,
            AutoTraverse = agent.AutoTraverse,
            StoppingDistance = agent.StoppingDistance,
            Speed = agent.Speed,
            OnLink = agent.OnLink,
            Velocity = agent.Velocity,
            RemainingDistance = agent.RemainingDistance,
            Arrived = agent.Arrived,
            OnNavMesh = agent.OnNavMesh,
            LinkProgress = agent.LinkProgress,
            LinkStart = agent.LinkStart,
            LinkEnd = agent.LinkEnd,
        };
    }

    /// <summary>
    /// An obstacle as the core stands it: its shape where its entity's GlobalTransform puts it, scaled
    /// as the entity is, a box turned with it about up alone.
    /// </summary>
    private static ObstacleRow Obstacle(ulong entity, in NavMeshObstacle3D obstacle, in GlobalTransform placed)
    {
        Vector3 x = placed.AxisX.AsVector3();
        Vector3 y = placed.AxisY.AsVector3();
        Vector3 z = placed.AxisZ.AsVector3();
        bool cylinder = obstacle.Shape == NavMeshObstacleShape3D.Cylinder;
        Vector3 half = cylinder
            ? new Vector3(MathF.Abs(obstacle.Radius) * MathF.Max(x.Length(), z.Length()), MathF.Abs(obstacle.Height) * y.Length() / 2f, 0f)
            : new Vector3(MathF.Abs(obstacle.Size.X) * x.Length(), MathF.Abs(obstacle.Size.Y) * y.Length(), MathF.Abs(obstacle.Size.Z) * z.Length()) / 2f;
        half.Z = cylinder ? half.X : half.Z;
        return new ObstacleRow
        {
            Entity = entity,
            Center = (x * obstacle.Center.X) + (y * obstacle.Center.Y) + (z * obstacle.Center.Z) + placed.Translation.AsVector3(),
            Half = half,

            // How far its X is turned about up, as the world turns and Detour takes it (DetourTileCache.cpp, addBoxObstacle).
            Yaw = MathF.Atan2(-x.Z, x.X),
            Cylinder = cylinder,
            Carve = obstacle.Carve,
            MoveThreshold = obstacle.MoveThreshold,
            TimeToStationary = obstacle.TimeToStationary,
            CarveOnlyStationary = obstacle.CarveOnlyStationary,
        };
    }

    /// <summary>
    /// An agent's entity put where it walks, <paramref name="feet"/>, <see cref="NavMeshAgent3D.BaseOffset"/>
    /// above it, and turned toward <paramref name="moving"/> about up, in its parent's units.
    /// </summary>
    private static void Place(World world, ulong entity, ref Transform transform, in GlobalTransform placed, in NavMeshAgent3D agent, Vector3 feet, Vector3 moving, float seconds, ComponentId global)
    {
        Matrix4x4 parent = world.ParentOf(entity) is { } above && GlobalOf(world, above, global) is { } held ? Matrix(held) : Matrix4x4.Identity;
        Matrix4x4.Invert(parent, out Matrix4x4 local);

        if (agent.UpdatePosition)
        {
            Vector3 there = Vector3.Transform(feet + new Vector3(0f, agent.BaseOffset, 0f), local);
            (transform.TranslationX, transform.TranslationY, transform.TranslationZ) = (there.X, there.Y, there.Z);
        }

        moving.Y = 0f;
        if (agent.UpdateRotation && moving.Length() > Turning)
        {
            Vector3 facing = placed.AxisZ.AsVector3() with { Y = 0f };
            float now = facing.LengthSquared() > 0f ? MathF.Atan2(facing.X, facing.Z) : 0f;
            float wanted = MathF.Atan2(moving.X, moving.Z);
            float turn = MathF.IEEERemainder(wanted - now, MathF.Tau);
            float most = MathF.Max(agent.AngularSpeed, 0f) * MathF.PI / 180f * seconds;
            float yaw = now + Math.Clamp(turn, -most, most);
            Quaternion inWorld = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
            Quaternion turned = Quaternion.Normalize(Quaternion.Inverse(RotationOf(parent)) * inWorld);
            transform.Rotation = Vector128.Create(turned.X, turned.Y, turned.Z, turned.W);
        }
    }

    /// <summary>Where an agent is sent: its target's entity where it names one that is there, else its destination where it has one.</summary>
    private static Vector3? GoalOf(World world, in NavMeshAgent3D agent, ComponentId global)
    {
        if (!agent.Target.IsNone && GlobalOf(world, agent.Target.Entity, global) is { } target)
        {
            return target.Translation.AsVector3();
        }

        return agent.HasDestination ? agent.Destination : null;
    }

    /// <summary>An entity's GlobalTransform; null where it is gone or has none.</summary>
    internal static GlobalTransform? GlobalOf(World world, ulong entity, ComponentId global)
    {
        Span<byte> bytes = stackalloc byte[ComponentType<GlobalTransform>.Size];
        try
        {
            world.ReadComponent(entity, global, bytes);
        }
        catch (AbyssException)
        {
            return null;
        }

        return MemoryMarshal.Read<GlobalTransform>(bytes);
    }

    /// <summary>A GlobalTransform as a matrix, which <see cref="Vector3.Transform(Vector3, Matrix4x4)"/> places points with.</summary>
    internal static Matrix4x4 Matrix(in GlobalTransform placed)
    {
        Vector3 x = placed.AxisX.AsVector3();
        Vector3 y = placed.AxisY.AsVector3();
        Vector3 z = placed.AxisZ.AsVector3();
        Vector3 at = placed.Translation.AsVector3();
        return new Matrix4x4(x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, z.X, z.Y, z.Z, 0f, at.X, at.Y, at.Z, 1f);
    }

    /// <summary>How a matrix turns, its scale left out.</summary>
    internal static Quaternion RotationOf(Matrix4x4 matrix) =>
        Matrix4x4.Decompose(matrix, out _, out Quaternion rotation, out _) ? rotation : Quaternion.Identity;
}
