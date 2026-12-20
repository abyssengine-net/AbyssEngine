using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Physics2D.Tests;

/// <summary>A player's stride for one step: how fast its character goes along X, in meters a second.</summary>
[AbyssComponent]
[NetInput]
public partial struct TestStride
{
    /// <summary>Meters a second along X.</summary>
    public float X;
}

/// <summary>A player's sight for one step: where along X its screen showed a crate, and how it showed a bar turned.</summary>
[AbyssComponent]
[NetInput]
public partial struct TestSight
{
    /// <summary>The crate's X, in meters; zero before the player saw it.</summary>
    public float CrateX;

    /// <summary>The bar's angle, in radians anticlockwise.</summary>
    public float BarAngle;
}

/// <summary>
/// Physics 2D in a networked game: a server and a player in this process, over this machine's own network, each with
/// Physics 2D and ground of its own in the same place; a character the player predicts, walked by its stride, and a
/// crate the server alone moves.
/// </summary>
public sealed class NetworkedTests : IDisposable
{
    private const float Step = 1f / 50f;

    /// <summary>A character its owner's game predicts.</summary>
    private const string Runner = "prefabs/runner.prefab";

    /// <summary>A body the server moves.</summary>
    private const string Crate = "prefabs/crate.prefab";

    /// <summary>A bar four meters long the server turns.</summary>
    private const string Bar = "prefabs/bar.prefab";

    /// <summary>What a player aims with: no body, its sight its input.</summary>
    private const string Gun = "prefabs/gun.prefab";

    /// <summary>The engine's own around a frame's systems, which a frame loop calls and a test of a package's has no other way to.</summary>
    private static readonly MethodInfo BeginFrame = typeof(GameNetwork).GetMethod("BeginFrame", BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <inheritdoc cref="BeginFrame"/>
    private static readonly MethodInfo EndFrame = typeof(GameNetwork).GetMethod("EndFrame", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-physics2d-net-{Guid.NewGuid():N}");
    private readonly World _server;
    private readonly World _player;
    private readonly Schedule _serving;
    private readonly Schedule _playing;

    public NetworkedTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "prefabs"));
        SceneComponent placed = new() { Name = "Transform", Fields = [new SceneField("rotation.w", [1]), new SceneField("scale.x", [1]), new SceneField("scale.y", [1]), new SceneField("scale.z", [1])] };
        var runner = new SceneDocument();
        runner.Entities.Add(new SceneEntity
        {
            Id = 1,
            Name = "Runner",
            Components =
            [
                new SceneComponent { Name = "Networked", Fields = [new SceneField("movement", [], "\"Predicted\"")] },
                placed,
                new SceneComponent { Name = nameof(Rigidbody2D) },
                new SceneComponent { Name = nameof(CapsuleCollider2D) },
                new SceneComponent { Name = nameof(CharacterController2D) },
                new SceneComponent { Name = nameof(TestStride) },
            ],
        });
        File.WriteAllText(Path.Combine(_root, Runner), SceneJson.ToJson(runner));
        var crate = new SceneDocument();
        crate.Entities.Add(new SceneEntity
        {
            Id = 1,
            Name = "Crate",
            Components =
            [
                new SceneComponent { Name = "Networked" },
                placed,
                new SceneComponent { Name = nameof(Rigidbody2D) },
                new SceneComponent { Name = nameof(BoxCollider2D) },
            ],
        });
        File.WriteAllText(Path.Combine(_root, Crate), SceneJson.ToJson(crate));
        crate.Entities[0].Components[3] = new SceneComponent { Name = nameof(BoxCollider2D), Fields = [new SceneField("Size.X", [4]), new SceneField("Size.Y", [0.2])] };
        File.WriteAllText(Path.Combine(_root, Bar), SceneJson.ToJson(crate));
        var gun = new SceneDocument();
        gun.Entities.Add(new SceneEntity { Id = 1, Name = "Gun", Components = [new SceneComponent { Name = "Networked" }, placed, new SceneComponent { Name = nameof(TestSight) }] });
        File.WriteAllText(Path.Combine(_root, Gun), SceneJson.ToJson(gun));

