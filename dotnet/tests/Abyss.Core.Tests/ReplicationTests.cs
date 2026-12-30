using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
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

/// <summary>A player's push on its runner for one step: how fast along X.</summary>
[AbyssComponent]
[NetInput]
public partial struct TestPush
{
    /// <summary>Meters a second along X.</summary>
    public float X;
}

/// <summary>A player's shot for one step: where along X its screen showed the target as it fired.</summary>
[AbyssComponent]
[NetInput]
public partial struct TestShot
{
    /// <summary>Meters along X; zero before the player saw it.</summary>
    public float SawX;
}

/// <summary>A player's throw for one step: whether it throws a ball.</summary>
[AbyssComponent]
[NetInput]
public partial struct TestThrow
{
    /// <summary>1 to throw one; 0 not to.</summary>
    public int Count;
}

/// <summary>A runner's speed, which only the player predicting it is sent: what a step starts from.</summary>
[AbyssComponent]
[Replicated(PredictionOnly = true)]
public partial struct TestSpeed
{
    /// <summary>Meters a second along X.</summary>
    public float X;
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

    /// <summary>A ship its owner's game moves ahead of the server.</summary>
    private const string Runner = "prefabs/runner.prefab";

    /// <summary>A ball a runner throws, which its owner's game predicts.</summary>
    private const string Ball = "prefabs/ball.prefab";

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
        ship.Entities[0].Components[0] = new SceneComponent { Name = "Networked", Fields = [new SceneField("movement", [], "\"Predicted\"")] };
        File.WriteAllText(Path.Combine(_root, Runner), SceneJson.ToJson(ship));
        File.WriteAllText(Path.Combine(_root, Ball), SceneJson.ToJson(ship));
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
        TestPush.Register(world);
        TestSpeed.Register(world);
        TestShot.Register(world);
        TestThrow.Register(world);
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

