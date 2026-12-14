using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics3D.Tests;

/// <summary>The 3D colliders edited in the Scene view with Edit Collider: their dots, and what dragging each does.</summary>
public sealed partial class Physics3DTests
{
    /// <summary>
    /// Edit Collider on a box puts a dot in the middle of each face, sliding out of it, which moves that
    /// face, the far one staying, or with Alt the middle, and with Shift grows the others as much; a
    /// sphere's six set its radius; a capsule's four round its middle its radius and its two ends its
    /// height; a dot's edit of the 2D kind changes nothing.
    /// </summary>
    [Fact]
    public void EditColliderSlidesFacesAndRadii()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders3DEditing());
        foreach (ComponentId collider in new[] { _box.Id, _sphere.Id, _capsule.Id, _cylinder.Id })
        {
            Assert.Contains(_world.EditableInScene, editable => editable.Component == collider && editable.Button == Colliders3DEditing.Button);
        }

        Assert.DoesNotContain(_world.EditableInScene, editable => editable.Component == _meshCollider.Id);
        ulong boxed = Spawn(Vector3.Zero, (_box, new BoxCollider3D { Size = new Vector3(1f, 2f, 3f), Offset = new Vector3(0.5f, 0f, 0f) }));
        byte[] bytes = _world.SceneEditBytes(boxed, _box.Id)!;
        var handles = new SceneEditHandles();
        Assert.True(_world.SceneHandles(boxed, _box.Id, bytes, handles));
        Assert.Equal([new Vector3(1f, 0f, 0f), new Vector3(0.5f, 1f, 0f), new Vector3(0.5f, 0f, 1.5f), Vector3.Zero, new Vector3(0.5f, -1f, 0f), new Vector3(0.5f, 0f, -1.5f)], handles.Points);
        Assert.Equal([Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitX, -Vector3.UnitY, -Vector3.UnitZ], handles.Ways);

        BoxCollider3D Box(int face, Vector3 to, bool shift = false, bool alt = false) =>
            MemoryMarshal.Read<BoxCollider3D>(_world.SceneEdited(boxed, _box.Id, bytes, new SceneEdit(SceneEditKind.PointMoved, face, default, shift, alt) { Point = to })!);
        Assert.Equal((new Vector3(2f, 2f, 3f), new Vector3(1f, 0f, 0f)), (Box(0, new Vector3(2f, 0f, 0f)).Size, Box(0, new Vector3(2f, 0f, 0f)).Offset));
        Assert.Equal((new Vector3(3f, 2f, 3f), new Vector3(0.5f, 0f, 0f)), (Box(0, new Vector3(2f, 0f, 0f), alt: true).Size, Box(0, new Vector3(2f, 0f, 0f), alt: true).Offset));
        Assert.Equal(new Vector3(2f, 4f, 6f), Box(0, new Vector3(2f, 0f, 0f), shift: true).Size);
        Assert.Equal((new Vector3(1f, 2f, 4f), new Vector3(0.5f, 0f, -0.5f)), (Box(5, new Vector3(0f, 0f, -2.5f)).Size, Box(5, new Vector3(0f, 0f, -2.5f)).Offset));
        BoxCollider3D untouched = MemoryMarshal.Read<BoxCollider3D>(_world.SceneEdited(boxed, _box.Id, bytes, new SceneEdit(SceneEditKind.Moved, 0, Vector2.One, false, false))!);
        Assert.Equal(new Vector3(1f, 2f, 3f), untouched.Size);

        ulong ball = Spawn(Vector3.Zero, (_sphere, new SphereCollider3D { Radius = 0.5f }));
        bytes = _world.SceneEditBytes(ball, _sphere.Id)!;
        _world.SceneHandles(ball, _sphere.Id, bytes, handles);
        Assert.Equal(6, handles.Points.Count);
        Assert.Equal(new Vector3(0f, 0f, -0.5f), handles.Points[5]);
        SphereCollider3D Ball(int dot, Vector3 to, bool alt = false) =>
            MemoryMarshal.Read<SphereCollider3D>(_world.SceneEdited(ball, _sphere.Id, bytes, new SceneEdit(SceneEditKind.PointMoved, dot, default, false, alt) { Point = to })!);
        Assert.Equal((0.75f, new Vector3(0.25f, 0f, 0f)), (Ball(0, Vector3.UnitX).Radius, Ball(0, Vector3.UnitX).Offset));
        Assert.Equal((1f, Vector3.Zero), (Ball(0, Vector3.UnitX, alt: true).Radius, Ball(0, Vector3.UnitX, alt: true).Offset));
        Assert.Equal((0.75f, new Vector3(0f, -0.25f, 0f)), (Ball(4, -Vector3.UnitY).Radius, Ball(4, -Vector3.UnitY).Offset));

        ulong pill = Spawn(Vector3.Zero, (_capsule, new CapsuleCollider3D { Radius = 0.5f, Height = 2f }));
        bytes = _world.SceneEditBytes(pill, _capsule.Id)!;
        _world.SceneHandles(pill, _capsule.Id, bytes, handles);
        Assert.Equal([new Vector3(0.5f, 0f, 0f), new Vector3(0f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0f), new Vector3(0f, 0f, -0.5f), Vector3.UnitY, -Vector3.UnitY], handles.Points);
        CapsuleCollider3D Pill(int dot, Vector3 to, bool shift = false, bool alt = false) =>
            MemoryMarshal.Read<CapsuleCollider3D>(_world.SceneEdited(pill, _capsule.Id, bytes, new SceneEdit(SceneEditKind.PointMoved, dot, default, shift, alt) { Point = to })!);
        Assert.Equal((3f, 0.5f, new Vector3(0f, 0.5f, 0f)), (Pill(4, 2f * Vector3.UnitY).Height, Pill(4, 2f * Vector3.UnitY).Radius, Pill(4, 2f * Vector3.UnitY).Offset));
        Assert.Equal(0.75f, Pill(4, 2f * Vector3.UnitY, shift: true).Radius);
        Assert.Equal((4f, Vector3.Zero), (Pill(4, 2f * Vector3.UnitY, alt: true).Height, Pill(4, 2f * Vector3.UnitY, alt: true).Offset));
        Assert.Equal((0.75f, 2f, new Vector3(0f, 0f, 0.25f)), (Pill(1, Vector3.UnitZ).Radius, Pill(1, Vector3.UnitZ).Height, Pill(1, Vector3.UnitZ).Offset));
        Assert.Equal(3f, Pill(1, Vector3.UnitZ, shift: true).Height);

        // Lying along X, its radius round X and its height along it.
        Put(pill, _capsule.Id, new CapsuleCollider3D { Radius = 0.5f, Height = 2f, Direction = CapsuleDirection3D.X });
        bytes = _world.SceneEditBytes(pill, _capsule.Id)!;
        _world.SceneHandles(pill, _capsule.Id, bytes, handles);
        Assert.Equal((new Vector3(0f, 0.5f, 0f), Vector3.UnitX), (handles.Points[0], handles.Points[4]));
    }
}
