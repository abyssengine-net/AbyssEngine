using System.Diagnostics;
using System.Numerics;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>A ship's hull, which a server copies to its players.</summary>
[AbyssComponent]
[Replicated]
public partial struct TestHull
{
    /// <summary>What is left of it.</summary>
    public int Health;
}

/// <summary>What a turret aims at, which a server copies to its players: an entity, and how hard.</summary>
[AbyssComponent]
[Replicated]
public partial struct TestAim
{
    /// <summary>The entity aimed at.</summary>
    public EntityRef Target;

    /// <summary>How hard.</summary>
    public int Power;
}

/// <summary>A player's aim at a ship for one step: an entity, and the player's count of its steps.</summary>
[AbyssComponent]
[NetInput]
public partial struct TestAimInput
{
    /// <summary>The ship aimed at.</summary>
    public EntityRef Target;

    /// <summary>The player's count of its steps as it set this.</summary>
    public int Step;
}

/// <summary>
/// Replication as a game uses it: a server and a player in this process, over this machine's own network, the server
/// building instances of a networked prefab and the player's copies following it.
/// </summary>
public sealed class ReplicationTests : IDisposable
{
    private const string Ship = "prefabs/ship.prefab";

    /// <summary>A ship its owner moves.</summary>
    private const string Glider = "prefabs/glider.prefab";

    /// <summary>A level the server loads.</summary>
    private const string Castle = "scenes/castle.scene";

