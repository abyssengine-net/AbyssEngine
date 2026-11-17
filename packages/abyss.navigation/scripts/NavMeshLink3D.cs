using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>
/// A way across what the navmesh cannot walk: a gap to jump, a ledge to drop off, a ladder. Baked
/// into the navmesh of each surface that collects its entity, from <see cref="Start"/> to
/// <see cref="End"/>, so a path is planned across it as it is across a floor of its
/// <see cref="Area"/>; an agent crosses it by itself, or waits at its start for the game's code where
/// its Auto Traverse is off.
/// </summary>
/// <remarks>
/// <para>
/// <b>Each end on the navmesh</b>, or within the agent's radius across of it and its step up or down:
/// an end too far from it joins nothing, and the link is not crossed.
/// </para>
/// <para>
/// <b>As wide as <see cref="Width"/></b>: several links side by side, an agent's width apart, so a
/// crowd crosses a wide gap abreast; 0 for one.
/// </para>
/// </remarks>
[AbyssComponent(Page = "manual/navigation/links-and-areas#nav-mesh-link-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct NavMeshLink3D
{
    /// <summary>Where it starts, in its entity's own units.</summary>
    [Tooltip("Where it starts, in its entity's own units: on the navmesh, or near it.")]
    public Vector3 Start = new(0f, 0f, -1f);

    /// <summary>Where it ends, in its entity's own units.</summary>
    [Tooltip("Where it ends, in its entity's own units: on the navmesh, or near it.")]
    public Vector3 End = new(0f, 0f, 1f);

    /// <summary>How wide it is, in meters, across the way it goes: 0 for one link.</summary>
    [Tooltip("How wide it is, in meters: links side by side across it, an agent's width apart; 0 for one.")]
    public float Width;

    /// <summary>Whether it is crossed from its end to its start too.</summary>
    [Tooltip("Whether it is crossed from its end to its start too, rather than one way alone.")]
    public bool BothWays = true;

    /// <summary>The area it counts as, by its place in Project Settings ▸ Navigation: what crossing it costs, and which agents may.</summary>
    [Tooltip("The area it counts as: what a meter of it costs, and the agents whose Area Mask ticks it cross it. Not Walkable leaves it out.")]
    public int Area;

    /// <summary>From a meter behind its entity to a meter in front, both ways, Walkable.</summary>
    public NavMeshLink3D()
    {
    }
}
