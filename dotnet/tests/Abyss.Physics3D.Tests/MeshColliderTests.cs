using System.Numerics;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Physics3D.Tests;

/// <summary>
/// Mesh Collider 3D: a crate resting on a floor of triangles and passing up through its underside; a
/// ball resting in a trench its hull would have covered, on ground and on a Kinematic body; a floor
/// flattened to nothing; a mesh mirrored with its entity; a Dynamic body, and a trigger, made of their
/// mesh's hull; a collider's layer and entity kept through the mesh its colliders share; a mesh naming
/// a corner it lacks refused; what the Inspector says; and what is drawn of one picked.
/// </summary>
public sealed partial class Physics3DTests
{
    /// <summary>A floor 20 across, its two triangles facing up.</summary>
    private static readonly float[] FloorCorners = [-10f, 0f, -10f, -10f, 0f, 10f, 10f, 0f, 10f, 10f, 0f, -10f];

    private static readonly uint[] FloorTriangles = [0, 1, 2, 0, 2, 3];

    /// <summary>A cube a meter across, its middle at its origin.</summary>
    private static readonly float[] CubeCorners =
        [-0.5f, -0.5f, -0.5f, 0.5f, -0.5f, -0.5f, 0.5f, 0.5f, -0.5f, -0.5f, 0.5f, -0.5f, -0.5f, -0.5f, 0.5f, 0.5f, -0.5f, 0.5f, 0.5f, 0.5f, 0.5f, -0.5f, 0.5f, 0.5f];

    private static readonly uint[] CubeTriangles =
        [0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 3, 7, 6, 3, 6, 2, 0, 4, 7, 0, 7, 3, 1, 2, 6, 1, 6, 5];

    /// <summary>The same cube standing on its origin, its middle half a meter up.</summary>
    private static readonly float[] StandingCubeCorners = [.. CubeCorners.Select((at, index) => index % 3 == 1 ? at + 0.5f : at)];