    /// <summary>A scene a player loads of its own.</summary>
    private const string Cellar = "scenes/cellar.scene";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-replication-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ReplicationTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "prefabs"));
        var ship = new SceneDocument();
        ship.Entities.Add(new SceneEntity
        {
            Id = 1,
            Name = "Ship",
            Components =
            [
                new SceneComponent { Name = "Networked" },
                new SceneComponent { Name = "Transform", Fields = [new SceneField("rotation.w", [1]), new SceneField("scale.x", [1]), new SceneField("scale.y", [1]), new SceneField("scale.z", [1])] },
            ],
        });
        File.WriteAllText(Path.Combine(_root, Ship), SceneJson.ToJson(ship));
        ship.Entities[0].Components[0] = new SceneComponent { Name = "Networked", Fields = [new SceneField("movement", [], "\"Owner\"")] };
        File.WriteAllText(Path.Combine(_root, Glider), SceneJson.ToJson(ship));
        Directory.CreateDirectory(Path.Combine(_root, "scenes"));
        foreach (string level in (string[])[Castle, Cellar])
        {
            var scene = new SceneDocument();
            scene.Entities.Add(new SceneEntity { Id = 1, Name = Path.GetFileNameWithoutExtension(level) });
            File.WriteAllText(Path.Combine(_root, level), SceneJson.ToJson(scene));
        }
    }

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private World Game()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.Application.Start(new PlayerSettings(), "Replication Tests", inEditor: false);
        world.Transform();
        world.GlobalTransform();
        TestHull.Register(world);
        TestAim.Register(world);
        TestAimInput.Register(world);
        world.SceneLoader.Database = AssetDatabase.Open(_root);
        world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);
        return world;
    }

    /// <summary>Frames of every world, as the engine runs them, until <paramref name="done"/> says so; twenty seconds at most.</summary>
    private static void Frames(World[] worlds, Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            foreach (World world in worlds)
            {
                world.SceneLoader.Step();
                world.Network.BeginFrame();
                world.Network.EndFrame();
                world.RunBevyFrame();
                world.Tick();
            }

            // A second alone; every test project at once on one machine has taken more than five.
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "it never came");
            Thread.Sleep(2);
        }
    }

    /// <summary>Every entity with <see cref="Networked"/>, with its mark, its position and its hull where it has one.</summary>
    private static List<(ulong Entity, Networked Mark, Vector3 Position, int? Health)> Copies(World world)
    {
        var found = new List<(ulong, Networked, Vector3, int?)>();
        using Query query = world.CreateQuery(world.Networked().Read(), world.Transform().Read());
        using var chunks = query.Resolve();
        foreach (var chunk in chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<Networked> marks = chunk.GetReadOnlySpan<Networked>(0);
            ReadOnlySpan<Transform> placed = chunk.GetReadOnlySpan<Transform>(1);
            for (int at = 0; at < entities.Length; at++)
            {
                found.Add((entities[at], marks[at], placed[at].Translation, HealthOf(world, entities[at])));
            }
        }

        return found;
    }

    private static int? HealthOf(World world, ulong wanted)
    {
        using Query query = world.CreateQuery(world.Component<TestHull>().Read());
        using var chunks = query.Resolve();
        foreach (var chunk in chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<TestHull> hulls = chunk.GetReadOnlySpan<TestHull>(0);
            for (int at = 0; at < entities.Length; at++)
            {
                if (entities[at] == wanted)
                {
                    return hulls[at].Health;
                }
            }
        }

        return null;
    }

    private static void SetHealth(World world, int health)
    {
        using Query query = world.CreateQuery(world.Component<TestHull>().Write());
        using var chunks = query.Resolve();
        foreach (var chunk in chunks)
        {
            foreach (ref TestHull hull in chunk.GetSpan<TestHull>(0))
            {
                hull.Health = health;
            }
        }
    }

    /// <summary>
    /// An instance of a networked prefab the server builds is built on its player too, where the server placed it, with
    /// what the server gave it; it follows what the server changes and whose it says it is, and goes as the server
    /// despawns it.
    /// </summary>
    [Fact]
    public void AServersInstanceIsCopiedToItsPlayerAndFollowsIt()
    {
        World server = Game();
        World player = Game();
        server.Network.Serve(port: 0);
        player.Network.Join($"127.0.0.1:{server.Network.Port}");
        Frames([server, player], () => player.Network.Client.IsConnected);

        PrefabId ship = server.LoadPrefab(Ship);
        Frames([server], () => server.StateOf(ship) == AssetState.Loaded);
        CommandBuffer commands = server.CreateCommandBuffer();
        ulong made = commands.Instantiate(ship, new Vector3(1f, 2f, 3f), Quaternion.Identity);
        commands.AddComponents(server.CreateArchetype(server.Component<TestHull>().Id), [made]).GetSpan<TestHull>(0)[0] = new TestHull { Health = 5 };
        server.Apply(commands);

        Frames([server, player], () => Copies(player) is [var first] && first.Health == 5);
        var (copy, mark, position, _) = Copies(player)[0];
        Assert.Equal(Copies(server)[0].Mark.Id, mark.Id);
        Assert.NotEqual(0UL, mark.Id);
        Assert.Equal(new Vector3(1f, 2f, 3f), position);

        SetHealth(server, 9);
        server.Network.Server.SetOwner(made, player.Network.Client.Player);
        Frames([server, player], () => Copies(player) is [var only] && only.Health == 9 && only.Mark.Owner == player.Network.Client.Player);
        Assert.Equal(copy, Copies(player)[0].Entity);

        commands = server.CreateCommandBuffer();
        commands.Despawn(made);
        server.Apply(commands);
        Frames([server, player], () => Copies(player).Count == 0);
    }

    /// <summary>A ship its owner moves goes where the owner's copy is, on the server and so on every side.</summary>
    [Fact]
    public void AnOwnerMovesItsOwnShip()
    {
        World server = Game();
        World player = Game();
        server.Network.Serve(port: 0);
        player.Network.Join($"127.0.0.1:{server.Network.Port}");
        Frames([server, player], () => player.Network.Client.IsConnected);

        PrefabId glider = server.LoadPrefab(Glider);
        Frames([server], () => server.StateOf(glider) == AssetState.Loaded);
        ulong made = server.Instantiate(glider, Vector3.Zero, Quaternion.Identity);
        server.Network.Server.SetOwner(made, player.Network.Client.Player);
        Frames([server, player], () => Copies(player) is [{ Mark.Movement: NetMovement.Owner } copy] && copy.Mark.Owner == player.Network.Client.Player);

        using (Query query = player.CreateQuery(player.Transform().Write()))
        {
            using var chunks = query.Resolve();
            foreach (var chunk in chunks)
            {
                foreach (ref Transform placed in chunk.GetSpan<Transform>(0))
                {
                    placed.Translation = new Vector3(4f, 0f, 0f);
                }
            }
        }

        Frames([server, player], () => Copies(server) is [{ Position.X: 4f }]);
    }

    /// <summary>
    /// An instance given to a player while its prefab still loads is theirs once it is built: a host's own player, which
    /// joins as hosting starts, is given one before the game's prefabs have loaded.
    /// </summary>
    [Fact]
    public void AnInstanceGivenWhileItsPrefabLoadsIsTheirsOnceBuilt()
    {
        World host = Game();
        host.Network.Host(port: 0);
        Frames([host], () => host.Network.Client.IsConnected);
        NetPlayer own = host.Network.Client.Player;

        PrefabId glider = host.LoadPrefab(Glider);
        CommandBuffer commands = host.CreateCommandBuffer();
        ulong made = commands.Instantiate(glider, Vector3.Zero, Quaternion.Identity);
        host.Apply(commands);
        host.Network.Server.SetOwner(made, own);
        Assert.NotEqual(AssetState.Loaded, host.StateOf(glider));

        Frames([host], () => Copies(host) is [{ Mark.Owner: var owner } built] && built.Entity == made && owner == own);
    }

    /// <summary>
    /// A player has the scenes its server has: one it lacks loaded beside its own, and unloaded as the server unloads it;
    /// a scene of its own the server never had stays.
    /// </summary>
    [Fact]
    public void APlayerHasTheScenesItsServerHas()
    {
        World server = Game();
        World player = Game();
        player.SceneLoader.Load(Cellar, SceneMode.Additive);
        server.Network.Serve(port: 0);
        SceneId castle = server.SceneLoader.Load(Castle);
        Frames([server], () => server.SceneLoader.StateOf(castle) == SceneState.Active);

        player.Network.Join($"127.0.0.1:{server.Network.Port}");
        Frames([server, player], () => PathsOf(player).Contains(Castle));
        Assert.Contains(Cellar, PathsOf(player));

        server.SceneLoader.Unload(castle);
        Frames([server, player], () => !PathsOf(player).Contains(Castle));
        Assert.Contains(Cellar, PathsOf(player));
    }

    private static List<string> PathsOf(World world) => [.. world.Scenes().Select(world.ScenePath)];

    /// <summary>An entity a copied value names is, on a player, the player's copy of that entity.</summary>
    [Fact]
    public void AnEntityACopiedValueNamesIsThePlayersCopyOfIt()
    {
        World server = Game();
        World player = Game();

        // Entities of its own first, so a copy is never the number the server's entity is by chance.
        CommandBuffer own = player.CreateCommandBuffer();
        own.Spawn(player.CreateArchetype(player.Transform().Id), 16);
        player.Apply(own);
        server.Network.Serve(port: 0);
        player.Network.Join($"127.0.0.1:{server.Network.Port}");
        Frames([server, player], () => player.Network.Client.IsConnected);

        PrefabId ship = server.LoadPrefab(Ship);
        Frames([server], () => server.StateOf(ship) == AssetState.Loaded);
        ulong target = server.Instantiate(ship, Vector3.Zero, Quaternion.Identity);
        CommandBuffer commands = server.CreateCommandBuffer();
        ulong turret = commands.Instantiate(ship, Vector3.UnitX, Quaternion.Identity);
        commands.AddComponents(server.CreateArchetype(server.Component<TestAim>().Id), [turret]).GetSpan<TestAim>(0)[0] = new TestAim { Target = new EntityRef(target), Power = 3 };
        server.Apply(commands);

        Frames([server, player], () => AimOf(player) is { Power: 3, Target.Entity: not 0 });
        ulong aimedAt = AimOf(player)!.Value.Target.Entity;
        Assert.Equal(Vector3.Zero, Assert.Single(Copies(player), copy => copy.Entity == aimedAt).Position);
        Assert.NotEqual(target, aimedAt);
    }

    /// <summary>
    /// A player's input crosses to its server each step, under the number the two share: the server writes it into the
    /// ship the player owns, one step's each step, in order, the ship it names the server's own.
    /// </summary>
    [Fact]
    public void APlayersInputReachesTheShipItOwnsOnTheServer()
    {
        World server = Game();
        World player = Game();

        // Entities of its own first, so a copy is never the number the server's entity is by chance.
        CommandBuffer own = player.CreateCommandBuffer();
        own.Spawn(player.CreateArchetype(player.Transform().Id), 16);
        player.Apply(own);
        server.Network.Serve(port: 0);
        player.Network.Join($"127.0.0.1:{server.Network.Port}");
        Frames([server, player], () => player.Network.Client.IsConnected);

        PrefabId ship = server.LoadPrefab(Ship);
        Frames([server], () => server.StateOf(ship) == AssetState.Loaded);
        CommandBuffer commands = server.CreateCommandBuffer();
        ulong made = commands.Instantiate(ship, Vector3.Zero, Quaternion.Identity);
        commands.AddComponents(server.CreateArchetype(server.Component<TestAimInput>().Id), [made]);
        server.Apply(commands);
        server.Network.Server.SetOwner(made, player.Network.Client.Player);
        Frames([server, player], () => Copies(player) is [var copy] && copy.Mark.Owner == player.Network.Client.Player);
        ulong copy = Copies(player)[0].Entity;
        Assert.NotEqual(made, copy);

        using var serving = new Schedule(server);
        var read = new List<TestAimInput>();
        serving.Fixed.Add("Read", [server.Component<TestAimInput>().Read()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                read.AddRange(chunk.GetReadOnlySpan<TestAimInput>(0).ToArray());
            }
        });
        using var playing = new Schedule(player);
        int steps = 0;
        playing.Input.Add("Aim", [], context => context.Network.SetInput(new TestAimInput { Target = new EntityRef(copy), Step = ++steps }));
        serving.Run(0f);
        playing.Run(0f);

        var clock = Stopwatch.StartNew();
        while (read.Count(aim => aim.Step > 0) < 60)
        {
            foreach ((World world, Schedule schedule) in (ReadOnlySpan<(World, Schedule)>)[(server, serving), (player, playing)])
            {
                world.Network.BeginFrame();
                schedule.RunFixed(0.02f);
                world.Network.EndFrame();
                world.RunBevyFrame();
                world.Tick();
            }

            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "it never came");
            Thread.Sleep(2);
        }

        TestAimInput[] crossed = [.. read.Where(aim => aim.Step > 0)];
        Assert.All(crossed, aim => Assert.Equal(made, aim.Target.Entity));
        Assert.True(crossed.Zip(crossed.Skip(1)).All(two => two.Second.Step >= two.First.Step), "in order");
        Assert.True(crossed.Zip(crossed.Skip(1)).Count(two => two.Second.Step == two.First.Step + 1) >= 50, "one step's each step");
    }

    private static TestAim? AimOf(World world)
    {
        using Query query = world.CreateQuery(world.Component<TestAim>().Read());
        using var chunks = query.Resolve();
        foreach (var chunk in chunks)
        {
            ReadOnlySpan<TestAim> aims = chunk.GetReadOnlySpan<TestAim>(0);
            if (aims.Length > 0)
            {
                return aims[0];
            }
        }

        return null;
    }

    /// <summary>A player's copies of its server's entities go as its connection ends.</summary>
    [Fact]
    public void APlayersCopiesGoAsItStops()
    {
        World server = Game();
        World player = Game();
        server.Network.Serve(port: 0);
        PrefabId ship = server.LoadPrefab(Ship);
        Frames([server], () => server.StateOf(ship) == AssetState.Loaded);
        server.Instantiate(ship, Vector3.Zero, Quaternion.Identity);
        server.Instantiate(ship, Vector3.UnitX, Quaternion.Identity);

        player.Network.Join($"127.0.0.1:{server.Network.Port}");
        Frames([server, player], () => Copies(player).Count == 2);
        player.Network.Stop();
        Assert.Empty(Copies(player));
        Assert.Equal(2, Copies(server).Count);
    }
}
