using System.Numerics;
using System.Runtime.Intrinsics;
using Abyss.Core;

namespace Abyss.Physics2D.Tests;

/// <summary>
/// The colliders that stand still in 2D, as convex outlines for a navmesh's bake (<see cref="IStaticGeometry2D"/>):
/// ground and what is on a Static body, each shape where its entity puts it, counter-clockwise; what
/// is on a body that moves, and a trigger, left out; and whether a Tilemap's tiles are met.
/// </summary>
public sealed partial class Physics2DTests
{
    /// <summary>
    /// Ground's box is its four corners about where it stands; a crate on a Dynamic body and a trigger
    /// are left out; a box under a Static body is in; a mirrored box is still wound counter-clockwise.
    /// </summary>
    [Fact]
    public void TheCollidersThatStandStillAreGivenAsOutlines()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders2DGeometry());
        IStaticGeometry2D statics = _world.Services.Get<IStaticGeometry2D>();

        ulong ground = Ground(new Vector2(1f, -1f), new Vector2(4f, 2f));
        ulong crate = Crate(new Vector2(0f, 3f));
        ulong trigger = Spawn(new Vector2(5f, 0f), (_box, new BoxCollider2D { IsTrigger = true }));
        ulong wall = Spawn(new Vector2(-5f, 0f), (_rigidbody, new Rigidbody2D { Type = BodyType2D.Static }));
        ulong brick = Under(wall, new Vector2(0f, 1f), (_box, new BoxCollider2D { Size = Vector2.One }));
        ulong mirrored = Mirrored(new Vector2(8f, 0f), (_box, new BoxCollider2D { Size = new Vector2(2f, 1f) }));

        IReadOnlyList<Vector2[]> still = statics.StaticOutlines(_world, [ground, crate, trigger, wall, brick, mirrored]);
        Assert.Equal(3, still.Count);
        Bounded((-1f, 3f, -2f, 0f), still[0]);
        Bounded((-5.5f, -4.5f, 0.5f, 1.5f), still[1]);
        Bounded((7f, 9f, -0.5f, 0.5f), still[2]);
        Assert.All(still, outline => Assert.True(Area(outline) > 0f, "wound counter-clockwise"));
    }

    /// <summary>
    /// A circle is eight corners whose sides touch its round, its radius scaled by the larger of its
    /// entity's X and Y; a capsule four corners round each end, as tall as it is; a rounded box eight
    /// whose sides touch its corners; a concave polygon its convex pieces; an edge a thin strip.
    /// </summary>
    [Fact]
    public void RoundAndBentShapesAreOutlinesAroundThem()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders2DGeometry());
        IStaticGeometry2D statics = _world.Services.Get<IStaticGeometry2D>();

        ulong ball = Scaled(new Vector2(3f, 0f), new Vector2(1f, 2f), (_circle, new CircleCollider2D { Radius = 0.5f }));
        Vector2[] round = Assert.Single(statics.StaticOutlines(_world, [ball]));
        Assert.Equal(8, round.Length);
        for (int at = 0; at < 8; at++)
        {
            Vector2 middle = (round[at] + round[(at + 1) % 8]) / 2f;
            Assert.Equal(1f, Vector2.Distance(middle, new Vector2(3f, 0f)), 4);
        }

        ulong pill = Spawn(new Vector2(-3f, 0f), (_capsule, new CapsuleCollider2D { Size = new Vector2(1f, 3f) }));
        Vector2[] capsule = Assert.Single(statics.StaticOutlines(_world, [pill]));
        Assert.Equal(8, capsule.Length);
        Bounded((-3.5f, -2.5f, -1.5f, 1.5f), capsule);

        // Two units straight between its ends, and round each end half an octagon whose sides touch it.
        float ends = 8f * MathF.Tan(MathF.PI / 8f) * 0.5f * 0.5f;
        Assert.Equal(2f + ends, Area(capsule), 3);

        ulong lying = Spawn(new Vector2(0f, 6f), (_capsule, new CapsuleCollider2D { Size = new Vector2(3f, 1f), Direction = CapsuleDirection2D.Horizontal }));
        Vector2[] across = Assert.Single(statics.StaticOutlines(_world, [lying]));
        Bounded((-1.5f, 1.5f, 5.5f, 6.5f), across);
        Assert.Equal(2f + ends, Area(across), 3);

        ulong rounded = Spawn(new Vector2(0f, -6f), (_box, new BoxCollider2D { Size = new Vector2(2f, 2f), EdgeRadius = 0.5f }));
        Vector2[] grown = Assert.Single(statics.StaticOutlines(_world, [rounded]));
        Assert.Equal(8, grown.Length);
        Bounded((-1.5f, 1.5f, -7.5f, -4.5f), grown);

        // Three by three, less a corner off each whose cut touches the round: its legs a radius times two less the root of two.
        float leg = 0.5f * (2f - MathF.Sqrt(2f));
        Assert.Equal(9f - (4f * leg * leg / 2f), Area(grown), 3);

        // An L: concave, so more than one piece, each convex.
        ulong bent = Spawn(new Vector2(10f, 0f), (_polygon, new PolygonCollider2D
        {
            Points = [new(0f, 0f), new(3f, 0f), new(3f, 1f), new(1f, 1f), new(1f, 3f), new(0f, 3f)],
        }));
        IReadOnlyList<Vector2[]> pieces = statics.StaticOutlines(_world, [bent]);
        Assert.True(pieces.Count > 1, $"cut into pieces: {pieces.Count}");
        Assert.Equal(5f, pieces.Sum(Area), 3);
        Assert.All(pieces, piece => Assert.InRange(piece.Length, 3, 8));

        ulong line = Spawn(new Vector2(0f, 10f), (_edge, new EdgeCollider2D { Points = [new(0f, 0f), new(2f, 0f), new(2f, 2f)] }));
        IReadOnlyList<Vector2[]> strips = statics.StaticOutlines(_world, [line]);
        Assert.Equal(2, strips.Count);
        Bounded((0f, 2f, 10f - Colliders2DGeometry.EdgeReach, 10f + Colliders2DGeometry.EdgeReach), strips[0]);
    }

    /// <summary>A Tilemap Collider 2D that stands still meets its tiles; a trigger's, or one on a Dynamic body, does not; nor does an entity with none.</summary>
    [Fact]
    public void ATilemapsTilesAreMetWhereItsColliderStandsStill()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders2DGeometry());
        IStaticGeometry2D statics = _world.Services.Get<IStaticGeometry2D>();
        ComponentType<TilemapCollider2D> tiled = _world.Component<TilemapCollider2D>();

        ulong walls = Spawn(Vector2.Zero, (tiled, new TilemapCollider2D()));
        ulong ghostly = Spawn(Vector2.Zero, (tiled, new TilemapCollider2D { IsTrigger = true }));
        ulong falling = Spawn(Vector2.Zero, (_rigidbody, new Rigidbody2D { Type = BodyType2D.Dynamic }), (tiled, new TilemapCollider2D()));
        ulong plain = Ground(Vector2.Zero, Vector2.One);

        Assert.True(statics.MeetsTiles(_world, walls));
        Assert.False(statics.MeetsTiles(_world, ghostly));
        Assert.False(statics.MeetsTiles(_world, falling));
        Assert.False(statics.MeetsTiles(_world, plain));
    }

    /// <summary>An entity at <paramref name="at"/>, scaled by <paramref name="scale"/>.</summary>
    private ulong Scaled<TA>(Vector2 at, Vector2 scale, (ComponentType<TA> Type, TA Value) a)
        where TA : unmanaged
    {
        ulong entity = Spawn(at, a);
        Transform placed = Transform.Identity;
        (placed.TranslationX, placed.TranslationY, placed.ScaleX, placed.ScaleY) = (at.X, at.Y, scale.X, scale.Y);
        _world.WriteTransform(entity, placed);
        _world.RunBevyFrame();
        return entity;
    }

    /// <summary>An entity at <paramref name="at"/>, mirrored across X.</summary>
    private ulong Mirrored<TA>(Vector2 at, (ComponentType<TA> Type, TA Value) a)
        where TA : unmanaged =>
        Scaled(at, new Vector2(-1f, 1f), a);

    /// <summary>That an outline reaches from <paramref name="expected"/>'s left to its right and its bottom to its top.</summary>
    private static void Bounded((float Left, float Right, float Bottom, float Top) expected, Vector2[] outline)
    {
        Assert.Equal(expected.Left, outline.Min(point => point.X), 4);
        Assert.Equal(expected.Right, outline.Max(point => point.X), 4);
        Assert.Equal(expected.Bottom, outline.Min(point => point.Y), 4);
        Assert.Equal(expected.Top, outline.Max(point => point.Y), 4);
    }

    private static float Area(Vector2[] outline)
    {
        float twice = 0f;
        for (int at = 0; at < outline.Length; at++)
        {
            Vector2 a = outline[at];
            Vector2 b = outline[(at + 1) % outline.Length];
            twice += (a.X * b.Y) - (b.X * a.Y);
        }

        return twice / 2f;
    }
}
