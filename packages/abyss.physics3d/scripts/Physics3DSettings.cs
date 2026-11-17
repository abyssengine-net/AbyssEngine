using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>
/// Physics 3D's settings, a page of Project Settings: the pull on every body, how many times Jolt
/// works each step out, what queries find, and which layers' bodies meet which. Kept in
/// <c>settings/physics-3d.json</c>, which a built game's pack carries; a game reads them with
/// <c>Res&lt;Physics3DSettings&gt;</c>, and may change them for the run.
/// </summary>
[ProjectSettings("Physics 3D")]
public partial struct Physics3DSettings
{
    /// <summary>The pull on every body, in meters a second squared, a world unit being a meter: down, as the Earth's.</summary>
    [Tooltip("The pull on every body, in meters a second squared: -9.81 is the Earth's.")]
    public Vector3 Gravity = new(0f, -9.81f, 0f);

    /// <summary>How many times Jolt works out each step's velocities: more holds stacks and joints steadier, and is slower.</summary>
    [Range(2, 32)]
    [Tooltip("How many times each step's velocities are worked out: more is steadier, and slower.")]
    public int VelocitySteps = 10;

    /// <summary>How many times Jolt works out how far apart what overlaps is pushed each step.</summary>
    [Range(1, 16)]
    [Tooltip("How many times each step pushes apart what overlaps: more is steadier, and slower.")]
    public int PositionSteps = 2;

    /// <summary>
    /// How far bodies may sink into each other, in meters, before they are pushed apart: what rests on
    /// the ground is that far into it. Less looks truer, and steadies a stack less readily.
    /// </summary>
    [Tooltip("How far bodies may sink into each other before they are pushed apart, in meters: less looks truer, and steadies a stack less readily.")]
    public float AllowedPenetration = 0.005f;

    /// <summary>What a collider is made of where it names no material of its own; none for Physics Material 3D's own.</summary>
    [Tooltip("What a collider is made of where it names no material of its own.")]
    public AssetRef<PhysicsMaterial3D> DefaultMaterial;

    /// <summary>
    /// Whether a ray, a swept shape or an overlap asked of <see cref="Physics3D"/> finds triggers as it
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
