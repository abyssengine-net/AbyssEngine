using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Physics3D.Tests;

/// <summary>
/// A Third Person camera shot keeping out of Physics 3D's colliders through the engine's collider casts: its view
/// comes in front of a wall between it and its player, and is never stopped by the player's own collider, which its
/// pivot is inside, while the game plays and while the editor looks through it.
/// </summary>
public sealed class ThirdPersonTests : IDisposable
{
    private const float Step = 1f / 60f;

    private readonly World _world = World.Create(new WorldSetup { Assets = new AssetSetup(), Rendering = new RenderSetup { Gpu = false } });
    private readonly Schedule _schedule;
    private readonly ComponentType<BoxCollider3D> _box;
    private readonly ComponentType<CapsuleCollider3D> _capsule;

    public ThirdPersonTests()
    {
        Physics3DSettings.Register(_world);
        PhysicsMaterial3D.Register(_world);
        Rigidbody3D.Register(_world);
        _box = BoxCollider3D.Register(_world);
        SphereCollider3D.Register(_world);
        _capsule = CapsuleCollider3D.Register(_world);
        CylinderCollider3D.Register(_world);
        MeshCollider3D.Register(_world);
        TerrainCollider3D.Register(_world);
        CharacterController3D.Register(_world);
        FixedJoint3D.Register(_world);
        BallJoint3D.Register(_world);
        HingeJoint3D.Register(_world);
        SliderJoint3D.Register(_world);
        DistanceJoint3D.Register(_world);
        SpringJoint3D.Register(_world);
        RagdollJoint3D.Register(_world);
        _schedule = new Schedule(_world);
        _schedule.AddPlugin(new Physics3DPlugin());
    }

    public void Dispose()
    {
        _schedule.Stop();
        _schedule.Dispose();
        _world.Dispose();
    }

    /// <summary>
    /// The view is four meters behind the player's shoulders, out through the player's capsule; a wall built between
    /// them brings it in front of the wall, its Wall Radius clear.
    /// </summary>
    [Fact]
    public void AThirdPersonShotComesInFrontOfAWallButNotOfItsPlayer()
    {
        (ulong camera, _) = Scene();

        Run(10);
        Vector3 open = At(camera);
        Assert.True(Vector3.Distance(new Vector3(0f, 1.5f, 9f), open) < 1e-3f, $"out through the player: {open}");

        Box(new Vector3(0f, 1.5f, 7f), new Vector3(10f, 4f, 0.2f));
        Run(5);
        Vector3 walled = At(camera);
        Assert.InRange(walled.Z, 6.9f - 0.2f - 0.01f, 6.9f - 0.2f);
        Assert.True(MathF.Abs(walled.X) < 1e-3f && MathF.Abs(walled.Y - 1.5f) < 1e-3f, $"{walled}");
    }

    /// <summary>
    /// While the game is edited, the camera is drawn from the shot the editor looks through as play would start it, in
    /// front of a wall of the editor's own Jolt world, though nothing steps it; the camera stays where the scene put it.
    /// </summary>
    [Fact]
    public void TheEditorLooksThroughAThirdPersonShotInFrontOfAWall()
    {
        (ulong camera, ulong behind) = Scene();
        _world.GameMode = GameMode.Editing;
        using var editing = new Schedule(_world);
        editing.AddPlugin(new ColliderCasts3DEditing());
        Box(new Vector3(0f, 1.5f, 7f), new Vector3(10f, 4f, 0.2f));
        _world.Cameras.LookThrough(behind);

        for (int frame = 0; frame < 5; frame++)
        {
            editing.Run(Step);
            _world.RunBevyFrame();
        }

        Vector3 drawn = Drawn(camera);
        Assert.InRange(drawn.Z, 6.9f - 0.2f - 0.01f, 6.9f - 0.2f);
        Assert.Equal(Vector3.Zero, At(camera));
        editing.Stop();
    }

    /// <summary>
    /// The player standing at z = 5 in a capsule, the camera directed, and a Third Person shot of it following at once.
    /// </summary>
    private (ulong Camera, ulong Behind) Scene()
    {
        SceneLoad load = SceneFile.Apply(_world, SceneJson.Parse($$"""
            {
              "abyssScene": {{SceneDocument.CurrentVersion}},
              "assets": [],
              "entities": [
                { "id": 1, "name": "Player", "transform": { "translation.y": 0.9, "translation.z": 5.0 } },
                { "id": 2, "name": "Main Camera", "transform": {}, "components": { "Camera3d": {}, "CameraDirector": {} } },
                { "id": 3, "name": "Behind", "transform": {}, "components": {
                  "CameraShot": { "blend_in": 0.0 },
                  "ThirdPerson": { "target": { "entity": 1 }, "pivot_offset.y": 0.6, "follow_lag": 0.0 },
                  "LookControl": {} } }
              ]
            }
            """), _world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        Assert.Empty(load.Notes);
        ulong player = load.Named["Player"];
        Assert.True(_world.AddComponent(player, _capsule.Id));
        CapsuleCollider3D person = new() { Radius = 0.4f, Height = 1.8f };
        _world.WriteComponent(player, _capsule.Id, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<CapsuleCollider3D>(in person)));
        return (load.Named["Main Camera"], load.Named["Behind"]);
    }

    /// <summary>Frames of the game playing: its systems, the engine's frame, a fixed step and the engine's frame again.</summary>
    private void Run(int frames)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            _schedule.Run(Step);
            _world.RunBevyFrame();
            _schedule.RunFixed(Step);
            _world.RunBevyFrame();
        }
    }

    private Vector3 At(ulong entity)
    {
        Transform transform = _world.ReadTransform(entity)!.Value;
        return new Vector3(transform.TranslationX, transform.TranslationY, transform.TranslationZ);
    }

    /// <summary>Where <paramref name="entity"/> is drawn from this frame, its global transform's translation.</summary>
    private Vector3 Drawn(ulong entity)
    {
        ComponentId id = _world.ComponentByName("GlobalTransform")!.Value;
        var bytes = new byte[Marshal.SizeOf<GlobalTransform>()];
        _world.ReadComponent(entity, id, bytes);
        GlobalTransform drawn = MemoryMarshal.Read<GlobalTransform>(bytes);
        return new Vector3(drawn.TranslationX, drawn.TranslationY, drawn.TranslationZ);
    }

    /// <summary>A box collider of <paramref name="size"/> with no body, ground, its middle at <paramref name="at"/>.</summary>
    private void Box(Vector3 at, Vector3 size)
    {
        CommandBuffer commands = _world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(_world.CreateArchetype([_world.Transform().Id, _box.Id]), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity with { TranslationX = at.X, TranslationY = at.Y, TranslationZ = at.Z };
        ulong wall = batch.Entities[0];
        _world.Apply(commands);
        _world.RunBevyFrame();
        BoxCollider3D box = new() { Size = size };
        _world.WriteComponent(wall, _box.Id, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<BoxCollider3D>(in box)));
    }
}
