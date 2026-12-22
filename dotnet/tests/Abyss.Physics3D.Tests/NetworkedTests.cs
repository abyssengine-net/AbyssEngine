using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Physics3D.Tests;

/// <summary>A player's stride for one step: how fast its character goes along X, in meters a second.</summary>
[AbyssComponent]
[NetInput]
public partial struct TestStride
{
    /// <summary>Meters a second along X.</summary>
    public float X;
}

/// <summary>A player's sight for one step: where along X its screen showed a crate and a guard as it fired.</summary>
[AbyssComponent]
[NetInput]
public partial struct TestSight
{
    /// <summary>The crate's X, in meters; zero before the player saw it.</summary>
    public float CrateX;

    /// <summary>The guard's X, in meters.</summary>
    public float GuardX;
}

/// <summary>
/// Physics 3D in a networked game: a server and a player in this process, over this machine's own network, each with
/// Physics 3D and ground of its own in the same place; a character the player predicts, walked by its stride, a
/// character and a crate the server alone moves.
/// </summary>
public sealed class NetworkedTests : IDisposable
{
    private const float Step = 1f / 50f;

    /// <summary>A character its owner's game predicts.</summary>
    private const string Runner = "prefabs/runner.prefab";

    /// <summary>A character the server moves.</summary>
    private const string Guard = "prefabs/guard.prefab";

    /// <summary>A body the server moves.</summary>
    private const string Crate = "prefabs/crate.prefab";

    /// <summary>What a player aims with: no body, its sight its input.</summary>
    private const string Gun = "prefabs/gun.prefab";

    /// <summary>The engine's own around a frame's systems, which a frame loop calls and a test of a package's has no other way to.</summary>
    private static readonly MethodInfo BeginFrame = typeof(GameNetwork).GetMethod("BeginFrame", BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <inheritdoc cref="BeginFrame"/>
    private static readonly MethodInfo EndFrame = typeof(GameNetwork).GetMethod("EndFrame", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-physics3d-net-{Guid.NewGuid():N}");
    private readonly World _server;
    private readonly World _player;
    private readonly Schedule _serving;
    private readonly Schedule _playing;

    public NetworkedTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "prefabs"));
        SceneComponent placed = new() { Name = "Transform", Fields = [new SceneField("rotation.w", [1]), new SceneField("scale.x", [1]), new SceneField("scale.y", [1]), new SceneField("scale.z", [1])] };
        Prefab(Runner, new SceneComponent { Name = "Networked", Fields = [new SceneField("movement", [], "\"Predicted\"")] }, placed, new SceneComponent { Name = nameof(Rigidbody3D) }, new SceneComponent { Name = nameof(CapsuleCollider3D) }, new SceneComponent { Name = nameof(CharacterController3D) }, new SceneComponent { Name = nameof(TestStride) });
        Prefab(Guard, new SceneComponent { Name = "Networked" }, placed, new SceneComponent { Name = nameof(Rigidbody3D) }, new SceneComponent { Name = nameof(CapsuleCollider3D) }, new SceneComponent { Name = nameof(CharacterController3D) });
        Prefab(Crate, new SceneComponent { Name = "Networked" }, placed, new SceneComponent { Name = nameof(Rigidbody3D) }, new SceneComponent { Name = nameof(BoxCollider3D) });
        Prefab(Gun, new SceneComponent { Name = "Networked" }, placed, new SceneComponent { Name = nameof(TestSight) });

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

    /// <summary>Each game's character that takes root motion, as an animator would give it, before each step.</summary>
    private Dictionary<World, ulong> Rooted { get; } = [];