        (_server, _serving) = Game();
        (_player, _playing) = Game();
        _playing.Input.Add("Stride", [], context => context.Network.SetInput(new TestStride { X = Stride }));
        _server.Network.Serve(port: 0);
        _player.Network.Join($"127.0.0.1:{_server.Network.Port}");
        Frames(() => _player.Network.Client.IsConnected);
    }

    /// <summary>How fast the player strides, meters a second along X.</summary>
    private float Stride { get; set; }

    /// <summary>How many times the player's game ran its predicted systems again.</summary>
    private int Replays { get; set; }

    /// <summary>How many times each game ran its predicted systems as a step was first taken.</summary>
    private Dictionary<World, int> FirstRuns { get; } = [];

    /// <summary>A crate of each game's own, far off, which its predicted system pushes once a step.</summary>
    private Dictionary<World, ulong> FarCrates { get; } = [];

    /// <summary>What the server's fixed system over each sight does, after Physics 2D's step.</summary>
    private Action<SystemContext>? Sighted { get; set; }

    public void Dispose()
    {
        _serving.Dispose();
        _playing.Dispose();
        _server.Dispose();
        _player.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A character its player predicts walks there at once by the player's stride, ahead of the server, which walks it
    /// a little later by the same stride; on level ground the two agree step for step, so nothing is put right, and
    /// both end in one place.
    /// </summary>
    [Fact]
    public void APredictedCharacterWalksAtOnceAndEndsWhereTheServerHasIt()
    {
        (ulong made, ulong copy) = Runners();
        Stride = 2f;
        float ahead = 0f;
        Frames(() =>
        {
            ahead = Math.Max(ahead, X(_player, copy) - X(_server, made));
            return X(_server, made) >= 1f;
        });
        Assert.True(ahead > 0.05f, $"the player's character walked ahead of the server's, by {ahead} m at most");

        Replays = 0;
        float from = X(_server, made);
        Frames(() => X(_server, made) >= from + 1f);
        Assert.Equal(0, Replays);
        Assert.True(Controller(_player, copy).IsGrounded);

        Stride = 0f;
        Frames(() => Agree(made, copy) && Body(_server, made).LinearVelocity.X == 0f);
        Assert.Equal(X(_server, made), X(_player, copy), 3);
    }

    /// <summary>
    /// A character its player's game puts somewhere the server does not is put back where the server has it: the
    /// server's place and velocity written into it, and the steps since walked again; what the steps since asked of
    /// the world, as they were walked again, not asked again.
    /// </summary>
    [Fact]
    public void ACharacterPutWhereTheServerDoesNotHaveItIsPutBack()
    {
        (ulong made, ulong copy) = Runners();
        FarCrates[_server] = Spawn(_server, new Vector2(40f, 20f), BodyType2D.Dynamic);
        FarCrates[_player] = Spawn(_player, new Vector2(40f, 20f), BodyType2D.Dynamic);
        int firstRuns = FirstRuns[_player];
        Assert.Equal(FirstRuns[_server], firstRuns);
        Stride = 1f;
        Frames(() => X(_server, made) >= 0.5f);
        Replays = 0;

        Transform put = _player.ReadTransform(copy)!.Value;
        put.TranslationX += 3f;
        _player.WriteTransform(copy, put);
        Frames(() => Replays > 0 && Math.Abs(X(_player, copy) - X(_server, made)) < 0.5f);
        Assert.True(_player.Network.Client.Stats.CorrectionsPerSecond > 0, "the player's stats count it");

        // Walked again from where the server had it, it walks on as the server does: put right once.
        int count = 0;
        Frames(() => ++count == 10);
        Replays = 0;
        count = 0;
        Frames(() => ++count == 30);
        Assert.Equal(0, Replays);

        // Walking, the player's is ahead of the server's; standing, the two are in one place.
        Stride = 0f;
        Frames(() => Agree(made, copy) && Body(_server, made).LinearVelocity.X == 0f);
        Assert.True(Controller(_player, copy).IsGrounded);

        // Each game asked an impulse of a crate of its own once a step it took, and the player none as it walked
        // steps again: both crates as fast, as each took as many.
        Assert.True(FirstRuns[_player] > firstRuns);
        Assert.Equal(FirstRuns[_server], FirstRuns[_player]);
        Assert.Equal(Body(_server, FarCrates[_server]).LinearVelocity.X, Body(_player, FarCrates[_player]).LinearVelocity.X);
    }

    /// <summary>
    /// A body the server alone moves is where the server has it on the player, never moved by the player's own physics
    /// in between: a Dynamic body the server holds in the air does not fall there, and goes where the server moves it.
    /// </summary>
    [Fact]
    public void ABodyTheServerMovesIsWhereTheServerHasItOnThePlayer()
    {
        PrefabId crate = _server.LoadPrefab(Crate);
        Frames(() => _server.StateOf(crate) == AssetState.Loaded);
        CommandBuffer commands = _server.CreateCommandBuffer();
        ulong made = commands.Instantiate(crate, new Vector3(5f, 3f, 0f), Quaternion.Identity);
        _server.Apply(commands);
        Rigidbody2D held = Body(_server, made);
        held.Type = BodyType2D.Kinematic;
        Put(_server, made, held);
        Frames(() => Copy(_player, character: false) is { } copied && _player.ReadTransform(copied)!.Value.TranslationY == 3f);
        ulong copy = Copy(_player, character: false)!.Value;

        float lowest = float.MaxValue;
        int count = 0;
        Frames(() =>
        {
            lowest = MathF.Min(lowest, _player.ReadTransform(copy)!.Value.TranslationY);
            return ++count == 60;
        });
        Assert.Equal(3f, lowest);

        Transform moved = _server.ReadTransform(made)!.Value;
        moved.TranslationX = 6f;
        _server.WriteTransform(made, moved);
        Frames(() => _player.ReadTransform(copy)!.Value.TranslationX == 6f);
        Assert.Equal(3f, _player.ReadTransform(copy)!.Value.TranslationY);
    }

    /// <summary>
    /// A server checks a player's shot where the player's screen showed what the server moves, well behind where it is:
    /// a crate that slides, found there by a ray, a circle and a point, which the same ray asked of the world as it is
    /// misses; and a bar that turns, met by a ray down at its end as the player saw it turned.
    /// </summary>
    [Fact]
    public void AShotHitsWhereItsPlayerSawWhatTheServerMoves()
    {
        ulong crate = Made(Crate, new Vector3(-20f, 3f, 0f));
        Put(_server, crate, Body(_server, crate) with { Type = BodyType2D.Kinematic });
        ulong bar = Made(Bar, new Vector3(10f, 3f, 0f));
        Put(_server, bar, Body(_server, bar) with { Type = BodyType2D.Kinematic });
        ulong gun = Made(Gun, new Vector3(0f, 8f, 0f));
        NetPlayer shooter = _player.Network.Client.Player;
        _server.Network.Server.SetOwner(gun, shooter);
        Frames(() => Bodies(_player).Count == 2);
        ulong crateCopy = Bodies(_player).Single(copy => Read<BoxCollider2D>(_player, copy).Size.X == 1f);
        ulong barCopy = Bodies(_player).Single(copy => Read<BoxCollider2D>(_player, copy).Size.X == 4f);

        _playing.Input.Add("Aim", [_player.Component<Rigidbody2D>().Read(), _player.Transform().Read()], context =>
        {
            var sight = new TestSight();
            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<ulong> entities = chunk.Entities;
                ReadOnlySpan<Transform> placed = chunk.GetReadOnlySpan<Transform>(1);
                for (int at = 0; at < entities.Length; at++)
                {
                    if (entities[at] == crateCopy)
                    {
                        sight.CrateX = placed[at].TranslationX;
                    }
                    else if (entities[at] == barCopy)
                    {
                        sight.BarAngle = 2f * MathF.Atan2(placed[at].RotationZ, placed[at].RotationW);
                    }
                }
            }

            context.Network.SetInput(sight);
        });

        // A ray down a meter and a half along the bar from its middle meets its top this high, turned this far.
        static float Top(float angle) => 3f + (1.5f * MathF.Tan(angle)) + (0.1f / MathF.Cos(angle));
        Physics2D physics = _server.Services.Get<Physics2D>();
        var shots = new List<(ulong? Crate, ulong? CrateNow, ulong? Circle, ulong[] Point, float Behind, float Saw, RaycastHit2D? Bar, RaycastHit2D? BarNow)>();
        Sighted = context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                TestSight sight = chunk.GetReadOnlySpan<TestSight>(0)[0];
                if (sight.CrateX == 0f)
                {
                    continue;
                }

                SeenPhysics2D seen = physics.AsSeenBy(shooter);
                Vector2 overCrate = new(sight.CrateX, 6f);
                Vector2 overEnd = new(11.5f, 8f);
                shots.Add((
                    seen.Raycast(overCrate, -Vector2.UnitY, 10f)?.Entity,
                    physics.Raycast(overCrate, -Vector2.UnitY, 10f)?.Entity,
                    seen.CircleCast(overCrate, 0.1f, -Vector2.UnitY, 10f)?.Entity,
                    seen.OverlapPoint(new Vector2(sight.CrateX, 3f)),
                    X(_server, crate) - sight.CrateX,
                    sight.BarAngle,
                    seen.Raycast(overEnd, -Vector2.UnitY, 10f),
                    physics.Raycast(overEnd, -Vector2.UnitY, 10f)));
            }
        };

        // The crate goes ten meters a second, so a tenth of a second behind is a meter, more than it is wide; the bar
        // turns thirty degrees a second, its end a tenth of a meter in a tenth of a second.
        const float Speed = 10f;
        Put(_server, crate, Body(_server, crate) with { LinearVelocity = new Vector2(Speed, 0f) });
        Put(_server, bar, Body(_server, bar) with { AngularVelocity = 30f });
        int taken = 0;
        RealTimeFrames(() => ++taken == 80 || shots.Count >= 40);
        Assert.True(shots.Count >= 20, $"the player fired {shots.Count} times");

        // The player's screen is about a sixth of a second behind the server, a meter and a half, but the engine shows
        // copies by the wall clock: a frame run late on a busy machine leaves fewer of the server's steps in that time, so
        // the shots soon after saw the crate closer. A shot further behind than half the crate and the circle is one the
        // world as it is misses; most are.
        const float Clear = 0.6f;
        var last = shots[^20..];
        int clear = last.Count(shot => shot.Behind > Clear);
        Assert.True(clear >= last.Count / 2, $"{clear} of the last {last.Count} shots saw the crate more than {Clear} m behind: {string.Join(", ", last.Select(shot => shot.Behind))}");
        foreach (var shot in last)
        {
            Assert.InRange(shot.Behind, 0f, _server.Network.LongestRewind * Speed);
            Assert.Equal(crate, shot.Crate);
            Assert.Equal(crate, shot.Circle);
            Assert.Contains(crate, shot.Point);
            Assert.Equal(bar, shot.Bar?.Entity);
            Assert.Equal(Top(shot.Saw), shot.Bar!.Value.Point.Y, 0.01f);
            if (shot.Behind > Clear)
            {
                Assert.NotEqual(crate, shot.CrateNow);
                Assert.True(Math.Abs(shot.BarNow!.Value.Point.Y - Top(shot.Saw)) > 0.03f, $"the bar as it is was met at {shot.BarNow.Value.Point.Y}, as seen {Top(shot.Saw)}");
            }
        }
    }

    /// <summary>The server's instance of <paramref name="prefab"/>, made <paramref name="at"/>.</summary>
    private ulong Made(string prefab, Vector3 at)
    {
        PrefabId loaded = _server.LoadPrefab(prefab);
        Frames(() => _server.StateOf(loaded) == AssetState.Loaded);
        CommandBuffer commands = _server.CreateCommandBuffer();
        ulong made = commands.Instantiate(loaded, at, Quaternion.Identity);
        _server.Apply(commands);
        return made;
    }

    /// <summary>The networked entities with a body in <paramref name="world"/>.</summary>
    private static List<ulong> Bodies(World world)
    {
        var found = new List<ulong>();
        using Query query = world.CreateQuery(world.Networked().Read(), world.Component<Rigidbody2D>().Read());
        using var chunks = query.Resolve();
        foreach (var chunk in chunks)
        {
            found.AddRange(chunk.Entities.ToArray());
        }

        return found;
    }

    /// <summary>
    /// Frames of both games, a fixed step each, a step's time apart, until <paramref name="done"/> says so: what a
    /// player's screen is behind its server by is the time a game's is.
    /// </summary>
    private void RealTimeFrames(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        for (int taken = 1; !done(); taken++)
        {
            foreach ((World world, Schedule schedule) in (ReadOnlySpan<(World, Schedule)>)[(_server, _serving), (_player, _playing)])
            {
                BeginFrame.Invoke(world.Network, null);
                schedule.RunFixed(Step);
                EndFrame.Invoke(world.Network, null);
                world.RunBevyFrame();
                world.Tick();
            }

            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "it never came");
            Thread.Sleep(TimeSpan.FromSeconds(Math.Max(0.0, (taken * Step) - clock.Elapsed.TotalSeconds)));
        }
    }

    /// <summary>A server's runner, the player's, and the player's copy of it, both standing on the ground and agreeing.</summary>
    private (ulong Made, ulong Copy) Runners()
    {
        PrefabId runner = _server.LoadPrefab(Runner);
        Frames(() => _server.StateOf(runner) == AssetState.Loaded);
        CommandBuffer commands = _server.CreateCommandBuffer();
        ulong made = commands.Instantiate(runner, new Vector3(0f, 1f, 0f), Quaternion.Identity);
        _server.Apply(commands);
        _server.Network.Server.SetOwner(made, _player.Network.Client.Player);
        Frames(() => Copy(_player, character: true) is not null);
        ulong copy = Copy(_player, character: true)!.Value;
        Frames(() => Controller(_server, made).IsGrounded && Controller(_player, copy).IsGrounded && Agree(made, copy));
        return (made, copy);
    }

    /// <summary>Whether the player's runner is where the server's is, give or take a millimeter.</summary>
    private bool Agree(ulong made, ulong copy)
    {
        Transform servers = _server.ReadTransform(made)!.Value;
        Transform mine = _player.ReadTransform(copy)!.Value;
        return Math.Abs(servers.TranslationX - mine.TranslationX) < 1e-3f && Math.Abs(servers.TranslationY - mine.TranslationY) < 1e-3f;
    }

    /// <summary>A game: a world playing with Physics 2D, ground in it, and a predicted system walking each runner by its stride.</summary>
    private (World World, Schedule Schedule) Game()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        world.Application.Start(new PlayerSettings(), "Physics 2D Network Tests", inEditor: false);
        world.Transform();
        world.GlobalTransform();
        Physics2DSettings.Register(world);
        PhysicsMaterial2D.Register(world);
        Rigidbody2D.Register(world);
        BoxCollider2D.Register(world);
        CircleCollider2D.Register(world);
        CapsuleCollider2D.Register(world);
        PolygonCollider2D.Register(world);
        EdgeCollider2D.Register(world);
        TilemapCollider2D.Register(world);
        CharacterController2D.Register(world);
        HingeJoint2D.Register(world);
        SliderJoint2D.Register(world);
        WheelJoint2D.Register(world);
        DistanceJoint2D.Register(world);
        SpringJoint2D.Register(world);
        FixedJoint2D.Register(world);
        PlatformEffector2D.Register(world);
        TestStride.Register(world);
        TestSight.Register(world);
        world.SceneLoader.Database = AssetDatabase.Open(_root);
        world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);

        var schedule = new Schedule(world);
        schedule.AddPlugin(new Physics2DPlugin());
        Spawn(world, Vector2.Zero, BodyType2D.Static, new Vector2(80f, 0.2f));
        Physics2D physics = world.Services.Get<Physics2D>();
        FirstRuns[world] = 0;
        SystemId walk = schedule.Fixed.Add("Walk", [world.Component<TestStride>().Read(), world.Component<Rigidbody2D>().Write()], context =>
        {
            if (context.Network.IsReplaying)
            {
                Replays++;
            }
            else
            {
                FirstRuns[world]++;
            }

            // A crate of this game's own, far off, pushed once a step: what a step run again does not push again.
            if (FarCrates.TryGetValue(world, out ulong far))
            {
                physics.AddImpulse(far, new Vector2(0.01f, 0f));
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<TestStride> strides = chunk.GetReadOnlySpan<TestStride>(0);
                Span<Rigidbody2D> bodies = chunk.GetSpan<Rigidbody2D>(1);
                for (int at = 0; at < strides.Length; at++)
                {
                    bodies[at].LinearVelocity.X = strides[at].X;
                }
            }
        });
        schedule.Fixed.Predict(walk);
        schedule.Fixed.Add("Sight", [world.Component<TestSight>().Read()], context =>
        {
            if (world == _server)
            {
                Sighted?.Invoke(context);
            }
        });
        schedule.Run(0f);
        return (world, schedule);
    }

    /// <summary>Frames of both games, a fixed step each, until <paramref name="done"/> says so; twenty seconds at most.</summary>
    private void Frames(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            foreach ((World world, Schedule schedule) in (ReadOnlySpan<(World, Schedule)>)[(_server, _serving), (_player, _playing)])
            {
                world.SceneLoader.Step();
                BeginFrame.Invoke(world.Network, null);
                schedule.RunFixed(Step);
                EndFrame.Invoke(world.Network, null);
                world.RunBevyFrame();
                world.Tick();
            }

            // A second alone; every test project at once on one machine has taken more than five.
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "it never came");
            Thread.Sleep(2);
        }
    }

    /// <summary>The player's copy of the server's runner, a <paramref name="character"/>, or of its crate.</summary>
    private static ulong? Copy(World world, bool character)
    {
        using Query query = world.CreateQuery(world.Networked().Read());
        using var chunks = query.Resolve();
        foreach (var chunk in chunks)
        {
            foreach (ulong entity in chunk.Entities)
            {
                if (world.ComponentsOf(entity).Contains(world.Component<CharacterController2D>().Id) == character)
                {
                    return entity;
                }
            }
        }

        return null;
    }

    /// <summary>A body in <paramref name="world"/> of its own, with a box, <paramref name="size"/> across or a crate's.</summary>
    private static ulong Spawn(World world, Vector2 at, BodyType2D type, Vector2? size = null)
    {
        ComponentType<BoxCollider2D> box = world.Component<BoxCollider2D>();
        ComponentType<Rigidbody2D> rigidbody = world.Component<Rigidbody2D>();
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = type == BodyType2D.Static
            ? commands.Spawn(world.CreateArchetype([world.Transform().Id, box.Id]), 1)
            : commands.Spawn(world.CreateArchetype([world.Transform().Id, box.Id, rigidbody.Id]), 1);
        Transform placed = Transform.Identity;
        placed.TranslationX = at.X;
        placed.TranslationY = at.Y;
        batch.GetSpan<Transform>(0)[0] = placed;
        batch.GetSpan<BoxCollider2D>(1)[0] = new BoxCollider2D { Size = size ?? new Vector2(0.5f, 0.5f) };
        if (type != BodyType2D.Static)
        {
            batch.GetSpan<Rigidbody2D>(2)[0] = new Rigidbody2D { Type = type, GravityScale = 0f };
        }

        ulong entity = batch.Entities[0];
        world.Apply(commands);
        world.RunBevyFrame();
        return entity;
    }

    private static float X(World world, ulong entity) => world.ReadTransform(entity)!.Value.TranslationX;

    private static CharacterController2D Controller(World world, ulong entity) => Read<CharacterController2D>(world, entity);

    private static Rigidbody2D Body(World world, ulong entity) => Read<Rigidbody2D>(world, entity);

    private static void Put(World world, ulong entity, Rigidbody2D body) =>
        world.WriteComponent(entity, world.Component<Rigidbody2D>().Id, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<Rigidbody2D>(in body)));

    private static T Read<T>(World world, ulong entity)
        where T : unmanaged
    {
        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<T>()];
        world.ReadComponent(entity, world.Component<T>().Id, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }
}
