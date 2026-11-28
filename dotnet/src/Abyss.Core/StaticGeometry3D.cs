namespace Abyss.Core;

/// <summary>
/// The triangles of what stands still in a world in 3D - its static colliders, as a physics package
/// has them - for what is worked out of a scene by code that has no physics of its own: a navmesh
/// baked from colliders rather than from what is drawn.
/// </summary>
/// <remarks>
/// A physics package adds one to <see cref="World.Services"/> as it is built, so neither it nor what
/// asks needs the other: where no physics package is installed there is none, and what asks makes do
/// without, saying so.
/// </remarks>
public interface IStaticGeometry3D
{
    /// <summary>
    /// The triangles of every collider of <paramref name="entities"/> that does not move - on no body,
    /// or on a static one - in world space, as the colliders are now: a box its six faces, a sphere and
    /// a capsule faces close to their round, a mesh its triangles. Empty where none has one.
    /// </summary>
    /// <param name="world">The world they are in.</param>
    /// <param name="entities">Which entities to take colliders from.</param>
    MeshGeometry StaticGeometry(World world, IReadOnlyCollection<ulong> entities);
}
