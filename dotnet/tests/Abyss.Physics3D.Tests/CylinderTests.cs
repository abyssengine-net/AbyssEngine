using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics3D.Tests;

/// <summary>
/// Cylinder Collider 3D: standing on an end and lying on its side as its Direction says, scaled; rolling
/// down a slope on its side that it stands on upright; weighing its volume; fitted in the editor along
/// the axis what the entity draws is roundest about; edited by its dots; its faces for a navmesh; and a
/// character's, standing on a ledge's edge where a capsule rolls off, walking up a step, and brought in
/// the editor without a capsule beside it.
/// </summary>
public sealed partial class Physics3DTests
{
    /// <summary>
    /// A cylinder rests on its flat end, upright, its middle half its height over the ground; one lying
    /// along X rests on its side, its radius over it; and one lying along Z, its entity twice as wide,
    /// rests on a radius twice its own.
    /// </summary>
    [Fact]
    public void CylindersStandOnAnEndAndLieOnTheirSide()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        ulong drum = Spawn(new Vector3(-6f, 3f, 0f), Vector3.One, (_rigidbody, new Rigidbody3D()), (_cylinder, new CylinderCollider3D { Radius = 0.3f, Height = 1f }));
        ulong log = Spawn(new Vector3(0f, 3f, 0f), Vector3.One, (_rigidbody, new Rigidbody3D()), (_cylinder, new CylinderCollider3D { Radius = 0.3f, Height = 2f, Direction = CylinderDirection3D.X }));
        ulong wide = Spawn(new Vector3(6f, 3f, 0f), new Vector3(2f, 1f, 1f), (_rigidbody, new Rigidbody3D()), (_cylinder, new CylinderCollider3D { Radius = 0.25f, Height = 1f, Direction = CylinderDirection3D.Z }));

        Run(150);

