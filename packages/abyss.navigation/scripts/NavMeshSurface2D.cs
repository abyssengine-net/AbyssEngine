using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>Which entities a <see cref="NavMeshSurface2D"/> is baked from.</summary>
public enum NavMeshCollect2D
{
    /// <summary>The surface's own entity, and every one under it.</summary>
    Children,

    /// <summary>Every entity of the surface's scene.</summary>
    Scene,
}

/// <summary>
/// Where agents of one type walk in a game seen from above, in 2D: a navmesh baked from the Tilemaps
/// under it, or of its whole scene, for the agent type it names; the bake kept in a file beside its scene
/// (<see cref="Baked"/>), which the game loads as the surface appears. Baked in the editor by
/// Window ▸ Navigation ▸ Navigation, or by Bake on its menu in the Inspector.
/// </summary>
/// <remarks>
/// <para>
/// <b>The floor</b> is every tile painted on the Tilemaps it collects, but those a Tilemap Collider 2D
/// meets as Solid, which are walls; where it collects no Tilemap, the rectangle of its
/// <see cref="Size"/> about its entity.
/// </para>
/// <para>
/// <b>Less what stands still</b>: the colliders of what it collects that do not move cut their shapes
/// out of the floor, as Physics 2D gives them, and an agent keeps its radius from every edge.
/// </para>
/// </remarks>
[AbyssComponent(Page = "manual/navigation/navmeshes#nav-mesh-surface-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct NavMeshSurface2D
{
    /// <summary>Which agent type it is baked for: its place in Project Settings ▸ Navigation.</summary>
    [Tooltip("Which agent type it is baked for: Project Settings ▸ Navigation lists them.")]
    public int AgentType;

    /// <summary>Which entities.</summary>
    [Tooltip("Which entities: this one and those under it, or the whole of its scene.")]
    public NavMeshCollect2D Collect = NavMeshCollect2D.Children;

    /// <summary>Only entities on these layers are baked.</summary>
    [Tooltip("Only entities on these layers are baked.")]
    public LayerMask Layers = LayerMask.Everything;

    /// <summary>The floor's size about its entity, in the entity's units, where it collects no Tilemap.</summary>
    [Tooltip("The floor's size about this entity, in its units, where it collects no Tilemap: the floor then, less what stands on it.")]
    public Vector2 Size = new(10f, 10f);

    /// <summary>The navmesh it was baked as, a file beside its scene; none before it is baked.</summary>
    [Tooltip("The navmesh it was baked as, a file beside its scene: Bake makes it.")]
    [FileKind(NavMeshFile.Extension)]
    public FileRef Baked;

    /// <summary>Baked for the first agent type, from the Tilemaps under it, on every layer.</summary>
    public NavMeshSurface2D()
    {
    }
}
