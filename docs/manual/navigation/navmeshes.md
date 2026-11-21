# Navmeshes

A navmesh is the area agents can walk. A bake builds it from a level's floors, keeping an agent's width from walls, with the steps and slopes the agent can climb.

## The Navigation package

Navigation is the package `abyss.navigation`, built on [Recast & Detour](https://github.com/recastnavigation/recastnavigation) 1.6.0. Install it from **Window ▸ Package Manager** (see [Using packages](../packages/using.md)).

1. Add a [Nav Mesh Surface 3D](#nav-mesh-surface-3d), or a [Nav Mesh Surface 2D](#nav-mesh-surface-2d) in 2D.
2. Bake it in the editor.
3. During Play, [agents](agents.md) walk it, and your code asks it for [paths](agents.md#paths-from-code).

Navigation works without the physics packages. With [Physics 3D](../physics-3d/bodies.md), you can also bake from colliders. With [Physics 2D](../physics-2d/bodies.md), a 2D bake cuts out colliders.

## Nav Mesh Surface 3D

A Nav Mesh Surface 3D bakes into one navmesh for one agent type. Put it on the top entity of a level, or any entity in the scene.

| Property | Description |
| --- | --- |
| **Agent Type** | The agent type it's for, from **Project Settings ▸ Navigation**. Default **Humanoid**. |
| **Geometry** | Bakes from **Meshes**, **Colliders** or **Both**. Default **Meshes**. |
| **Collect** | **Children** bakes this entity and those under it. **Scene** bakes the whole scene. Default **Children**. |
| **Layers** | The layers to bake. Default every layer. |
| **Baked** | The navmesh file. **Bake** fills it. |

The bake uses active entities where they are now. For another agent type, such as a larger creature, add another surface on another entity.

### Baked from colliders

With **Colliders** or **Both**, the bake uses Physics 3D colliders that stand still, on ground or Static bodies. Triggers and moving bodies are left out. Without Physics 3D, the **Logs** panel says the colliders were left out.

## Nav Mesh Surface 2D

A Nav Mesh Surface 2D is the navmesh of a top-down 2D game, on the XY plane. Put it on the top entity of a level, such as the one that holds its Tilemaps.

| Property | Description |
| --- | --- |
| **Agent Type** | The agent type it's for. Default **Humanoid**. |
| **Collect** | **Children** bakes this entity and those under it. **Scene** bakes the whole scene. Default **Children**. |
| **Layers** | The layers to bake. Default every layer. |
| **Size** | The floor's width and height around the entity, when it collects no Tilemap. Default 10 × 10. |
| **Baked** | The navmesh file. **Bake** fills it. |

A 2D bake starts with a floor and cuts out what stands on it:

- **Floor**: every painted cell of the [Tilemaps](../2d/tilemaps.md) it collects. With no Tilemap, the **Size** rectangle.
- **Tile walls**: Solid tiles of a Tilemap with a [Tilemap Collider 2D](../2d/tilemaps.md#tilemap-collider-2d) that stands still and isn't a trigger, cut out by their [shape](../2d/tilemaps.md#tile-shapes). None and One-Way tiles stay floor.
- **Other colliders**: box, circle, capsule, polygon and edge colliders that stand still. Triggers and moving bodies are left out.

A typical level has a floor Tilemap under everything and a walls Tilemap with a Tilemap Collider 2D. Without Physics 2D, nothing is cut out.

Agent types use the game's units, so with 1-unit tiles a Humanoid keeps half a tile from walls. Give a 2D game an agent type with its own sizes.

## Agent types

**Edit ▸ Project Settings ▸ Navigation** lists up to eight **Agent Types**. Each sets where agents of that type can go.

| Property | Description |
| --- | --- |
| **Name** | The name that surfaces and agents pick in **Agent Type**. |
| **Radius** | How far it keeps from walls, in meters. Half its width. |
| **Height** | The room it needs above the floor, in meters. |
| **Step Height** | The tallest step it walks up, in meters. |
| **Max Slope** | The steepest slope it walks, up to 89 degrees. |

Every project starts with **Humanoid**: radius 0.5, height 2, step height 0.4 and max slope 45. The settings are saved in `settings/navigation.json`, with the [areas](links-and-areas.md#areas).

## Bake a navmesh

1. Save the scene. The navmesh is written next to it.
2. Right-click the surface's header in the Inspector and choose **Bake**. You can also click **Bake All** or **Bake Selected** in **Window ▸ Navigation ▸ Navigation**.

The **Logs** panel shows the result, such as `Navigation: Ground baked for Humanoid, 30 polygons from 260 triangles, in scenes/Level1/Ground.abynav.` A bake fails if the scene hasn't been saved, is outside the project's assets, or has nothing to walk on the surface's layers.

Each bake is one undo step. Bake again when the level changes.

### The Navigation window

| Control | Description |
| --- | --- |
| **Show Nav Mesh** | Draws every navmesh, link and volume in the Scene view while the window is open. On by default. |
| **Show Agents** | Draws every agent with its path, and every obstacle. Off by default. |
| **Surfaces** | Each surface in the open scenes, with its agent type and polygon count, or **not baked**. Click one to select it. |
| **Bake Selected** | Bakes the selected surfaces. |
| **Bake All** | Bakes every surface. |
| **Clear All** | Clears every surface's bake. |

A selected surface's navmesh is drawn in see-through blue, with each [area](links-and-areas.md#areas) in its color.

## The navmesh file

A bake writes an `.abynav` file in a folder named after the scene, named after the surface. The surface **Ground** in `scenes/Level1.scene` bakes to `scenes/Level1/Ground.abynav`, or `Ground 2.abynav` if that name is taken.

Baking again overwrites the file, so it keeps its ID. Undo restores the surface's **Baked** value but not the file. **Clear**, in the surface's right-click menu, empties **Baked** and leaves the file in your assets.

A navmesh loads when its surface appears, in the editor and during Play, and unloads when the surface goes. A build includes the file of each surface in its scenes.

A navmesh is made of tiles 64 cells across, where a cell is a third of the agent's radius. A Humanoid tile is about 10.7 meters across. An [obstacle](obstacles.md) that carves the navmesh rebuilds only the tiles it covers.

## Nav Mesh Modifier 3D

A Nav Mesh Modifier 3D changes how its entity's meshes and colliders bake, and those under it.

| Property | Description |
| --- | --- |
| **Leave Out** | Leaves them out of the bake, such as a bush agents walk through. |
| **Area** | The [area](links-and-areas.md#areas) their floor bakes as. Default **Walkable**. **Not Walkable** makes them a wall. |
| **Apply To Children** | Applies to the entities under it too. On by default. |

The nearest modifier counts, on the entity or above it. Use it to make a road cheaper, a swamp more expensive, or a roof Not Walkable.

## Nav Mesh Modifier Volume 3D

A Nav Mesh Modifier Volume 3D is a box that sets the area of the floor inside it, such as a pond on a terrain. It moves, rotates and scales with its entity, and applies to every surface that collects its entity.

| Property | Description |
| --- | --- |
| **Center** | Its center, in its entity's units. |
| **Size** | Its size on each axis. Default 2 × 2 × 2. |
| **Area** | The area of the floor inside it. Default **Not Walkable**, which cuts the floor out. |

The box applies to what it covers seen from above. Where boxes overlap, **Not Walkable** wins, then the one baked later. Agents keep their radius from a Not Walkable box, as from a wall.

Click **Edit Volume** in its section and drag the dot on a face to move it. Hold Alt to keep the center in place, or Ctrl to snap. A selected box is drawn in its area's color, red for Not Walkable.

## Notes

- A navmesh stays where it was baked. If you move a surface, or place it elsewhere in a prefab, bake again.
- Navmeshes bake only in the editor. A level your game generates during Play has none.
- Floor islands smaller than 2 square meters, such as a tabletop, are left out.
- A file from a version of Navigation before tiles needs baking again. The **Logs** panel says so.

## See also

- [Agents](agents.md)
- [Links and areas](links-and-areas.md)
- [Obstacles](obstacles.md)
- Scripting API: [NavMeshSurface3D](../../api/abyss.navigation.navmeshsurface3d.md), [NavMeshSurface2D](../../api/abyss.navigation.navmeshsurface2d.md), [NavMeshModifier3D](../../api/abyss.navigation.navmeshmodifier3d.md), [NavMeshModifierVolume3D](../../api/abyss.navigation.navmeshmodifiervolume3d.md), [NavigationSettings](../../api/abyss.navigation.navigationsettings.md), [Navigation3D](../../api/abyss.navigation.navigation3d.md), [Navigation2D](../../api/abyss.navigation.navigation2d.md), [IStaticGeometry2D](../../api/abyss.core.istaticgeometry2d.md), [NavMeshFile](../../api/abyss.navigation.navmeshfile.md)
