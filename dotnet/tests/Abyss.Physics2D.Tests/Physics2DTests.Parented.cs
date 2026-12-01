using System.Numerics;
using System.Runtime.Intrinsics;
using Abyss.Core;

namespace Abyss.Physics2D.Tests;

/// <summary>A body under a parent: placed, moved and written back in the parent's units, as Bevy draws it.</summary>
public sealed partial class Physics2DTests
{
    /// <summary>
    /// A body under a parent moved, turned a quarter and scaled twice is where its parent puts it, its
    /// box twice as big: it falls straight down in the world, not along its parent's axes, onto
    /// ground there, its Transform written back in its parent's units.
    /// </summary>
    [Fact]
    public void ABodyUnderAParentIsWhereItsParentPutsIt()
    {
        ulong holder = Placed(new Vector2(10f, 5f));
        Turn(holder, 90f);
        Scale(holder, 2f, 2f);

        // One along its parent's X: two up in the world, at (10, 7).
        ulong crate = Under(holder, new Vector2(1f, 0f), (_rigidbody, new Rigidbody2D { Mass = 1f, GravityScale = 1f }), (_box, CrateBox));
        Ground(new Vector2(10f, 4f), new Vector2(4f, 0.2f));

        Run(1);
        RaycastHit2D top = _physics.Raycast(new Vector2(10f, 9f), -Vector2.UnitY)!.Value;
        Assert.Equal(crate, top.Entity);
        Assert.True(top.Point.Y is > 7.5f and < 7.7f, $"the box's top is {top.Point}: 0.64 above its middle at 7, twice its 0.32");

        // Resting on the ground's top at 4.1, its middle 0.64 above: 0.26 below its parent, which is
        // 0.13 along the parent's -X in the parent's units.
        Run(180);
        Transform rested = _world.ReadTransform(crate)!.Value;
        Near(new Vector2(-0.13f, 0f), new Vector2(rested.TranslationX, rested.TranslationY), 0.02f);
    }

    /// <summary>
    /// A Kinematic body goes with its parent where code moves the parent, and a crate falling onto
    /// where it now is lands on it; a Dynamic body under a parent stays where the world has it.
    /// </summary>
    [Fact]
    public void AKinematicBodyGoesWithItsParentAndADynamicOneStays()
    {
        ulong holder = Placed(Vector2.Zero);
        ulong platform = Under(holder, new Vector2(2f, 0f), (_rigidbody, new Rigidbody2D { Type = BodyType2D.Kinematic }), (_box, new BoxCollider2D { Size = new Vector2(2f, 0.2f) }));
        ulong hanging = Under(holder, new Vector2(-4f, 3f), (_rigidbody, new Rigidbody2D { GravityScale = 0f }), (_box, CrateBox));
        Run(1);

        Transform moved = _world.ReadTransform(holder)!.Value;
        moved.TranslationX = 5f;
        _world.WriteTransform(holder, moved);
        Run(1);

        RaycastHit2D down = _physics.Raycast(new Vector2(7f, 3f), -Vector2.UnitY)!.Value;
        Assert.Equal(platform, down.Entity);
        Near(new Vector2(7f, 0.1f), down.Point);
        Assert.Null(_physics.Raycast(new Vector2(2f, 3f), -Vector2.UnitY));

        // Not carried: at -4 in the world still, -9 from its parent now.
        Transform stayed = _world.ReadTransform(hanging)!.Value;
        Near(new Vector2(-9f, 3f), new Vector2(stayed.TranslationX, stayed.TranslationY));
    }

    /// <summary>
    /// A body turned half about Y to face the other way keeps that turn as it is turned about Z by the
    /// step, rather than having it dropped.
    /// </summary>
    [Fact]
    public void ABodyTurnedAboutYKeepsTheTurn()
    {
        ulong facing = Spawn(Vector2.Zero, (_rigidbody, new Rigidbody2D { GravityScale = 0f, AngularDamping = 0f, AngularVelocity = 90f }), (_box, CrateBox));
        Transform turned = _world.ReadTransform(facing)!.Value;
        turned.Rotation = new System.Numerics.Quaternion(0f, 1f, 0f, 0f);
        _world.WriteTransform(facing, turned);
        _world.RunBevyFrame();

        Run(30);
        Transform after = _world.ReadTransform(facing)!.Value;
        float aboutXAndY = MathF.Sqrt((after.RotationX * after.RotationX) + (after.RotationY * after.RotationY));
        Assert.True(aboutXAndY > 0.99f, $"{after.Rotation} keeps its half turn about an axis across X and Y");
        Assert.True(MathF.Abs(after.RotationY) < 0.99f, $"{after.Rotation} was turned about Z too");
    }
}
