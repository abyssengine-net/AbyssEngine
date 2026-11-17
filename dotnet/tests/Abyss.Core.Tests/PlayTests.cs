using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Tests;
using Abyss.Native;

[assembly: AbyssPlugin<Pacing>]
[assembly: AbyssPlugin<Idling>]
[assembly: AbyssPlugin<Tidying>]
[assembly: AbyssPlugin<Outlining>]
[assembly: AbyssPlugin<Annotating>]

namespace Abyss.Core.Tests;

/// <summary>How far something has gone, and how fast it goes: what the tests' plugin moves.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Pace
{
    /// <summary>How far, in meters.</summary>
    public float Distance;

    /// <summary>How fast, in meters a second.</summary>
    public float Speed;
}

/// <summary>A plugin with one system, which moves every <see cref="Pace"/> on.</summary>
public sealed class Pacing : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule) =>
        schedule.Add("Pace", [schedule.World.Component<Pace>().Write()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                foreach (ref Pace pace in chunk.GetSpan<Pace>(0))
                {
                    pace.Distance += pace.Speed * context.DeltaTime;
                }
            }
        });
}

/// <summary>A plugin that adds nothing, so that an assembly names more than one.</summary>
public sealed class Idling : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
    }
}

/// <summary>A plugin that adds nothing and runs always: what the editor builds when it opens a game.</summary>
[ExecuteAlways]
public sealed class Tidying : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
    }
}

/// <summary>The editor's alone, with a system a game on its own must not have.</summary>
[EditorOnly]
public sealed class Outlining : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule) =>
        schedule.Add("Outline", [schedule.World.Component<Pace>().Read()], context => context.Gizmos.Line(default, default, default));
}

/// <summary>The editor's alone though it is marked to run always too, which it does in the editor anyway.</summary>
[EditorOnly]
[ExecuteAlways]
public sealed class Annotating : IPlugin
{
    /// <inheritdoc/>
    public void Build(Schedule schedule) =>
        schedule.Add("Annotate", [schedule.World.Component<Pace>().Read()], context => context.Gizmos.Line(default, default, default));
}