    /// <summary>A floor flattened to nothing by its entity's scale is a floor still, a ten-thousandth of a meter thick.</summary>
    [Fact]
    public void AFloorFlattenedToNothingStillHolds()
    {
        Carrying(Spawn(Vector3.Zero, new Vector3(1f, 0f, 1f), (_meshCollider, new MeshCollider3D()), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static })), Mesh(FloorCorners, FloorTriangles));
        ulong crate = Crate(new Vector3(0f, 2f, 0f));
        Run(120);
        Assert.InRange(Y(crate), 0.30f, 0.33f);
    }

    /// <summary>Jolt is given no mesh whose triangles name a corner it does not have.</summary>
    [Fact]
    public void AMeshNamingACornerItDoesNotHaveIsRefused()
    {
        Assert.Equal(0, Jolt.CreateMesh(new MeshGeometry([Vector3.Zero, Vector3.UnitX, Vector3.UnitY], [0, 1, 3])));
        nint made = Jolt.CreateMesh(new MeshGeometry([Vector3.Zero, Vector3.UnitX, Vector3.UnitY], [0, 1, 2]));
        Assert.NotEqual(0, made);
        Jolt.DestroyMesh(made);
    }

    /// <summary>
    /// A crate falls onto a floor of triangles and rests on it; one thrown up from under it passes
    /// through, a triangle meeting things on its front alone, and lands on it.
    /// </summary>
    [Fact]
    public void ACrateRestsOnAFloorOfTrianglesAndPassesUpThroughItsUnderside()
    {
        Carrying(Spawn(Vector3.Zero, (_meshCollider, new MeshCollider3D())), Mesh(FloorCorners, FloorTriangles));
        ulong crate = Crate(new Vector3(0f, 2f, 0f));
        ulong thrown = Crate(new Vector3(5f, -1f, 0f));
        Write(thrown, Body(thrown) with { LinearVelocity = new Vector3(0f, 8f, 0f) });

        // Half a second on, 1.77 up, had nothing held it.
        Run(30);
        Assert.True(Y(thrown) > 1f, $"up through the floor: {Y(thrown)}");

        Run(150);
        Assert.InRange(Y(crate), 0.30f, 0.33f);
        Assert.InRange(Y(thrown), 0.30f, 0.33f);
    }

    /// <summary>
    /// A floor made by code and replaced as the game plays is met as it now is from the next step: a
    /// crate resting on it is lifted onto it raised a little, and drops through where it was taken away; the
    /// mesh made again, and only once a change.
    /// </summary>
    [Fact]
    public void AMeshReplacedAsItPlaysIsMetAsItNowIs()
    {
        MeshId floor = Mesh(FloorCorners, FloorTriangles);
        ulong ground = Carrying(Spawn(Vector3.Zero, (_meshCollider, new MeshCollider3D())), floor);
        ulong crate = Crate(new Vector3(0f, 2f, 0f));
        ulong other = Crate(new Vector3(5f, 2f, 5f));
        Run(120);
        Assert.InRange(Y(crate), 0.30f, 0.33f);
        int made = _physics.Bodies.ShapesMade;

        // Raised ten centimeters where the crate is, its middle still above it, and taken away under the
        // other: one quad, from -2 to 2.
        _world.UpdateMesh(floor, new MeshData
        {
            Positions = [-2f, 0.1f, -2f, -2f, 0.1f, 2f, 2f, 0.1f, 2f, 2f, 0.1f, -2f],
            Indices = FloorTriangles,
        });
        Run(60);

        Assert.InRange(Y(crate), 0.40f, 0.44f);
        Assert.True(Y(other) < -1f, $"fell through where the floor was: {Y(other)}");
        Assert.Equal(made + 1, _physics.Bodies.ShapesMade);
        Assert.Equal(1, _physics.Bodies.MeshCount);
        Assert.Contains(ground, _physics.TouchingOf(crate));

        // Up and down again, each time met as it now is: Jolt's mesh of the new data is made where the
        // old one was let go of about one time in three, and the body is made again all the same.
        for (int change = 1; change <= 8; change++)
        {
            float height = change % 2 == 0 ? 0.1f : 0.2f;
            _world.UpdateMesh(floor, new MeshData
            {
                Positions = [-2f, height, -2f, -2f, height, 2f, 2f, height, 2f, 2f, height, -2f],
                Indices = FloorTriangles,
            });
            Run(30);
            Assert.InRange(Y(crate), height + 0.30f, height + 0.34f);
        }

        Assert.Equal(made + 9, _physics.Bodies.ShapesMade);
    }

    /// <summary>
    /// A shape worked out ahead on another thread is handed over with its mesh in one call, and the step
    /// makes nothing: a crate rests on the floor it is of, and is lifted onto it raised with another. A
    /// mesh replaced without one is made in the step, as is one whose shape is of data it was replaced
    /// past; a shape is handed over once; one refused with its mesh is still the caller's.
    /// </summary>
    [Fact]
    public void AShapeWorkedOutAheadIsHandedOverWithItsMesh()
    {
        MeshShape3D Ahead(float height, bool hull = false) => OnAnotherThread(() => MeshShape3D.Prepare(Quad(height), hull));
        int alive = Jolt.MeshesAlive();

        MeshShape3D first = Ahead(0f);
        Assert.True(first.IsWorkedOut(hull: false));
        Assert.False(first.IsWorkedOut(hull: true));
        MeshId floor = _physics.CreateMesh(Quad(0f), first);
        Assert.True(first.IsHandedOver);
        Carrying(Spawn(Vector3.Zero, (_meshCollider, new MeshCollider3D())), floor);
        ulong crate = Crate(new Vector3(0f, 2f, 0f));
        Run(120);
        Assert.InRange(Y(crate), 0.30f, 0.33f);
        Assert.Equal((0, 1), (_physics.Bodies.MeshesMade, _physics.Bodies.MeshesHanded));

        _physics.UpdateMesh(floor, Quad(0.1f), Ahead(0.1f));
        Run(30);
        Assert.InRange(Y(crate), 0.40f, 0.44f);
        Assert.Equal((0, 2), (_physics.Bodies.MeshesMade, _physics.Bodies.MeshesHanded));

        // Replaced without one: made in the step.
        _world.UpdateMesh(floor, Quad(0.2f));
        Run(30);
        Assert.InRange(Y(crate), 0.50f, 0.54f);
        Assert.Equal((1, 2), (_physics.Bodies.MeshesMade, _physics.Bodies.MeshesHanded));

        // One of data replaced past before a step asked: let go of, and what the mesh is now made.
        _physics.UpdateMesh(floor, Quad(0.3f), Ahead(0.3f));
        _world.UpdateMesh(floor, Quad(0.1f));
        Run(30);
        Assert.InRange(Y(crate), 0.40f, 0.44f);
        Assert.Equal((2, 2), (_physics.Bodies.MeshesMade, _physics.Bodies.MeshesHanded));

        // Two before a step: the later taken, the earlier let go of.
        _physics.UpdateMesh(floor, Quad(0.3f), Ahead(0.3f));
        _physics.UpdateMesh(floor, Quad(0.2f), Ahead(0.2f));
        Run(30);
        Assert.InRange(Y(crate), 0.50f, 0.54f);
        Assert.Equal((2, 3), (_physics.Bodies.MeshesMade, _physics.Bodies.MeshesHanded));
        Assert.Equal(alive + 1, Jolt.MeshesAlive());

        // Handed over once; refused with its mesh, still the caller's; and a hull worked out ahead for a body that moves.
        MeshShape3D once = Ahead(0f);
        MeshId pad = _physics.CreateMesh(Quad(0f), once);
        Assert.ThrowsAny<InvalidOperationException>(() => _physics.UpdateMesh(pad, Quad(0f), once));
        Assert.Throws<InvalidOperationException>(() => once.Take());
        MeshShape3D kept = Ahead(0f);
        Assert.Throws<AbyssException>(() => _physics.UpdateMesh(_world.MeshByName("Cube")!.Value, Quad(0f), kept));
        Assert.False(kept.IsHandedOver);
        kept.Dispose();
        Assert.True(kept.IsHandedOver);

        MeshShape3D block = OnAnotherThread(() => MeshShape3D.Prepare(new MeshData { Positions = CubeCorners, Indices = CubeTriangles }, hull: true));
        Assert.True(block.IsWorkedOut(hull: true));
        MeshId cube = _physics.CreateMesh(new MeshData { Positions = CubeCorners, Indices = CubeTriangles }, block);
        ulong falling = Carrying(Spawn(new Vector3(5f, 2f, 0f), (_meshCollider, new MeshCollider3D { Convex = true }), (_rigidbody, new Rigidbody3D { GravityScale = 1f })), cube);
        Run(5);
        Assert.Equal((2, 4), (_physics.Bodies.MeshesMade, _physics.Bodies.MeshesHanded));
        Assert.True(Y(falling) < 2f, "it falls, as a hull");

        Assert.Throws<ArgumentException>(() => MeshShape3D.Prepare(new MeshData { Positions = [0f, 0f, 0f], Indices = [0, 1, 2] }));
        Assert.Throws<ArgumentException>(() => MeshShape3D.Prepare(new MeshData { Positions = [0f, 0f, 0f, 1f, 0f, 0f, 2f, 0f, 0f], Indices = [0, 1, 2] }));

        // The floor's and the cube's, and the one handed over for a mesh no collider asked for, until the game stops.
        Assert.Equal(alive + 3, Jolt.MeshesAlive());
        _schedule.Stop();
        Assert.Equal(alive, Jolt.MeshesAlive());
        Assert.Throws<ArgumentException>(() => MeshShape3D.Prepare(new MeshData { Positions = [0f, 0f, 0f, 1f, 0f, 0f], Indices = [0, 1] }));
    }

    /// <summary>A floor four meters across, <paramref name="height"/> up.</summary>
    private static MeshData Quad(float height) => new()
    {
        Positions = new[] { -2f, height, -2f, -2f, height, 2f, 2f, height, 2f, 2f, height, -2f },
        Indices = FloorTriangles,
    };

    /// <summary>What <paramref name="work"/> makes, made on a thread of its own: as a game's generation job makes it.</summary>
    private static T OnAnotherThread<T>(Func<T> work)
    {
        T made = default!;
        var thread = new Thread(() => made = work());
        thread.Start();
        thread.Join();
        return made;
    }

    /// <summary>
    /// A ball dropped into a trench of triangles rests at its bottom, which a hull, flat across its
    /// top, would have kept it out of; and one into a trench on a Kinematic body, which is its triangles
    /// too.
    /// </summary>
    [Fact]
    public void ABallRestsInATrenchOfTriangles()
    {
        MeshId trench = Mesh(
            [-5f, 2f, -2f, 5f, 2f, -2f, -5f, 0f, 0f, 5f, 0f, 0f, -5f, 2f, 2f, 5f, 2f, 2f],
            [0, 2, 3, 0, 3, 1, 2, 4, 5, 2, 5, 3]);
        Carrying(Spawn(Vector3.Zero, (_meshCollider, new MeshCollider3D())), trench);
        Carrying(Spawn(new Vector3(20f, 0f, 0f), (_meshCollider, new MeshCollider3D()), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Kinematic })), trench);
        ulong ball = Spawn(new Vector3(0f, 3f, 0f), (_rigidbody, new Rigidbody3D()), (_sphere, new SphereCollider3D { Radius = 0.25f }));
        ulong carried = Spawn(new Vector3(20f, 3f, 0f), (_rigidbody, new Rigidbody3D()), (_sphere, new SphereCollider3D { Radius = 0.25f }));

        Run(240);

        // Its middle a quarter over each side, square to it: 0.354 over the trench's bottom.
        Assert.InRange(Y(ball), 0.34f, 0.37f);
        Assert.InRange(Z(ball), -0.02f, 0.02f);
        Assert.InRange(Y(carried), 0.34f, 0.37f);
    }

    /// <summary>A ramp mirrored along Z by its entity's scale rises the other way, and is met from above as before.</summary>
    [Fact]
    public void AMeshIsMirroredWithItsEntity()
    {
        MeshId ramp = Mesh([-5f, 0f, 0f, 5f, 0f, 0f, 5f, 2f, 4f, -5f, 2f, 4f], [0, 2, 1, 0, 3, 2]);
        Carrying(Spawn(Vector3.Zero, (_meshCollider, new MeshCollider3D())), ramp);
        Carrying(Spawn(new Vector3(20f, 0f, 0f), new Vector3(1f, 1f, -1f), (_meshCollider, new MeshCollider3D()), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static })), ramp);
        Run(1);

        RaycastHit3D rising = _physics.Raycast(new Vector3(0f, 5f, 2f), -Vector3.UnitY)!.Value;
        Assert.InRange(rising.Point.Y, 0.999f, 1.001f);
        Assert.True(rising.Normal.Y > 0.8f && rising.Normal.Z < -0.4f, $"up, and back down the ramp: {rising.Normal}");
        Assert.Null(_physics.Raycast(new Vector3(0f, 5f, -2f), -Vector3.UnitY));

        RaycastHit3D mirrored = _physics.Raycast(new Vector3(20f, 5f, -2f), -Vector3.UnitY)!.Value;
        Assert.InRange(mirrored.Point.Y, 0.999f, 1.001f);
        Assert.True(mirrored.Normal.Y > 0.8f && mirrored.Normal.Z > 0.4f, $"up, and back down the mirrored ramp: {mirrored.Normal}");
        Assert.Null(_physics.Raycast(new Vector3(20f, 5f, 2f), -Vector3.UnitY));
    }

    /// <summary>
    /// A Dynamic body of a cube's mesh is its hull: it weighs its volume times its density, falls and
    /// rests on the ground as a box would, one standing on its origin with its origin on the ground;
    /// two colliders of one mesh share what Jolt holds of it, each mesh let go of once no collider asks
    /// for it.
    /// </summary>
    [Fact]
    public void ADynamicBodyIsItsMeshsHull()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        MeshId cube = Mesh(CubeCorners, CubeTriangles);
        ulong block = Carrying(Spawn(new Vector3(0f, 2f, 0f), new Vector3(2f, 1f, 1f), (_meshCollider, new MeshCollider3D { Density = 3f }), (_rigidbody, new Rigidbody3D { GravityScale = 1f, UseAutoMass = true })), cube);
        ulong other = Carrying(Spawn(new Vector3(5f, 2f, 0f), (_meshCollider, new MeshCollider3D { Convex = true }), (_rigidbody, new Rigidbody3D { GravityScale = 1f })), cube);
        ulong standing = Carrying(Spawn(new Vector3(-5f, 2f, 0f), (_meshCollider, new MeshCollider3D()), (_rigidbody, new Rigidbody3D())), Mesh(StandingCubeCorners, CubeTriangles));

        Run(180);

        Assert.Equal(6f, Body(block).Mass, 0.01f);
        Assert.InRange(Y(block), 0.59f, 0.61f);
        Assert.InRange(Y(other), 0.59f, 0.61f);
        Assert.InRange(Y(standing), 0.09f, 0.11f);
        Assert.Equal(2, _physics.Bodies.MeshCount);
        int made = _physics.Bodies.ShapesMade;
        Run(5);
        Assert.Equal(made, _physics.Bodies.ShapesMade);

        _world.RemoveComponent(block, _meshCollider.Id);
        _world.RemoveComponent(other, _meshCollider.Id);
        Run(1);
        Assert.Equal(1, _physics.Bodies.MeshCount);
        _world.RemoveComponent(standing, _meshCollider.Id);
        Run(1);
        Assert.Equal(0, _physics.Bodies.MeshCount);
    }

    /// <summary>A trigger of a cube's mesh is its hull: a crate resting wholly inside it, touching no triangle of it, is in it.</summary>
    [Fact]
    public void ATriggerIsItsMeshsHull()
    {
        Ground(Vector3.Zero, new Vector3(20f, 0.2f, 20f));
        ulong zone = Carrying(Spawn(new Vector3(0f, 1f, 0f), new Vector3(4f), (_meshCollider, new MeshCollider3D { IsTrigger = true }), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static })), Mesh(CubeCorners, CubeTriangles));
        ulong crate = Crate(new Vector3(0f, 1f, 0f));

        Run(120);

        Assert.InRange(Y(crate), 0.40f, 0.43f);
        Assert.Contains(_physics.TriggersStaying, trigger => trigger.Trigger == zone && trigger.Other == crate);
    }

    /// <summary>
    /// Ground of a box and, under it, a floor of triangles on a layer that does not meet Default: a crate
    /// made of two boxes falls through the floor and one rests on the box; a ray down onto the floor finds
    /// it on its own layer, saying its collider, and passes it on Default's.
    /// </summary>
    [Fact]
    public void AMeshCollidersLayerAndEntityAreItsOwn()
    {
        ulong ground = Spawn(Vector3.Zero, (_box, new BoxCollider3D { Size = new Vector3(4f, 0.2f, 4f), Offset = new Vector3(10f, 0f, 0f) }), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static }));
        ulong floor = Carrying(Under(ground, Vector3.Zero, (_meshCollider, new MeshCollider3D())), Mesh(FloorCorners, FloorTriangles));
        _world.SetLayer(floor, 8);
        _world.Settings<Physics3DSettings>().Collisions.Set(8, 0, meet: false);
        ulong falling = Crate(new Vector3(-3f, 2f, 0f));
        Under(falling, new Vector3(0f, 0.7f, 0f), (_box, CrateBox));
        ulong resting = Crate(new Vector3(10f, 2f, 0f));

        Run(120);

        Assert.True(Y(falling) < -1f, $"through the floor on a layer it does not meet: {Y(falling)}");
        Assert.InRange(Y(resting), 0.40f, 0.43f);
        RaycastHit3D hit = _physics.Raycast(new Vector3(0f, 5f, 0f), -Vector3.UnitY, layers: LayerMask.Of(8))!.Value;
        Assert.Equal((ground, floor), (hit.Entity, hit.Collider));
        Assert.Null(_physics.Raycast(new Vector3(0f, 5f, 0f), -Vector3.UnitY, layers: LayerMask.Of(0)));
    }

    /// <summary>
    /// The Inspector says under a mesh collider what makes it its hull — a Dynamic body above it, being
    /// a trigger — and that it meets nothing where its entity carries no mesh; and nothing for one that
    /// is as it says.
    /// </summary>
    [Fact]
    public void TheInspectorSaysWhatAMeshColliderIs()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders3DNotes());
        MeshId cube = Mesh(CubeCorners, CubeTriangles);
        ulong body = Spawn(Vector3.Zero, (_rigidbody, new Rigidbody3D()));
        ulong under = Carrying(Under(body, Vector3.Zero, (_meshCollider, new MeshCollider3D())), cube);
        ulong trigger = Carrying(Spawn(Vector3.Zero, (_meshCollider, new MeshCollider3D { IsTrigger = true })), cube);
        ulong convex = Carrying(Under(body, Vector3.Zero, (_meshCollider, new MeshCollider3D { Convex = true })), cube);
        ulong ground = Carrying(Spawn(Vector3.Zero, (_meshCollider, new MeshCollider3D())), cube);
        ulong bare = Spawn(Vector3.Zero, (_meshCollider, new MeshCollider3D()));

        Assert.Contains("Dynamic", _world.NoteInEditor(under, _meshCollider.Id));
        Assert.Contains("trigger", _world.NoteInEditor(trigger, _meshCollider.Id));
        Assert.Contains("no mesh", _world.NoteInEditor(bare, _meshCollider.Id));
        Assert.Equal("", _world.NoteInEditor(convex, _meshCollider.Id));
        Assert.Equal("", _world.NoteInEditor(ground, _meshCollider.Id));

        Write(body, Body(body) with { Type = BodyType3D.Kinematic });
        Assert.Equal("", _world.NoteInEditor(under, _meshCollider.Id));
    }

    /// <summary>
    /// A picked mesh collider is drawn as its triangles' edges, each once, where its entity puts them;
    /// on a Dynamic body as its hull's, a cube's twelve; and one not picked not at all.
    /// </summary>
    [Fact]
    public void APickedMeshColliderIsDrawnAsPhysicsMeetsIt()
    {
        MeshId cube = Mesh(CubeCorners, CubeTriangles);
        ulong ground = Carrying(Spawn(new Vector3(10f, 0f, 0f), new Vector3(2f), (_meshCollider, new MeshCollider3D()), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Static })), cube);
        ulong block = Carrying(Spawn(new Vector3(-10f, 0f, 0f), (_meshCollider, new MeshCollider3D()), (_rigidbody, new Rigidbody3D())), Mesh(StandingCubeCorners, CubeTriangles));
        using var editing = new Schedule(_world) { DrawsGizmos = true };
        editing.AddPlugin(new Physics3DGizmos());

        // Twelve sides and a diagonal across each of the six faces, two meters across.
        _world.Select([ground], new ulong[1]);
        editing.Run(Step);
        List<GizmoSegment> lines = [];
        Assert.Equal(18, editing.Drawn(lines));
        Assert.All(lines, line => Assert.Equal(Physics3DGizmos.Green, line.FromColor));
        Assert.All(lines, line => Assert.Equal(Vector3.One, Vector3.Abs(line.From - new Vector3(10f, 0f, 0f))));

        // Its hull's twelve edges, standing on its origin, as soon as the frame after it is picked finds
        // its body.
        _world.Select([block], new ulong[1]);
        editing.Run(Step);
        editing.Run(Step);
        lines.Clear();
        Assert.Equal(12, editing.Drawn(lines));
        Assert.All(lines, line => Assert.Equal(new Vector3(0.5f), Vector3.Abs(line.From - new Vector3(-10f, 0.5f, 0f)), new Vector3Within(0.0001f)));

        _world.Select([], []);
        editing.Run(Step);
        lines.Clear();
        Assert.Equal(0, editing.Drawn(lines));
    }

    private MeshId Mesh(float[] corners, uint[] triangles) => _world.CreateMesh(new MeshData { Positions = corners, Indices = triangles });

    /// <summary>Gives <paramref name="entity"/> <paramref name="mesh"/> to carry.</summary>
    private ulong Carrying(ulong entity, MeshId mesh)
    {
        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.SetMesh(entity, mesh, _world.CreateMaterial(MaterialSpec.Default));
        _world.Apply(commands);
        _world.RunBevyFrame();
        return entity;
    }
}
