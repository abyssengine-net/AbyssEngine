using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Physics3D.Tests;

/// <summary>
/// Particles meeting Physics 3D's colliders through the engine's hookup: the game's Jolt world while
/// it plays, and while it is edited the editor's, kept in step with the entities and never stepped.
/// </summary>
public sealed class ParticleCollidersTests : IDisposable
{
    private const float Step = 1f / 60f;

    private readonly World _world = World.Create(new WorldSetup { Assets = new AssetSetup() });
    private readonly ComponentType<BoxCollider3D> _box;
    private readonly ComponentType<MeshCollider3D> _meshCollider;

    public ParticleCollidersTests()
    {
        Physics3DSettings.Register(_world);
        PhysicsMaterial3D.Register(_world);
        Rigidbody3D.Register(_world);
        _box = BoxCollider3D.Register(_world);
        SphereCollider3D.Register(_world);
        CapsuleCollider3D.Register(_world);
        CylinderCollider3D.Register(_world);
        _meshCollider = MeshCollider3D.Register(_world);
        TerrainCollider3D.Register(_world);
        CharacterController3D.Register(_world);
        FixedJoint3D.Register(_world);
        BallJoint3D.Register(_world);
        HingeJoint3D.Register(_world);
        SliderJoint3D.Register(_world);
        DistanceJoint3D.Register(_world);
        SpringJoint3D.Register(_world);
        RagdollJoint3D.Register(_world);
    }

    public void Dispose() => _world.Dispose();

    /// <summary>
    /// While the game plays, an emitter in World mode on Auto, drawn in 3D, meets the game's 3D
    /// colliders: its particles lose their lives on the ground, so it has far fewer out than one
    /// naming a package not installed. Physics 3D is listed among the providers, not 2D.
    /// </summary>
    [Fact]
    public void ParticlesMeetTheGamesCollidersAsItPlays()
    {
        using var schedule = new Schedule(_world);
        schedule.AddPlugin(new Physics3DPlugin());
        Ground();
        (ulong met, ulong missing) = Emitters();

        for (int frame = 0; frame < 120; frame++)
        {
            Frame(schedule);
        }

        AssertMet(met, missing);
        Assert.Contains(new ColliderProvider("abyss.physics3d", "Physics 3D", false), _world.Colliders.Providers);
        schedule.Stop();
    }