/// <summary>
/// What playing a game in an editor needs of the engine: a game's plugins found and built, its
/// components reached as they were registered, its Rust held until it plays, and every entity put
/// back afterwards.
/// </summary>
public sealed class PlayTests
{
    /// <summary>
    /// A component is found as the world first registered it, which registering it again is not.
    /// </summary>
    [Fact]
    public void AComponentIsFoundAsTheWorldRegisteredIt()
    {
        using World world = World.Create();
        ComponentType<Pace> first = Pace.Register(world);
        ComponentType<Pace> again = Pace.Register(world);

        Assert.NotEqual(first.Id, again.Id);
        Assert.Equal(first.Id, world.Component<Pace>().Id);

        InvalidOperationException missing = Assert.Throws<InvalidOperationException>(() => world.Component<Gauge>());
        Assert.Contains("Gauge.Register(world)", missing.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An assembly's plugins are the ones it names, what always runs first and the editor's own last,
    /// and a game's schedule is built from them but the editor's own.
    /// </summary>
    [Fact]
    public void AnAssemblysPluginsAreTheOnesItNames()
    {
        IReadOnlyList<AbyssPluginAttribute> named = AbyssPluginAttribute.In(typeof(PlayTests).Assembly);
        Assert.Equal([typeof(Tidying), typeof(Idling), typeof(Pacing), typeof(Annotating), typeof(Outlining)], named.Select(plugin => plugin.Plugin));
        Assert.Equal([true, false, false, true, false], named.Select(plugin => plugin.ExecutesAlways));
        Assert.Equal([false, false, false, true, true], named.Select(plugin => plugin.IsEditorOnly));

        using World world = World.Create();
        ComponentType<Pace> pace = Pace.Register(world);
        ulong entity = Spawn(world, pace, new Pace { Speed = 2f });

        using var schedule = new Schedule(world);
        schedule.AddPlugins(typeof(PlayTests).Assembly);

        Assert.Equal(1, schedule.Count);
        schedule.Run(0.5f);
        Assert.Equal(1f, Read(world, pace, entity).Distance);
    }

    /// <summary>A world plays from the start, is told otherwise, and refuses what is not a mode.</summary>
    [Fact]
    public void AWorldPlaysFromTheStartAndIsToldOtherwise()
    {
        using World world = World.Create();
        Assert.Equal(GameMode.Playing, world.GameMode);

        foreach (GameMode mode in Enum.GetValues<GameMode>())
        {
            world.GameMode = mode;
            Assert.Equal(mode, world.GameMode);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => world.GameMode = (GameMode)3);
        Assert.Equal(GameMode.Paused, world.GameMode);

        world.RestartGame();
    }

    /// <summary>
    /// A step is the next whole frame: the game is held until it starts, plays it, and is held from
    /// the start of the one after. Setting the mode forgets a step not yet taken.
    /// </summary>
    [Fact]
    public void AStepIsTheNextWholeFrame()
    {
        using World world = World.Create();
        world.GameMode = GameMode.Paused;

        world.StepGame();
        Assert.Equal(GameMode.Paused, world.GameMode);

        Assert.True(world.RunBevyFrame());
        Assert.Equal(GameMode.Playing, world.GameMode);

        Assert.True(world.RunBevyFrame());
        Assert.Equal(GameMode.Paused, world.GameMode);

        world.StepGame();
        world.GameMode = GameMode.Paused;
        Assert.True(world.RunBevyFrame());
        Assert.Equal(GameMode.Paused, world.GameMode);
    }

    /// <summary>
    /// Clearing the systems after a count keeps the ones before it, which still run: what Stop does
    /// to the game's systems and what always runs.
    /// </summary>
    [Fact]
    public void ClearingTheSystemsAfterACountKeepsTheOnesBefore()
    {
        using World world = World.Create();
        ComponentType<Pace> pace = Pace.Register(world);
        using var always = new Schedule(world);
        always.AddPlugin(new Pacing());
        int before = world.SystemCount;

        using (var playing = new Schedule(world))
        {
            playing.AddPlugin(new Pacing());
        }

        Assert.Equal(before + 1, world.SystemCount);
        world.ClearSystemsAfter(before);
        Assert.Equal(before, world.SystemCount);

        ulong entity = Spawn(world, pace, new Pace { Speed = 2f });
        always.Run(0.5f);
        Assert.Equal(1f, Read(world, pace, entity).Distance);

        Assert.Throws<ArgumentOutOfRangeException>(() => world.ClearSystemsAfter(-1));
    }

    /// <summary>
    /// What a game changed is put back onto the same entities, and what it made is taken away.
    /// </summary>
    [Fact]
    public void ASnapshotPutsBackWhatAGameChangedAndTakesAwayWhatItMade()
    {
        using World world = World.Create();
        ComponentType<Pace> pace = Pace.Register(world);
        ulong entity = Spawn(world, pace, new Pace { Speed = 2f });

        using WorldSnapshot before = world.Snapshot();
        Assert.Equal(1, before.Entities);
        Assert.Empty(before.Unkept);

        using (var schedule = new Schedule(world))
        {
            schedule.AddPlugin(new Pacing()).Run(1f);
        }

        ulong made = Spawn(world, pace, new Pace { Speed = 9f });
        Assert.Equal(2f, Read(world, pace, entity).Distance);

        SnapshotRestore restored = before.Restore();

        Assert.Equal(1, restored.Despawned);
        Assert.Empty(restored.Respawned);
        Assert.Equal(new Pace { Speed = 2f }, Read(world, pace, entity));
        Assert.Throws<AbyssException>(() => world.ComponentsOf(made));
    }

    /// <summary>
    /// A game's resources are put back too: what it changed written back, what it made taken
    /// away, and what it took away given back.
    /// </summary>
    [Fact]
    public void ASnapshotPutsBackTheGamesResources()
    {
        using World world = World.Create();
        ResourceType<Pace> score = world.RegisterResource<Pace>("Score");
        ResourceType<Pace> lives = world.RegisterResource<Pace>("Lives");
        ResourceType<Pace> bonus = world.RegisterResource<Pace>("Bonus");
        world.InsertResource(score);
        world.ResourceValue(score) = new Pace { Distance = 3f };
        world.InsertResource(lives);
        world.ResourceValue(lives) = new Pace { Distance = 2f };

        using WorldSnapshot before = world.Snapshot();
        Assert.Equal(2, before.Resources);

        world.ResourceValue(score).Distance = 40f;
        Assert.True(world.RemoveResource(lives));
        world.InsertResource(bonus);

        before.Restore();

        Assert.Equal(new Pace { Distance = 3f }, world.ResourceValue(score));
        Assert.True(world.HasResource(lives), "given back");
        Assert.Equal(new Pace { Distance = 2f }, world.ResourceValue(lives));
        Assert.False(world.HasResource(bonus), "taken away");
        Assert.Equal(0, world.EntityCount);
    }

    /// <summary>An entity the game took away is back, under a new id that is reported.</summary>
    [Fact]
    public void AnEntityTheGameTookAwayComesBackUnderANewId()
    {
        using World world = World.Create();
        ComponentType<Pace> pace = Pace.Register(world);
        ulong entity = Spawn(world, pace, new Pace { Distance = 4f, Speed = 1f });

        using WorldSnapshot before = world.Snapshot();

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Despawn(entity);
        world.Apply(commands);

        (ulong was, ulong now) = Assert.Single(before.Restore().Respawned);

        Assert.Equal(entity, was);
        Assert.NotEqual(entity, now);
        Assert.Equal(new Pace { Distance = 4f, Speed = 1f }, Read(world, pace, now));
    }

    /// <summary>An entity named is left out, and alone.</summary>
    [Fact]
    public void AnEntityNamedIsLeftAlone()
    {
        using World world = World.Create();
        ComponentType<Pace> pace = Pace.Register(world);
        ulong entity = Spawn(world, pace, new Pace { Speed = 2f });

        using WorldSnapshot before = world.Snapshot([entity]);
        Assert.Equal(0, before.Entities);

        Write(world, pace, entity, new Pace { Distance = 7f });
        before.Restore();

        Assert.Equal(new Pace { Distance = 7f }, Read(world, pace, entity));
    }

    /// <summary>
    /// A snapshot says the world holds the same until something changes, then what, by its
    /// component's name; and the same again once put back. What an entity named does is not asked.
    /// </summary>
    [Fact]
    public void ASnapshotSaysWhatTheWorldHoldsOtherwise()
    {
        using World world = World.Create();
        ComponentType<Pace> pace = Pace.Register(world);
        ulong entity = Spawn(world, pace, new Pace { Speed = 2f });
        ulong named = Spawn(world, pace, new Pace());

        using WorldSnapshot before = world.Snapshot([named]);
        Assert.Null(before.Changed());

        Write(world, pace, named, new Pace { Distance = 7f });
        Assert.Null(before.Changed());

        Write(world, pace, entity, new Pace { Speed = 3f });
        Assert.StartsWith("Pace on ", before.Changed());

        before.Restore();
        Assert.Null(before.Changed());
        Spawn(world, pace, new Pace());
        Assert.StartsWith("entities: 2", before.Changed());
    }

    /// <summary>A snapshot that has been let go cannot be put back.</summary>
    [Fact]
    public void ADisposedSnapshotCannotBePutBack()
    {
        using World world = World.Create();
        WorldSnapshot snapshot = world.Snapshot();
        snapshot.Dispose();

        Assert.Throws<ObjectDisposedException>(() => snapshot.Restore());
        Assert.Throws<ObjectDisposedException>(() => snapshot.Changed());
    }

    private static ulong Spawn(World world, ComponentType<Pace> pace, Pace value)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(pace.Id), 1);
        batch.GetSpan<Pace>(0)[0] = value;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    private static Pace Read(World world, ComponentType<Pace> pace, ulong entity)
    {
        var bytes = new byte[Marshal.SizeOf<Pace>()];
        world.ReadComponent(entity, pace.Id, bytes);
        return MemoryMarshal.Read<Pace>(bytes);
    }

    private static void Write(World world, ComponentType<Pace> pace, ulong entity, Pace value)
    {
        var bytes = new byte[Marshal.SizeOf<Pace>()];
        MemoryMarshal.Write(bytes, in value);
        world.WriteComponent(entity, pace.Id, 0, bytes);
    }
}
