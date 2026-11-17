using System.Numerics;

namespace Abyss.Core;

/// <summary>
/// A ray in a 3D world: where it starts, and the way it goes, a unit long. What a camera sees along
/// through a point of the screen (<see cref="World.ScreenRay"/>), to cast into a world's colliders
/// for what is under the pointer.
/// </summary>
/// <param name="Origin">Where it starts.</param>
/// <param name="Direction">The way it goes, a unit long.</param>
public readonly record struct Ray3D(Vector3 Origin, Vector3 Direction)
{
    /// <summary>The point <paramref name="distance"/> along it.</summary>
    public Vector3 At(float distance) => Origin + (Direction * distance);
}
