using System.Numerics;

namespace Abyss.Core;

/// <summary>
/// What stands still in a world in 2D - its static colliders, as a physics package has them - for what
/// is worked out of a scene by code that has no physics of its own: a navmesh in 2D, its floor less what
/// the colliders cover.
/// </summary>
/// <remarks>
/// A physics package adds one to <see cref="World.Services"/> as it is built, so neither it nor what
/// asks needs the other: where no physics package is installed there is none, and so no collider either.
/// </remarks>
public interface IStaticGeometry2D
{
    /// <summary>
    /// The outline of every collider of <paramref name="entities"/> that does not move - on no body, or
    /// on a static one - and is no trigger, in world space, as the colliders are now: each convex,
    /// counter-clockwise, of at most eight corners, a shape more round or bent than that as several,
    /// round ends a little outside what they meet, an edge as a strip of a few centimeters. A Tilemap's
    /// colliders are left out: whether its tiles are met is <see cref="MeetsTiles"/>.
    /// </summary>
    /// <param name="world">The world they are in.</param>
    /// <param name="entities">Which entities to take colliders from.</param>
    IReadOnlyList<Vector2[]> StaticOutlines(World world, IReadOnlyCollection<ulong> entities);

    /// <summary>
    /// Whether the tiles of the Tilemap on <paramref name="entity"/> are met as their slices' collision
    /// says: whether it has a collider of its tiles that stands still and is no trigger.
    /// </summary>
    /// <param name="world">The world it is in.</param>
    /// <param name="entity">The Tilemap's entity.</param>
    bool MeetsTiles(World world, ulong entity);
}
