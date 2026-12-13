using System.Numerics;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>A player's controls for one step, as a game marks them.</summary>
[AbyssComponent]
[NetInput]
public partial struct TestSteer
{
    /// <summary>Which way it steers.</summary>
    public Vector2 Move;

    /// <summary>Whether it jumps.</summary>
    public bool Jump;
}

/// <summary>
/// Inputs as a game alone uses them: its input systems set the step's controls, which its fixed systems read from
/// every entity holding them, zero in a step that set none; set nowhere else.
/// </summary>
public sealed class NetInputTests
{
    private const float Step = 0.02f;

    /// <summary>Each entity's <see cref="TestSteer"/>, in the order the query gives them.</summary>
    private static List<TestSteer> Read(SystemContext context)
    {
        var read = new List<TestSteer>();
        foreach (Chunk chunk in context.Chunks)
        {
            read.AddRange(chunk.GetReadOnlySpan<TestSteer>(0).ToArray());
        }

        return read;
    }

    /// <summary>
    /// An input system runs at the start of each step, before the fixed systems, which read what it set from every
    /// entity holding the input; the step after, where it sets none, they read zero.
    /// </summary>
    [Fact]
    public void AnInputSystemSetsWhatTheStepsFixedSystemsRead()
    {
        using World world = World.Create();
        TestSteer.Register(world);
        ComponentType<TestSteer> steer = world.Component<TestSteer>();
        world.Spawn(2, steer.Id);

        using var schedule = new Schedule(world);
        var ran = new List<string>();
        bool sets = true;
        schedule.Input.Add("Steer", [], context =>
        {
            ran.Add("input");
            if (sets)
            {
                context.Network.SetInput(new TestSteer { Move = new Vector2(0, 0.5f) });
                context.Network.SetInput(new TestSteer { Move = new Vector2(1, 0), Jump = true });
            }
        });
        var read = new List<TestSteer>();
        schedule.Fixed.Add("Walk", [steer.Read()], context =>
        {
            ran.Add("fixed");
            read = Read(context);
        });

        schedule.Run(0f);
        schedule.RunFixed(Step);
        Assert.Equal(["input", "fixed"], ran);
        Assert.Equal([new TestSteer { Move = new Vector2(1, 0), Jump = true }, new TestSteer { Move = new Vector2(1, 0), Jump = true }], read);
        Assert.True(schedule.Input.IsInput && schedule.Input.IsFixed);
        Assert.Same(schedule.Fixed, schedule.Input.Fixed);

        sets = false;
        schedule.RunFixed(Step);
        Assert.Equal([default, default], read);
    }

    /// <summary>
    /// A predicted fixed system in a game alone, with no server to put it right, runs as any fixed system: once a step,
    /// over every entity it matches, never again. Only a fixed system is made one.
    /// </summary>
    [Fact]
    public void APredictedSystemAloneRunsAsAnyFixedSystem()
    {
        using World world = World.Create();
        TestSteer.Register(world);
        ComponentType<TestSteer> steer = world.Component<TestSteer>();
        world.Spawn(2, steer.Id);

        using var schedule = new Schedule(world);
        var seen = new List<int>();
        SystemId walk = schedule.Fixed.Add("Walk", [steer.Read()], context => seen.Add(context.Network.IsReplaying ? -1 : Read(context).Count));
        schedule.Fixed.Predict(walk);
        SystemId turn = schedule.Add("Turn", [steer.Read()], _ => { });
        SystemId aim = schedule.Input.Add("Aim", [], _ => { });

        schedule.Run(0f);
        schedule.RunFixed(Step);
        schedule.RunFixed(Step);
        Assert.Equal([2, 2], seen);

        Assert.Throws<InvalidOperationException>(() => schedule.Predict(turn));
        Assert.Throws<InvalidOperationException>(() => schedule.Input.Predict(aim));
    }

