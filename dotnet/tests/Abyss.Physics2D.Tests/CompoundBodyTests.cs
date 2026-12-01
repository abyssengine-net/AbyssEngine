using System.Numerics;
using System.Runtime.Intrinsics;
using Abyss.Core;

namespace Abyss.Physics2D.Tests;

/// <summary>
/// The arithmetic of a collider under a body: a Transform across X and Y, two frames one after the
/// other, a frame as a scale, a turn and a move, a shape put where its collider is on its body, and a
/// touch asked of from either side by a body or by a collider.
/// </summary>
public sealed class CompoundBodyTests
{
    /// <summary>A Transform turned 30 degrees, scaled and moved is its two axes, turned and scaled, and its place.</summary>
    [Fact]
    public void ATransformIsItsAxesAndItsPlaceAcrossXAndY()
    {
        Frame2D frame = Frame2D.Of(Placed(new Vector2(3f, -2f), 30f, new Vector2(2f, 0.5f)));

        float cos = MathF.Cos(MathF.PI / 6f);
        float sin = MathF.Sin(MathF.PI / 6f);
        Near(new Vector2(2f * cos, 2f * sin), new Vector2(frame.Xx, frame.Xy));
        Near(new Vector2(-0.5f * sin, 0.5f * cos), new Vector2(frame.Yx, frame.Yy));
        Assert.Equal((3f, -2f), (frame.X, frame.Y));
        Assert.Equal(Frame2D.Identity, Frame2D.Of(Transform.Identity));
    }

    /// <summary>
    /// A point a meter along a child turned a quarter turn and a meter across, under a parent scaled
    /// two by three and moved to (5, 5), is at (7, 8) - and the other way round it is somewhere else.
    /// </summary>
    [Fact]
    public void TwoFramesAreOneAfterTheOther()
    {
        Frame2D child = Frame2D.Of(Placed(new Vector2(1f, 0f), 90f, Vector2.One));
        Frame2D parent = Frame2D.Of(Placed(new Vector2(5f, 5f), 0f, new Vector2(2f, 3f)));

        Near(new Vector2(7f, 8f), Apply(child.Then(parent), Vector2.UnitX));
        Near(new Vector2(7f, 5f), Apply(child.Then(parent), Vector2.Zero));
        Near(new Vector2(-4f, 7f), Apply(parent.Then(child), Vector2.UnitX));
        Assert.Equal(parent, Frame2D.Identity.Then(parent));

        // Two turned and scaled are one after the other at every point.
        Frame2D inner = Frame2D.Of(Placed(new Vector2(0.5f, -1f), 30f, new Vector2(2f, 0.5f)));
        Frame2D outer = Frame2D.Of(Placed(new Vector2(-2f, 3f), 75f, new Vector2(1.5f, 3f)));
        foreach (Vector2 point in new[] { Vector2.Zero, Vector2.UnitX, Vector2.UnitY, new Vector2(-2f, 0.7f) })
        {
            Near(Apply(outer, Apply(inner, point)), Apply(inner.Then(outer), point), 0.001f);
        }
    }

    /// <summary>
    /// A frame is a scale across its own axes, a turn and a move: unturned, the numbers as they are and
    /// a flip a scale below zero; turned and flipped, a quarter turn of a scale flipped across Y.
    /// </summary>
    [Fact]
    public void AFrameIsAScaleATurnAndAMove()
    {
        Assert.Equal((new Vector2(-1f, 2f), 0f, new Vector2(4f, 5f)), new Frame2D(-1f, 0f, 0f, 2f, 4f, 5f).Parts());

        (Vector2 scale, float angle, Vector2 offset) = new Frame2D(0f, 2f, 3f, 0f, 1f, 1f).Parts();
        Near(new Vector2(2f, -3f), scale);
        Assert.Equal(MathF.PI / 2f, angle, 0.0001f);
        Assert.Equal(Vector2.One, offset);

        (Vector2 turned, float by, _) = Frame2D.Of(Placed(Vector2.Zero, 135f, new Vector2(0.5f, 4f))).Parts();
        Near(new Vector2(0.5f, 4f), turned);
        Assert.Equal(135f * (MathF.PI / 180f), by, 0.0001f);

        Assert.Equal((new Vector2(0f, 2f), 0f, Vector2.Zero), new Frame2D(0f, 0f, 0f, 2f, 0f, 0f).Parts());
        Assert.Equal((new Vector2(0f, 2f), 0f, Vector2.Zero), new Frame2D(0f, 0f, 2f, 0f, 0f, 0f).Parts());
    }

