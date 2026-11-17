using System.Numerics;
using Abyss.Core;

namespace Abyss.Navigation.Tests;

/// <summary>
/// Links and areas in a world: an agent jumping a link up onto a ledge in an arc and walking on; one
/// that does not cross by itself waiting as it comes to the link until the game's code has moved it
/// across; what a surface is baked from, a modifier leaving a bush out and giving a pond its area, a
/// box's shape where its entity puts it, a link as wide as two agents two links and one of Not
/// Walkable none; an agent's Area Mask keeping it off the pond; and a picked link and box drawn.
/// </summary>
public sealed partial class NavigationTests
{
    /// <summary>The place of the project's first own area, Jump at first.</summary>
    private const int FirstArea = 2;

    /// <summary>
    /// An agent sent onto a ledge a meter and a half up, two meters across a gap, walks to the link,
    /// jumps it in an arc higher than the ledge, On Link the while and its progress going up to 1,
    /// and walks on to its destination on the ledge.
    /// </summary>
    [Fact]
    public void AnAgentJumpsALinkInAnArcAndWalksOn()
    {
        Ledged();
        (Schedule playing, _) = Playing();
        using (playing)
        {
            ulong walker = Agent("Walker", new Vector3(-6f, 0f, 0f), new NavMeshAgent3D { Destination = new Vector3(6f, 1.5f, 0f), HasDestination = true });
            bool linked = false;
            float progress = 0f;
            float highest = float.MinValue;
            Assert.True(Play(playing, 900, () =>
            {
                NavMeshAgent3D now = AgentOf(walker);
                Vector3 at = Where(walker);
                Assert.False(at.X is > 0.3f and < 1.7f && at.Y < 1.4f, $"{at} fell into the gap");
                if (now.OnLink)
                {
                    linked = true;
                    progress = MathF.Max(progress, now.LinkProgress);
                    highest = MathF.Max(highest, at.Y);
                    Assert.InRange(now.LinkEnd.X, 2f, 3f);
                }

                return now.Arrived;
            }));

            Assert.True(linked, "never on the link");
            Assert.True(progress > 0.9f, $"crossed {progress} of it");
            Assert.True(highest > 1.75f, $"its highest {highest}, no arc above the ledge");
            Assert.InRange(Vector3.Distance(Where(walker), new Vector3(6f, 1.5f, 0f)), 0f, 0.35f);
            Assert.False(AgentOf(walker).OnLink);
        }
    }

    /// <summary>
    /// An agent that does not cross by itself stops as it comes to the link, On Link, and stays there
    /// however long; moved onto the ledge by the game's code, which clears On Link, it walks on.
    /// </summary>
    [Fact]
    public void AnAgentThatDoesNotCrossByItselfWaitsForTheGamesCode()
    {
        Ledged();
        (Schedule playing, _) = Playing();
        using (playing)
        {
            ulong walker = Agent("Climber", new Vector3(-6f, 0f, 0f), new NavMeshAgent3D { Destination = new Vector3(6f, 1.5f, 0f), HasDestination = true, AutoTraverse = false });
            Assert.True(Play(playing, 600, () => AgentOf(walker).OnLink));
            Vector3 stopped = Where(walker);
            Assert.InRange(stopped.X, -2.5f, 0f);

            Play(playing, 60);
            Assert.True(AgentOf(walker).OnLink);
            Assert.InRange(Vector3.Distance(Where(walker), stopped), 0f, 0.01f);

            NavMeshAgent3D waiting = AgentOf(walker);
            Transform placed = _world.ReadTransform(walker)!.Value;
            (placed.TranslationX, placed.TranslationY, placed.TranslationZ) = (waiting.LinkEnd.X, waiting.LinkEnd.Y, waiting.LinkEnd.Z);
            _world.WriteTransform(walker, placed);
            Write(walker, _agent, waiting with { OnLink = false });

            Assert.True(Play(playing, 600, () => AgentOf(walker).Arrived));
            Assert.InRange(Vector3.Distance(Where(walker), new Vector3(6f, 1.5f, 0f)), 0f, 0.35f);
        }
    }

