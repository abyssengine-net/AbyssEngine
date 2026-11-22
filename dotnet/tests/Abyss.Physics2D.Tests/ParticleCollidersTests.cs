using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Physics2D.Tests;

/// <summary>
/// Particles meeting Physics 2D's colliders through the engine's hookup: the game's Box2D world while
/// it plays, and while it is edited the editor's, kept in step with the entities and never stepped.
/// </summary>
public sealed class ParticleCollidersTests : IDisposable
{
    private const float Step = 1f / 60f;

    private readonly World _world = World.Create(new WorldSetup { Assets = new AssetSetup() });
    private readonly ComponentType<BoxCollider2D> _box;

    public ParticleCollidersTests()
    {
        Physics2DSettings.Register(_world);
        PhysicsMaterial2D.Register(_world);
        Rigidbody2D.Register(_world);
        _box = BoxCollider2D.Register(_world);
        CircleCollider2D.Register(_world);
        CapsuleCollider2D.Register(_world);
        PolygonCollider2D.Register(_world);
        EdgeCollider2D.Register(_world);
        TilemapCollider2D.Register(_world);
        CharacterController2D.Register(_world);
        HingeJoint2D.Register(_world);
        SliderJoint2D.Register(_world);
        WheelJoint2D.Register(_world);
        DistanceJoint2D.Register(_world);
        SpringJoint2D.Register(_world);
        FixedJoint2D.Register(_world);
        PlatformEffector2D.Register(_world);
    }

    public void Dispose() => _world.Dispose();

    /// <summary>
    /// While the game plays, a flat emitter in World mode on Auto meets the game's 2D colliders: its
    /// particles lose their lives on the ground, so it has far fewer out than one naming a package not
    /// installed. Physics 2D is listed among the providers, 2D.
    /// </summary>
    [Fact]
    public void ParticlesMeetTheGamesCollidersAsItPlays()
    {
        using var schedule = new Schedule(_world);
        schedule.AddPlugin(new Physics2DPlugin());
        Ground();
        (ulong met, ulong missing) = Emitters();

        for (int frame = 0; frame < 120; frame++)
        {
            schedule.Run(Step);
            _world.RunBevyFrame();
            schedule.RunFixed(Step);
            _world.RunBevyFrame();
            Thread.Sleep(16);
        }

        AssertMet(met, missing);
        Assert.Contains(new ParticleColliderProvider("abyss.physics2d", "Physics 2D", true), _world.Particles.Colliders);
        schedule.Stop();
    }

    /// <summary>
    /// While the game is edited, the editor's world: an emitter played in the Scene panel meets the
    /// ground the same way, though nothing steps Box2D.
    /// </summary>
    [Fact]
    public void ParticlesMeetTheEditorsCollidersWhileTheGameIsEdited()
    {
        _world.GameMode = GameMode.Editing;
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Particles2DEditing());
        Ground();
        (ulong met, ulong missing) = Emitters();
        _world.Particles.Preview([met, missing], paused: false);

        for (int frame = 0; frame < 120; frame++)
        {
            editing.Run(Step);
            _world.RunBevyFrame();
            Thread.Sleep(16);
        }

