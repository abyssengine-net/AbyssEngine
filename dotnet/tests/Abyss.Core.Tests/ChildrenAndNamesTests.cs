using System.Runtime.CompilerServices;

namespace Abyss.Core.Tests;

/// <summary>What a test squad's leader knows of the entities under it, and of its own name.</summary>
[AbyssComponent]
public partial struct TestSquad
{
    /// <summary>How many are under it.</summary>
    public int Members;

    /// <summary>The first under it, or none.</summary>
    public ulong First;

    /// <summary>Whether it is called Captain.</summary>
    public bool Captain;

    /// <summary>How many bytes its name is.</summary>
    public int NameBytes;
}

/// <summary>
/// An entity's children and its name: the children between frames, in the hierarchy's order; in a
/// system a row's and a chunk's, on several threads too, from where Bevy keeps them; a name read
/// and compared without a string; and a name given and taken away by a system's commands, which it
/// declares.
/// </summary>
public sealed partial class ChildrenAndNamesTests : IDisposable
{
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

    /// <summary>Leaders, each with as many entities under it as <paramref name="members"/> says, and each named as <paramref name="names"/> says.</summary>
    private (World World, ComponentType<TestSquad> Squad, ulong[] Leaders, ulong[][] Members) Squads(int[] members, string?[] names)
    {
        World world = World.Create();
        _worlds.Add(world);
        ComponentType<TestSquad> squad = TestSquad.Register(world);

        CommandBuffer commands = world.CreateCommandBuffer();
        ulong[] leaders = commands.Spawn(world.CreateArchetype(squad.Id), members.Length).Entities.ToArray();
        ulong[][] under = [.. members.Select(count => count == 0 ? Array.Empty<ulong>() : commands.Spawn(world.CreateArchetype(squad.Id), count).Entities.ToArray())];
        world.Apply(commands);

        commands = world.CreateCommandBuffer();
        for (int at = 0; at < leaders.Length; at++)
        {
            foreach (ulong member in under[at])
            {
                commands.SetParent(member, leaders[at]);
            }

            if (names[at] is string name)
            {
                commands.SetName(leaders[at], name);
            }
        }

        world.Apply(commands);
        return (world, squad, leaders, under);
    }

    private static TestSquad Read(World world, ComponentType<TestSquad> squad, ulong entity)
    {
        TestSquad read = default;
        world.ReadComponent(entity, squad.Id, System.Runtime.InteropServices.MemoryMarshal.AsBytes(new Span<TestSquad>(ref read)));
        return read;
    }

    /// <summary>
    /// Between frames, an entity's children are the entities under it in the hierarchy's order, past
    /// the room asked for first among them; one with none has none; and a name given by a world's
    /// commands is the entity's.
    /// </summary>
    [Fact]
    public void AnEntitysChildrenAreTheOnesUnderIt()
    {
        (World world, _, ulong[] leaders, ulong[][] members) = Squads([3, 0, 40], ["Captain", null, "Sergeant"]);

        Assert.Equal(members[0], world.ChildrenOf(leaders[0]));
        Assert.Empty(world.ChildrenOf(leaders[1]));
        Assert.Empty(world.ChildrenOf(members[0][0]));
        Assert.Equal(members[2], world.ChildrenOf(leaders[2]));
        Assert.Equal(("Captain", null), (world.EntityName(leaders[0]), world.EntityName(leaders[1])));

        // A child put back first is first.
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.ClearParent(members[0][0]);
        world.Apply(commands);
        Assert.Equal(members[0][1..], world.ChildrenOf(leaders[0]));
    }

    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Count(ref TestSquad squad, ChildrenView children)
    {
        squad.Members = children.Count;
        squad.First = children.Count > 0 ? children[0] : 0;
        foreach (ulong child in children)
        {
            Assert.NotEqual(0UL, child);
        }
    }

    [AbyssSystem]
    private static void CountChunked(Span<TestSquad> squads, ChildrenColumn children)
    {
        for (int row = 0; row < squads.Length; row++)
        {
            squads[row].Members = children[row].Count;
            squads[row].First = children[row].AsSpan() is [ulong first, ..] ? first : 0;
        }
    }

