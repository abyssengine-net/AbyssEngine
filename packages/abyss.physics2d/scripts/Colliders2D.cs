using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>
/// A box an entity meets things with: on its <see cref="Rigidbody2D"/>, or the nearest one above it,
/// or ground where there is none. The other colliders are on a body the same way.
/// Its size and place in the entity's own units, scaled with it.
/// </summary>
[AbyssComponent(Page = "manual/physics-2d/bodies#box-collider-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct BoxCollider2D
{
    /// <summary>How wide and high it is.</summary>
    [Tooltip("How wide and high it is, in the entity's own units.")]
    public Vector2 Size = new(1f, 1f);

    /// <summary>Where its middle is, from the entity's.</summary>
    [Tooltip("Where its middle is, from the entity's.")]
    public Vector2 Offset;

    /// <summary>How round its corners are: the box grows by it all round.</summary>
    [Tooltip("How round its corners are: the box grows by this all round.")]
    public float EdgeRadius;

    /// <summary>Whether it meets nothing and is told of what enters it.</summary>
    [Tooltip("A trigger meets nothing, and is told of what enters it.")]
    public bool IsTrigger;

    /// <summary>What it is made of; none for Physics 2D's settings' default.</summary>
    [Tooltip("What it is made of; none for Physics 2D's Default Material.")]
    public AssetRef<PhysicsMaterial2D> Material;

    /// <summary>How heavy it is for its size, in kilograms a square meter: what its body's mass is worked out from where its Rigidbody 2D says Use Auto Mass.</summary>
    [Tooltip("How heavy it is for its size, in kilograms a square meter: what its body's mass is made of where the Rigidbody 2D says Use Auto Mass.")]
    public float Density = 1f;
}

/// <summary>A circle an entity meets things with, scaled by the larger of the entity's X and Y.</summary>
[AbyssComponent(Page = "manual/physics-2d/bodies#circle-collider-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct CircleCollider2D
{
    /// <summary>How far its edge is from its middle.</summary>
    [Tooltip("How far its edge is from its middle, in the entity's own units.")]
    public float Radius = 0.5f;

    /// <summary>Where its middle is, from the entity's.</summary>
    [Tooltip("Where its middle is, from the entity's.")]
    public Vector2 Offset;

    /// <summary>Whether it meets nothing and is told of what enters it.</summary>
    [Tooltip("A trigger meets nothing, and is told of what enters it.")]
    public bool IsTrigger;

    /// <summary>What it is made of; none for Physics 2D's settings' default.</summary>
    [Tooltip("What it is made of; none for Physics 2D's Default Material.")]
    public AssetRef<PhysicsMaterial2D> Material;

    /// <summary>How heavy it is for its size, in kilograms a square meter: what its body's mass is worked out from where its Rigidbody 2D says Use Auto Mass.</summary>
    [Tooltip("How heavy it is for its size, in kilograms a square meter: what its body's mass is made of where the Rigidbody 2D says Use Auto Mass.")]
    public float Density = 1f;
}

/// <summary>Which way a capsule stands: <see cref="CapsuleCollider2D.Direction"/>.</summary>
public enum CapsuleDirection2D
{
    /// <summary>Upright, its round ends at the top and the bottom.</summary>
    Vertical = 0,

    /// <summary>Lying, its round ends at the left and the right.</summary>
    Horizontal = 1,
}

/// <summary>A capsule an entity meets things with: a box with round ends, a character's.</summary>
[AbyssComponent(Page = "manual/physics-2d/bodies#capsule-collider-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct CapsuleCollider2D
{
    /// <summary>How wide and high it is, round ends and all.</summary>
    [Tooltip("How wide and high it is, round ends and all, in the entity's own units.")]
    public Vector2 Size = new(0.5f, 1f);

    /// <summary>Which way it stands.</summary>
    [Tooltip("Which way it stands: its round ends at the top and bottom, or the sides.")]
    public CapsuleDirection2D Direction = CapsuleDirection2D.Vertical;

    /// <summary>Where its middle is, from the entity's.</summary>
    [Tooltip("Where its middle is, from the entity's.")]
    public Vector2 Offset;

    /// <summary>Whether it meets nothing and is told of what enters it.</summary>
    [Tooltip("A trigger meets nothing, and is told of what enters it.")]
    public bool IsTrigger;

    /// <summary>What it is made of; none for Physics 2D's settings' default.</summary>
    [Tooltip("What it is made of; none for Physics 2D's Default Material.")]
    public AssetRef<PhysicsMaterial2D> Material;

    /// <summary>How heavy it is for its size, in kilograms a square meter: what its body's mass is worked out from where its Rigidbody 2D says Use Auto Mass.</summary>
    [Tooltip("How heavy it is for its size, in kilograms a square meter: what its body's mass is made of where the Rigidbody 2D says Use Auto Mass.")]
    public float Density = 1f;
}

/// <summary>
/// A shape of up to 64 corners an entity meets things with, in order round it, concave or convex: cut
/// into the convex pieces of eight corners at most Box2D's polygons are, its hollows left out. One
/// whose sides cross is its corners' hull; fewer than three, or three in a line, meet nothing.
/// </summary>
[AbyssComponent(Page = "manual/physics-2d/bodies#polygon-collider-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct PolygonCollider2D
{
    /// <summary>Its corners, in order round it, in the entity's own units.</summary>
    [Tooltip("Its corners, in order round it, in the entity's own units: a hollow between them is left out.")]
    public FixedList64<Vector2> Points = [new(-0.5f, -0.5f), new(0.5f, -0.5f), new(0.5f, 0.5f), new(-0.5f, 0.5f)];

    /// <summary>Where its points are from, from the entity's middle.</summary>
    [Tooltip("Where its points are from, from the entity's middle.")]
    public Vector2 Offset;

    /// <summary>How round its corners are: the shape grows by it all round.</summary>
    [Tooltip("How round its corners are: the shape grows by this all round.")]
    public float EdgeRadius;

    /// <summary>Whether it meets nothing and is told of what enters it.</summary>
    [Tooltip("A trigger meets nothing, and is told of what enters it.")]
    public bool IsTrigger;

    /// <summary>What it is made of; none for Physics 2D's settings' default.</summary>
    [Tooltip("What it is made of; none for Physics 2D's Default Material.")]
    public AssetRef<PhysicsMaterial2D> Material;

    /// <summary>How heavy it is for its size, in kilograms a square meter: what its body's mass is worked out from where its Rigidbody 2D says Use Auto Mass.</summary>
    [Tooltip("How heavy it is for its size, in kilograms a square meter: what its body's mass is made of where the Rigidbody 2D says Use Auto Mass.")]
    public float Density = 1f;
}

/// <summary>
/// The outline of the Tilemap on its entity, which it meets things with: a loop round each region of
/// solid tiles joined by their sides, each straight run of it one edge - no seam between two tiles for
/// what slides along it to catch on - and the top of each row of one-way tiles, met from above
/// alone. Which a tile is, Solid, None or One-Way, its slice says, as the Tile Palette sets it; made
/// again as the tiles change.
/// </summary>
/// <remarks>
/// Its one-way tiles are a one-way platform as a Platform Effector 2D on its entity says, or met
/// from along its entity's up, half round, where it has none; its solid tiles are met from every side
/// whatever the effector says.
/// </remarks>
[AbyssComponent(Page = "manual/physics-2d/bodies#tilemap-collider-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct TilemapCollider2D
{
    /// <summary>Whether it meets nothing and is told of what crosses its outline.</summary>
    [Tooltip("A trigger meets nothing, and is told of what crosses its outline.")]
    public bool IsTrigger;

    /// <summary>What it is made of; none for Physics 2D's settings' default.</summary>
    [Tooltip("What it is made of; none for Physics 2D's Default Material.")]
    public AssetRef<PhysicsMaterial2D> Material;
}

/// <summary>A line of edges an entity meets things with, one way or the other: ground's outline, a slope, a ledge.</summary>
[AbyssComponent(Page = "manual/physics-2d/bodies#edge-collider-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct EdgeCollider2D
{
    /// <summary>The points the line goes through, in order, in the entity's own units.</summary>
    [Tooltip("The points the line goes through, in order, in the entity's own units.")]
    public FixedList32<Vector2> Points = [new(-0.5f, 0f), new(0.5f, 0f)];

    /// <summary>Where its points are from, from the entity's middle.</summary>
    [Tooltip("Where its points are from, from the entity's middle.")]
    public Vector2 Offset;

    /// <summary>Whether it meets nothing and is told of what enters it.</summary>
    [Tooltip("A trigger meets nothing, and is told of what crosses it.")]
    public bool IsTrigger;

    /// <summary>What it is made of; none for Physics 2D's settings' default.</summary>
    [Tooltip("What it is made of; none for Physics 2D's Default Material.")]
    public AssetRef<PhysicsMaterial2D> Material;
}