    private static float? SpeedOf(World world, ulong wanted)
    {
        using Query query = world.CreateQuery(world.Component<TestSpeed>().Read());
        using var chunks = query.Resolve();
        foreach (var chunk in chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<TestSpeed> speeds = chunk.GetReadOnlySpan<TestSpeed>(0);
            for (int at = 0; at < entities.Length; at++)
            {
                if (entities[at] == wanted)
                {
                    return speeds[at].X;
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

    /// <summary>
    /// A player whose loop ended on its own, as when its renderer stops it, is told its server as it goes, and ending its
    /// game afterwards, as the engine's player does, asks nothing of the world that went: its network, its copies and
    /// their prefab went with it.
    /// </summary>
    [Fact]
    public void APlayerWhoseLoopEndedEndsItsGameWithoutItsWorld()
    {
        World server = Game();
        World player = Game();
        server.Network.Serve(port: 0);
        PrefabId ship = server.LoadPrefab(Ship);
        Frames([server], () => server.StateOf(ship) == AssetState.Loaded);
        server.Instantiate(ship, Vector3.Zero, Quaternion.Identity);
        player.Network.Join($"127.0.0.1:{server.Network.Port}");

        // The player played in its loop, as the engine's player plays it, a frame of the server's beside each of its
        // own, and the loop ended once the player has its copy.
        NetPlayer leaving = default;
        var clock = Stopwatch.StartNew();
        player.RunFrameLoop(_ =>
        {
            server.SceneLoader.Step();
            server.Network.BeginFrame();
            server.Network.EndFrame();
            server.RunBevyFrame();
            server.Tick();
            player.SceneLoader.Step();
            player.Network.BeginFrame();
            player.Network.EndFrame();
            player.Tick();
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "it never came");
            leaving = player.Network.Client.Player;
            return player.Network.Client.IsConnected && Copies(player).Count == 1;
        });
        Assert.True(player.LoopEnded);
        player.EndGame();
        Assert.False(player.Network.IsActive);

        var left = new List<NetLeft>();
        Frames([server], () =>
        {
            left.AddRange(server.Network.Server.Left);
            return left.Count == 1;
        });
        Assert.Equal(new NetLeft(leaving, NetLeaveReason.Left), left[0]);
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

    /// <summary>
    /// A runner its owner's game predicts moves there at once by the owner's push, ahead of the server, which moves it a
    /// little later by the same push; the two agree step for step, so nothing is put right, and both end in one place.
    /// </summary>
    [Fact]
    public void APredictedRunnerMovesAtOnceAndEndsWhereTheServerHasIt()
    {
        using var game = new Race(this);
        float ahead = 0f;
        game.Steps(() =>
        {
            ahead = Math.Max(ahead, game.Mine - game.Servers);
            return game.Servers >= 1f;
        });
        Assert.True(ahead > 0.05f, $"the player's copy moved ahead of the server's, by {ahead} m at most");

        // The steps the server took before the player's inputs came are put right as they come back; after them, the
        // server's state of each step is what the player's was.
        game.Steps(30);
        game.Replays = 0;
        float from = game.Servers;
        game.Steps(() => game.Servers >= from + 1f);
        Assert.Equal(0, game.Replays);

        game.Push = 0f;
        game.Steps(() => game.Agree && game.Servers == game.ServersBefore);
        Assert.Equal(game.Servers, game.Mine, 3);
    }

    /// <summary>
    /// A runner the server moves by what the player's game cannot know is put where the server has it: the server's
    /// state written into the copy, and the steps since run again, the predicted system knowing it.
    /// </summary>
    [Fact]
    public void APredictedRunnerTheServerMovesIsPutRight()
    {
        using var game = new Race(this);
        game.Steps(() => game.Servers >= 0.5f);
        game.Push = 0f;
        game.Steps(() => game.Agree && game.Servers == game.ServersBefore);
        game.Replays = 0;

        using (Query query = game.Server.CreateQuery(game.Server.Transform().Write()))
        {
            using var chunks = query.Resolve();
            foreach (var chunk in chunks)
            {
                foreach (ref Transform placed in chunk.GetSpan<Transform>(0))
                {
                    placed.Translation += Vector3.UnitZ;
                }
            }
        }

        game.Steps(() => game.Agree && game.MineZ >= 1f);
        Assert.True(game.Replays > 0, "the steps since were run again");
        Assert.True(game.Player.Network.Client.Stats.CorrectionsPerSecond > 0, "the player's stats count it");
        Assert.Equal(0, game.Server.Network.Server.StatsOf(game.Player.Network.Client.Player).CorrectionsPerSecond);
        Assert.Equal(1f, game.MineZ, 3);
    }

    /// <summary>
    /// A value copied for prediction only, such as a speed, never puts a predicted copy right by itself, as a player's
    /// game has its own and would put it right at every step; it is written with the rest as the copy is put right, so
    /// the steps since run from it again.
    /// </summary>
    [Fact]
    public void APredictedRunnersSpeedIsPutRightWithItAndNeverAlone()
    {
        using var game = new Race(this);
        game.Steps(() => game.Servers >= 0.5f);
        game.Push = 0f;
        game.Steps(() => game.Agree && game.Servers == game.ServersBefore);
        game.Replays = 0;

        game.ServersSpeed = 5f;
        game.Steps(30);
        Assert.Equal(0, game.Replays);
        Assert.Equal(0f, game.MySpeed);

        using (Query query = game.Server.CreateQuery(game.Server.Transform().Write()))
        {
            using var chunks = query.Resolve();
            foreach (var chunk in chunks)
            {
                chunk.GetSpan<Transform>(0)[0].Translation += Vector3.UnitZ;
            }
        }

        game.Steps(() => game.Agree && game.MineZ >= 1f);
        Assert.True(game.Replays > 0, "the steps since were run again");
        Assert.Equal(5f, game.MySpeed);
    }

    /// <summary>
    /// Which copy of a game moves a networked entity itself: every entity in a game of one; on a server, all but those
    /// another player moves; on a player, its own that it moves or predicts.
    /// </summary>
    [Fact]
    public void EachCopyOfAGameMovesWhatItsMovementSaysItDoes()
    {
        World server = Game();
        World player = Game();
        var other = new NetPlayer(77);
        Networked Of(NetPlayer owner, NetMovement movement) => new() { Owner = owner, Movement = movement };

        foreach (NetMovement movement in Enum.GetValues<NetMovement>())
        {
            Assert.True(player.Network.MovesHere(Of(other, movement)), $"a game of one moves {movement}");
        }

        server.Network.Serve(port: 0);
        player.Network.Join($"127.0.0.1:{server.Network.Port}");
        Frames([server, player], () => player.Network.Client.IsConnected);
        NetPlayer me = player.Network.Client.Player;

        Assert.True(server.Network.MovesHere(Of(NetPlayer.None, NetMovement.Owner)));
        Assert.True(server.Network.MovesHere(Of(me, NetMovement.Server)));
        Assert.True(server.Network.MovesHere(Of(me, NetMovement.Predicted)));
        Assert.False(server.Network.MovesHere(Of(me, NetMovement.Owner)));

        Assert.True(player.Network.MovesHere(Of(me, NetMovement.Owner)));
        Assert.True(player.Network.MovesHere(Of(me, NetMovement.Predicted)));
        Assert.False(player.Network.MovesHere(Of(me, NetMovement.Server)));
        Assert.False(player.Network.MovesHere(Of(other, NetMovement.Predicted)));
        Assert.False(player.Network.MovesHere(Of(NetPlayer.None, NetMovement.Server)));

        World host = Game();
        host.Network.Host(port: 0);
        host.Network.BeginFrame();
        NetPlayer own = host.Network.Client.Player;
        Assert.True(host.Network.MovesHere(Of(own, NetMovement.Owner)));
        Assert.True(host.Network.MovesHere(Of(other, NetMovement.Predicted)));
        Assert.False(host.Network.MovesHere(Of(other, NetMovement.Owner)));
        host.Network.EndFrame();
    }

    /// <summary>
    /// A server and a player, the server's runner the player's, each running the same predicted system that moves it by
    /// its push; the player pushes it along X.
    /// </summary>
    private sealed class Race : IDisposable
    {
        private readonly Schedule _serving;
        private readonly Schedule _playing;
        private readonly ulong _made;
        private readonly ulong _copy;

        public Race(ReplicationTests tests)
        {
            Server = tests.Game();
            Player = tests.Game();
            Server.Network.Serve(port: 0);
            Player.Network.Join($"127.0.0.1:{Server.Network.Port}");
            Frames([Server, Player], () => Player.Network.Client.IsConnected);

            PrefabId runner = Server.LoadPrefab(Runner);
            Frames([Server], () => Server.StateOf(runner) == AssetState.Loaded);
            CommandBuffer commands = Server.CreateCommandBuffer();
            _made = commands.Instantiate(runner, Vector3.Zero, Quaternion.Identity);
            commands.AddComponents(Server.CreateArchetype(Server.Component<TestPush>().Id, Server.Component<TestSpeed>().Id), [_made]);
            Server.Apply(commands);
            Server.Network.Server.SetOwner(_made, Player.Network.Client.Player);
            Frames([Server, Player], () => Copies(Player) is [{ Mark.Movement: NetMovement.Predicted } copy] && copy.Mark.Owner == Player.Network.Client.Player && SpeedOf(Player, copy.Entity) is not null);
            _copy = Copies(Player)[0].Entity;

            // The push is the player's input, which its copy reads as the server's does.
            commands = Player.CreateCommandBuffer();
            commands.AddComponents(Player.CreateArchetype(Player.Component<TestPush>().Id), [_copy]);
            Player.Apply(commands);

            _serving = Pushing(Server);
            _playing = Pushing(Player);
            _playing.Input.Add("Steer", [], context => context.Network.SetInput(new TestPush { X = Push }));
            _serving.Run(0f);
            _playing.Run(0f);
        }

        public World Server { get; }

        public World Player { get; }

        /// <summary>How fast the player pushes, meters a second along X.</summary>
        public float Push { get; set; } = 1f;

        /// <summary>How many times the player's game ran its predicted system again.</summary>
        public int Replays { get; set; }

        /// <summary>Where the server's runner is along X.</summary>
        public float Servers => PlaceOf(Server, _made).X;

        /// <summary>Where the server's runner was along X a step before.</summary>
        public float ServersBefore { get; private set; }

        /// <summary>Where the player's copy is along X.</summary>
        public float Mine => PlaceOf(Player, _copy).X;

        /// <summary>Where the player's copy is along Z.</summary>
        public float MineZ => PlaceOf(Player, _copy).Z;

        /// <summary>The speed of the server's runner, along X.</summary>
        public float ServersSpeed
        {
            get => SpeedOf(Server, _made)!.Value;
            set
            {
                using Query query = Server.CreateQuery(Server.Component<TestSpeed>().Write());
                using var chunks = query.Resolve();
                foreach (var chunk in chunks)
                {
                    chunk.GetSpan<TestSpeed>(0)[0].X = value;
                }
            }
        }

        /// <summary>The speed of the player's copy, along X.</summary>
        public float MySpeed => SpeedOf(Player, _copy)!.Value;

        /// <summary>Whether the player's copy is where the server's runner is, give or take a millimeter.</summary>
        public bool Agree => Math.Abs(Mine - Servers) < 1e-3f && Math.Abs(MineZ - PlaceOf(Server, _made).Z) < 1e-3f;

        /// <summary><paramref name="count"/> fixed steps of both, a frame each.</summary>
        public void Steps(int count)
        {
            int taken = 0;
            Steps(() => taken++ == count);
        }

        /// <summary>Fixed steps of both, a frame each, until <paramref name="done"/> says so; twenty seconds at most.</summary>
        public void Steps(Func<bool> done)
        {
            var clock = Stopwatch.StartNew();
            while (!done())
            {
                ServersBefore = Servers;
                foreach ((World world, Schedule schedule) in (ReadOnlySpan<(World, Schedule)>)[(Server, _serving), (Player, _playing)])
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
        }

        public void Dispose()
        {
            _serving.Dispose();
            _playing.Dispose();
        }

        /// <summary>A schedule moving each entity with a push along X by it, predicted.</summary>
        private Schedule Pushing(World world)
        {
            var schedule = new Schedule(world);
            SystemId push = schedule.Fixed.Add("Push", [world.Component<TestPush>().Read(), world.Transform().Write()], context =>
            {
                if (context.Network.IsReplaying)
                {
                    Replays++;
                }

                foreach (Chunk chunk in context.Chunks)
                {
                    ReadOnlySpan<TestPush> pushes = chunk.GetReadOnlySpan<TestPush>(0);
                    Span<Transform> placed = chunk.GetSpan<Transform>(1);
                    for (int at = 0; at < pushes.Length; at++)
                    {
                        placed[at].Translation += new Vector3(pushes[at].X * context.DeltaTime, 0f, 0f);
                    }
                }
            });
            schedule.Fixed.Predict(push);
            return schedule;
        }

    }

    /// <summary>
    /// A ball the player throws is in its game from the step it threw it, before the server's copy could be, and is that
    /// copy once it comes: the same entity, built once, and right, so nothing is put right.
    /// </summary>
    [Fact]
    public void ABallThrownAheadIsBuiltAtOnceAndIsTheServersCopy()
    {
        using var game = new Throwing(this);
        game.Steps(30);
        game.Replays = 0;

        game.Throw();
        game.Steps(() => game.Made.Count == 1);
        Assert.Empty(game.Balls(game.Server));
        ulong mine = game.Made[0];
        Assert.Equal([mine], game.Balls(game.Player).Select(ball => ball.Entity));

        game.Steps(() => game.Balls(game.Server) is [var served] && game.Balls(game.Player) is [var copy] && copy.Mark.Id == served.Mark.Id);
        Assert.Equal(mine, game.Balls(game.Player)[0].Entity);
        game.Steps(30);
        Assert.Equal(0, game.Replays);
        Assert.Single(game.Made);
        Assert.Equal(0, game.ThrownAgain);
    }

    /// <summary>A ball the player threw that the server never did goes from the player's game as the server's state of its step comes.</summary>
    [Fact]
    public void ABallTheServerNeverThrewGoes()
    {
        using var game = new Throwing(this);
        game.Steps(30);
        game.ServerThrows = false;

        game.Throw();
        game.Steps(() => game.Made.Count == 1);
        Assert.Equal([game.Made[0]], game.Balls(game.Player).Select(ball => ball.Entity));
        game.Steps(() => game.Balls(game.Player).Count == 0);
        game.Steps(30);
        Assert.Empty(game.Balls(game.Server));
        Assert.Empty(game.Balls(game.Player));
    }

    /// <summary>
    /// A throw run again, as the server puts the player's runner right at every step, builds no second ball: it finds the
    /// one it built and places it where the runner is now, and that ball is the server's copy once it comes.
    /// </summary>
    [Fact]
    public void AThrowRunAgainBuildsNoSecondBall()
    {
        using var game = new Throwing(this) { Drift = 0.01f };
        game.Steps(30);

        game.Throw();
        int most = 0;
        game.Steps(() =>
        {
            most = Math.Max(most, game.Balls(game.Player).Count);
            return game.Balls(game.Server) is [var served] && game.Balls(game.Player) is [var copy] && copy.Mark.Id == served.Mark.Id;
        });
        Assert.Equal(1, most);
        Assert.True(game.ThrownAgain > 0, "a correction ran the throw again");
        Assert.Equal([game.Made[0]], game.Balls(game.Player).Select(ball => ball.Entity));

        // Where the server threw it from, on the runner it moved, once the server's state of a step since comes.
        game.Steps(() => game.BallsAgree);
    }

    /// <summary>
    /// A spawn ahead is a predicted system's alone, as only one runs for the same step in every copy of the game; in a game
    /// of one, it builds the instance as <see cref="CommandBuffer.Instantiate"/> does.
    /// </summary>
    [Fact]
    public void ASpawnAheadIsAPredictedSystemsAlone()
    {
        World world = Game();
        PrefabId ball = world.LoadPrefab(Ball);
        Frames([world], () => world.StateOf(ball) == AssetState.Loaded);
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        world.Apply(commands);
        Assert.Throws<InvalidOperationException>(() => world.Network.Spawn(ball, Vector3.Zero, Quaternion.Identity, NetPlayer.None));

        using var schedule = new Schedule(world);
        InvalidOperationException? refused = null;
        ulong made = 0;
        schedule.Fixed.Add("Unpredicted", [world.Transform().Read()], context =>
        {
            GameNetwork network = context.Network;
            refused = Assert.Throws<InvalidOperationException>(() => network.Spawn(ball, Vector3.Zero, Quaternion.Identity, NetPlayer.None));
        }, structural: StructuralAccess.Everything);
        SystemId spawning = schedule.Fixed.Add("Spawn", [world.Transform().Read()], context => made = context.Network.Spawn(ball, new Vector3(1f, 2f, 3f), Quaternion.Identity, NetPlayer.None), structural: StructuralAccess.Everything);
        schedule.Fixed.Predict(spawning);
        schedule.Run(0f);
        schedule.RunFixed(0.02f);

        Assert.NotNull(refused);
        Assert.NotEqual(0UL, made);
        Assert.Equal(new Vector3(1f, 2f, 3f), Assert.Single(Copies(world), copy => copy.Entity == made).Position);
    }

    /// <summary>
    /// A server and a player, the server's runner the player's, each running the same predicted systems: one throwing a
    /// ball from the runner, spawned ahead, as the player's input says, and one flying each ball up by its speed.
    /// </summary>
    private sealed class Throwing : IDisposable
    {
        private readonly Schedule _serving;
        private readonly Schedule _playing;
        private readonly ulong _made;
        private readonly ulong _copy;
        private bool _throw;

        public Throwing(ReplicationTests tests)
        {
            Server = tests.Game();
            Player = tests.Game();
            Server.Network.Serve(port: 0);
            Player.Network.Join($"127.0.0.1:{Server.Network.Port}");
            Frames([Server, Player], () => Player.Network.Client.IsConnected);

            PrefabId runner = Server.LoadPrefab(Runner);
            PrefabId serversBall = Server.LoadPrefab(Ball);
            PrefabId playersBall = Player.LoadPrefab(Ball);
            Frames([Server, Player], () => Server.StateOf(runner) == AssetState.Loaded && Server.StateOf(serversBall) == AssetState.Loaded && Player.StateOf(playersBall) == AssetState.Loaded);
            CommandBuffer commands = Server.CreateCommandBuffer();
            _made = commands.Instantiate(runner, Vector3.Zero, Quaternion.Identity);
            commands.AddComponents(Server.CreateArchetype(Server.Component<TestThrow>().Id), [_made]);
            Server.Apply(commands);
            Server.Network.Server.SetOwner(_made, Player.Network.Client.Player);
            Frames([Server, Player], () => Copies(Player) is [{ Mark.Movement: NetMovement.Predicted } copy] && copy.Mark.Owner == Player.Network.Client.Player);
            _copy = Copies(Player)[0].Entity;

            // The throw is the player's input, which its copy reads as the server's does.
            commands = Player.CreateCommandBuffer();
            commands.AddComponents(Player.CreateArchetype(Player.Component<TestThrow>().Id), [_copy]);
            Player.Apply(commands);

            _serving = Playing(Server, serversBall, serving: true);
            _playing = Playing(Player, playersBall, serving: false);
            _playing.Input.Add("Throw", [], context =>
            {
                context.Network.SetInput(new TestThrow { Count = _throw ? 1 : 0 });
                _throw = false;
            });
            _serving.Run(0f);
            _playing.Run(0f);
        }

        public World Server { get; }

        public World Player { get; }

        /// <summary>Whether the server's game throws as its player does; a server that knows better does not.</summary>
        public bool ServerThrows { get; set; } = true;

        /// <summary>Meters along Z the server moves the runner each step by what the player's game cannot know.</summary>
        public float Drift { get; set; }

        /// <summary>The balls the player's game built, in the order it built them.</summary>
        public List<ulong> Made { get; } = [];

        /// <summary>How many times the player's game ran its throw again over a ball it built.</summary>
        public int ThrownAgain { get; private set; }

        /// <summary>How many times the player's game ran its predicted systems again.</summary>
        public int Replays { get; set; }

        /// <summary>Whether the player's ball, flown on, is where the server's was a step of its own before: on the same path.</summary>
        public bool BallsAgree => Balls(Server) is [var served] && Balls(Player) is [var mine]
            && Math.Abs(mine.Position.X - served.Position.X) < 1e-3f && Math.Abs(mine.Position.Z - served.Position.Z) < 1e-3f;

        /// <summary>The player throws a ball in its next step.</summary>
        public void Throw() => _throw = true;

        /// <summary>Every ball in <paramref name="world"/>: what is networked but the runner.</summary>
        public List<(ulong Entity, Networked Mark, Vector3 Position, int? Health)> Balls(World world)
        {
            ulong runner = world == Server ? _made : _copy;
            return [.. Copies(world).Where(copy => copy.Entity != runner)];
        }

        /// <summary><paramref name="count"/> fixed steps of both, a frame each.</summary>
        public void Steps(int count)
        {
            int taken = 0;
            Steps(() => taken++ == count);
        }

        /// <summary>Fixed steps of both, a frame each, until <paramref name="done"/> says so; twenty seconds at most.</summary>
        public void Steps(Func<bool> done)
        {
            var clock = Stopwatch.StartNew();
            while (!done())
            {
                foreach ((World world, Schedule schedule) in (ReadOnlySpan<(World, Schedule)>)[(Server, _serving), (Player, _playing)])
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
        }

        public void Dispose()
        {
            _serving.Dispose();
            _playing.Dispose();
        }

        /// <summary>
        /// A schedule throwing a ball of <paramref name="ball"/> from each runner whose input says so, at two meters a
        /// second up, and flying each ball, both predicted; on the <paramref name="serving"/> side, the runner drifting.
        /// </summary>
        private Schedule Playing(World world, PrefabId ball, bool serving)
        {
            var schedule = new Schedule(world);
            Archetype flying = world.CreateArchetype(world.Component<TestSpeed>().Id);
            SystemId fly = schedule.Fixed.Add("Fly", [world.Component<TestSpeed>().Read(), world.Transform().Write()], context =>
            {
                if (context.Network.IsReplaying)
                {
                    Replays++;
                }

                foreach (Chunk chunk in context.Chunks)
                {
                    ReadOnlySpan<TestSpeed> speeds = chunk.GetReadOnlySpan<TestSpeed>(0);
                    Span<Transform> placed = chunk.GetSpan<Transform>(1);
                    for (int at = 0; at < speeds.Length; at++)
                    {
                        placed[at].Translation += new Vector3(0f, speeds[at].X * context.DeltaTime, 0f);
                    }
                }
            });
            SystemId throws = schedule.Fixed.Add("Throw", [world.Component<TestThrow>().Read(), world.Networked().Read(), world.Transform().Read()], context =>
            {
                if (serving && !ServerThrows)
                {
                    return;
                }

                foreach (Chunk chunk in context.Chunks)
                {
                    ReadOnlySpan<TestThrow> asked = chunk.GetReadOnlySpan<TestThrow>(0);
                    ReadOnlySpan<Networked> marks = chunk.GetReadOnlySpan<Networked>(1);
                    ReadOnlySpan<Transform> placed = chunk.GetReadOnlySpan<Transform>(2);
                    for (int at = 0; at < asked.Length; at++)
                    {
                        if (asked[at].Count == 0)
                        {
                            continue;
                        }

                        ulong thrown = context.Network.Spawn(ball, placed[at].Translation, Quaternion.Identity, marks[at].Owner);
                        Assert.NotEqual(0UL, thrown);
                        context.Commands.AddComponents(flying, [thrown]).GetSpan<TestSpeed>(0)[0] = new TestSpeed { X = 2f };
                        if (serving)
                        {
                            continue;
                        }

                        if (context.Network.IsReplaying)
                        {
                            ThrownAgain++;
                        }
                        else
                        {
                            Made.Add(thrown);
                        }
                    }
                }
            }, structural: StructuralAccess.Using(flying).AndInstantiate);
            schedule.Fixed.Predict(fly);
            schedule.Fixed.Predict(throws);
            if (serving)
            {
                schedule.Fixed.Add("Drift", [world.Component<TestThrow>().Read(), world.Transform().Write()], context =>
                {
                    foreach (Chunk chunk in context.Chunks)
                    {
                        chunk.GetSpan<Transform>(1)[0].Translation += new Vector3(0f, 0f, Drift);
                    }
                });
            }

            return schedule;
        }
    }

    /// <summary>
    /// A server knows where its player's screen showed a target the server slides along, as the player fired: where the
    /// player's copy of it was drawn then, behind where it is; the player's own gun, which never moved, is not answered.
    /// </summary>
    [Fact]
    public void AServerKnowsWhereItsPlayerSawATarget()
    {
        World server = Game();
        World player = Game();
        server.Network.Serve(port: 0);
        player.Network.Join($"127.0.0.1:{server.Network.Port}");
        Frames([server, player], () => player.Network.Client.IsConnected);
        NetPlayer shooter = player.Network.Client.Player;

        PrefabId ship = server.LoadPrefab(Ship);
        Frames([server], () => server.StateOf(ship) == AssetState.Loaded);
        CommandBuffer commands = server.CreateCommandBuffer();
        ulong target = commands.Instantiate(ship, Vector3.Zero, Quaternion.Identity);
        commands.AddComponents(server.CreateArchetype(server.Component<TestHull>().Id), [target]);
        ulong gun = commands.Instantiate(ship, new Vector3(0f, 5f, 0f), Quaternion.Identity);
        commands.AddComponents(server.CreateArchetype(server.Component<TestShot>().Id), [gun]);
        server.Apply(commands);
        server.Network.Server.SetOwner(gun, shooter);
        Frames([server, player], () => Copies(player).Count == 2 && Copies(player).Any(copy => copy.Mark.Owner == shooter));

        // The target goes a meter a step; each step the server reads the shot and asks where the shooter saw what moved.
        using var serving = new Schedule(server);
        float now = 0f;
        serving.Fixed.Add("Slide", [server.Component<TestHull>().Read(), server.Transform().Write()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                foreach (ref Transform placed in chunk.GetSpan<Transform>(1))
                {
                    placed.Translation += Vector3.UnitX;
                    now = placed.Translation.X;
                }
            }
        });
        var shots = new List<(float Saw, NetSeen[] Seen, float Now)>();
        serving.Fixed.Add("Check", [server.Component<TestShot>().Read()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                float saw = chunk.GetReadOnlySpan<TestShot>(0)[0].SawX;
                if (saw > 0f)
                {
                    shots.Add((saw, context.Network.Server.SeenBy(shooter).ToArray(), now));
                }
            }
        });
        using var playing = new Schedule(player);
        playing.Input.Add("Fire", [player.Component<TestHull>().Read(), player.Transform().Read()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                context.Network.SetInput(new TestShot { SawX = chunk.GetReadOnlySpan<Transform>(1)[0].Translation.X });
            }
        });
        serving.Run(0f);
        playing.Run(0f);

        // Steps as long as the network's own, so a tenth of a second behind is the six steps a game's is.
        const float step = 1f / 60f;
        var clock = Stopwatch.StartNew();
        for (int taken = 0; shots.Count < 90; taken++)
        {
            foreach ((World world, Schedule schedule) in (ReadOnlySpan<(World, Schedule)>)[(server, serving), (player, playing)])
            {
                world.Network.BeginFrame();
                schedule.RunFixed(step);
                world.Network.EndFrame();
                world.RunBevyFrame();
                world.Tick();
            }

            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "it never came");
            Thread.Sleep(TimeSpan.FromSeconds(Math.Max(0.0, ((taken + 1) * step) - clock.Elapsed.TotalSeconds)));
        }

        foreach ((float saw, NetSeen[] seen, float then) in shots[^30..])
        {
            NetSeen where = Assert.Single(seen);
            Assert.Equal(target, where.Entity);
            Assert.InRange(then - saw, 4f, 40f);
            Assert.Equal(saw, where.Position.X, 0.01f);
            Assert.Equal(0f, where.Position.Y, 1e-4f);
        }

        Assert.True(player.Network.Server.SeenBy(shooter).IsEmpty, "a player is no server");
    }

    private static Vector3 PlaceOf(World world, ulong entity) => Assert.Single(Copies(world), copy => copy.Entity == entity).Position;

    /// <summary>How far back a server checks is 0 to 2 seconds, kept as set.</summary>
    [Fact]
    public void HowFarBackAServerChecksIsZeroToTwoSeconds()
    {
        World world = Game();
        Assert.Equal(0.6f, world.Network.LongestRewind);
        world.Network.LongestRewind = 1.5f;
        Assert.Equal(1.5f, world.Network.LongestRewind);
        world.Network.LongestRewind = 0f;
        Assert.Equal(0f, world.Network.LongestRewind);
        foreach (float wrong in (float[])[-0.1f, 2.1f, float.NaN, float.PositiveInfinity])
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => world.Network.LongestRewind = wrong);
        }

        Assert.Equal(0f, world.Network.LongestRewind);
        Assert.Equal(40, Unsafe.SizeOf<NetSeen>());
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
