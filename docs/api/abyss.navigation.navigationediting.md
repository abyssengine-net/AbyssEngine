# NavigationEditing

Class in `Abyss.Navigation`, from `Abyss.Navigation`.

Navigation in the editor: a [`NavMeshSurface3D`](abyss.navigation.navmeshsurface3d.md) baked by Bake in its Inspector menu, or with all the others from Window \> Navigation \> Navigation, which lists them; its Agent Type chosen by name, as Project Settings \> Navigation names them; and its navmesh drawn in the Scene, translucent blue with its edges, while it is selected or the window is open.

```csharp
public sealed class NavigationEditing : IPlugin
```

## Remarks

A bake gathers the triangles the surface is baked from (the meshes and Terrains of the entities it collects, as placed now, the colliders a physics package provides through [`IStaticGeometry3D`](abyss.core.istaticgeometry3d.md), or both) on its layers and enabled, and has Recast build its agent type's navmesh from them. The navmesh is written beside the scene, in a folder named after the scene, under the surface's name (`scenes/Level1/Ground.abynav`), rewritten in place on each bake so it keeps its identity. The surface's reference to it is the undo step; the file stays as written.

Clear removes the surface's reference to its bake. The file stays among the assets, and the next bake rewrites it.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`

## Constants

### EditLink

```csharp
public const string EditLink = "Edit Link"
```

What the Inspector's button on a link reads.

### EditVolume

```csharp
public const string EditVolume = "Edit Volume"
```

What the Inspector's button on a box reads.
