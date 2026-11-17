using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>
/// What a 2D collider is made of: how it slides along what it touches and how it bounces off it. A
/// data asset, made from Create ▸ Physics 2D ▸ Physics Material 2D, named by a collider, or by Physics
/// 2D's settings for every collider that names none.
/// </summary>
[DataAsset("Physics Material 2D", Menu = "Physics 2D")]
public partial struct PhysicsMaterial2D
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