    /// <summary>
    /// While the game is edited, the editor's world: an emitter played in the Scene panel meets the
    /// ground the same way, though nothing steps Jolt.
    /// </summary>
    [Fact]
    public void ParticlesMeetTheEditorsCollidersWhileTheGameIsEdited()
    {
        _world.GameMode = GameMode.Editing;
        using var editing = new Schedule(_world);
        editing.AddPlugin(new ColliderCasts3DEditing());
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
    /// slipping through: each is left a little clear of what it met, and one that creeps back into it
    /// is put back onto it.
    /// </summary>
    [Fact]
    public void RestingParticlesStayOnTheGround()
    {
        using var schedule = new Schedule(_world);
        schedule.AddPlugin(new Physics3DPlugin());
        Ground();
        Frame(schedule);
        ulong resting = Burst("Resting", 3f, 40);

        for (int frame = 0; frame < 180; frame++)
        {
            Frame(schedule);
        }

        Particle[] particles = _world.Particles.Read(resting);
        Assert.Equal(40, particles.Length);
        Assert.All(particles, particle => Assert.InRange(particle.Position.Y, 0.199f, 0.21f));
        schedule.Stop();
    }

    /// <summary>
    /// A particle that begins its move a little into the ground - nearly two centimeters, as one that
    /// crept in would - meets it there, put back on it at once, within a frame or two, rather than
    /// going on through it or climbing out of it over many.
    /// </summary>
    [Fact]
    public void AParticleBeginningALittleIntoTheGroundIsPutBackOnItAtOnce()
    {
        using var schedule = new Schedule(_world);
        schedule.AddPlugin(new Physics3DPlugin());
        Ground();
        Frame(schedule);

        // The ground's top a tenth up, the particle's radius a tenth, 1.8 centimeters into it.
        ulong near = Burst("Near", 0.182f, 10);
        for (int frame = 0; frame < 3; frame++)
        {
            Frame(schedule);
        }

        Assert.All(_world.Particles.Read(near), particle => Assert.InRange(particle.Position.Y, 0.199f, 0.21f));
        for (int frame = 0; frame < 60; frame++)
        {
            Frame(schedule);
        }

        Particle[] particles = _world.Particles.Read(near);
        Assert.Equal(10, particles.Length);
        Assert.All(particles, particle => Assert.InRange(particle.Position.Y, 0.199f, 0.21f));
        schedule.Stop();
    }

    /// <summary>
    /// Particles born deep inside a collider go on out of it, rather than being held in it, and fall
    /// onto the ground below to rest there.
    /// </summary>
    [Fact]
    public void ParticlesBornInsideAColliderGoOnOutOfIt()
    {
        using var schedule = new Schedule(_world);
        schedule.AddPlugin(new Physics3DPlugin());
        Ground();
        Box(new Vector3(0f, 3f, 0f), new Vector3(8f, 2f, 8f));
        Frame(schedule);
        ulong born = Burst("Born", 3f, 20);

        for (int frame = 0; frame < 240; frame++)
        {
            Frame(schedule);
        }

        Particle[] particles = _world.Particles.Read(born);
        Assert.Equal(20, particles.Length);
        Assert.All(particles, particle => Assert.InRange(particle.Position.Y, 0.199f, 0.21f));
        schedule.Stop();
    }

    /// <summary>
    /// Particles leaving a collider they were born in meet nothing as they leave: going out of it, its
    /// surface is behind them. Rising out of its top slowly, a meter a second, so each begins a move
    /// or two over its surface on the way out, and losing all their lives on what they meet, every
    /// one is still there, out of it.
    /// </summary>
    [Fact]
    public void ParticlesLeavingWhatTheyWereBornInMeetNothing()
    {
        using var schedule = new Schedule(_world);
        schedule.AddPlugin(new Physics3DPlugin());
        Box(new Vector3(0f, 3f, 0f), new Vector3(8f, 2f, 8f));
        Frame(schedule);
        ulong born = Burst("Born", 3f, 20, lifetimeLoss: 1f, speed: 1f, gravity: 0f);

        for (int frame = 0; frame < 120; frame++)
        {
            Frame(schedule);
        }

        Particle[] particles = _world.Particles.Read(born);
        Assert.Equal(20, particles.Length);
        Assert.All(particles, particle => Assert.True(particle.Position.Y > 4.2f, $"{particle.Position.Y}"));
        schedule.Stop();
    }

    /// <summary>
    /// Particles with no size to them, Radius Scale 0, cast as rays: they rest on the ground as balls
    /// do, their middles on its top, left a little clear.
    /// </summary>
    [Fact]
    public void PointParticlesRestOnTheGround()
    {
        using var schedule = new Schedule(_world);
        schedule.AddPlugin(new Physics3DPlugin());
        Ground();
        Frame(schedule);
        ulong points = Burst("Points", 3f, 20, radiusScale: 0f);

        for (int frame = 0; frame < 180; frame++)
        {
            Frame(schedule);
        }

        Particle[] particles = _world.Particles.Read(points);
        Assert.Equal(20, particles.Length);
        Assert.All(particles, particle => Assert.InRange(particle.Position.Y, 0.099f, 0.11f));
        schedule.Stop();
    }

    /// <summary>
    /// An emitter meets the colliders on the layers its Collides With names alone: ground on a layer
    /// it leaves out is fallen through, as a trigger is by every emitter.
    /// </summary>
    [Fact]
    public void ParticlesMeetTheLayersTheyCollideWithAndNoTriggers()
    {
        using var schedule = new Schedule(_world);
        schedule.AddPlugin(new Physics3DPlugin());
        _world.SetLayer(Ground(), 3);
        Box(new Vector3(0f, 1.5f, 0f), new BoxCollider3D { Size = new Vector3(40f, 0.2f, 40f), IsTrigger = true });
        Frame(schedule);
        ulong meeting = Burst("Meeting", 3f, 10);
        ulong leaving = Burst("Leaving", 3f, 10, collidesWith: ~(1u << 3));

        for (int frame = 0; frame < 120; frame++)
        {
            Frame(schedule);
        }

        Assert.All(_world.Particles.Read(meeting), particle => Assert.InRange(particle.Position.Y, 0.199f, 0.21f));
        Assert.All(_world.Particles.Read(leaving), particle => Assert.True(particle.Position.Y < -1f, $"{particle.Position.Y}"));
        schedule.Stop();
    }

    /// <summary>A floor of triangles, a Mesh Collider 3D, holds particles as a box does, met from its front.</summary>
    [Fact]
    public void ParticlesRestOnAFloorOfTriangles()
    {
        using var schedule = new Schedule(_world);
        schedule.AddPlugin(new Physics3DPlugin());
        CommandBuffer commands = _world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(_world.CreateArchetype([_world.Transform().Id, _meshCollider.Id]), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong floor = batch.Entities[0];
        _world.Apply(commands);
        _world.RunBevyFrame();
        MeshId triangles = _world.CreateMesh(new MeshData { Positions = [-10f, 0f, -10f, -10f, 0f, 10f, 10f, 0f, 10f, 10f, 0f, -10f], Indices = [0, 1, 2, 0, 2, 3] });
        commands = _world.CreateCommandBuffer();
        commands.SetMesh(floor, triangles, _world.CreateMaterial(MaterialSpec.Default));
        _world.Apply(commands);
        _world.RunBevyFrame();
        Frame(schedule);
        ulong resting = Burst("Resting", 3f, 20);

        for (int frame = 0; frame < 180; frame++)
        {
            Frame(schedule);
        }

        Particle[] particles = _world.Particles.Read(resting);
        Assert.Equal(20, particles.Length);
        Assert.All(particles, particle => Assert.InRange(particle.Position.Y, 0.099f, 0.11f));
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
        schedule.AddPlugin(new Physics3DPlugin());
        Ground();
        Frame(schedule);
        ulong resting = Burst("Resting", 3f, 10);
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
    /// The editor's plugin stopping - the editor building its plugins again for a rebuilt game, or
    /// closing it - takes the provider away with its world, so the package's code is held by nothing
    /// the engine keeps and the plugins built next register again.
    /// </summary>
    [Fact]
    public void TheEditorsPluginStoppingTakesTheProviderAway()
    {
        _world.GameMode = GameMode.Editing;
        var editing = new Schedule(_world);
        editing.AddPlugin(new ColliderCasts3DEditing());
        editing.Run(Step);
        Assert.Contains(_world.Colliders.Providers, provider => provider.Id == ColliderCasts3D.Id);
        Assert.True(_world.Services.TryGet(out ColliderCasts3D? _));

        editing.Dispose();
        Assert.DoesNotContain(_world.Colliders.Providers, provider => provider.Id == ColliderCasts3D.Id);
        Assert.False(_world.Services.TryGet(out ColliderCasts3D? _));

        using var again = new Schedule(_world);
        again.AddPlugin(new ColliderCasts3DEditing());
        again.Run(Step);
        Assert.Contains(_world.Colliders.Providers, provider => provider.Id == ColliderCasts3D.Id);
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

    /// <summary>Ground forty meters across, its top a tenth of a meter up.</summary>
    private ulong Ground() => Box(Vector3.Zero, new Vector3(40f, 0.2f, 40f));

    /// <summary>A box collider of <paramref name="size"/> with no body, ground, its middle at <paramref name="at"/>.</summary>
    private ulong Box(Vector3 at, Vector3 size) => Box(at, new BoxCollider3D { Size = size });

    /// <summary><paramref name="box"/> with no body, ground, its middle at <paramref name="at"/>.</summary>
    private ulong Box(Vector3 at, BoxCollider3D box)
    {
        CommandBuffer commands = _world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(_world.CreateArchetype([_world.Transform().Id, _box.Id]), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity with { TranslationX = at.X, TranslationY = at.Y, TranslationZ = at.Z };
        ulong ground = batch.Entities[0];
        _world.Apply(commands);
        _world.RunBevyFrame();
        _world.WriteComponent(ground, _box.Id, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<BoxCollider3D>(in box)));
        return ground;
    }

    /// <summary>
    /// An emitter <paramref name="height"/> up putting out <paramref name="count"/> particles a tenth
    /// of a meter across at once, still, over four meters square, to fall and stay: what meets the
    /// world is slowed and bounces a little, and loses <paramref name="lifetimeLoss"/> of its life; on
    /// the layers <paramref name="collidesWith"/> says, as wide as <paramref name="radiusScale"/> says;
    /// or going up at <paramref name="speed"/>, pulled down by <paramref name="gravity"/>.
    /// </summary>
    private ulong Burst(string name, float height, int count, uint collidesWith = uint.MaxValue, float radiusScale = 1f, float lifetimeLoss = 0f, float speed = 0f, float gravity = 1f)
    {
        SceneLoad loaded = SceneFile.Apply(_world, SceneJson.Parse(
            $$"""
            { "abyssScene": 1, "assets": [], "entities": [
              { "name": "{{name}}", "transform": { "translation.y": {{height}} }, "components": { "ParticleEmitter": {
                "looping": false, "rate_over_time": { "Constant": 0.0 }, "bursts": [ { "Once": { "time": 0.0, "count": {{count}} } } ],
                "start_speed": { "Constant": {{speed.ToString(System.Globalization.CultureInfo.InvariantCulture)}} }, "start_lifetime": { "Constant": 100.0 }, "start_size": { "Constant": 0.2 },
                "gravity": { "Constant": {{gravity.ToString(System.Globalization.CultureInfo.InvariantCulture)}} }, "simulation_space": "World", "shape": { "Box": { "width": 4.0, "height": 0.0, "depth": 4.0 } },
                "collides_with": {{collidesWith}},
                "collision": { "mode": "World", "collide_with": "", "dampen": { "Constant": 0.3 }, "bounce": { "Constant": 0.2 },
                  "lifetime_loss": { "Constant": {{lifetimeLoss.ToString(System.Globalization.CultureInfo.InvariantCulture)}} }, "min_kill_speed": 0.0, "max_kill_speed": 10000.0, "radius_scale": {{radiusScale.ToString(System.Globalization.CultureInfo.InvariantCulture)}} } } } }
            ] }
            """), _world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        return Assert.Single(loaded.Entities);
    }

    /// <summary>
    /// Two emitters three meters up, drawn in 3D, their particles falling and losing all their lives
    /// on what they meet: one meeting what suits it, one naming a package not installed.
    /// </summary>
    private (ulong Met, ulong Missing) Emitters()
    {
        string Emitter(string name, string provider, float x) =>
            $$"""
            { "name": "{{name}}", "transform": { "translation.x": {{x}}, "translation.y": 3.0 }, "components": { "ParticleEmitter": {
                "rate_over_time": { "Constant": 40.0 }, "start_speed": { "Constant": 0.0 }, "start_lifetime": { "Constant": 10.0 },
                "gravity": { "Constant": 1.0 }, "simulation_space": "World",
                "collision": { "mode": "World", "collide_with": "{{provider}}", "dampen": { "Constant": 0.0 }, "bounce": { "Constant": 1.0 },
                  "lifetime_loss": { "Constant": 1.0 }, "min_kill_speed": 0.0, "max_kill_speed": 10000.0, "radius_scale": 1.0 } } } }
            """;
        SceneLoad loaded = SceneFile.Apply(_world, SceneJson.Parse(
            $$"""{ "abyssScene": 1, "assets": [], "entities": [ {{Emitter("Met", string.Empty, -5f)}}, {{Emitter("Missing", "acme.physics", 5f)}} ] }"""),
            _world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        return (loaded.Entities[0], loaded.Entities[1]);
    }
}