    /// <summary>
    /// A shape put a quarter turn round and moved to (2, 3): a box's middle moved and the box turned,
    /// a circle's middle, a capsule's two, a polygon's points; and not moved at all, the same shape.
    /// </summary>
    [Fact]
    public void AShapeIsPutWhereItsColliderIsOnItsBody()
    {
        const float Quarter = MathF.PI / 2f;
        var to = new Vector2(2f, 3f);

        ShapeSpec box = new ShapeSpec(ShapeKind.Box, 0.5f, 0.25f, 1f, 0f, 0f, false, default, []) { Angle = 0.25f }.Placed(Quarter, to);
        Assert.Equal((0.5f, 0.25f), (box.A, box.B));
        Near(new Vector2(2f, 4f), new Vector2(box.C, box.D));
        Assert.Equal(Quarter + 0.25f, box.Angle, 0.0001f);

        ShapeSpec circle = new ShapeSpec(ShapeKind.Circle, 1f, 0f, 0f, 0f, 0.3f, false, default, []).Placed(Quarter, to);
        Near(new Vector2(2f, 4f), new Vector2(circle.A, circle.B));
        Assert.Equal(0.3f, circle.Radius);

        ShapeSpec capsule = new ShapeSpec(ShapeKind.Capsule, 1f, 0f, -1f, 0f, 0.2f, false, default, []).Placed(Quarter, to);
        Near(new Vector2(2f, 4f), new Vector2(capsule.A, capsule.B));
        Near(new Vector2(2f, 2f), new Vector2(capsule.C, capsule.D));

        var points = new[] { new Vector2(1f, 0f), new Vector2(0f, 1f) };
        foreach (ShapeKind kind in new[] { ShapeKind.Polygon, ShapeKind.Edge })
        {
            ShapeSpec placed = new ShapeSpec(kind, 0f, 0f, 0f, 0f, 0f, false, default, points).Placed(Quarter, to);
            Near(new Vector2(2f, 4f), placed.Points[0]);
            Near(new Vector2(1f, 3f), placed.Points[1]);
        }

        Assert.Equal(new Vector2(1f, 0f), points[0]);
        ShapeSpec still = new(ShapeKind.Polygon, 0f, 0f, 0f, 0f, 0f, false, default, points);
        Assert.Same(still, still.Placed(0f, Vector2.Zero));
        Assert.NotEqual(still, still with { Collider = 7 });
        Assert.NotEqual(still, still with { Category = 2 });
        Assert.NotEqual(still, still with { Mask = 2 });
        Assert.NotEqual(still, still with { Angle = 1f });
    }

    /// <summary>
    /// A touch asked of by either body, or by either collider, says the other body, the other collider
    /// and the normal toward the one asking; a trigger involves the trigger, the body and its collider.
    /// </summary>
    [Fact]
    public void ATouchIsAskedOfFromEitherSideByABodyOrACollider()
    {
        var touch = new Collision2D(1, 2, 10, 20, Vector2.Zero, Vector2.UnitY);

        Assert.Equal([2ul, 2ul, 1ul, 1ul], new ulong[] { 1, 10, 2, 20 }.Select(touch.Other));
        Assert.Equal([20ul, 20ul, 10ul, 10ul], new ulong[] { 1, 10, 2, 20 }.Select(touch.OtherCollider));
        Assert.Equal([-Vector2.UnitY, -Vector2.UnitY, Vector2.UnitY, Vector2.UnitY], new ulong[] { 1, 10, 2, 20 }.Select(touch.NormalToward));
        Assert.All(new ulong[] { 1, 2, 10, 20 }, entity => Assert.True(touch.Involves(entity)));
        Assert.False(touch.Involves(3));

        var into = new Trigger2D(5, 2, 20);
        Assert.All(new ulong[] { 5, 2, 20 }, entity => Assert.True(into.Involves(entity)));
        Assert.False(into.Involves(10));
    }

    private static Transform Placed(Vector2 at, float degrees, Vector2 scale)
    {
        Transform placed = Transform.Identity;
        placed.TranslationX = at.X;
        placed.TranslationY = at.Y;
        placed.ScaleX = scale.X;
        placed.ScaleY = scale.Y;
        float half = degrees * (MathF.PI / 360f);
        placed.Rotation = new System.Numerics.Quaternion(0f, 0f, MathF.Sin(half), MathF.Cos(half));
        return placed;
    }

    private static Vector2 Apply(in Frame2D frame, Vector2 point) =>
        new((frame.Xx * point.X) + (frame.Yx * point.Y) + frame.X, (frame.Xy * point.X) + (frame.Yy * point.Y) + frame.Y);

    private static void Near(Vector2 expected, Vector2 actual, float within = 0.0001f) =>
        Assert.True(Vector2.Distance(expected, actual) <= within, $"{actual} is not within {within} of {expected}");
}
