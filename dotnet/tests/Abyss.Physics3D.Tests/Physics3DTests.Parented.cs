using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics3D.Tests;

/// <summary>A body under a parent: placed, moved and written back in the parent's units, as Bevy draws it.</summary>
public sealed partial class Physics3DTests
{
    /// <summary>
    /// A body under a parent moved, turned a quarter about Z and scaled twice is where its parent puts
    /// it, its box twice as big: it falls straight down in the world, not along its parent's axes,
    /// onto ground there, its Transform written back in its parent's units.
    /// </summary>
    [Fact]
    public void ABodyUnderAParentIsWhereItsParentPutsIt()
    {
        ulong holder = Placed(new Vector3(10f, 5f, 0f), new Vector3(2f));
        Turn(holder, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f));

        // One along its parent's X: two up in the world, at (10, 7, 0).
        ulong crate = Parented(Spawn(new Vector3(1f, 0f, 0f), (_rigidbody, new Rigidbody3D { Mass = 1f, GravityScale = 1f }), (_box, CrateBox)), holder);
        Ground(new Vector3(10f, 4f, 0f), new Vector3(4f, 0.2f, 4f));

        Run(1);
        RaycastHit3D top = _physics.Raycast(new Vector3(10f, 9f, 0f), -Vector3.UnitY)!.Value;
        Assert.Equal(crate, top.Entity);
        Assert.True(top.Point.Y is > 7.5f and < 7.7f, $"the box's top is {top.Point}: 0.64 above its middle at 7, twice its 0.32");

        // Resting on the ground's top at 4.1, its middle 0.64 above: 0.26 below its parent, which is
        // 0.13 along the parent's -X in the parent's units.
        Run(180);
        Assert.True(Vector3.Distance(new Vector3(-0.13f, 0f, 0f), new Vector3(X(crate), Y(crate), Z(crate))) < 0.02f, $"rests at ({X(crate)}, {Y(crate)}, {Z(crate)}) in its parent's units");
    }

    /// <summary>
    /// A Kinematic body goes with its parent where code moves the parent; a Dynamic body under a parent
    /// stays where the world has it.
    /// </summary>
    [Fact]
    public void AKinematicBodyGoesWithItsParentAndADynamicOneStays()
    {
        ulong holder = Placed(Vector3.Zero, Vector3.One);
        ulong platform = Parented(Spawn(new Vector3(2f, 0f, 0f), (_rigidbody, new Rigidbody3D { Type = BodyType3D.Kinematic }), (_box, new BoxCollider3D { Size = new Vector3(2f, 0.2f, 2f) })), holder);
        ulong hanging = Parented(Spawn(new Vector3(-4f, 3f, 0f), (_rigidbody, new Rigidbody3D { GravityScale = 0f }), (_box, CrateBox)), holder);
        Run(1);

        Transform moved = _world.ReadTransform(holder)!.Value;
        moved.TranslationX = 5f;
        _world.WriteTransform(holder, moved);
        Run(1);

        RaycastHit3D down = _physics.Raycast(new Vector3(7f, 3f, 0f), -Vector3.UnitY)!.Value;
        Assert.Equal(platform, down.Entity);
        Assert.True(MathF.Abs(down.Point.Y - 0.1f) < 0.001f, $"{down.Point}");
        Assert.Null(_physics.Raycast(new Vector3(2f, 3f, 0f), -Vector3.UnitY));

        // Not carried: at -4 in the world still, -9 from its parent now.
        Assert.True(MathF.Abs(X(hanging) + 9f) < 0.001f && MathF.Abs(Y(hanging) - 3f) < 0.001f, $"({X(hanging)}, {Y(hanging)})");
    }

    private ulong Parented(ulong child, ulong parent)
    {
        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.SetParent(child, parent);
        _world.Apply(commands);
        _world.RunBevyFrame();
        return child;
    }
}