    /// <summary>Set anywhere but an input system - a fixed system, a frame's, code outside them - it is refused, saying where.</summary>
    [Fact]
    public void AnInputIsSetFromAnInputSystemAlone()
    {
        using World world = World.Create();
        TestSteer.Register(world);
        ComponentType<TestSteer> steer = world.Component<TestSteer>();
        world.Spawn(1, steer.Id);

        using var schedule = new Schedule(world);
        var refused = new List<string>();
        void TrySet(SystemContext context, string where)
        {
            try
            {
                context.Network.SetInput(new TestSteer { Jump = true });
            }
            catch (InvalidOperationException error) when (error.Message.Contains("input system", StringComparison.Ordinal))
            {
                refused.Add(where);
            }
        }

        schedule.Fixed.Add("Walk", [steer.Read()], context => TrySet(context, "fixed"));
        schedule.Add("Frame", [steer.Read()], context => TrySet(context, "frame"));
        schedule.Run(0f);
        schedule.RunFixed(Step);
        Assert.Equal(["frame", "fixed"], refused);
        Assert.Throws<InvalidOperationException>(() => world.Network.SetInput(new TestSteer()));
    }

    /// <summary>
    /// Several schedules over one world take a step as one, as an editor runs its own beside a game's: every one's
    /// input systems before any one's fixed systems, so the first one's fixed systems read what the second one set.
    /// </summary>
    [Fact]
    public void EverySchedulesInputSystemsRunBeforeAnyOnesFixedSystems()
    {
        using World world = World.Create();
        TestSteer.Register(world);
        ComponentType<TestSteer> steer = world.Component<TestSteer>();
        world.Spawn(1, steer.Id);

        using var reads = new Schedule(world);
        using var sets = new Schedule(world);
        var read = new List<TestSteer>();
        reads.Fixed.Add("Walk", [steer.Read()], context => read = Read(context));
        sets.Input.Add("Steer", [], context => context.Network.SetInput(new TestSteer { Jump = true }));
        reads.Run(0f);
        sets.Run(0f);

        Schedule.RunStep(Step, reads, null, sets);
        Assert.Equal([new TestSteer { Jump = true }], read);

        using World other = World.Create();
        using var elsewhere = new Schedule(other);
        Assert.Throws<ArgumentException>(() => Schedule.RunStep(Step, reads, elsewhere));
    }

    /// <summary>A server with no player of its own has no controls to set: what its input systems set is nobody's.</summary>
    [Fact]
    public void AServerWithNoPlayerOfItsOwnSetsNothing()
    {
        using World world = World.Create();
        TestSteer.Register(world);
        ComponentType<TestSteer> steer = world.Component<TestSteer>();
        world.Spawn(1, steer.Id);

        using var schedule = new Schedule(world);
        schedule.Input.Add("Steer", [], context => context.Network.SetInput(new TestSteer { Jump = true }));
        var read = new List<TestSteer>();
        schedule.Fixed.Add("Walk", [steer.Read()], context => read = Read(context));
        schedule.Run(0f);

        world.Network.Serve(port: 0);
        try
        {
            schedule.RunFixed(Step);
            Assert.Equal([default], read);
        }
        finally
        {
            world.Network.Stop();
        }

        schedule.RunFixed(Step);
        Assert.Equal([new TestSteer { Jump = true }], read);
    }

    /// <summary>An input of more than 256 bytes is refused as it is registered: a step's inputs cross to the server several times over.</summary>
    [Fact]
    public void AnInputIsSmall()
    {
        using World world = World.Create();
        AbyssException refused = Assert.Throws<AbyssException>(() => world.RegisterComponent<TestHugeInput>());
        Assert.Contains("at most 256 bytes", refused.Message, StringComparison.Ordinal);
    }
}

/// <summary>More than an input may hold.</summary>
[NetInput]
public unsafe partial struct TestHugeInput
{
    /// <summary>Too many bytes.</summary>
    public fixed byte Bytes[257];
}
