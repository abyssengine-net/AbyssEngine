using System.Numerics;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>
/// An agent as the core walks it, in Recast's space: what its component and its entity say, read before
/// a frame, and what walking it did, written back after it.
/// </summary>
internal struct AgentRow
{
    /// <summary>Its entity.</summary>
    public ulong Entity;

    /// <summary>Its agent type, by its place, and the type itself.</summary>
    public int AgentType;

    public NavAgentType3D Type;

    /// <summary>How it walks, as the crowd takes it.</summary>
    public Recast.Agent Walks;

    /// <summary>Where its feet are, as its GlobalTransform puts it.</summary>
    public Vector3 Feet;

    /// <summary>Where its feet are as its Transform puts it now: where the game's code moved it across a link.</summary>
    public Vector3 Now;

    /// <summary>Where it is sent; null for nowhere.</summary>
    public Vector3? Goal;

    public bool Stopped;
    public bool UpdatePosition;
    public bool UpdateRotation;
    public bool AutoBraking;
    public bool AutoTraverse;
    public float StoppingDistance;
    public float Speed;

    /// <summary>Whether it is on a link: written as it starts across, and cleared by the game's code that moved it across.</summary>
    public bool OnLink;

    public Vector3 Velocity;
    public float RemainingDistance;
    public bool Arrived;
    public bool OnNavMesh;
    public float LinkProgress;
    public Vector3 LinkStart;
    public Vector3 LinkEnd;

    /// <summary>Whether its entity is to be put at <see cref="PlacedAt"/>, its feet, and turned toward <see cref="Facing"/>, as its fields say.</summary>
    public bool Placed;

    public Vector3 PlacedAt;
    public Vector3 Facing;
}

/// <summary>An obstacle as the core stands it, in Recast's space: its shape where its entity puts it, and how it is cut out.</summary>
internal struct ObstacleRow
{
    public ulong Entity;
    public Vector3 Center;

    /// <summary>A box's half size each way; a cylinder's radius in X and Z, and half its height in Y.</summary>
    public Vector3 Half;

    /// <summary>How far a box is turned about up, as Detour takes it.</summary>
    public float Yaw;

    public bool Cylinder;
    public bool Carve;
    public float MoveThreshold;
    public float TimeToStationary;
    public bool CarveOnlyStationary;
}

/// <summary>The agents and obstacles of a <see cref="NavigationCore"/> while the game plays.</summary>
internal sealed partial class NavigationCore
{
    // How far a goal moves, at least, before its agent is sent to it again, in meters: a target
    // walking away is followed without its path searched for every frame.
    private const float Resend = 0.25f;

    // How far past its stopping distance an agent that arrived is pushed, in meters, before it walks back.
    private const float Rearrive = 0.25f;

    private readonly Dictionary<ulong, Walker> _walkers = [];
    private readonly Dictionary<ulong, Blocker> _blockers = [];
    private readonly HashSet<ulong> _met = [];
    private readonly HashSet<string> _said = [];

    /// <summary>How many agents walk a navmesh while the game plays.</summary>
    public int Walking
    {
        get
        {
            lock (_gate)
            {
                return _walkers.Values.Count(walker => walker.On is not null);
            }
        }
    }

    /// <summary>How many obstacles are cut out of a navmesh while the game plays.</summary>
    public int Carved
    {
        get
        {
            lock (_gate)
            {
                return _blockers.Values.Sum(blocker => blocker.On.Values.Count(cut => cut.Carved != 0));
            }
        }
    }

    /// <summary>
    /// The corners of the path the agent on <paramref name="agent"/> walks while the game plays, from
    /// where it is to where it was sent, into <paramref name="corners"/>.
    /// </summary>
    /// <returns>How many; none where it walks nowhere, or the game is not playing.</returns>
    public int PathOf(ulong agent, Span<Vector3> corners)
    {
        lock (_gate)
        {
            return _walkers.TryGetValue(agent, out Walker? walker) && walker.On is { } on && walker.Index >= 0
                ? on.NavMesh.AgentPath(walker.Index, corners)
                : 0;
        }
    }

