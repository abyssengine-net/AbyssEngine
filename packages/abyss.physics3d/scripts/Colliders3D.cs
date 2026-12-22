using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>
/// A box an entity meets things with: on its <see cref="Rigidbody3D"/>, or the nearest one above it,
/// or ground where there is none. The other colliders are on a body the same way. Its size and place
/// in the entity's own units, scaled with it.
/// </summary>
[AbyssComponent(Page = "manual/physics-3d/bodies#box-collider-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct BoxCollider3D
{
    /// <summary>How wide, high and deep it is.</summary>
    [Tooltip("How wide, high and deep it is, in the entity's own units.")]
    public Vector3 Size = new(1f, 1f, 1f);

    /// <summary>Where its middle is, from the entity's.</summary>
    [Tooltip("Where its middle is, from the entity's.")]
    public Vector3 Offset;

    /// <summary>Whether it meets nothing.</summary>
    [Tooltip("A trigger meets nothing.")]
    public bool IsTrigger;

    /// <summary>What it is made of; none for Physics 3D's settings' default.</summary>
    [Tooltip("What it is made of; none for Physics 3D's Default Material.")]
    public AssetRef<PhysicsMaterial3D> Material;

    /// <summary>How heavy it is for its size, in kilograms a cubic meter: what its body's mass is worked out from where its Rigidbody 3D says Use Auto Mass.</summary>
    [Tooltip("How heavy it is for its size, in kilograms a cubic meter: what its body's mass is made of where the Rigidbody 3D says Use Auto Mass.")]
    public float Density = 1f;
}

/// <summary>A ball an entity meets things with, scaled by the largest of the entity's scales.</summary>
[AbyssComponent(Page = "manual/physics-3d/bodies#sphere-collider-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct SphereCollider3D
{
    /// <summary>How far its surface is from its middle.</summary>
    [Tooltip("How far its surface is from its middle, in the entity's own units.")]
    public float Radius = 0.5f;

    /// <summary>Where its middle is, from the entity's.</summary>
    [Tooltip("Where its middle is, from the entity's.")]
    public Vector3 Offset;

    /// <summary>Whether it meets nothing.</summary>
    [Tooltip("A trigger meets nothing.")]
    public bool IsTrigger;

    /// <summary>What it is made of; none for Physics 3D's settings' default.</summary>
    [Tooltip("What it is made of; none for Physics 3D's Default Material.")]
    public AssetRef<PhysicsMaterial3D> Material;

    /// <summary>How heavy it is for its size, in kilograms a cubic meter: what its body's mass is worked out from where its Rigidbody 3D says Use Auto Mass.</summary>
    [Tooltip("How heavy it is for its size, in kilograms a cubic meter: what its body's mass is made of where the Rigidbody 3D says Use Auto Mass.")]
    public float Density = 1f;
}

/// <summary>Which of the entity's own axes a capsule lies along: <see cref="CapsuleCollider3D.Direction"/>.</summary>
public enum CapsuleDirection3D
{
    /// <summary>Along X.</summary>
    X = 0,

    /// <summary>Along Y: upright, a character's.</summary>
    Y = 1,

    /// <summary>Along Z.</summary>
    Z = 2,
}

/// <summary>
/// A capsule an entity meets things with: a cylinder with a half ball at each end, a character's. Its
/// radius is scaled by the larger of the entity's scales across it, its height by the scale along it.
/// </summary>
[AbyssComponent(Page = "manual/physics-3d/bodies#capsule-collider-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct CapsuleCollider3D
{
    /// <summary>How far its surface is from the line down its middle.</summary>
    [Tooltip("How far its surface is from the line down its middle, in the entity's own units.")]
    public float Radius = 0.5f;

    /// <summary>How long it is end to end, its round ends among it; a ball where no longer than it is wide.</summary>
    [Tooltip("How long it is end to end, round ends and all, in the entity's own units.")]
    public float Height = 2f;

    /// <summary>Which of the entity's own axes it lies along.</summary>
    [Tooltip("Which of the entity's own axes it lies along: Y stands it upright.")]
    public CapsuleDirection3D Direction = CapsuleDirection3D.Y;

    /// <summary>Where its middle is, from the entity's.</summary>
    [Tooltip("Where its middle is, from the entity's.")]
    public Vector3 Offset;

    /// <summary>Whether it meets nothing.</summary>
    [Tooltip("A trigger meets nothing.")]
    public bool IsTrigger;

    /// <summary>What it is made of; none for Physics 3D's settings' default.</summary>
    [Tooltip("What it is made of; none for Physics 3D's Default Material.")]
    public AssetRef<PhysicsMaterial3D> Material;

    /// <summary>How heavy it is for its size, in kilograms a cubic meter: what its body's mass is worked out from where its Rigidbody 3D says Use Auto Mass.</summary>
    [Tooltip("How heavy it is for its size, in kilograms a cubic meter: what its body's mass is made of where the Rigidbody 3D says Use Auto Mass.")]
    public float Density = 1f;
}

/// <summary>Which of the entity's own axes a cylinder lies along: <see cref="CylinderCollider3D.Direction"/>.</summary>
public enum CylinderDirection3D
{
    /// <summary>Along X.</summary>
    X = 0,

    /// <summary>Along Y: upright, standing on an end.</summary>
    Y = 1,

    /// <summary>Along Z.</summary>
    Z = 2,
}

/// <summary>
/// A cylinder an entity meets things with: flat at each end, so it stands on an end and rolls on its
/// side, as a barrel, a wheel or a pillar does; and a character's that stands on a ledge's edge while
/// any of it is over it, where a capsule's round foot rolls off it or up it. Its radius is scaled by
/// the larger of the entity's scales across it, its height by the scale along it.
/// </summary>
[AbyssComponent(Page = "manual/physics-3d/bodies#cylinder-collider-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct CylinderCollider3D
{
    /// <summary>How far its side is from the line down its middle.</summary>
    [Tooltip("How far its side is from the line down its middle, in the entity's own units.")]
    public float Radius = 0.5f;

    /// <summary>How long it is from one flat end to the other.</summary>
    [Tooltip("How long it is from one flat end to the other, in the entity's own units.")]
    public float Height = 2f;

    /// <summary>Which of the entity's own axes it lies along.</summary>
    [Tooltip("Which of the entity's own axes it lies along: Y stands it upright.")]
    public CylinderDirection3D Direction = CylinderDirection3D.Y;

    /// <summary>Where its middle is, from the entity's.</summary>
    [Tooltip("Where its middle is, from the entity's.")]
    public Vector3 Offset;

    /// <summary>Whether it meets nothing.</summary>
    [Tooltip("A trigger meets nothing.")]
    public bool IsTrigger;

    /// <summary>What it is made of; none for Physics 3D's settings' default.</summary>
    [Tooltip("What it is made of; none for Physics 3D's Default Material.")]
    public AssetRef<PhysicsMaterial3D> Material;

    /// <summary>How heavy it is for its size, in kilograms a cubic meter: what its body's mass is worked out from where its Rigidbody 3D says Use Auto Mass.</summary>
    [Tooltip("How heavy it is for its size, in kilograms a cubic meter: what its body's mass is made of where the Rigidbody 3D says Use Auto Mass.")]
    public float Density = 1f;
}

/// <summary>
/// The entity's own mesh, as what it meets things with: its triangles, where it is ground or on a body
/// that moves only as it is moved, or its hull - the smallest convex shape round it, what Convex makes
/// it - on a Dynamic body and as a trigger, triangles having no inside to weigh or to be in, which the
/// Inspector says. Scaled, turned and flipped with the entity; it meets nothing where the entity
/// carries no mesh.
/// </summary>
/// <remarks>
/// The mesh's corners and triangles are read once each time the game plays, and made a shape once for
/// every collider of that mesh. Triangles meet things on their front, the side their corners go round
/// counter-clockwise from, so what falls on a floor's underside passes through it; and a hull is no more
/// than 256 corners, a mesh of more held by those furthest out.
/// </remarks>
[AbyssComponent(Page = "manual/physics-3d/bodies#mesh-collider-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct MeshCollider3D
{
    /// <summary>Whether it is its mesh's hull rather than its triangles, as it always is on a Dynamic body and as a trigger.</summary>
    [Tooltip("Its mesh's hull, the smallest convex shape round it, rather than its triangles: what it always is on a Dynamic body and as a trigger.")]
    public bool Convex;

    /// <summary>Whether it meets nothing.</summary>
    [Tooltip("A trigger meets nothing.")]
    public bool IsTrigger;

    /// <summary>What it is made of; none for Physics 3D's settings' default.</summary>
    [Tooltip("What it is made of; none for Physics 3D's Default Material.")]
    public AssetRef<PhysicsMaterial3D> Material;

    /// <summary>How heavy its hull is for its size, in kilograms a cubic meter: what its body's mass is worked out from where its Rigidbody 3D says Use Auto Mass.</summary>
    [Tooltip("How heavy its hull is for its size, in kilograms a cubic meter: what its body's mass is made of where the Rigidbody 3D says Use Auto Mass. Triangles weigh nothing.")]
    public float Density = 1f;
}

/// <summary>
/// The ground of the entity's own Terrain, as what it meets things with: every one of its heights, as
/// drawn, scaled, turned and flipped with the entity. Ground, or on a body that moves only as it is
/// moved; on a Dynamic body it meets nothing, a terrain having no inside to weigh, which the Inspector
/// says, and so where the entity has no Terrain.
/// </summary>
/// <remarks>
/// The ground is made a shape once, and again only as it changes: as its file is read anew, or the
/// Terrain's Size changes. It meets things from above alone, so what is under it falls on.
/// </remarks>
[AbyssComponent(Page = "manual/physics-3d/bodies#terrain-collider-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct TerrainCollider3D
{
    /// <summary>What it is made of; none for Physics 3D's settings' default.</summary>
    [Tooltip("What it is made of; none for Physics 3D's Default Material.")]
    public AssetRef<PhysicsMaterial3D> Material;
}