    /// <summary>
    /// A surface is baked from what its modifiers say: a bush left out, a pond's floor of its area; the
    /// box of a volume where its entity puts it, its size scaled; a link two agents wide two links of
    /// one, and one of Not Walkable none.
    /// </summary>
    [Fact]
    public void ASurfaceIsBakedAsItsModifiersBoxesAndLinksSay()
    {
        ulong ground = Floor("Ground");
        ulong bush = Crate(ground, new Vector3(4f, 0f, 4f));
        _world.AddComponent(bush, _modifier.Id);
        Write(bush, _modifier, new NavMeshModifier3D { LeaveOut = true });
        ulong pond = Entity("Pond", new Vector3(-4f, 0.05f, -4f), ground);
        Carrying(pond, Mesh([new(-2f, 0f, -2f), new(2f, 0f, -2f), new(2f, 0f, 2f), new(-2f, 0f, 2f)], [0, 2, 1, 0, 3, 2]));
        _world.AddComponent(pond, _modifier.Id);
        Write(pond, _modifier, new NavMeshModifier3D { Area = FirstArea });

        ulong mud = Entity("Mud", new Vector3(5f, 0f, -5f), ground);
        Transform scaled = _world.ReadTransform(mud)!.Value;
        scaled.ScaleX = 2f;
        _world.WriteTransform(mud, scaled);
        _world.AddComponent(mud, _volume.Id);
        Write(mud, _volume, new NavMeshModifierVolume3D { Center = new Vector3(0f, 0f, 1f), Size = new Vector3(1f, 2f, 1f), Area = FirstArea });

        ulong wide = Entity("Wide", new Vector3(0f, 0f, 8f), ground);
        _world.AddComponent(wide, _link.Id);
        Write(wide, _link, new NavMeshLink3D { Width = 2f });
        ulong shut = Entity("Shut", new Vector3(0f, 0f, -8f), ground);
        _world.AddComponent(shut, _link.Id);
        Write(shut, _link, new NavMeshLink3D { Area = NavigationSettings.NotWalkable });
        _world.RunBevyFrame();

        NavMeshSurface3D surface = Surface(ground, new NavMeshSurface3D());
        NavigationEditing.Gathered gathered = NavigationEditing.Gather(_world, ground, surface, out _);
        Assert.Equal(4, gathered.Triangles.Length / 3);
        Assert.Equal([0, 0, FirstArea, FirstArea], gathered.Areas.Select(area => (int)area).Order());
        Assert.Null(NavigationEditing.AreaOf(_world, bush));

        NavMeshBakeVolume3D box = Assert.Single(gathered.Volumes);
        Assert.Equal(FirstArea, box.Area);
        Assert.InRange(Vector3.Distance(box.Center, new Vector3(5f, 0f, -4f)), 0f, 0.001f);
        Assert.InRange(Vector3.Distance(box.Size, new Vector3(2f, 2f, 1f)), 0f, 0.001f);

        Assert.Equal(2, gathered.Links.Length);
        Assert.Single(gathered.Links.Select(link => link.Id).Distinct());
        Assert.Equal([-0.5f, 0.5f], gathered.Links.Select(link => MathF.Round(link.Start.X, 3)).Order());
        Assert.All(gathered.Links, link => Assert.Equal(new Vector3(link.Start.X, 0f, 9f), link.End));

        Assert.True(NavigationEditing.Bake(_world, ground, ref surface));
        Put(ground, surface);
        Run();
        byte[] baked = [];
        Assert.True(_world.Navigation3D().With(ground, navmesh => navmesh.Triangles(out baked)));
        Assert.Contains((byte)FirstArea, baked);
    }

