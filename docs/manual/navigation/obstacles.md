# Obstacles

An obstacle is something agents go around during Play, such as a crate pushed into a doorway or a parked car.

## Nav Mesh Obstacle 3D

A Nav Mesh Obstacle 3D is a box or an upright cylinder, placed and scaled by its entity. It acts during Play on every [navmesh](navmeshes.md) it stands on.

| Property | Description |
| --- | --- |
| **Shape** | **Box**, which rotates with its entity about the up axis only, or **Cylinder**, which stays upright. Default **Box**. |
| **Center** | Its center relative to the entity's, in the entity's units. |
| **Size** | The box's size on each axis. Default 1 × 1 × 1. |
| **Radius** | The cylinder's radius. Default 0.5. |
| **Height** | The cylinder's height. Default 2. |
| **Carve** | Cuts it out of the navmesh, so paths go around it. Off by default. |
| **Move Threshold** | How far it moves, in meters, before it counts as moving. Default 0.1. |
| **Time To Stationary** | How long it stands still, in seconds, before it's cut out. Default 0.5. |
| **Carve Only Stationary** | Cuts it out only while it stands still. On by default. |

## Nav Mesh Obstacle 2D

A Nav Mesh Obstacle 2D does the same on a [2D navmesh](navmeshes.md#nav-mesh-surface-2d). Its **Shape** is **Box**, which rotates with its entity about Z, or **Circle**, whose **Radius** scales by the larger of its entity's X and Y scale. It has no **Height**. Its other properties are those of the 3D obstacle.

## Steered around

Without **Carve**, [agents](agents.md) steer around the obstacle by their **Avoidance**, as they do around each other. Their paths still go through it, so an obstacle in a doorway doesn't send agents another way. Steering suits things that keep moving, such as a rolling barrel.

Agents steer around an obstacle as a circle, so a long, thin box gets more room than it takes.

## Carving

With **Carve** on, the obstacle is cut out of the navmesh after it has stood still for **Time To Stationary**. The hole grows by the agent's radius, as walls do. Paths go around it, and a doorway it fills is blocked, so agents find another way or get as close as they can.

Only the [tiles](navmeshes.md#the-navmesh-file) the obstacle covers are rebuilt, so carving is cheap even in a large level. A navmesh holds up to 256 carved obstacles.

## Obstacles that move

An obstacle counts as moving once it's farther than **Move Threshold** from where it last stood still.

- With **Carve Only Stationary** on, its cut is removed and agents steer around it until it stands still again for **Time To Stationary**.
- With it off, the obstacle is cut out again each time it moves past **Move Threshold**. Paths follow it closely, but rebuilding tiles costs more.

To move an obstacle, move its entity. You can also change its properties during Play. This gate, with a `Gate` component of your own, carves only while it's shut:

```csharp
[AbyssSystem]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Block(ref NavMeshObstacle3D obstacle, in Gate gate)
{
    obstacle.Carve = gate.Shut;   // shut, the way is cut; open, agents walk through
}
```

When Play stops, each navmesh reloads from its file without the carving.

## In the Scene view

A selected obstacle is drawn as its shape, orange when **Carve** is on and gray-blue otherwise. The Navigation window's **Show Agents** draws every obstacle.

## See also

- [Navmeshes](navmeshes.md)
- [Agents](agents.md)
- Scripting API: [NavMeshObstacle3D](../../api/abyss.navigation.navmeshobstacle3d.md), [NavMeshObstacle2D](../../api/abyss.navigation.navmeshobstacle2d.md), [Navigation3D](../../api/abyss.navigation.navigation3d.md) (its `Carved` count), [Navigation2D](../../api/abyss.navigation.navigation2d.md)