    /// <summary>
    /// A frame of the agents and obstacles: each obstacle cut into, or steered around on, the navmeshes
    /// it stands on; each agent put on the navmesh of its type, sent where its row says, and moved on by
    /// <paramref name="seconds"/> with the others; and what each then does written into its row.
    /// </summary>
    public void Walk(Span<AgentRow> agents, ReadOnlySpan<ObstacleRow> obstacles, float seconds)
    {
        lock (_gate)
        {
            Block(obstacles, seconds);
            Send(agents);
            foreach (Loaded loaded in _loaded.Values)
            {
                if (loaded.NavMesh.Update(seconds))
                {
                    Version++;
                }
            }

            Moved(agents, seconds);
        }
    }

    /// <summary>
    /// Lets go of every agent and obstacle as the game stops, and of every navmesh with them, which
    /// are read again from their files as they were baked: what obstacles cut into them goes.
    /// </summary>
    public void Stop()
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
            _said.Clear();
            Version++;
        }
    }

    /// <summary>Forgets what walked or stood on a navmesh let go of: its crowd and its cuts went with it.</summary>
    private void Drop(Loaded loaded)
    {
        foreach (Walker walker in _walkers.Values.Where(walker => walker.On == loaded))
        {
            walker.On = null;
            walker.Index = -1;
            walker.Crossing = null;
        }

        foreach (Blocker blocker in _blockers.Values)
        {
            blocker.On.Remove(loaded);
        }
    }

    /// <summary>Each obstacle, where it is now, on each navmesh it stands on: cut in, or steered around.</summary>
    private void Block(ReadOnlySpan<ObstacleRow> obstacles, float seconds)
    {
        _met.Clear();
        foreach (ref readonly ObstacleRow obstacle in obstacles)
        {
            _met.Add(obstacle.Entity);
            if (!_blockers.TryGetValue(obstacle.Entity, out Blocker? blocker))
            {
                blocker = new Blocker();
                _blockers[obstacle.Entity] = blocker;
            }

            blocker.Follow(obstacle, seconds);
            foreach (Loaded loaded in _loaded.Values)
            {
                Stand(obstacle.Entity, blocker, loaded);
            }
        }

        foreach (ulong gone in _blockers.Keys.Where(entity => !_met.Contains(entity)).ToList())
        {
            _blockers.Remove(gone, out Blocker? blocker);
            foreach ((Loaded loaded, Cut cut) in blocker!.On)
            {
                Lift(loaded, cut);
            }
        }
    }

    /// <summary>An obstacle on one navmesh: cut into it, steered around on it, or nothing where it is not on it.</summary>
    private void Stand(ulong entity, Blocker blocker, Loaded loaded)
    {
        bool on = loaded.Holds(blocker.Center, blocker.Reach);
        if (!on)
        {
            if (blocker.On.Remove(loaded, out Cut? left))
            {
                Lift(loaded, left);
            }

            return;
        }

        if (!blocker.On.TryGetValue(loaded, out Cut? cut))
        {
            cut = new Cut();
            blocker.On[loaded] = cut;
        }

        if (blocker.Carving)
        {
            if (cut.Agent >= 0)
            {
                loaded.NavMesh.RemoveAgent(cut.Agent);
                cut.Agent = -1;
            }

            // Cut again where it is now, where it moved since: what a carving that moves does.
            if (cut.Carved != 0 && !blocker.Cuts(cut) && loaded.NavMesh.RemoveObstacle(cut.Carved))
            {
                cut.Carved = 0;
            }

            if (cut.Carved == 0)
            {
                cut.Carved = loaded.NavMesh.AddObstacle(blocker.Cylinder, blocker.Center, blocker.Half, blocker.Yaw);
                if (cut.Carved != 0)
                {
                    (cut.Center, cut.Half, cut.Yaw) = (blocker.Center, blocker.Half, blocker.Yaw);
                }
                else
                {
                    Say(entity, $"an obstacle could not be cut into a navmesh: {Recast.Error()}");
                }
            }

            return;
        }

        if (cut.Carved != 0 && loaded.NavMesh.RemoveObstacle(cut.Carved))
        {
            cut.Carved = 0;
        }

        Vector3 foot = blocker.Center - new Vector3(0f, blocker.Half.Y, 0f);
        if (cut.Agent < 0)
        {
            cut.Agent = loaded.NavMesh.AddAgent(foot, blocker.Steered());
            if (cut.Agent < 0)
            {
                Say(entity, $"an obstacle could not be steered around: {Recast.Error()}");
            }
        }
        else
        {
            loaded.NavMesh.SetAgent(cut.Agent, blocker.Steered());
            loaded.NavMesh.PlaceAgent(cut.Agent, foot);
        }
    }

    private static void Lift(Loaded loaded, Cut cut)
    {
        if (cut.Agent >= 0)
        {
            loaded.NavMesh.RemoveAgent(cut.Agent);
        }

        if (cut.Carved != 0)
        {
            loaded.NavMesh.RemoveObstacle(cut.Carved);
        }
    }

    /// <summary>Each agent put on the navmesh of its type, walking as its row says, and sent where it says.</summary>
    private void Send(Span<AgentRow> agents)
    {
        _met.Clear();
        foreach (ref AgentRow agent in agents)
        {
            ulong entity = agent.Entity;
            _met.Add(entity);
            if (!_walkers.TryGetValue(entity, out Walker? walker))
            {
                walker = new Walker();
                _walkers[entity] = walker;
            }

            // Across a link, the crowd holds it not: it is put back on the far side, and sent again.
            if (walker.Crossing is not null)
            {
                continue;
            }

            Vector3 feet = agent.Feet;
            Recast.Agent walks = agent.Walks;
            if (walker.On is null || walker.AgentType != agent.AgentType)
            {
                Leave(walker);
                if (OnNavMeshOf(agent.AgentType, feet) is not { } on)
                {
                    continue;
                }

                int index = on.NavMesh.AddAgent(feet, walks);
                if (index < 0)
                {
                    Say(entity, $"an agent could not be put on its navmesh: {Recast.Error()}");
                    continue;
                }

                (walker.On, walker.Index, walker.Walks, walker.AgentType) = (on, index, walks, agent.AgentType);
                walker.Sent = walker.Arrived = walker.Braking = false;
            }
            else if (!Same(walker.Walks, walks))
            {
                walker.On.NavMesh.SetAgent(walker.Index, walks);
                walker.Walks = walks;
            }

            NavMesh3D navmesh = walker.On.NavMesh;
            if (!agent.UpdatePosition)
            {
                navmesh.PlaceAgent(walker.Index, feet);
            }

            if (agent.Stopped || agent.Goal is not { } goal)
            {
                if (walker.Sent)
                {
                    navmesh.StopAgent(walker.Index);
                }

                walker.Sent = walker.Arrived = walker.Braking = false;
                continue;
            }

            bool moved = !walker.Sent || Vector3.Distance(goal, walker.Goal) > Resend;
            bool pushed = walker.Arrived && Horizontal(feet - walker.End) > agent.StoppingDistance + Rearrive;
            if (moved || pushed)
            {
                walker.Goal = goal;
                walker.End = navmesh.ClosestPoint(goal, out Vector3 end) ? end : goal;
                walker.Sent = navmesh.MoveAgent(walker.Index, goal);
                walker.Arrived = walker.Braking = false;
            }
        }

        foreach (ulong gone in _walkers.Keys.Where(entity => !_met.Contains(entity)).ToList())
        {
            _walkers.Remove(gone, out Walker? walker);
            Leave(walker!);
        }
    }

    /// <summary>What each agent did, written into its row: where it is to be put, and its stop where it came to its end.</summary>
    private void Moved(Span<AgentRow> agents, float seconds)
    {
        foreach (ref AgentRow agent in agents)
        {
            agent.Placed = false;
            if (_walkers.TryGetValue(agent.Entity, out Walker? crossing) && crossing.On is not null && crossing.Crossing is { } leap)
            {
                Cross(ref agent, crossing, leap, seconds);
                continue;
            }

            if (!_walkers.TryGetValue(agent.Entity, out Walker? walker) || walker.On is null
                || !walker.On.NavMesh.ReadAgent(walker.Index, out Recast.AgentState state))
            {
                (agent.Velocity, agent.RemainingDistance, agent.OnNavMesh, agent.Arrived) = (Vector3.Zero, 0f, false, false);
                (agent.OnLink, agent.LinkProgress) = (false, 0f);
                continue;
            }

            NavMesh3D navmesh = walker.On.NavMesh;

            // The crowd started it across a link: the crossing is the agent's own, held where it is.
            if (state.Link >= 0)
            {
                walker.Crossing = Leap.Of(navmesh, state, agent.Type);
                Cross(ref agent, walker, walker.Crossing, seconds);
                continue;
            }

            (agent.OnLink, agent.LinkProgress) = (false, 0f);
            float remaining = walker.Braking ? Horizontal(walker.End - state.Position) : state.RemainingDistance;
            if (walker.Sent && !walker.Arrived && state.PathPending == 0 && (walker.Braking || state.Moving != 0))
            {
                if (remaining <= MathF.Max(agent.StoppingDistance, 0.01f))
                {
                    navmesh.StopAgent(walker.Index);
                    walker.Arrived = true;
                    walker.Braking = false;
                }
                else if (!agent.AutoBraking && (walker.Braking || remaining < agent.Type.Radius * 2f))
                {
                    // Its last stretch at full speed, straight at its end, which Detour's crowd would slow along.
                    Vector3 toward = walker.End - state.Position;
                    toward.Y = 0f;
                    navmesh.AgentVelocity(walker.Index, toward.LengthSquared() > 0f ? Vector3.Normalize(toward) * agent.Speed : Vector3.Zero);
                    walker.Braking = true;
                }
            }

            agent.Velocity = state.Velocity;
            agent.RemainingDistance = walker.Sent && !walker.Arrived ? remaining : 0f;
            agent.Arrived = walker.Arrived;
            agent.OnNavMesh = state.OnNavMesh != 0;

            if (agent.UpdatePosition || agent.UpdateRotation)
            {
                Place(ref agent, state.Position, state.Velocity);
            }
        }
    }

    /// <summary>
    /// A frame of an agent crossing a link: walking to its start, then across in an arc or straight at
    /// its speed, or waiting there for the game's code where it does not cross by itself; and put back on
    /// the navmesh on the far side, or where the game's code moved it, to be sent again.
    /// </summary>
    private static void Cross(ref AgentRow agent, Walker walker, Leap leap, float seconds)
    {
        float speed = MathF.Max(agent.Speed, 0.01f);
        Vector3 was = leap.At;
        if (!agent.AutoTraverse && leap.Done == 0f)
        {
            // Where the crowd stopped it, until the game's code has moved its entity across and says so:
            // put down where its Transform puts it now, which its GlobalTransform shows a frame later.
            if (leap.Waiting && !agent.OnLink)
            {
                Land(walker, agent.Now, ref agent);
                return;
            }

            (leap.Waiting, leap.Approaching) = (true, false);
        }
        else if (leap.Approaching)
        {
            Vector3 toward = leap.Start - leap.At;
            float step = speed * seconds;
            if (toward.Length() <= step)
            {
                (leap.At, leap.Approaching) = (leap.Start, false);
            }
            else
            {
                leap.At += Vector3.Normalize(toward) * step;
            }
        }
        else
        {
            leap.Waiting = false;
            leap.Done = MathF.Min(leap.Done + (speed * seconds / leap.Length), 1f);
            leap.At = leap.Point(leap.Done);
            if (leap.Done >= 1f)
            {
                Land(walker, leap.End, ref agent);
                if (agent.UpdatePosition || agent.UpdateRotation)
                {
                    Place(ref agent, leap.End, Facing(leap) * speed);
                }

                return;
            }
        }

        agent.Velocity = seconds > 0f ? (leap.At - was) / seconds : Vector3.Zero;
        walker.On!.NavMesh.HoldAgent(walker.Index, leap.At, agent.Velocity);
        agent.RemainingDistance = Vector3.Distance(leap.At, leap.End) + Vector3.Distance(leap.End, walker.End);
        (agent.Arrived, agent.OnNavMesh, agent.OnLink) = (false, true, true);
        (agent.LinkProgress, agent.LinkStart, agent.LinkEnd) = (leap.Done, leap.Start, leap.End);
        if (leap.Waiting || !(agent.UpdatePosition || agent.UpdateRotation))
        {
            return;
        }

        Place(ref agent, leap.At, leap.Approaching ? agent.Velocity : Facing(leap) * speed);
    }

    /// <summary>Has an agent's entity put at <paramref name="feet"/> and turned toward <paramref name="velocity"/>, as its fields say.</summary>
    private static void Place(ref AgentRow agent, Vector3 feet, Vector3 velocity) =>
        (agent.Placed, agent.PlacedAt, agent.Facing) = (true, feet, velocity);

    /// <summary>An agent across its link put down on its navmesh at <paramref name="feet"/>, to be sent again where it was sent.</summary>
    private static void Land(Walker walker, Vector3 feet, ref AgentRow agent)
    {
        walker.Crossing = null;
        (agent.OnLink, agent.LinkProgress) = (false, 0f);
        walker.On!.NavMesh.PlaceAgent(walker.Index, feet);
        walker.Sent = walker.Arrived = walker.Braking = false;
    }

    /// <summary>Which way across a link is, seen from above: from its start to its end.</summary>
    private static Vector3 Facing(Leap leap)
    {
        Vector3 across = (leap.End - leap.Start) with { Y = 0f };
        return across.LengthSquared() > 0f ? Vector3.Normalize(across) : Vector3.Zero;
    }

    /// <summary>The navmesh of <paramref name="agentType"/> a point is on, the first of them; null for none.</summary>
    private Loaded? OnNavMeshOf(int agentType, Vector3 at) =>
        _loaded.Values.FirstOrDefault(loaded => loaded.AgentType == agentType && loaded.NavMesh.ClosestPoint(at, out _));

    private static void Leave(Walker walker)
    {
        if (walker.On is { } on && walker.Index >= 0)
        {
            on.NavMesh.RemoveAgent(walker.Index);
        }

        (walker.On, walker.Index, walker.Crossing) = (null, -1, null);
    }

    /// <summary>Says something once of an entity until the game stops.</summary>
    private void Say(ulong entity, string what)
    {
        if (_said.Add($"{entity} {what}"))
        {
            Log.Warning($"Navigation: {what}");
        }
    }

    /// <summary>
    /// How an agent walks, as the crowd takes it: its type's size, its speed and acceleration, a higher
    /// priority's number keeping clear of others more, how well it avoids them, and the areas it walks.
    /// </summary>
    public static Recast.Agent Walks(in NavAgentType3D type, float speed, float acceleration, int priority, int avoidance, int areaMask) => new()
    {
        Radius = type.Radius,
        Height = type.Height,
        MaxSpeed = MathF.Max(speed, 0f),
        MaxAcceleration = MathF.Max(acceleration, 0f),
        SeparationWeight = 2f * (Math.Clamp(priority, 0, 99) + 1) / 51f,
        Avoidance = avoidance,
        Areas = NavMesh3D.Flags(areaMask),
    };

    private static bool Same(in Recast.Agent a, in Recast.Agent b) =>
        a.Radius == b.Radius && a.Height == b.Height && a.MaxSpeed == b.MaxSpeed && a.MaxAcceleration == b.MaxAcceleration
        && a.SeparationWeight == b.SeparationWeight && a.Avoidance == b.Avoidance && a.Areas == b.Areas;

    private static float Horizontal(Vector3 offset) => MathF.Sqrt((offset.X * offset.X) + (offset.Z * offset.Z));

    /// <summary>One agent while the game plays: the navmesh it walks, its number in that one's crowd, and where it was sent.</summary>
    private sealed class Walker
    {
        public Loaded? On;
        public int Index = -1;
        public int AgentType;
        public Recast.Agent Walks;
        public bool Sent;
        public Vector3 Goal;
        public Vector3 End;
        public bool Arrived;
        public bool Braking;
        public Leap? Crossing;
    }

    /// <summary>
    /// An agent crossing a link: where it is, the link's ends, whether it is still walking to the start
    /// or waits there for the game's code, how far across it is, and the arc it jumps in, if any.
    /// </summary>
    private sealed class Leap
    {
        public Vector3 At;
        public Vector3 Start;
        public Vector3 End;
        public bool Approaching = true;
        public bool Waiting;
        public float Done;

        // How far the middle of its arc is above the line between the ends; 0 for a walk across.
        public float Height;

        // How far it goes from the start to the end, in meters, at least a step's.
        public float Length;

        /// <summary>
        /// The crossing of the link an agent of <paramref name="type"/> was started across: a jump in an
        /// arc where its ends differ in height by more than the agent's step or no floor lies under its
        /// middle, its top a quarter of the way across above the higher end, between a quarter of a
        /// meter and a meter and a half; a walk otherwise.
        /// </summary>
        public static Leap Of(NavMesh3D navmesh, in Recast.AgentState state, in NavAgentType3D type)
        {
            var leap = new Leap { At = state.Position, Start = state.LinkStart, End = state.LinkEnd };
            Vector3 middle = (leap.Start + leap.End) / 2f;
            float step = MathF.Max(type.StepHeight, 0.1f);
            bool gap = !navmesh.Near(middle, new Vector3(MathF.Max(type.Radius, 0.1f), step, MathF.Max(type.Radius, 0.1f)));
            float straight = Vector3.Distance(leap.Start, leap.End);
            if (MathF.Abs(leap.End.Y - leap.Start.Y) > step || gap)
            {
                float lift = Math.Clamp(Horizontal(leap.End - leap.Start) / 4f, 0.25f, 1.5f);
                leap.Height = MathF.Max(leap.Start.Y, leap.End.Y) + lift - middle.Y;
                leap.Length = MathF.Max(straight + lift, 0.1f);
            }
            else
            {
                leap.Length = MathF.Max(straight, 0.1f);
            }

            return leap;
        }

        /// <summary>Where it is <paramref name="done"/> of the way across, 0 to 1: along the line between the ends, and up the arc.</summary>
        public Vector3 Point(float done) =>
            Vector3.Lerp(Start, End, done) + new Vector3(0f, 4f * Height * done * (1f - done), 0f);
    }

    /// <summary>One obstacle while the game plays: its shape where it is, whether it stands still, and what it is on each navmesh.</summary>
    private sealed class Blocker
    {
        public readonly Dictionary<Loaded, Cut> On = [];
        public Vector3 Center;
        public Vector3 Half;
        public float Yaw;
        public bool Cylinder;
        public bool Carving;
        private Vector3 _rested = new(float.NaN);
        private float _still;
        private float _threshold;

        /// <summary>How far from its middle it reaches, any way.</summary>
        public float Reach => Half.Length();

        /// <summary>Its shape where its row puts it now, and whether it is cut out: carving, and still long enough or carved as it moves.</summary>
        public void Follow(in ObstacleRow obstacle, float seconds)
        {
            (Center, Half, Yaw, Cylinder) = (obstacle.Center, obstacle.Half, obstacle.Yaw, obstacle.Cylinder);
            _threshold = MathF.Max(obstacle.MoveThreshold, 0f);
            if (float.IsNaN(_rested.X) || Vector3.Distance(Center, _rested) > _threshold)
            {
                _rested = Center;
                _still = 0f;
            }
            else
            {
                _still += seconds;
            }

            Carving = obstacle.Carve && (_still >= obstacle.TimeToStationary || !obstacle.CarveOnlyStationary);
        }

        /// <summary>Whether a cut is where it is now, within its move threshold.</summary>
        public bool Cuts(Cut cut) =>
            Vector3.Distance(cut.Center, Center) <= _threshold && Vector3.Distance(cut.Half, Half) <= _threshold && MathF.Abs(MathF.IEEERemainder(cut.Yaw - Yaw, MathF.Tau)) <= 0.01f;

        /// <summary>How the crowd steers around it: an agent of its size that never moves of itself.</summary>
        public Recast.Agent Steered() => new()
        {
            Radius = Cylinder ? Half.X : MathF.Max(Half.X, Half.Z),
            Height = Half.Y * 2f,
            Areas = NavMesh3D.Flags(NavMesh3D.EveryArea),
        };
    }

    /// <summary>An obstacle on one navmesh: the agent the crowd steers around in its place, or its cut.</summary>
    private sealed class Cut
    {
        public int Agent = -1;
        public uint Carved;
        public Vector3 Center;
        public Vector3 Half;
        public float Yaw;
    }
}