    /// <summary>
    /// An agent whose Area Mask leaves the pond out walks around it, where one of every area walks
    /// across it; both by the same navmesh, at the pond's cost of one.
    /// </summary>
    [Fact]
    public void AnAgentsAreaMaskKeepsItOffAnArea()
    {
        ulong ground = Floor("Ground");
        ulong pond = Entity("Pond", Vector3.Zero, ground);
        _world.AddComponent(pond, _volume.Id);
        Write(pond, _volume, new NavMeshModifierVolume3D { Size = new Vector3(4f, 2f, 14f), Area = FirstArea });
        _world.RunBevyFrame();
        NavMeshSurface3D surface = Surface(ground, new NavMeshSurface3D());
        Assert.True(NavigationEditing.Bake(_world, ground, ref surface));
        Put(ground, surface);
        WriteSettings(new NavigationSettings { Areas = [new NavArea3D { Name = new FixedText32("Pond"), Cost = 1f }] });
        Run();

        (Schedule playing, _) = Playing();
        using (playing)
        {
            ulong wader = Agent("Wader", new Vector3(-6f, 0f, -3f), new NavMeshAgent3D { Destination = new Vector3(6f, 0f, -3f), HasDestination = true });
            ulong dry = Agent("Dry", new Vector3(-6f, 0f, 3f), new NavMeshAgent3D { Destination = new Vector3(6f, 0f, 3f), HasDestination = true, AreaMask = 1 });
            float widest = 0f;
            bool done = Play(playing, 1200, () =>
            {
                Vector3 at = Where(dry);
                Assert.False(MathF.Abs(at.X) < 1.9f && MathF.Abs(at.Z) < 6.9f, $"{at} is in the pond");
                widest = MathF.Max(widest, MathF.Abs(Where(wader).Z + 3f));
                return AgentOf(wader).Arrived && AgentOf(dry).Arrived;
            });
            Assert.True(done, $"wader {Where(wader)} {AgentOf(wader).Arrived} {AgentOf(wader).OnNavMesh}, dry {Where(dry)} {AgentOf(dry).Arrived} {AgentOf(dry).OnNavMesh} {AgentOf(dry).RemainingDistance}");

            Assert.True(widest < 2f, $"the one of every area went {widest} out of its way");
        }
    }

    /// <summary>A picked link is drawn from its start to its end, an arc where they differ in height, and a picked box as its edges, each in its color.</summary>
    [Fact]
    public void APickedLinkAndBoxAreDrawnInTheScene()
    {
        Floor("Ground");
        using var editing = new Schedule(_world) { DrawsGizmos = true };
        editing.AddPlugin(new NavigationEditing());
        ulong link = Entity("Jump", Vector3.Zero);
        _world.AddComponent(link, _link.Id);
        Write(link, _link, new NavMeshLink3D { End = new Vector3(0f, 1.5f, 2f), BothWays = false });
        ulong box = Entity("Hole", new Vector3(3f, 0f, 0f));
        _world.AddComponent(box, _volume.Id);
        Write(box, _volume, new NavMeshModifierVolume3D());

        List<GizmoSegment> lines = [];
        editing.Run(Step);
        Assert.Equal(0, editing.Drawn(lines));

        _world.Select([link], new ulong[1]);
        editing.Run(Step);
        editing.Drawn(lines);
        List<GizmoSegment> drawn = [.. lines.Where(line => line.FromColor == NavigationEditing.LinkColor)];
        Assert.Equal(16 + 16 + 16 + 2, drawn.Count);
        Assert.True(drawn.Max(line => MathF.Max(line.From.Y, line.To.Y)) > 1.7f, "no arc above its end");

        _world.Select([box], new ulong[1]);
        editing.Run(Step);
        editing.Drawn(lines);
        Assert.Equal(12, lines.Count(line => line.FromColor == NavigationEditing.NotWalkableColor));
    }

    /// <summary>
    /// A level of a floor and a ledge a meter and a half up, two meters across a gap, under one entity
    /// whose surface is baked from them, with a link from the floor's edge up onto the ledge.
    /// </summary>
    private ulong Ledged()
    {
        ulong level = Entity("Level", Vector3.Zero);
        ulong floor = Entity("Floor", Vector3.Zero, level);
        Carrying(floor, Mesh([new(-10f, 0f, -5f), new(0f, 0f, -5f), new(0f, 0f, 5f), new(-10f, 0f, 5f)], [0, 2, 1, 0, 3, 2]));
        ulong ledge = Entity("Ledge", new Vector3(0f, 1.5f, 0f), level);
        Carrying(ledge, Mesh([new(2f, 0f, -5f), new(10f, 0f, -5f), new(10f, 0f, 5f), new(2f, 0f, 5f)], [0, 2, 1, 0, 3, 2]));
        ulong jump = Entity("Jump", Vector3.Zero, level);
        _world.AddComponent(jump, _link.Id);
        Write(jump, _link, new NavMeshLink3D { Start = new Vector3(-0.6f, 0f, 0f), End = new Vector3(2.6f, 1.5f, 0f), Area = FirstArea });
        _world.RunBevyFrame();

        NavMeshSurface3D surface = Surface(level, new NavMeshSurface3D());
        Assert.True(NavigationEditing.Bake(_world, level, ref surface));
        Put(level, surface);
        Run();
        return level;
    }

    private void WriteSettings(NavigationSettings settings) =>
        _world.Settings<NavigationSettings>() = settings;
}
