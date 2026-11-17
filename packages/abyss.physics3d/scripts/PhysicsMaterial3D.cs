using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>
/// What a 3D collider is made of: how it slides along what it touches and how it bounces off it. A
/// data asset, made from Create ▸ Physics 3D ▸ Physics Material 3D, named by a collider, or by Physics
/// 3D's settings for every collider that names none. Two that touch hold as the square root of their
/// frictions multiplied, and bounce as the bouncier.
/// </summary>
[DataAsset("Physics Material 3D", Menu = "Physics 3D")]
public partial struct PhysicsMaterial3D
{
    /// <summary>How much it holds against sliding: zero slides as on ice.</summary>
    [Range(0, 1)]
    [Tooltip("How much it holds against sliding: 0 slides as on ice.")]
    public float Friction = 0.4f;

    /// <summary>How much it bounces back: zero stops dead, one bounces as high as it fell.</summary>
    [Range(0, 1)]
    [Tooltip("How much it bounces back: 0 stops dead, 1 bounces as high as it fell.")]
    public float Bounciness = 0f;
}
