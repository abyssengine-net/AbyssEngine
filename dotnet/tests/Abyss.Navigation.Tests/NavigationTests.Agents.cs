using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Navigation.Tests;

/// <summary>
/// Agents and obstacles in a world while the game plays: an agent walking around the crate to where it
/// is sent, turned to the way it walks, and stopping; following its target wherever that goes; only
/// steering, its entity moved by what reads its velocity; halted where it stands; an obstacle cut out
/// of the navmesh once it stands still, turned as its entity is, and gone as the game stops; one that
/// is not cut out steered around; and what the Scene draws of a picked agent and obstacle.
/// </summary>
public sealed partial class NavigationTests
{
    /// <summary>
    /// An agent sent across the floor walks around the crate, never through it, its entity a meter
    /// above the navmesh as its Base Offset says and turned to face the way it walks; at its
    /// destination it stops, arrived, nothing left to walk; and as the game stops it is let go of.
    /// </summary>
    [Fact]
    public void AnAgentWalksAroundTheCrateToItsDestinationAndStops()
    {
        ulong ground = Baked(crate: true);
        (Schedule playing, NavigationAgentsPlugin plugin) = Playing();
        using (playing)
        {
            ulong walker = Agent("Walker", new Vector3(-6f, 1f, 0.3f), new NavMeshAgent3D { BaseOffset = 1f, Destination = new Vector3(6f, 0f, 0.3f), HasDestination = true });
            Assert.True(Play(playing, 900, () =>
            {
                Vector3 at = Where(walker);
                Assert.False(MathF.Abs(at.X) < 1.4f && MathF.Abs(at.Z) < 1.4f, $"{at} is in the crate");
                return AgentOf(walker).Arrived;
            }));

            Assert.InRange(Vector3.Distance(Where(walker), new Vector3(6f, 1f, 0.3f)), 0f, 0.35f);
            NavMeshAgent3D arrived = AgentOf(walker);
            Assert.Equal((0f, true), (arrived.RemainingDistance, arrived.OnNavMesh));
            Assert.True(Facing(walker).X > 0.7f, $"facing {Facing(walker)}, not the way it walked");
            Assert.Equal(1, _world.Navigation3D().Walking);

            plugin.Stopping(_world);
            Assert.Equal(0, _world.Navigation3D().Walking);
            Run();
            Assert.Equal([(ground, 0)], _world.Navigation3D().Surfaces);
        }
    }

    /// <summary>
    /// An agent sent up a slope arrives at its end: the crowd stops it within a centimeter of it seen from
    /// above, which is more than a centimeter along the slope.
    /// </summary>
    [Fact]
    public void AnAgentSentUpASlopeArrives()
    {
        float rise = MathF.Tan(MathF.PI / 6f);
        ulong ramp = Carrying(
            Entity("Ramp", Vector3.Zero),
            Mesh([new(-10f, 0f, -10f), new(10f, 20f * rise, -10f), new(10f, 20f * rise, 10f), new(-10f, 0f, 10f)], [0, 2, 1, 0, 3, 2]));
        NavMeshSurface3D surface = Surface(ramp, new NavMeshSurface3D());
        Assert.True(NavigationEditing.Bake(_world, ramp, ref surface));
        Put(ramp, surface);
        Run();

        (Schedule playing, _) = Playing();
        using (playing)
        {
            var end = new Vector3(6f, 16f * rise, 0f);
            ulong walker = Agent("Walker", new Vector3(-6f, 4f * rise, 0f), new NavMeshAgent3D { Destination = end, HasDestination = true });
            Assert.True(Play(playing, 600, () => AgentOf(walker).Arrived), $"{AgentOf(walker).RemainingDistance} from its end");
            // Seen from above; and as high as the navmesh is over a slope, each a twelfth of a meter with
            // the default cells: a cell's height of rounding up as the scene is sampled, a cell's rise
            // across the slope (0.1), and the cell's height Recast lifts its detail by.
            Vector3 at = Where(walker);
            Assert.InRange(Vector2.Distance(new Vector2(at.X, at.Z), new Vector2(end.X, end.Z)), 0f, 0.02f);
            Assert.InRange(at.Y - end.Y, 0f, 0.27f);
            Assert.Equal(0f, AgentOf(walker).RemainingDistance);
        }
    }