    /// <summary>What the server's fixed system over each sight does, after Physics 3D's step.</summary>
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
    /// server's place and velocity written into it, and the steps since walked again, by the root motion each took;
    /// what the steps since asked of the world, as they were walked again, not asked again.
    /// </summary>
    [Fact]
    public void ACharacterPutWhereTheServerDoesNotHaveItIsPutBack()
    {
        (ulong made, ulong copy) = Runners();
        FarCrates[_server] = Spawn(_server, new Vector3(40f, 20f, 0f), BodyType3D.Dynamic);
        FarCrates[_player] = Spawn(_player, new Vector3(40f, 20f, 0f), BodyType3D.Dynamic);
        Rooted[_server] = made;
        Rooted[_player] = copy;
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

        // Walked again from where the server had it, by the root motion each step took, it walks on as the server
        // does: put right once.
        int count = 0;
        Frames(() => ++count == 10);
        Replays = 0;
        count = 0;
        Frames(() => ++count == 30);
        Assert.Equal(0, Replays);

        // Walking, the player's is ahead of the server's; standing, the two are in one place.
        Stride = 0f;
        Rooted.Clear();
        Frames(() => Agree(made, copy) && Body(_server, made).LinearVelocity.X == 0f);
        Assert.True(Controller(_player, copy).IsGrounded);
        Assert.True(Z(_server, made) > 0.5f, $"root motion moved it along Z: {Z(_server, made)}");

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
        ulong made = Made(Crate, new Vector3(5f, 3f, 0f));
        Rigidbody3D held = Body(_server, made);
        held.Type = BodyType3D.Kinematic;
        Put(_server, made, held);
        Frames(() => Copy(_player, Crate) is { } copied && _player.ReadTransform(copied)!.Value.TranslationY == 3f);
        ulong copy = Copy(_player, Crate)!.Value;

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
    /// A character the server alone moves is where the server has it on the player, walking there as the server walks
    /// it, standing on the player's ground as it goes, and found standing there by the player's own physics.
    /// </summary>
    [Fact]
    public void ACharacterTheServerMovesWalksWhereTheServerHasItOnThePlayer()
    {
        ulong made = Made(Guard, new Vector3(0f, 2f, 0f));
        Frames(() => Copy(_player, Guard) is not null);
        ulong copy = Copy(_player, Guard)!.Value;
        Frames(() => Controller(_server, made).IsGrounded && Controller(_player, copy).IsGrounded && Agree(made, copy));
        float standing = Y(_player, copy);

        Put(_server, made, Body(_server, made) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        bool grounded = true;
        float highest = standing;
        float lowest = standing;
        Frames(() =>
        {
            grounded &= Controller(_player, copy).IsGrounded;
            highest = MathF.Max(highest, Y(_player, copy));
            lowest = MathF.Min(lowest, Y(_player, copy));
            return X(_player, copy) >= 2f;
        });
        Assert.True(grounded, "found standing as it walked");
        Assert.InRange(highest - lowest, 0f, 0.01f);

        Put(_server, made, Body(_server, made) with { LinearVelocity = Vector3.Zero });
        Frames(() => Agree(made, copy) && Body(_server, made).LinearVelocity == Vector3.Zero);
        Assert.Equal(X(_server, made), X(_player, copy), 3);
    }

    /// <summary>
    /// A ray on the player through where it has a character the server moves, standing and walking, hits that
    /// character: a shot the player's game shows strikes what it draws there. Over a network as slow as a far player's,
    /// the server sends the character whole again until the player says it has it, and its copy keeps its Rigidbody 3D,
    /// which only a player predicting it is sent, so physics still moves it.
    /// </summary>
    [Fact]
    public void ARayOnThePlayerHitsACharacterTheServerMovesWhereItIs()
    {
        _server.Network.Simulate(0.2f, 0f);
        _player.Network.Simulate(0.2f, 0f);
        ulong made = Made(Guard, new Vector3(0f, 2f, 0f));
        Frames(() => Copy(_player, Guard) is not null);
        ulong copy = Copy(_player, Guard)!.Value;
        Frames(() => Controller(_server, made).IsGrounded && Agree(made, copy));
        Assert.Contains(_player.Component<Rigidbody3D>().Id, _player.ComponentsOf(copy));
        Frames(() => Controller(_player, copy).IsGrounded);
        Physics3D physics = _player.Services.Get<Physics3D>();
        ulong? Across() => physics.Raycast(_player.ReadTransform(copy)!.Value.Translation with { Z = -5f }, Vector3.UnitZ, 10f)?.Entity;
        Assert.Equal(copy, Across());

        Put(_server, made, Body(_server, made) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        int rays = 0;
        int hits = 0;
        Frames(() =>
        {
            rays++;
            hits += Across() == copy ? 1 : 0;
            return X(_player, copy) >= 2f;
        });
        Assert.Equal(rays, hits);
    }

    /// <summary>
    /// A server checks a player's shot where the player's screen showed what the server moves, a crate and a walking
    /// guard well behind where they are: a ray down there hits each, a ball and a point too, as the player saw them;
    /// asked of the world as it is, the same ray misses.
    /// </summary>
    [Fact]
    public void AShotHitsWhereItsPlayerSawWhatTheServerMoves()
    {
        ulong crate = Made(Crate, new Vector3(-20f, 3f, 0f));
        Put(_server, crate, Body(_server, crate) with { Type = BodyType3D.Kinematic });
        ulong guard = Made(Guard, new Vector3(-20f, 2f, 3f));
        ulong gun = Made(Gun, new Vector3(0f, 1f, -10f));
        NetPlayer shooter = _player.Network.Client.Player;
        _server.Network.Server.SetOwner(gun, shooter);
        Frames(() => Copy(_player, Crate) is not null && Copy(_player, Guard) is not null && Controller(_server, guard).IsGrounded);
        ulong crateCopy = Copy(_player, Crate)!.Value;
        ulong guardCopy = Copy(_player, Guard)!.Value;

        _playing.Input.Add("Aim", [_player.Component<Rigidbody3D>().Read(), _player.Transform().Read()], context =>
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
                        sight.CrateX = placed[at].Translation.X;
                    }
                    else if (entities[at] == guardCopy)
                    {
                        sight.GuardX = placed[at].Translation.X;
                    }
                }
            }

            context.Network.SetInput(sight);
        });
        Physics3D physics = _server.Services.Get<Physics3D>();
        var shots = new List<(ulong? Crate, ulong? CrateNow, ulong? Guard, ulong? GuardNow, ulong? Ball, ulong[] Point, float Behind, float GuardBehind)>();
        Sighted = context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                TestSight sight = chunk.GetReadOnlySpan<TestSight>(0)[0];
                if (sight.CrateX == 0f)
                {
                    continue;
                }

