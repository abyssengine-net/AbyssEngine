using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>What a <see cref="NavMeshSurface3D"/> is baked from.</summary>
public enum NavMeshGeometry3D
{
    /// <summary>What is drawn: every mesh, and every Terrain's ground, as finely as the navmesh is sampled.</summary>
    Meshes,

    /// <summary>The colliders that do not move, as a physics package has them.</summary>
    Colliders,

    /// <summary>Both.</summary>
    Both,
}

/// <summary>Which entities a <see cref="NavMeshSurface3D"/> is baked from.</summary>
public enum NavMeshCollect3D
{
    /// <summary>The surface's own entity, and every one under it.</summary>
    Children,

    /// <summary>Every entity of the surface's scene.</summary>
    Scene,
}

/// <summary>
/// Where agents of one type walk: a navmesh baked from the entities under it, or its whole scene -
/// their meshes, their colliders or both - for the agent type it names; the bake kept in a file beside
/// its scene (<see cref="Baked"/>), which the game loads as the surface appears. Baked in the editor by
/// Window > Navigation > Navigation, or by Bake on its menu in the Inspector.
/// </summary>
[AbyssComponent(Page = "manual/navigation/navmeshes#nav-mesh-surface-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct NavMeshSurface3D
{
    /// <summary>Which agent type it is baked for: its place in Project Settings > Navigation.</summary>
    [Tooltip("Which agent type it is baked for: Project Settings ▸ Navigation lists them.")]
    public int AgentType;

    /// <summary>What it is baked from.</summary>
    [Tooltip("What it is baked from: what is drawn, the colliders a physics package has, or both.")]
    public NavMeshGeometry3D Geometry = NavMeshGeometry3D.Meshes;

    /// <summary>Which entities.</summary>
    [Tooltip("Which entities: this one and those under it, or the whole of its scene.")]
    public NavMeshCollect3D Collect = NavMeshCollect3D.Children;

    /// <summary>Only entities on these layers are baked.</summary>
    [Tooltip("Only entities on these layers are baked.")]
    public LayerMask Layers = LayerMask.Everything;

    /// <summary>The navmesh it was baked as, a file beside its scene; none before it is baked.</summary>
    [Tooltip("The navmesh it was baked as, a file beside its scene: Bake makes it.")]
    [FileKind(NavMeshFile.Extension)]
    public FileRef Baked;

    /// <summary>Baked for the first agent type, from the meshes under it, on every layer.</summary>
    public NavMeshSurface3D()
    {
    }
}