    /// <summary>An agent whose Target names an entity walks to it, and to where it is next as it moves on.</summary>
    [Fact]
    public void AnAgentFollowsItsTargetWhereverItGoes()
    {
        Baked(crate: false);
        (Schedule playing, _) = Playing();
        using (playing)
        {
            ulong player = Entity("Player", new Vector3(5f, 0f, 5f));
            ulong follower = Agent("Follower", new Vector3(-5f, 0f, -5f), new NavMeshAgent3D { Target = new EntityRef(player), StoppingDistance = 1f });
            Assert.True(Play(playing, 600, () => AgentOf(follower).Arrived));
            Assert.InRange(Vector3.Distance(Where(follower), new Vector3(5f, 0f, 5f)), 0f, 1.3f);

            Transform moved = _world.ReadTransform(player)!.Value;
            (moved.TranslationX, moved.TranslationZ) = (-5f, 5f);
            _world.WriteTransform(player, moved);
            Assert.True(Play(playing, 600, () => Vector3.Distance(Where(follower), new Vector3(-5f, 0f, 5f)) < 1.3f));
        }
    }

    /// <summary>
    /// An agent with Update Position and Update Rotation off leaves its entity where it is, saying the
    /// velocity it would walk at; moved by that, as a game's own system moves it, it gets where it was
    /// sent, the agent following where it went. Stopped, it stands; let go again, it walks on.
    /// </summary>
    [Fact]
    public void AnAgentThatOnlySteersIsMovedByWhatReadsItsVelocity()
    {
        Baked(crate: false);
        (Schedule playing, _) = Playing();
        using (playing)
        {
            ulong steered = Agent("Steered", new Vector3(-6f, 0f, 0f), new NavMeshAgent3D { UpdatePosition = false, UpdateRotation = false, Destination = new Vector3(6f, 0f, 0f), HasDestination = true });
            Play(playing, 20);
            Assert.Equal(-6f, Where(steered).X, 3);
            Assert.True(AgentOf(steered).Velocity.X > 1f, $"{AgentOf(steered).Velocity}");

            // Moved four meters aside by something else, it walks from there: back toward its line.
            Transform aside = _world.ReadTransform(steered)!.Value;
            aside.TranslationZ = 4f;
            _world.WriteTransform(steered, aside);
            Play(playing, 30);
            Assert.True(AgentOf(steered).Velocity.Z < -0.5f, $"{AgentOf(steered).Velocity} does not head back from where it was put");

            Assert.True(Play(playing, 900, () =>
            {
                Transform moved = _world.ReadTransform(steered)!.Value;
                Vector3 velocity = AgentOf(steered).Velocity;
                (moved.TranslationX, moved.TranslationZ) = (moved.TranslationX + (velocity.X * Step), moved.TranslationZ + (velocity.Z * Step));
                _world.WriteTransform(steered, moved);
                return AgentOf(steered).Arrived;
            }));
            Assert.InRange(Vector3.Distance(Where(steered) with { Y = 0f }, new Vector3(6f, 0f, 0f)), 0f, 0.35f);

            ulong halted = Agent("Halted", new Vector3(-6f, 0f, 4f), new NavMeshAgent3D { Stopped = true, Destination = new Vector3(6f, 0f, 4f), HasDestination = true });
            Play(playing, 30);
            Assert.Equal(-6f, Where(halted).X, 2);
            NavMeshAgent3D going = AgentOf(halted);
            going.Stopped = false;
            Write(halted, _agent, going);
            Play(playing, 60);
            Assert.True(Where(halted).X > -4f, $"{Where(halted)} did not walk on");
        }
    }