    [AbyssSystem(Parallel = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CountParallel(ref TestSquad squad, ChildrenView children)
    {
        squad.Members = children.Count;
        squad.First = children.Count > 0 ? children[0] : 0;
    }

    /// <summary>
    /// A system is given each row's children, a row at a time, a chunk at a time and on several
    /// threads; an entity with no children carries no <c>Children</c>, so no row of it is given.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ASystemIsGivenEachRowsChildren(int form)
    {
        int[] counts = [.. Enumerable.Range(0, 60).Select(at => at % 3 == 0 ? 0 : at % 7 + 1)];
        (World world, ComponentType<TestSquad> squad, ulong[] leaders, ulong[][] members) = Squads(counts, new string?[counts.Length]);
        using (var schedule = new Schedule(world))
        {
            _ = form switch
            {
                0 => AddCount(schedule, squad, world.Children()),
                1 => AddCountChunked(schedule, squad, world.Children()),
                _ => AddCountParallel(schedule, squad, world.Children()),
            };
            schedule.Run(0.1f);
        }

        for (int at = 0; at < leaders.Length; at++)
        {
            TestSquad read = Read(world, squad, leaders[at]);
            Assert.Equal((members[at].Length, members[at].FirstOrDefault()), (read.Members, read.First));
        }
    }

    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Know(ref TestSquad squad, NameView name)
    {
        squad.Captain = name.Is("Captain") && name.Is("Captain"u8) && name.ToString() == "Captain";
        squad.NameBytes = name.Utf8.Length;
    }

    [AbyssSystem]
    private static void KnowChunked(Span<TestSquad> squads, NameColumn names)
    {
        for (int row = 0; row < squads.Length; row++)
        {
            squads[row].Captain = names[row].Is("Captain");
            squads[row].NameBytes = names[row].Utf8.Length;
        }
    }

    /// <summary>
    /// A system is given each row's name, compared as text and as UTF-8 without a string, one of
    /// many bytes to a letter among them, one as long but another, and one longer than the stack is given; an entity nothing
    /// named carries no <c>Name</c>, so no row of it is given.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASystemIsGivenEachRowsName(bool chunked)
    {
        string longest = new('x', 300);
        (World world, ComponentType<TestSquad> squad, ulong[] leaders, _) = Squads([0, 0, 0, 0, 0], ["Captain", "Капитан", null, longest, "Colonel"]);
        using (var schedule = new Schedule(world))
        {
            _ = chunked ? AddKnowChunked(schedule, squad, world.Name()) : AddKnow(schedule, squad, world.Name());
            schedule.Run(0.1f);
        }

        Assert.Equal(
            [(true, 7), (false, 14), (false, 0), (false, 300), (false, 7)],
            leaders.Select(leader => Read(world, squad, leader)).Select(read => (read.Captain, read.NameBytes)));
    }

    /// <summary>
    /// A system that declares it names entities names one and takes another's name away; one that
    /// does not is refused, as the failure of the system it is.
    /// </summary>
    [Fact]
    public void ASystemNamesEntitiesItSaidItWould()
    {
        (World world, ComponentType<TestSquad> squad, ulong[] leaders, _) = Squads([0, 0], [null, "Old"]);
        var failures = new List<SystemFailure>();
        using (var schedule = new Schedule(world))
        {
            schedule.SystemFailed = failures.Add;
            schedule.Add(
                "Names",
                [squad.Read()],
                context =>
                {
                    context.Commands.SetName(leaders[0], "Captain");
                    context.Commands.SetName(leaders[1], string.Empty);
                },
                structural: StructuralAccess.None.AndSetName);
            schedule.Add("Undeclared", [squad.Read()], context => context.Commands.SetName(leaders[0], "Nobody"));
            schedule.Run(0.1f);
        }

        Assert.Equal(("Captain", null), (world.EntityName(leaders[0]), world.EntityName(leaders[1])));
        Assert.Contains("naming an entity, which it did not declare", Assert.Single(failures).Exception.Message, StringComparison.Ordinal);
    }

    /// <summary>A column that holds neither is refused as children or a name, saying which it is.</summary>
    [Fact]
    public void AColumnOfAnythingElseIsNoChildrenNorName()
    {
        (World world, ComponentType<TestSquad> squad, _, _) = Squads([2], ["Captain"]);
        _ = world.Children();
        _ = world.Name();
        using Query query = world.CreateQuery(squad.Read());
        InvalidOperationException children = Assert.Throws<InvalidOperationException>(() => Refused(query, children: true));
        Assert.Contains("which is not Bevy's Children", children.Message, StringComparison.Ordinal);
        InvalidOperationException name = Assert.Throws<InvalidOperationException>(() => Refused(query, children: false));
        Assert.Contains("world.Name().Read()", name.Message, StringComparison.Ordinal);
    }

    private static void Refused(Query query, bool children)
    {
        using ChunkCollection chunks = query.Resolve();
        foreach (Chunk chunk in chunks)
        {
            if (children)
            {
                _ = chunk.GetChildren(0);
            }
            else
            {
                _ = chunk.GetNames(0);
            }
        }
    }
}