        AssertMet(met, missing);
    }

    /// <summary>
    /// Particles that fall onto the ground and rest there stay on it, frame after frame, never
    /// slipping through: each is left a little clear of what it met, where Box2D would otherwise begin
    /// its next move over it and let it through.
    /// </summary>
    [Fact]
    public void RestingParticlesStayOnTheGround()
    {
        using var schedule = new Schedule(_world);
        schedule.AddPlugin(new Physics2DPlugin());
        Ground();

        // Box2D's world made, and the provider with it, before anything falls: a first frame long enough
        // to drop a particle into the ground would leave it starting over it, which it goes on through.
        Frame(schedule);
        string Emitter(string name, float x) =>
            $$"""
            { "name": "{{name}}", "transform": { "translation.x": {{x}}, "translation.y": 3.0 }, "components": { "ParticleEmitter": {
                "flat": 1, "looping": false, "rate_over_time": { "Constant": 0.0 }, "bursts": [ { "Once": { "time": 0.0, "count": 40 } } ],
                "start_speed": { "Constant": 0.0 }, "start_lifetime": { "Constant": 100.0 }, "start_size": { "Constant": 0.2 },
                "gravity": { "Constant": 1.0 }, "simulation_space": "World", "shape": { "Edge": { "length": 4.0 } },
                "collision": { "mode": "World", "collide_with": "", "dampen": { "Constant": 0.3 }, "bounce": { "Constant": 0.2 },
                  "lifetime_loss": { "Constant": 0.0 }, "min_kill_speed": 0.0, "max_kill_speed": 10000.0, "radius_scale": 1.0 } } } }
            """;
        SceneLoad loaded = SceneFile.Apply(_world, SceneJson.Parse(
            $$"""{ "abyssScene": 14, "assets": [], "entities": [ {{Emitter("Resting", -5f)}} ] }"""),
            _world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);

        for (int frame = 0; frame < 180; frame++)
        {
            Frame(schedule);
        }

        Particle[] resting = _world.Particles.Read(loaded.Entities[0]);
        Assert.Equal(40, resting.Length);
        Assert.All(resting, particle => Assert.InRange(particle.Position.Y, 0.15f, 0.25f));
        schedule.Stop();
    }

    /// <summary>
    /// A particle that begins its move as near the ground as Box2D's cast stops — a slop into its
    /// reach, which the cast counts as starting over it and gives no way out of — meets it there, put
    /// back on it, rather than going on through it.
    /// </summary>
    [Fact]
    public void AParticleBeginningWithinBox2DsReachOfTheGroundMeetsIt()
    {
        using var schedule = new Schedule(_world);
        schedule.AddPlugin(new Physics2DPlugin());
        Ground();
        Frame(schedule);

        // The ground's top a tenth up, the particle a tenth across, less Box2D's slop of 0.005.
        SceneLoad loaded = SceneFile.Apply(_world, SceneJson.Parse("""
            { "abyssScene": 14, "assets": [], "entities": [
              { "name": "Near", "transform": { "translation.y": 0.195 }, "components": { "ParticleEmitter": {
                "flat": 1, "looping": false, "rate_over_time": { "Constant": 0.0 }, "bursts": [ { "Once": { "time": 0.0, "count": 10 } } ],
                "start_speed": { "Constant": 0.0 }, "start_lifetime": { "Constant": 100.0 }, "start_size": { "Constant": 0.2 },
                "gravity": { "Constant": 1.0 }, "simulation_space": "World", "shape": { "Edge": { "length": 4.0 } },
                "collision": { "mode": "World", "collide_with": "", "dampen": { "Constant": 0.3 }, "bounce": { "Constant": 0.0 },
                  "lifetime_loss": { "Constant": 0.0 }, "min_kill_speed": 0.0, "max_kill_speed": 10000.0, "radius_scale": 1.0 } } } }
            ] }
            """), _world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);

        for (int frame = 0; frame < 60; frame++)
        {
            Frame(schedule);
        }

        Particle[] near = _world.Particles.Read(Assert.Single(loaded.Entities));
        Assert.Equal(10, near.Length);
        Assert.All(near, particle => Assert.InRange(particle.Position.Y, 0.15f, 0.25f));
        schedule.Stop();
    }

    /// <summary>
    /// The game's world let go of as it stops, particles meet nothing more, never the world that was:
    /// what was resting on the ground falls.
    /// </summary>
    [Fact]
    public void ParticlesMeetNothingOnceTheGamesWorldIsGone()
    {
        var schedule = new Schedule(_world);
        schedule.AddPlugin(new Physics2DPlugin());
        Ground();
        Frame(schedule);
        SceneLoad loaded = SceneFile.Apply(_world, SceneJson.Parse("""
            { "abyssScene": 14, "assets": [], "entities": [
              { "name": "Resting", "transform": { "translation.y": 3.0 }, "components": { "ParticleEmitter": {
                "flat": 1, "looping": false, "rate_over_time": { "Constant": 0.0 }, "bursts": [ { "Once": { "time": 0.0, "count": 10 } } ],
                "start_speed": { "Constant": 0.0 }, "start_lifetime": { "Constant": 100.0 }, "start_size": { "Constant": 0.2 },
                "gravity": { "Constant": 1.0 }, "simulation_space": "World", "shape": { "Edge": { "length": 4.0 } },
                "collision": { "mode": "World", "collide_with": "", "dampen": { "Constant": 0.3 }, "bounce": { "Constant": 0.2 },
                  "lifetime_loss": { "Constant": 0.0 }, "min_kill_speed": 0.0, "max_kill_speed": 10000.0, "radius_scale": 1.0 } } } }
            ] }
            """), _world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        ulong resting = Assert.Single(loaded.Entities);
        for (int frame = 0; frame < 120; frame++)
        {
            Frame(schedule);
        }

        Assert.All(_world.Particles.Read(resting), particle => Assert.True(particle.Position.Y > 0.15f));
        schedule.Dispose();
        for (int frame = 0; frame < 60; frame++)
        {
            _world.RunBevyFrame();
            Thread.Sleep(16);
        }

        Assert.All(_world.Particles.Read(resting), particle => Assert.True(particle.Position.Y < 0f, $"{particle.Position.Y}"));
    }

    /// <summary>
    /// The editor's plugin stopping — the editor building its plugins again for a rebuilt game, or
    /// closing it — takes the provider away with its world, so the package's code is held by nothing
    /// the engine keeps and the plugins built next register again.
    /// </summary>
    [Fact]
    public void TheEditorsPluginStoppingTakesTheProviderAway()
    {
        _world.GameMode = GameMode.Editing;
        var editing = new Schedule(_world);
        editing.AddPlugin(new Particles2DEditing());
        editing.Run(Step);
        Assert.Contains(_world.Particles.Colliders, provider => provider.Id == ParticleColliders2D.Id);
        Assert.True(_world.Services.TryGet(out ParticleColliders2D? _));

        editing.Dispose();
        Assert.DoesNotContain(_world.Particles.Colliders, provider => provider.Id == ParticleColliders2D.Id);
        Assert.False(_world.Services.TryGet(out ParticleColliders2D? _));

        using var again = new Schedule(_world);
        again.AddPlugin(new Particles2DEditing());
        again.Run(Step);
        Assert.Contains(_world.Particles.Colliders, provider => provider.Id == ParticleColliders2D.Id);
    }

    /// <summary>
    /// Particles leaving a collider they were born in meet nothing as they leave: going out of it, its
    /// surface is behind them. Losing all their lives on what they meet, every one is still there,
    /// fallen out of it.
    /// </summary>
    [Fact]
    public void ParticlesLeavingWhatTheyWereBornInMeetNothing()
    {
        using var schedule = new Schedule(_world);
        schedule.AddPlugin(new Physics2DPlugin());
        CommandBuffer commands = _world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(_world.CreateArchetype([_world.Transform().Id, _box.Id]), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity with { TranslationY = 3f };
        ulong crate = batch.Entities[0];
        _world.Apply(commands);
        _world.RunBevyFrame();
        var box = new BoxCollider2D { Size = new System.Numerics.Vector2(8f, 2f) };
        _world.WriteComponent(crate, _box.Id, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<BoxCollider2D>(in box)));
        Frame(schedule);
        SceneLoad loaded = SceneFile.Apply(_world, SceneJson.Parse("""
            { "abyssScene": 14, "assets": [], "entities": [
              { "name": "Born", "transform": { "translation.y": 3.0 }, "components": { "ParticleEmitter": {
                "flat": 1, "looping": false, "rate_over_time": { "Constant": 0.0 }, "bursts": [ { "Once": { "time": 0.0, "count": 20 } } ],
                "start_speed": { "Constant": 0.0 }, "start_lifetime": { "Constant": 100.0 }, "start_size": { "Constant": 0.2 },
                "gravity": { "Constant": 1.0 }, "simulation_space": "World", "shape": { "Edge": { "length": 4.0 } },
                "collision": { "mode": "World", "collide_with": "", "dampen": { "Constant": 0.3 }, "bounce": { "Constant": 0.2 },
                  "lifetime_loss": { "Constant": 1.0 }, "min_kill_speed": 0.0, "max_kill_speed": 10000.0, "radius_scale": 1.0 } } } }
            ] }
            """), _world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);

        for (int frame = 0; frame < 60; frame++)
        {
            Frame(schedule);
        }

        Particle[] particles = _world.Particles.Read(Assert.Single(loaded.Entities));
        Assert.Equal(20, particles.Length);
        Assert.All(particles, particle => Assert.True(particle.Position.Y < 1.5f, $"{particle.Position.Y}"));
        schedule.Stop();
    }

    /// <summary>A frame of the game playing: its systems, the engine's frame, a fixed step and the engine's frame again.</summary>
    private void Frame(Schedule schedule)
    {
        schedule.Run(Step);
        _world.RunBevyFrame();
        schedule.RunFixed(Step);
        _world.RunBevyFrame();
        Thread.Sleep(16);
    }

    /// <summary>A met emitter's particles go on the ground, so it has far fewer out than the other.</summary>
    private void AssertMet(ulong met, ulong missing)
    {
        int found = _world.Particles.StateOf(met).Count;
        int through = _world.Particles.StateOf(missing).Count;
        Assert.True(found > 0 && found * 2 < through, $"{found} against {through}");
    }

    /// <summary>Ground forty units wide, its top a tenth of a unit up.</summary>
    private void Ground()
    {
        CommandBuffer commands = _world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(_world.CreateArchetype([_world.Transform().Id, _box.Id]), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong ground = batch.Entities[0];
        _world.Apply(commands);
        _world.RunBevyFrame();
        var box = new BoxCollider2D { Size = new System.Numerics.Vector2(40f, 0.2f) };
        _world.WriteComponent(ground, _box.Id, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<BoxCollider2D>(in box)));
    }

    /// <summary>
    /// Two flat emitters three units up, their particles falling and losing all their lives on what
    /// they meet: one meeting what suits it, one naming a package not installed.
    /// </summary>
    private (ulong Met, ulong Missing) Emitters()
    {
        string Emitter(string name, string provider, float x) =>
            $$"""
            { "name": "{{name}}", "transform": { "translation.x": {{x}}, "translation.y": 3.0 }, "components": { "ParticleEmitter": {
                "flat": 1, "rate_over_time": { "Constant": 40.0 }, "start_speed": { "Constant": 0.0 }, "start_lifetime": { "Constant": 10.0 },
                "gravity": { "Constant": 1.0 }, "simulation_space": "World",
                "collision": { "mode": "World", "collide_with": "{{provider}}", "dampen": { "Constant": 0.0 }, "bounce": { "Constant": 1.0 },
                  "lifetime_loss": { "Constant": 1.0 }, "min_kill_speed": 0.0, "max_kill_speed": 10000.0, "radius_scale": 1.0 } } } }
            """;
        SceneLoad loaded = SceneFile.Apply(_world, SceneJson.Parse(
            $$"""{ "abyssScene": 14, "assets": [], "entities": [ {{Emitter("Met", string.Empty, -5f)}}, {{Emitter("Missing", "acme.physics", 5f)}} ] }"""),
            _world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        return (loaded.Entities[0], loaded.Entities[1]);
    }
}