    /// <summary>
    /// An obstacle that carves is cut out of the navmesh only once it has stood still long enough,
    /// turned as its entity is turned; the cut goes as the game stops, the navmesh as it was baked.
    /// </summary>
    [Fact]
    public void ACarvingObstacleIsCutOutOnceStillAndGoneAsTheGameStops()
    {
        Baked(crate: false);
        (Schedule playing, NavigationAgentsPlugin plugin) = Playing();
        using (playing)
        {
            // A wall 8 meters along its X, turned 45 degrees about up: along X less Z in the world.
            ulong wall = Entity("Wall", new Vector3(0f, 1f, 0f));
            Transform turned = _world.ReadTransform(wall)!.Value;
            Quaternion quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4f);
            turned.Rotation = quarter;
            _world.WriteTransform(wall, turned);
            _world.AddComponent(wall, _obstacle.Id);
            Write(wall, _obstacle, new NavMeshObstacle3D { Carve = true, Size = new Vector3(8f, 2f, 1f) });

            Navigation3D navigation = _world.Navigation3D();
            Play(playing, 10);
            Assert.Equal(0, navigation.Carved);
            Play(playing, 40);
            Assert.Equal(1, navigation.Carved);

            Vector3 across = new(1.5f, 0f, -1.5f);
            Vector3 beside = new(1.5f, 0f, 1.5f);
            Assert.True(navigation.ClosestPoint(across, out Vector3 moved));
            Assert.True(Vector3.Distance(moved, across) > 0.6f, $"{across} on the wall's line is cut out: {moved}");
            Assert.True(navigation.ClosestPoint(beside, out Vector3 kept));
            Assert.InRange(Vector3.Distance(kept with { Y = 0f }, beside), 0f, 0.1f);

            plugin.Stopping(_world);
            Assert.Equal(0, navigation.Carved);
            Run();
            Assert.True(navigation.ClosestPoint(across, out Vector3 back));
            Assert.InRange(Vector3.Distance(back with { Y = 0f }, across), 0f, 0.1f);
        }
    }

    /// <summary>An obstacle that does not carve stands in an agent's way: the agent steers around it to where it was sent.</summary>
    [Fact]
    public void AnObstacleThatDoesNotCarveIsSteeredAround()
    {
        Baked(crate: false);
        (Schedule playing, _) = Playing();
        using (playing)
        {
            ulong post = Entity("Post", new Vector3(0f, 1f, 0f));
            _world.AddComponent(post, _obstacle.Id);
            Write(post, _obstacle, new NavMeshObstacle3D { Shape = NavMeshObstacleShape3D.Cylinder, Radius = 1f, Height = 2f });
            ulong walker = Agent("Walker", new Vector3(-6f, 0f, 0f), new NavMeshAgent3D { Destination = new Vector3(6f, 0f, 0f), HasDestination = true });

            float closest = float.MaxValue;
            Assert.True(Play(playing, 900, () =>
            {
                closest = MathF.Min(closest, (Where(walker) with { Y = 0f }).Length());
                return AgentOf(walker).Arrived;
            }));
            Assert.InRange(closest, 1.2f, float.MaxValue);
        }
    }

    /// <summary>
    /// A picked agent is drawn in the Scene as its size, a cylinder of two rings and four sides, with
    /// the path it would take to its destination while the game is edited, and the one it walks while
    /// it plays; a picked obstacle as its box, in the carving color where it carves.
    /// </summary>
    [Fact]
    public void APickedAgentAndObstacleAreDrawnInTheScene()
    {
        Baked(crate: true);
        using var editing = new Schedule(_world) { DrawsGizmos = true };
        editing.AddPlugin(new NavigationEditing());
        ulong walker = Agent("Walker", new Vector3(-6f, 0f, 0.3f), new NavMeshAgent3D { Destination = new Vector3(6f, 0f, 0.3f), HasDestination = true });
        ulong box = Entity("Box", new Vector3(0f, 1f, 6f));
        _world.AddComponent(box, _obstacle.Id);
        Write(box, _obstacle, new NavMeshObstacle3D { Carve = true });

        List<GizmoSegment> lines = [];
        editing.Run(Step);
        Assert.Equal(0, editing.Drawn(lines));

        _world.Select([walker], new ulong[1]);
        editing.Run(Step);
        editing.Drawn(lines);
        Assert.Equal(24 + 24 + 4, lines.Count(line => line.FromColor == NavigationEditing.AgentColor));
        Assert.True(lines.Count(line => line.FromColor == NavigationEditing.PathColor) > 16 + 2, "the path it would take, around the crate, and its end");

        _world.Select([box], new ulong[1]);
        editing.Run(Step);
        editing.Drawn(lines);
        Assert.Equal(12, lines.Count(line => line.FromColor == NavigationEditing.CarveColor));

        (Schedule playing, _) = Playing();
        using (playing)
        {
            _world.Select([walker], new ulong[1]);
            Play(playing, 30);
            editing.Run(Step);
            editing.Drawn(lines);
            Assert.True(lines.Count(line => line.FromColor == NavigationEditing.PathColor) > 12 + 16, "the path it walks, the corner it heads for, and its end");
        }
    }

    /// <summary>A floor with its surface baked and loaded, the crate on it where asked.</summary>
    private ulong Baked(bool crate)
    {
        ulong ground = Floor("Ground");
        if (crate)
        {
            Crate(ground, Vector3.Zero);
        }

        NavMeshSurface3D surface = Surface(ground, new NavMeshSurface3D());
        Assert.True(NavigationEditing.Bake(_world, ground, ref surface));
        Put(ground, surface);
        Run();
        return ground;
    }

    /// <summary>The schedule the game plays with, the agents' plugin in it.</summary>
    private (Schedule Playing, NavigationAgentsPlugin Plugin) Playing()
    {
        var plugin = new NavigationAgentsPlugin();
        var playing = new Schedule(_world);
        playing.AddPlugin(plugin);
        return (playing, plugin);
    }

    /// <summary>Plays frames, the surfaces followed then the agents walked, until <paramref name="done"/> says so.</summary>
    /// <returns>Whether it did before <paramref name="frames"/> were played.</returns>
    private bool Play(Schedule playing, int frames, Func<bool>? done = null)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            _schedule.Run(Step);
            playing.Run(Step);
            _world.RunBevyFrame();
            if (done?.Invoke() == true)
            {
                return true;
            }
        }

        return done is null;
    }

    private ulong Agent(string name, Vector3 at, NavMeshAgent3D agent)
    {
        ulong entity = Entity(name, at);
        _world.AddComponent(entity, _agent.Id);
        Write(entity, _agent, agent);
        return entity;
    }

    private NavMeshAgent3D AgentOf(ulong entity)
    {
        Span<byte> bytes = stackalloc byte[ComponentType<NavMeshAgent3D>.Size];
        _world.ReadComponent(entity, _agent.Id, bytes);
        return MemoryMarshal.Read<NavMeshAgent3D>(bytes);
    }

    private void Write<T>(ulong entity, ComponentType<T> type, T value)
        where T : unmanaged =>
        _world.WriteComponent(entity, type.Id, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value)));

    private Vector3 Where(ulong entity)
    {
        Transform placed = _world.ReadTransform(entity)!.Value;
        return new Vector3(placed.TranslationX, placed.TranslationY, placed.TranslationZ);
    }

    /// <summary>Where an entity's +Z points.</summary>
    private Vector3 Facing(ulong entity)
    {
        Transform placed = _world.ReadTransform(entity)!.Value;
        var turned = new Quaternion(placed.RotationX, placed.RotationY, placed.RotationZ, placed.RotationW);
        return Vector3.Transform(Vector3.UnitZ, turned);
    }
}
