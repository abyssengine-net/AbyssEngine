# Navmeshes

A navmesh is the area agents can walk. A bake builds it from a level's floors, keeping an agent's width from walls, with the steps and slopes the agent can climb.

A navmesh follows the floor's rises and dips, such as a terrain's hills and hollows. It lies a little above the floor, closer for an agent type with a smaller **Radius**.

## The Navigation package

Navigation is the package `abyss.navigation`, built on [Recast & Detour](https://github.com/recastnavigation/recastnavigation) 1.6.0. Install it from **Window ▸ Package Manager** (see [Using packages](../packages/using.md)).

1. Add a [Nav Mesh Surface 3D](#nav-mesh-surface-3d), or a [Nav Mesh Surface 2D](#nav-mesh-surface-2d) in 2D.
2. [Bake it](#bake-a-navmesh) in the editor.
3. During Play, [agents](agents.md) walk it, and your code asks it for [paths](agents.md#paths-from-code).

## Nav Mesh Surface 3D

A Nav Mesh Surface 3D bakes into one navmesh for one agent type. Put it on the top entity of a level. For another agent type, such as a larger creature, add another surface on another entity.

| Property | Description |
| --- | --- |
| **Agent Type** | The agent type it's for, from **Project Settings ▸ Navigation**. |
| **Geometry** | Bakes from **Meshes**, **Colliders** or **Both**. |
| **Collect** | **Children** bakes this entity and those under it. **Scene** bakes the whole scene. |
| **Layers** | The layers to bake. |
| **Baked** | The navmesh file. **Bake** fills it. |

With **Meshes** or **Both**, the bake uses every mesh it collects, and the ground of every [Terrain](../graphics/terrain.md), as finely as the navmesh is sampled.

With **Colliders** or **Both**, the bake uses [Physics 3D](../physics-3d/bodies.md) colliders that stand still. Triggers and moving bodies are left out.

## Nav Mesh Surface 2D

A Nav Mesh Surface 2D is the navmesh of a top-down 2D game, on the XY plane. Put it on the top entity of a level, such as the one that holds its Tilemaps. It has the properties of the 3D surface except **Geometry**. **Size** sets the floor's width and height around the entity when it collects no Tilemap.

The floor is every painted cell of the [Tilemaps](../2d/tilemaps.md) it collects. Solid tiles with a [Tilemap Collider 2D](../2d/tilemaps.md#tilemap-collider-2d), and other [Physics 2D](../physics-2d/bodies.md) colliders that stand still, are cut out of it. A typical level has a floor Tilemap under everything and a walls Tilemap with a Tilemap Collider 2D.

Agent types use the game's units, so give a 2D game an agent type with its own sizes.

## Agent types

**Edit ▸ Project Settings ▸ Navigation** lists up to eight **Agent Types**. Every project starts with **Humanoid**.

| Property | Description |
| --- | --- |
| **Name** | The name that surfaces and agents pick in **Agent Type**. |
| **Radius** | How far it keeps from walls, in meters. Half its width. |
| **Height** | The room it needs above the floor, in meters. |
| **Step Height** | The tallest step it walks up, in meters. |
| **Max Slope** | The steepest slope it walks, up to 89 degrees. |

## Bake a navmesh

1. Save the scene. The navmesh is written next to it.
2. Right-click the surface's header in the Inspector and choose **Bake**.

You can also click **Bake All** or **Bake Selected** in **Window ▸ Navigation ▸ Navigation**. The **Logs** panel shows the result. Bake again when the level changes, or when you move a surface. Navmeshes bake only in the editor, so a level your game generates during Play has none.

In the Navigation window, **Show Nav Mesh** draws every navmesh, link and volume in the Scene view, and **Show Agents** every agent and obstacle.

## The navmesh file

The surface **Ground** in `scenes/Level1.scene` bakes to `scenes/Level1/Ground.abynav`. A build includes the file of each surface in its scenes. **Clear**, in the surface's right-click menu, empties **Baked** and leaves the file in your assets.

A navmesh is made of tiles, about 10.7 meters across for a Humanoid. An [obstacle](obstacles.md) that carves the navmesh rebuilds only the tiles it covers.

## Nav Mesh Modifier 3D

A Nav Mesh Modifier 3D changes how its entity's meshes and colliders bake, and those under it. Use it to make a road cheaper, a swamp more expensive, or a roof Not Walkable.

| Property | Description |
| --- | --- |
| **Leave Out** | Leaves them out of the bake, such as a bush agents walk through. |
| **Area** | The [area](links-and-areas.md#areas) their floor bakes as. **Not Walkable** makes them a wall. |
| **Apply To Children** | Applies to the entities under it too. |

## Nav Mesh Modifier Volume 3D

A Nav Mesh Modifier Volume 3D is a box that sets the area of the floor inside it, such as a pond on a terrain. It applies to every surface that collects its entity.

| Property | Description |
| --- | --- |
| **Center** | Its center, in its entity's units. |
| **Size** | Its size on each axis. |
| **Area** | The area of the floor inside it. The default, **Not Walkable**, cuts the floor out. |

Where boxes overlap, **Not Walkable** wins. To resize a box in the Scene view, click **Edit Volume** in its section and drag the dot on a face.

## See also

- [Agents](agents.md)
- [Links and areas](links-and-areas.md)
- [Obstacles](obstacles.md)
- Scripting API: [NavMeshSurface3D](../../api/abyss.navigation.navmeshsurface3d.md), [NavMeshSurface2D](../../api/abyss.navigation.navmeshsurface2d.md), [NavMeshModifier3D](../../api/abyss.navigation.navmeshmodifier3d.md), [NavMeshModifierVolume3D](../../api/abyss.navigation.navmeshmodifiervolume3d.md), [NavigationSettings](../../api/abyss.navigation.navigationsettings.md), [Navigation3D](../../api/abyss.navigation.navigation3d.md), [Navigation2D](../../api/abyss.navigation.navigation2d.md), [NavMeshFile](../../api/abyss.navigation.navmeshfile.md)
