using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Particles from C#: an emitter a scene holds, asked to emit, play and stop through
/// <c>world.Particles</c>, and asked how it is; what cannot be asked refused.
/// </summary>
public sealed class ParticlesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-particles-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ParticlesTests() => Directory.CreateDirectory(_root);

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

    /// <summary>
    /// A fountain a scene holds, which does not play on awake, has none out until it is asked to
    /// emit five; played, it sends out more and says it is playing; stopped and cleared, it has none
    /// and is not.
    /// </summary>
    [Fact]
    public void AnEmitterEmitsPlaysAndStopsAsItIsAsked()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Fountain", "transform": {}, "components": { "ParticleEmitter": { "play_on_awake": false, "rate_over_time": { "Constant": 200.0 } } } }
              ]
            }
            """), world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        ulong fountain = Assert.Single(loaded.Entities);
        Frames(world, 3);
        Assert.Equal(new ParticleState(0, false), world.Particles.StateOf(fountain));

        world.Particles.Emit(fountain, 5);
        Frames(world, 1);
        Assert.Equal(new ParticleState(5, false), world.Particles.StateOf(fountain));

        world.Particles.Play(fountain);
        Frames(world, 3);
        ParticleState playing = world.Particles.StateOf(fountain);
        Assert.True(playing.Playing);
        Assert.True(playing.Count > 5, $"{playing.Count}");

        world.Particles.Stop(fountain, clear: true);
        Frames(world, 1);
        Assert.Equal(new ParticleState(0, false), world.Particles.StateOf(fountain));
    }

    /// <summary>
    /// While the game is edited, the editor plays what is picked: a fountain under the entity picked
    /// plays though it does not play on awake, says how long and how many, holds while paused and
    /// starts again from nothing; nothing picked, nothing plays. An id that packs no entity is refused.
    /// </summary>
    [Fact]
    public void TheEditorPlaysWhatIsPickedWhileTheGameIsEdited()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.GameMode = GameMode.Editing;
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Effect", "transform": {} },
                { "name": "Fountain", "parent": 0, "transform": {}, "components": { "ParticleEmitter": { "play_on_awake": false, "rate_over_time": { "Constant": 200.0 } } } }
              ]
            }
            """), world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        ulong effect = loaded.Entities[0];
        Frames(world, 2);
        Assert.Equal(default, world.Particles.PreviewState);

        world.Particles.Preview([effect], paused: false);
        Frames(world, 4);
        ParticlePreviewState playing = world.Particles.PreviewState;
        Assert.Equal((1, true), (playing.Emitters, playing.Playing));
        Assert.True(playing.Count > 0 && playing.Seconds > 0f, $"{playing}");

        world.Particles.Preview([effect], paused: true);
        Frames(world, 1);
        ParticlePreviewState held = world.Particles.PreviewState;
        Frames(world, 3);
        Assert.Equal(held, world.Particles.PreviewState);

        world.Particles.RestartPreview();
        Frames(world, 1);
        Assert.Equal((0, 0f), (world.Particles.PreviewState.Count, world.Particles.PreviewState.Seconds));

        world.Particles.Preview([], paused: false);
        Frames(world, 1);
        Assert.Equal(0, world.Particles.PreviewState.Emitters);
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Particles.Preview([0UL], paused: false)).Status);
    }

    /// <summary>A move and a hit are laid out as a provider's own mirrors of them are; Rust asserts the same numbers.</summary>
    [Fact]
    public unsafe void AMoveAndAHitAreLaidOutAsProvidersWriteThem()
    {
        ColliderHit hit = default;
        ref byte start = ref Unsafe.As<ColliderHit, byte>(ref hit);

        Assert.Equal((28, 40), (sizeof(ColliderCast), sizeof(ColliderHit)));
        Assert.Equal(28, (int)Unsafe.ByteOffset(ref start, ref Unsafe.As<bool, byte>(ref hit.Met)));
        Assert.Equal(32, (int)Unsafe.ByteOffset(ref start, ref Unsafe.As<ulong, byte>(ref hit.Entity)));
    }

    /// <summary>The layers the floor below was last asked about.</summary>
    private static uint s_floorLayers;

    /// <summary>
    /// A provider of particle colliders written in C#: a floor at Y nought facing up, met by each move
    /// reaching it within its radius from above.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe int Floor(nint context, ColliderCast* casts, uint count, uint layers, ColliderHit* hits)
    {
        s_floorLayers = layers;
        for (int i = 0; i < count; i++)
        {
            float from = casts[i].From.Y - casts[i].Radius;
            float to = casts[i].To.Y - casts[i].Radius;
            if (from >= 0f && to < 0f)
            {
                float along = from / (from - to);
                hits[i] = new ColliderHit
                {
                    Fraction = along,
                    Point = Vector3.Lerp(casts[i].From, casts[i].To, along),
                    Normal = Vector3.UnitY,
                    Met = true,
                };
            }
        }

        return 0;
    }

    /// <summary>
    /// A provider still registered as the frame loop ends goes with the world, so unregistering it
    /// after - as a package's plugin does, stopped as the editor closes - finds none, and throws nothing.
    /// </summary>
    [Fact]
    public unsafe void AProviderUnregisteredOnceTheLoopHasEndedIsNone()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.Colliders.Register("tests.floor", "Floor", flat: false, &Floor, 0);

        world.RunFrameLoop(_ => true);

        Assert.True(world.LoopEnded);
        Assert.False(world.Colliders.Unregister("tests.floor"));
    }

    /// <summary>
    /// A provider written in C# is listed once registered, and met by an emitter in World mode that
    /// names it, asked about the layers its Collides With says: what it meets loses all its life
    /// there, so it has far fewer out than one naming a provider not registered. Another version of
    /// the contract is refused; unregistered, it is listed no more.
    /// </summary>
    [Fact]
    public unsafe void AProviderWrittenInCSharpIsMetInWorldMode()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.Colliders.Register("tests.floor", "Floor", flat: false, &Floor, 0);
        Assert.Equal([new ColliderProvider("tests.floor", "Floor", false)], world.Colliders.Providers);

        string Emitter(string name, string provider, float x) =>
            $$"""
            { "name": "{{name}}", "transform": { "translation.x": {{x}}, "translation.y": 2.0 }, "components": { "ParticleEmitter": {
                "rate_over_time": { "Constant": 20.0 }, "start_speed": { "Constant": 0.0 }, "start_lifetime": { "Constant": 10.0 },
                "gravity": { "Constant": 1.0 }, "simulation_space": "World", "collides_with": 6,
                "collision": { "mode": "World", "collide_with": "{{provider}}", "dampen": { "Constant": 0.0 }, "bounce": { "Constant": 1.0 },
                  "lifetime_loss": { "Constant": 1.0 }, "min_kill_speed": 0.0, "max_kill_speed": 10000.0, "radius_scale": 1.0 } } } }
            """;
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse(
            $$"""{ "abyssScene": 1, "assets": [], "entities": [ {{Emitter("Met", "tests.floor", 0f)}}, {{Emitter("Missing", "acme.physics", 3f)}} ] }"""),
            world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        Frames(world, 60);

        int met = world.Particles.StateOf(loaded.Entities[0]).Count;
        int missing = world.Particles.StateOf(loaded.Entities[1]).Count;
        Assert.True(met > 0 && met * 2 < missing, $"{met} against {missing}");
        Assert.Equal(6u, s_floorLayers);

        byte[] id = "tests.later"u8.ToArray();
        fixed (byte* first = id)
        {
            int refused = AbyssFfi.abyss_colliders_register(world.Handle, first, (uint)id.Length, first, (uint)id.Length, 0, WorldColliders.Version + 1, (nint)(delegate* unmanaged[Cdecl]<nint, ColliderCast*, uint, uint, ColliderHit*, int>)&Floor, 0);
            Assert.Equal(AbyssStatus.InvalidColliders, refused);
        }

        Assert.Equal(WorldColliders.Version, AbyssFfi.abyss_colliders_version());
        Assert.True(world.Colliders.Unregister("tests.floor"));
        Assert.False(world.Colliders.Unregister("tests.floor"));
        Assert.Empty(world.Colliders.Providers);
    }

    /// <summary>
    /// Each shape an emitter's Shape offers starts sized, as the Inspector picks it: a sphere a unit
    /// across, a box a unit each way, a circle all the way round, an edge two units long.
    /// </summary>
    [Fact]
    public void EachShapeStartsSized()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        ComponentId emitter = world.ComponentByName("ParticleEmitter")!.Value;

        ComponentChoice shape = world.ChoicesOf(emitter).Single(choice => choice.Path == "shape");
        Assert.Equal(
            [
                """{"Cone":{"angle":25.0,"radius":1.0,"thickness":1.0}}""",
                """{"Sphere":{"radius":1.0,"thickness":1.0}}""",
                """{"Hemisphere":{"radius":1.0,"thickness":1.0}}""",
                """{"Box":{"width":1.0,"height":1.0,"depth":1.0}}""",
                """{"Circle":{"radius":1.0,"thickness":1.0,"arc":360.0}}""",
                """{"Edge":{"length":2.0}}""",
            ],
            shape.Variants.Select(variant => variant.Value));
    }

    /// <summary>
    /// Code reads an emitter's particles as of the last frame, in the world: a burst of four, sent up
    /// from two units up, each where it is and how it goes, how long it lives and how big; into a
    /// span too short, as many as it holds, all counted.
    /// </summary>
    [Fact]
    public void CodeReadsAnEmittersParticles()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Fountain", "transform": { "translation.y": 2.0 }, "components": { "ParticleEmitter": {
                  "rate_over_time": { "Constant": 0.0 }, "bursts": [ { "Once": { "time": 0.0, "count": 4 } } ],
                  "start_speed": { "Constant": 3.0 }, "start_size": { "Constant": 0.5 }, "start_lifetime": { "Constant": 4.0 },
                  "shape": { "Edge": { "length": 0.0 } } } } }
              ]
            }
            """), world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        ulong fountain = Assert.Single(loaded.Entities);
        Assert.Empty(world.Particles.Read(fountain));
        Frames(world, 3);

        Particle[] read = world.Particles.Read(fountain);
        Assert.Equal(4, read.Length);
        Assert.All(read, particle =>
        {
            Assert.True(particle.Position.Y > 2f && particle.Velocity.Y > 2.5f, $"{particle.Position} {particle.Velocity}");
            Assert.Equal((4f, new Vector3(0.5f)), (particle.Lifetime, particle.Size));
            Assert.True(particle.Age > 0f && particle.Color.A > 0f);
        });

        Span<Particle> two = stackalloc Particle[2];
        Assert.Equal(4, world.Particles.Read(fountain, two));
        Assert.Equal(read[0].Lifetime, two[0].Lifetime);
    }

    /// <summary>
    /// An emitter's sub-emitters are the emitters under it with a Sub Emitter module whose nearest
    /// emitter above is it, in the order they are under it: through an entity with none, but not past
    /// another emitter, whose own they are. An entity with no emitter has none.
    /// </summary>
    [Fact]
    public void AnEmittersSubEmittersAreTheOnesItFires()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        static string Fired(string trigger) =>
            $$"""{ "trigger": "{{trigger}}", "probability": 1.0, "inherit_color": false, "inherit_size": false, "inherit_rotation": false, "inherit_lifetime": false, "inherit_velocity": 0.0 }""";
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Rocket", "transform": {}, "components": { "ParticleEmitter": {} } },
                { "name": "Sparks", "parent": 0, "transform": {}, "components": { "ParticleEmitter": { "sub_emitter": {{Fired("Death")}} } } },
                { "name": "Group", "parent": 0, "transform": {} },
                { "name": "Trail", "parent": 2, "transform": {}, "components": { "ParticleEmitter": { "sub_emitter": {{Fired("Birth")}} } } },
                { "name": "Smoke", "parent": 0, "transform": {}, "components": { "ParticleEmitter": {} } },
                { "name": "Ash", "parent": 4, "transform": {}, "components": { "ParticleEmitter": { "sub_emitter": {{Fired("Collision")}} } } }
              ]
            }
            """), world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        IReadOnlyList<ulong> made = loaded.Entities;

        Assert.Equal(
            [new ParticleSubEmitter(made[1], SubEmitterTrigger.Death), new ParticleSubEmitter(made[3], SubEmitterTrigger.Birth)],
            world.Particles.SubEmitters(made[0]));
        Assert.Equal([new ParticleSubEmitter(made[5], SubEmitterTrigger.Collision)], world.Particles.SubEmitters(made[4]));
        Assert.Empty(world.Particles.SubEmitters(made[2]));
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Particles.SubEmitters(0UL)).Status);
    }

    /// <summary>A count below zero is refused before anything is asked, and an id that packs no entity by the engine.</summary>
    [Fact]
    public void WhatCannotBeAskedIsRefused()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);

        Assert.Throws<ArgumentOutOfRangeException>(() => world.Particles.Emit(1, -1));
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Particles.Play(0UL)).Status);
    }

    private static void Frames(World world, int count)
    {
        for (int frame = 0; frame < count; frame++)
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(20);
        }
    }
}