        Assert.InRange(Y(drum), 0.6f - 0.02f, 0.6f + 0.01f);
        Vector3 up = Vector3.Transform(Vector3.UnitY, _world.ReadTransform(drum)!.Value.Rotation);
        Assert.True(up.Y > 0.999f, $"upright: {up}");
        Assert.InRange(Y(log), 0.4f - 0.02f, 0.4f + 0.01f);
        Assert.InRange(Y(wide), 0.6f - 0.02f, 0.6f + 0.01f);
    }

    /// <summary>
    /// On a slope a cylinder stands on upright, its flat end holding it, the same cylinder lying on its
    /// side rolls down: what tells a cylinder from a box and from a ball.
    /// </summary>
    [Fact]
    public void ACylinderOnItsSideRollsDownASlopeItStandsOnUpright()
    {
        ulong slope = Ground(new Vector3(0f, 0f, 0f), new Vector3(30f, 0.2f, 10f));
        Turn(slope, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 12f * MathF.PI / 180f));
        ulong standing = Spawn(new Vector3(0f, 1f, -2f), Vector3.One, (_rigidbody, new Rigidbody3D()), (_cylinder, new CylinderCollider3D { Radius = 0.4f, Height = 0.4f }));
        ulong lying = Spawn(new Vector3(0f, 1f, 2f), Vector3.One, (_rigidbody, new Rigidbody3D()), (_cylinder, new CylinderCollider3D { Radius = 0.4f, Height = 0.4f, Direction = CylinderDirection3D.Z }));
        Run(60);
        (float stood, float lay) = (X(standing), X(lying));

        Run(90);

        Assert.InRange(X(standing) - stood, -0.05f, 0.05f);
        Assert.True(MathF.Abs(X(lying) - lay) > 1f, $"rolled down the slope: from {lay} to {X(lying)}");
    }

    /// <summary>A cylinder's body that says Use Auto Mass weighs its volume, pi times its radius squared times its height, times its density.</summary>
    [Fact]
    public void ACylindersAutoMassIsItsVolumeTimesItsDensity()
    {
        _world.Settings<Physics3DSettings>().Gravity = Vector3.Zero;
        ulong drum = Spawn(Vector3.Zero, (_rigidbody, new Rigidbody3D { UseAutoMass = true }), (_cylinder, new CylinderCollider3D { Radius = 0.5f, Height = 2f, Density = 3f }));
        Run(1);
        Assert.Equal(MathF.PI * 0.25f * 2f * 3f, Body(drum).Mass, 0.01f);
    }

    /// <summary>
    /// A cylinder added in the editor lies along the axis what its entity draws is roundest about: a coin
    /// stands upright, though it is widest across; a log lies along its length; and one on an entity that
    /// draws nothing keeps its defaults.
    /// </summary>
    [Fact]
    public void ACylinderAddedInTheEditorLiesAlongTheAxisWhatItDrawsIsRoundestAbout()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders3DFitting());
        ulong coin = Drawing(new Vector3(1f, 0.1f, 1f));
        ulong log = Drawing(new Vector3(3f, 0.4f, 0.5f));
        ulong bare = Placed(Vector3.Zero, Vector3.One);

        CylinderCollider3D Added(ulong entity)
        {
            _world.AddComponent(entity, _cylinder.Id);
            _world.FillAddedInEditor(entity, _cylinder.Id);
            Span<byte> bytes = stackalloc byte[Marshal.SizeOf<CylinderCollider3D>()];
            _world.ReadComponent(entity, _cylinder.Id, bytes);
            return MemoryMarshal.Read<CylinderCollider3D>(bytes);
        }

        CylinderCollider3D standing = Added(coin);
        Assert.Equal((CylinderDirection3D.Y, 0.5f, 0.1f, new Vector3(0.5f, 0.05f, 0.5f)), (standing.Direction, standing.Radius, standing.Height, standing.Offset));
        CylinderCollider3D lying = Added(log);
        Assert.Equal((CylinderDirection3D.X, 0.25f, 3f), (lying.Direction, lying.Radius, lying.Height));
        Assert.Equal(new CylinderCollider3D(), Added(bare));
    }

    /// <summary>
    /// A cylinder's dots are a capsule's: four round its middle, which set its radius, and one at each
    /// end, which set its height, the far end staying, or with Alt the middle; with Shift the other grown
    /// as much. Lying along X, its height is along X.
    /// </summary>
    [Fact]
    public void ACylindersDotsSetItsRadiusAndItsHeight()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders3DEditing());
        var handles = new SceneEditHandles();
        ulong drum = Spawn(Vector3.Zero, (_cylinder, new CylinderCollider3D { Radius = 0.5f, Height = 2f }));
        byte[] bytes = _world.SceneEditBytes(drum, _cylinder.Id)!;
        _world.SceneHandles(drum, _cylinder.Id, bytes, handles);
        Assert.Equal([new Vector3(0.5f, 0f, 0f), new Vector3(0f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0f), new Vector3(0f, 0f, -0.5f), Vector3.UnitY, -Vector3.UnitY], handles.Points);
        CylinderCollider3D Drum(int dot, Vector3 to, bool shift = false, bool alt = false) =>
            MemoryMarshal.Read<CylinderCollider3D>(_world.SceneEdited(drum, _cylinder.Id, bytes, new SceneEdit(SceneEditKind.PointMoved, dot, default, shift, alt) { Point = to })!);
        Assert.Equal((3f, 0.5f, new Vector3(0f, 0.5f, 0f)), (Drum(4, 2f * Vector3.UnitY).Height, Drum(4, 2f * Vector3.UnitY).Radius, Drum(4, 2f * Vector3.UnitY).Offset));
        Assert.Equal(0.75f, Drum(4, 2f * Vector3.UnitY, shift: true).Radius);
        Assert.Equal((4f, Vector3.Zero), (Drum(4, 2f * Vector3.UnitY, alt: true).Height, Drum(4, 2f * Vector3.UnitY, alt: true).Offset));
        Assert.Equal((0.75f, 2f, new Vector3(0f, 0f, 0.25f)), (Drum(1, Vector3.UnitZ).Radius, Drum(1, Vector3.UnitZ).Height, Drum(1, Vector3.UnitZ).Offset));
        Assert.Equal(3f, Drum(1, Vector3.UnitZ, shift: true).Height);

        Put(drum, _cylinder.Id, new CylinderCollider3D { Radius = 0.5f, Height = 2f, Direction = CylinderDirection3D.X });
        bytes = _world.SceneEditBytes(drum, _cylinder.Id)!;
        _world.SceneHandles(drum, _cylinder.Id, bytes, handles);
        Assert.Equal((new Vector3(0f, 0.5f, 0f), Vector3.UnitX), (handles.Points[0], handles.Points[4]));
    }

    /// <summary>
    /// A cylinder's faces for a navmesh: its side no further from its axis than its radius, its flat ends
    /// at its two ends, lying along X as long as its height, as round as its radius.
    /// </summary>
    [Fact]
    public void ACylinderIsFacesRoundItsSideAndFlatAtItsEnds()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders3DGeometry());
        IStaticGeometry3D statics = _world.Services.Get<IStaticGeometry3D>();
        ulong log = Spawn(Vector3.Zero, (_cylinder, new CylinderCollider3D { Radius = 0.5f, Height = 3f, Direction = CylinderDirection3D.X }));

        MeshGeometry faces = statics.StaticGeometry(_world, [log]);

        Assert.Equal(Colliders3DGeometry.Around * 4 * 3, faces.Indices.Length);
        Assert.All(faces.Positions, point => Assert.InRange(new Vector2(point.Y, point.Z).Length(), 0f, 0.5001f));
        Assert.All(faces.Positions, point => Assert.InRange(MathF.Abs(point.X), 0f, 1.5001f));
        Assert.Equal(1.5f, faces.Positions.Max(point => point.X), 4);
        Assert.Equal(0.5f, faces.Positions.Max(point => point.Y), 3);
    }

    /// <summary>
    /// A cylinder character stands on a block's edge with five centimeters of it over the block - still,
    /// grounded, at its height - where a capsule as far over rolls off and falls: its flat underside, as
    /// a box character's.
    /// </summary>
    [Fact]
    public void ACylinderCharacterStandsOnAnEdgeWhereACapsuleRollsOff()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        Spawn(new Vector3(0f, 0.6f, 0f), (_box, new BoxCollider3D { Size = Vector3.One }));
        Spawn(new Vector3(0f, 0.6f, 10f), (_box, new BoxCollider3D { Size = Vector3.One }));
        ulong flat = CylinderCharacter(new Vector3(0.5f + 0.25f, 1.1f + Standing, 0f));
        ulong round = Character(new Vector3(0.5f + 0.35f, 1.1f + Standing, 10f));

        Run(30);
        float stood = X(flat);
        Run(90);

        Assert.True(Controller(flat).IsGrounded);
        Assert.InRange(X(flat) - stood, -0.01f, 0.01f);
        Assert.InRange(Y(flat), 1.1f + Standing - 0.03f, 1.1f + Standing + 0.03f);
        Assert.True(Y(round) < 1.1f, $"the capsule rolled off its edge: {Y(round)}");
    }

    /// <summary>A cylinder character walks up a step no higher than its Step Offset and on across it, as a capsule does.</summary>
    [Fact]
    public void ACylinderCharacterWalksUpAStep()
    {
        Ground(Vector3.Zero, new Vector3(40f, 0.2f, 40f));
        Spawn(new Vector3(3f, 0.1f + 0.125f, 0f), (_box, new BoxCollider3D { Size = new Vector3(4f, 0.25f, 4f) }));
        ulong person = CylinderCharacter(new Vector3(0f, 0.1f + Standing, 0f));
        Run(10);
        Write(person, Body(person) with { LinearVelocity = new Vector3(2f, 0f, 0f) });

        Run(90);

        Assert.True(Controller(person).IsGrounded);
        Assert.InRange(Y(person), 0.35f + Standing - 0.03f, 0.35f + Standing + 0.03f);
        Assert.True(X(person) > 2f, $"up the step and on: {X(person)}");
    }

    /// <summary>
    /// A Character Controller 3D added in the editor to an entity with a cylinder or a box moves as that,
    /// and brings no capsule beside it; the Inspector says a cylinder lying along X stands up as it moves.
    /// </summary>
    [Fact]
    public void ACharacterAddedInTheEditorMovesAsTheCylinderOrBoxItHas()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders3DFitting());
        editing.AddPlugin(new Characters3DEditing());
        ulong drum = Placed(Vector3.Zero, Vector3.One, _cylinder.Id);
        ulong block = Placed(new Vector3(3f, 0f, 0f), Vector3.One, _box.Id);
        foreach (ulong person in (ulong[])[drum, block])
        {
            _world.AddComponent(person, _character.Id);
            _world.FillAddedInEditor(person, _character.Id);
            Assert.Equal(BodyType3D.Kinematic, Body(person).Type);
            Assert.DoesNotContain(_capsule.Id, _world.ComponentsOf(person));
            Assert.Equal("", _world.NoteInEditor(person, _character.Id));
        }

        Put(drum, _cylinder.Id, new CylinderCollider3D { Direction = CylinderDirection3D.X });
        Assert.Contains("Its cylinder stands up", _world.NoteInEditor(drum, _character.Id));
    }

    /// <summary>A cylinder character a person's size, 0.3 round and 1.8 high, its middle at its place, as <see cref="Person"/>'s is.</summary>
    private ulong CylinderCharacter(Vector3 at)
    {
        ulong person = Placed(at, Vector3.One, _rigidbody.Id, _cylinder.Id, _character.Id);
        Put(person, _rigidbody.Id, new Rigidbody3D { Type = BodyType3D.Kinematic, Mass = 70f });
        Put(person, _cylinder.Id, new CylinderCollider3D { Radius = 0.3f, Height = 1.8f });
        Put(person, _character.Id, new CharacterController3D());
        return person;
    }

    /// <summary>An entity drawing a block of <paramref name="size"/> from its origin, its mesh's box what a collider added in the editor fits.</summary>
    private ulong Drawing(Vector3 size)
    {
        ulong entity = Placed(Vector3.Zero, Vector3.One);
        MeshId mesh = _world.CreateMesh(new MeshData
        {
            Positions = [0f, 0f, 0f, size.X, 0f, 0f, size.X, size.Y, 0f, 0f, size.Y, size.Z],
            Indices = [0, 1, 2, 0, 2, 3],
        });
        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.SetMesh(entity, mesh, _world.CreateMaterial(MaterialSpec.Default));
        _world.Apply(commands);
        _world.RunBevyFrame();
        return entity;
    }
}
