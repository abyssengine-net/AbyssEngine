using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>
/// Changes how a navmesh is baked from its entity's meshes and colliders, and from those under it:
/// gives their floor an <see cref="Area"/> — a road, a pond — or leaves them out of the bake, neither
/// floor nor wall.
/// </summary>
/// <remarks>
/// The nearest one counts: an entity's own, else the nearest above it that applies to its children.
/// </remarks>
[AbyssComponent(Page = "manual/navigation/navmeshes#nav-mesh-modifier-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct NavMeshModifier3D
{
    /// <summary>Whether what it changes is left out of the bake: neither floor nor wall.</summary>
    [Tooltip("Leaves its meshes and colliders out of the bake: neither floor nor wall, as a bush agents walk through.")]
    public bool LeaveOut;

    /// <summary>The area their floor is baked as, by its place in Project Settings ▸ Navigation.</summary>
    [Tooltip("The area their floor is baked as: Not Walkable a wall however flat it is.")]
    public int Area;

    /// <summary>Whether the entities under it are changed too.</summary>
    [Tooltip("Whether the entities under it are changed too, rather than its own alone.")]
    public bool ApplyToChildren = true;

    /// <summary>Walkable, with those under it.</summary>
    public NavMeshModifier3D()
    {
    }
}

/// <summary>
/// A box that makes the floor within it an area as a navmesh is baked: a pond painted on one big
/// terrain's mesh, a strip of mud, a spot no agent goes. Baked into the navmesh of each surface that
/// collects its entity.
/// </summary>
/// <remarks>
/// Where boxes meet, Not Walkable wins, then the one baked later. Turned as its entity is, but seen
/// from above: a box tipped over makes the area of what it covers from above.
/// </remarks>
[AbyssComponent(Page = "manual/navigation/navmeshes#nav-mesh-modifier-volume-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct NavMeshModifierVolume3D
{
    /// <summary>Its middle, in its entity's own units.</summary>
    [Tooltip("Its middle, in its entity's own units.")]
    public Vector3 Center;

    /// <summary>How big it is along each of its entity's axes, in its own units.</summary>
    [Tooltip("How big it is along each of its entity's axes.")]
    public Vector3 Size = new(2f, 2f, 2f);

    /// <summary>The area the floor within it is, by its place in Project Settings ▸ Navigation.</summary>
    [Tooltip("The area the floor within it is baked as: Not Walkable cuts it out.")]
    public int Area = NavigationSettings.NotWalkable;

    /// <summary>Two meters across, cutting out the floor within it.</summary>
    public NavMeshModifierVolume3D()
    {
    }
}
