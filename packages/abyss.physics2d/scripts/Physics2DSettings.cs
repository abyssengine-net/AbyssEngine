using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>
/// Physics 2D's settings, a page of Project Settings: the pull on every body, how many times Box2D
/// works each step out, what queries find, and which layers' bodies meet which. Kept in
/// <c>settings/physics-2d.json</c>, which a built game's pack carries; a game reads them with
/// <c>Res&lt;Physics2DSettings&gt;</c>, and may change them for the run.
/// </summary>
[ProjectSettings("Physics 2D")]
public partial struct Physics2DSettings
{
    /// <summary>The pull on every body, in meters a second squared, a world unit being a meter: down, as the Earth's.</summary>
    [Tooltip("The pull on every body, in meters a second squared: -9.81 is the Earth's.")]
    public Vector2 Gravity = new(0f, -9.81f);

    /// <summary>How many times Box2D works each step out, Box2D's sub-steps: more is steadier and slower.</summary>
    [Range(1, 16)]
    [Tooltip("How many times Box2D works each step out: more is steadier, and slower.")]
    public int SubSteps = 4;

    /// <summary>What a collider is made of where it names no material of its own; none for Box2D's own.</summary>
    [Tooltip("What a collider is made of where it names no material of its own.")]
    public AssetRef<PhysicsMaterial2D> DefaultMaterial;

    /// <summary>
    /// Whether a ray, a swept shape or an overlap asked of <see cref="Physics2D"/> finds triggers as it
    /// finds solid colliders; off, it passes through them.
    /// </summary>
    [Tooltip("Whether raycasts, shape casts and overlaps find triggers; off, they pass through them.")]
    public bool QueriesHitTriggers = true;

    /// <summary>
    /// Whether a ray or a swept shape that starts inside a collider hits it there, at no distance; off,
    /// it passes over it to what is beyond, so a ray down from a body's middle finds what is under it.
    /// </summary>
    [Tooltip("Whether a raycast or shape cast that starts inside a collider hits it there; off, it passes over it.")]
    public bool QueriesStartInColliders = true;

    /// <summary>Which layers' bodies meet which; those that do not pass through each other.</summary>
    [Tooltip("Which layers' bodies meet which; those that do not pass through each other.")]
    public LayerMatrix Collisions = LayerMatrix.All;
}
