using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>
/// A way across what the navmesh cannot walk, in 2D: a gap to jump, a hole to climb through, a door
/// the game opens. Baked into the navmesh of each <see cref="NavMeshSurface2D"/> that collects its entity,
/// from <see cref="Start"/> to <see cref="End"/>, so a path is planned across it as it is across a floor
/// of its <see cref="Area"/>; an agent crosses it by itself, or waits at its start for the game's code
/// where its Auto Traverse is off.
/// </summary>
/// <remarks>
/// <para>
/// <b>Each end on the navmesh</b>, or within the agent's radius of it: an end too far from it joins
/// nothing, and the link is not crossed.
/// </para>
/// <para>
/// <b>As wide as <see cref="Width"/></b>: several links side by side, an agent's width apart; 0 for one.
/// </para>
/// </remarks>
[AbyssComponent(Page = "manual/navigation/links-and-areas#nav-mesh-link-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct NavMeshLink2D
{
    /// <summary>Where it starts, in its entity's own units.</summary>
    [Tooltip("Where it starts, in its entity's own units: on the navmesh, or near it.")]
    public Vector2 Start = new(-1f, 0f);

    /// <summary>Where it ends, in its entity's own units.</summary>
    [Tooltip("Where it ends, in its entity's own units: on the navmesh, or near it.")]
    public Vector2 End = new(1f, 0f);

    /// <summary>How wide it is across the way it goes: 0 for one link.</summary>
    [Tooltip("How wide it is, in units: links side by side across it, an agent's width apart; 0 for one.")]
    public float Width;

    /// <summary>Whether it is crossed from its end to its start too.</summary>
    [Tooltip("Whether it is crossed from its end to its start too, rather than one way alone.")]
    public bool BothWays = true;

    /// <summary>The area it counts as, by its place in Project Settings ▸ Navigation: what crossing it costs, and which agents may.</summary>
    [Tooltip("The area it counts as: what a unit of it costs, and the agents whose Area Mask ticks it cross it. Not Walkable leaves it out.")]
    public int Area;

    /// <summary>From a unit left of its entity to a unit right of it, both ways, Walkable.</summary>
    public NavMeshLink2D()
    {
    }
}