                SeenPhysics3D seen = physics.AsSeenBy(shooter);
                Vector3 overCrate = new(sight.CrateX, 6f, 0f);
                Vector3 overGuard = new(sight.GuardX, 6f, 3f);
                shots.Add((
                    seen.Raycast(overCrate, -Vector3.UnitY, 10f)?.Entity,
                    physics.Raycast(overCrate, -Vector3.UnitY, 10f)?.Entity,
                    seen.Raycast(overGuard, -Vector3.UnitY, 10f)?.Entity,
                    physics.Raycast(overGuard, -Vector3.UnitY, 10f)?.Entity,
                    seen.SphereCast(overCrate, 0.1f, -Vector3.UnitY, 10f)?.Entity,
                    seen.OverlapPoint(new Vector3(sight.CrateX, 3f, 0f)),
                    X(_server, crate) - sight.CrateX,
                    X(_server, guard) - sight.GuardX));
            }
        };

        // Both go ten meters a second, so a tenth of a second behind is a meter, more than either is wide.
        const float Speed = 10f;
        Put(_server, crate, Body(_server, crate) with { LinearVelocity = new Vector3(Speed, 0f, 0f) });
        Put(_server, guard, Body(_server, guard) with { LinearVelocity = new Vector3(Speed, 0f, 0f) });
        int taken = 0;
        RealTimeFrames(() => ++taken == 80 || shots.Count >= 40);
        Assert.True(shots.Count >= 20, $"the player fired {shots.Count} times");

        // The player's screen is about a sixth of a second behind the server, a meter and a half, but the engine shows
        // copies by the wall clock: a frame run late on a busy machine leaves fewer of the server's steps in that time, so
        // the shots soon after saw both closer. A shot further behind than half the crate or the guard and the ball is one
        // the world as it is misses; most are.
        const float Clear = 0.6f;
        var last = shots[^20..];
        int clear = last.Count(shot => shot.Behind > Clear);
        Assert.True(clear >= last.Count / 2, $"{clear} of the last {last.Count} shots saw the crate more than {Clear} m behind: {string.Join(", ", last.Select(shot => shot.Behind))}");
        foreach (var shot in last)
        {
            Assert.InRange(shot.Behind, 0f, _server.Network.LongestRewind * Speed);
            Assert.Equal(crate, shot.Crate);
            Assert.Equal(guard, shot.Guard);
            Assert.Equal(crate, shot.Ball);
            Assert.Contains(crate, shot.Point);
            if (shot.Behind > Clear)
            {
                Assert.NotEqual(crate, shot.CrateNow);
            }

            if (shot.GuardBehind > Clear)
            {
                Assert.NotEqual(guard, shot.GuardNow);
            }
        }
    }

    /// <summary>A server's runner, the player's, and the player's copy of it, both standing on the ground and agreeing.</summary>
    private (ulong Made, ulong Copy) Runners()
    {
        ulong made = Made(Runner, new Vector3(0f, 2f, 0f));
        _server.Network.Server.SetOwner(made, _player.Network.Client.Player);
        Frames(() => Copy(_player, Runner) is not null);
        ulong copy = Copy(_player, Runner)!.Value;
        Frames(() => Controller(_server, made).IsGrounded && Controller(_player, copy).IsGrounded && Agree(made, copy));
        return (made, copy);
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

    /// <summary>Whether the player's copy is where the server's entity is, give or take a millimeter.</summary>
    private bool Agree(ulong made, ulong copy)
    {
        Transform servers = _server.ReadTransform(made)!.Value;
        Transform mine = _player.ReadTransform(copy)!.Value;
        return Vector3.Distance(servers.Translation, mine.Translation) < 1e-3f;
    }

    /// <summary>A prefab of one entity with <paramref name="components"/>, written at <paramref name="path"/>.</summary>
    private void Prefab(string path, params SceneComponent[] components)
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity { Id = 1, Name = Path.GetFileNameWithoutExtension(path), Components = [.. components] });
        File.WriteAllText(Path.Combine(_root, path), SceneJson.ToJson(document));
    }

    /// <summary>A game: a world playing with Physics 3D, ground in it, and a predicted system walking each runner by its stride.</summary>
    private (World World, Schedule Schedule) Game()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        world.Application.Start(new PlayerSettings(), "Physics 3D Network Tests", inEditor: false);
        world.Transform();
        world.GlobalTransform();
        Physics3DSettings.Register(world);
        PhysicsMaterial3D.Register(world);
        Rigidbody3D.Register(world);
        BoxCollider3D.Register(world);
        SphereCollider3D.Register(world);
        CapsuleCollider3D.Register(world);
        CylinderCollider3D.Register(world);
        MeshCollider3D.Register(world);
        TerrainCollider3D.Register(world);
        CharacterController3D.Register(world);
        FixedJoint3D.Register(world);
        BallJoint3D.Register(world);
        HingeJoint3D.Register(world);
        SliderJoint3D.Register(world);
        DistanceJoint3D.Register(world);
        SpringJoint3D.Register(world);
        RagdollJoint3D.Register(world);
        TestStride.Register(world);
        TestSight.Register(world);
        world.SceneLoader.Database = AssetDatabase.Open(_root);
        world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);

        var schedule = new Schedule(world);
        schedule.AddPlugin(new Physics3DPlugin());
        Spawn(world, Vector3.Zero, BodyType3D.Static, new Vector3(80f, 0.2f, 80f));
        Physics3D physics = world.Services.Get<Physics3D>();
        FirstRuns[world] = 0;
        SystemId walk = schedule.Fixed.Add("Walk", [world.Component<TestStride>().Read(), world.Component<Rigidbody3D>().Write()], context =>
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
                physics.AddImpulse(far, new Vector3(0.01f, 0f, 0f));
            }

            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlySpan<TestStride> strides = chunk.GetReadOnlySpan<TestStride>(0);
                Span<Rigidbody3D> bodies = chunk.GetSpan<Rigidbody3D>(1);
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

    /// <summary>
    /// Frames of both games, a fixed step each, until <paramref name="done"/> says so; twenty seconds at most. Each
    /// character in <see cref="Rooted"/> takes 2 centimeters of root motion along Z before its game's step.
    /// </summary>
    private void Frames(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            foreach ((World world, Schedule schedule) in (ReadOnlySpan<(World, Schedule)>)[(_server, _serving), (_player, _playing)])
            {
                world.SceneLoader.Step();
                BeginFrame.Invoke(world.Network, null);
                if (Rooted.TryGetValue(world, out ulong rooted))
                {
                    world.Services.Get<Physics3D>().Bodies.Rooted(rooted, new RootMotionStep(new Vector3(0f, 0f, 0.02f), 0f));
                }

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

    /// <summary>The player's copy of the server's instance of <paramref name="prefab"/>, told apart by its components.</summary>
    private static ulong? Copy(World world, string prefab)
    {
        using Query query = world.CreateQuery(world.Networked().Read());
        using var chunks = query.Resolve();
        foreach (var chunk in chunks)
        {
            foreach (ulong entity in chunk.Entities)
            {
                IReadOnlyCollection<ComponentId> has = world.ComponentsOf(entity);
                bool character = has.Contains(world.Component<CharacterController3D>().Id);
                bool strides = has.Contains(world.Component<TestStride>().Id);
                bool body = has.Contains(world.Component<Rigidbody3D>().Id);
                if (prefab switch { Runner => character && strides, Guard => character && !strides, Gun => !body, _ => body && !character })
                {
                    return entity;
                }
            }
        }

        return null;
    }

    /// <summary>A body in <paramref name="world"/> of its own, with a box, <paramref name="size"/> across or a crate's.</summary>
    private static ulong Spawn(World world, Vector3 at, BodyType3D type, Vector3? size = null)
    {
        ComponentType<BoxCollider3D> box = world.Component<BoxCollider3D>();
        ComponentType<Rigidbody3D> rigidbody = world.Component<Rigidbody3D>();
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = type == BodyType3D.Static
            ? commands.Spawn(world.CreateArchetype([world.Transform().Id, box.Id]), 1)
            : commands.Spawn(world.CreateArchetype([world.Transform().Id, box.Id, rigidbody.Id]), 1);
        Transform placed = Transform.Identity;
        placed.Translation = at;
        batch.GetSpan<Transform>(0)[0] = placed;
        batch.GetSpan<BoxCollider3D>(1)[0] = new BoxCollider3D { Size = size ?? new Vector3(0.5f) };
        if (type != BodyType3D.Static)
        {
            batch.GetSpan<Rigidbody3D>(2)[0] = new Rigidbody3D { Type = type, GravityScale = 0f, Mass = 1f };
        }

        ulong entity = batch.Entities[0];
        world.Apply(commands);
        world.RunBevyFrame();
        return entity;
    }

    private static float X(World world, ulong entity) => world.ReadTransform(entity)!.Value.TranslationX;

    private static float Y(World world, ulong entity) => world.ReadTransform(entity)!.Value.TranslationY;

    private static float Z(World world, ulong entity) => world.ReadTransform(entity)!.Value.TranslationZ;

    private static CharacterController3D Controller(World world, ulong entity) => Read<CharacterController3D>(world, entity);

    private static Rigidbody3D Body(World world, ulong entity) => Read<Rigidbody3D>(world, entity);

    private static void Put(World world, ulong entity, Rigidbody3D body) =>
        world.WriteComponent(entity, world.Component<Rigidbody3D>().Id, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<Rigidbody3D>(in body)));

    private static T Read<T>(World world, ulong entity)
        where T : unmanaged
    {
        Span<byte> bytes = stackalloc byte[Marshal.SizeOf<T>()];
        world.ReadComponent(entity, world.Component<T>().Id, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }
}
