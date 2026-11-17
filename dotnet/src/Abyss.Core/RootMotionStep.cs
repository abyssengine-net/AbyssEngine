using System.Numerics;

namespace Abyss.Core;

/// <summary>
/// How far root motion moves an entity: its travel and its turning about its up axis. An
/// animator's own (<see cref="World.RootMotionOf"/>) is in its own space as it stood; one given to
/// an entity that takes it (<see cref="World.TakeRootMotion"/>) is in the world.
/// </summary>
/// <param name="Moved">How far it travels.</param>
/// <param name="Turned">How far it turns about its up axis, in radians, to the left for more than none.</param>
public readonly record struct RootMotionStep(Vector3 Moved, float Turned)
{
    /// <summary>No motion at all.</summary>
    public static RootMotionStep None => default;

    /// <summary>Whether it moves or turns at all.</summary>
    public bool Any => Moved != Vector3.Zero || Turned != 0f;
}
