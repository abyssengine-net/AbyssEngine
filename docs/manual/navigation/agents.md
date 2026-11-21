# Agents

An agent walks the navmesh to where you send it. It follows a path around walls, steers around other agents and slows as it arrives.

## Nav Mesh Agent 3D

A Nav Mesh Agent 3D walks its entity on the navmesh of its agent type during Play. It needs a [baked navmesh](navmeshes.md) of its type within a couple of meters of its entity.

| Property | Description |
| --- | --- |
| **Agent Type** | Its agent type, which sets its size and the navmesh it walks. Default **Humanoid**. |
| **Speed** | Walking speed, in meters per second. Default 3.5. |
| **Angular Speed** | Turning speed, in degrees per second. Default 120. |
| **Acceleration** | How fast it speeds up and slows down, in meters per second squared. Default 8. |
| **Stopping Distance** | How close to its destination it stops, in meters. Default 0. |
| **Auto Braking** | Slows it down as it arrives. On by default. |
| **Base Offset** | The height of the entity's center above the navmesh, in meters. |
| **Avoidance** | How well it steers around other agents and moving obstacles: **None**, **Low**, **Medium**, **Good** or **High**. Default **High**. |
| **Priority** | How readily it keeps clear of others, from 0 to 99. Default 50. |
| **Update Position** | Moves its entity. Off, it only steers (see [Move the entity yourself](#move-the-entity-yourself)). |
| **Update Rotation** | Turns its entity's +Z, the way an imported model faces, toward where it walks. |
| **Destination** | Where it walks, while **Has Destination** is on and **Target** is empty. |
| **Has Destination** | Sends it to **Destination**. |
| **Target** | An entity it follows. While set, **Destination** is ignored. |
| **Stopped** | Holds it in place. |
| **Area Mask** | The [areas](links-and-areas.md#area-masks) its path may cross. Default **Everything**. |
| **Auto Traverse** | Crosses [links](links-and-areas.md#crossing-a-link) by itself. On by default. |

### What it writes back

Each frame, the agent writes these fields for any system to read. They show only in the Inspector's **Debug** view.

| Field | Description |
| --- | --- |
| `Velocity` | Its velocity, in meters per second. |
| `RemainingDistance` | The distance left along its path, in meters. 0 with nowhere to go. |
| `Arrived` | Whether it's within **Stopping Distance** of its destination. |
| `OnNavMesh` | Whether it stands on a navmesh of its type. |
| `OnLink` | Whether it's crossing a link. |
| `LinkProgress` | How far across the link it is, from 0 to 1. |
| `LinkStart`, `LinkEnd` | The ends of the link it's crossing, in world space. |

## Nav Mesh Agent 2D

A Nav Mesh Agent 2D walks the navmesh of a [Nav Mesh Surface 2D](navmeshes.md#nav-mesh-surface-2d), across X and Y. It has the same properties as the 3D agent, with these differences:

- **Destination**, `Velocity`, `LinkStart` and `LinkEnd` are on the XY plane.
- It has no **Base Offset**.
- **Update Rotation** is off by default and turns the entity's +Y toward where it walks. **Angular Speed** defaults to 360.

For a 2D patrol, use the sample below with `Vector2` points and `NavMeshAgent2D`.

## Send an agent from code

To send an agent, set its fields from a system. This patrol walks each agent between two points:

```csharp
using System.Numerics;
using System.Runtime.CompilerServices;
using Abyss.Core;
using Abyss.Navigation;

namespace MyGame;

[AbyssComponent]
public partial struct Patrol
{
    public Vector3 A;
    public Vector3 B;
    public bool ToB;
}

public static partial class Patrolling
{
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Walk(ref NavMeshAgent3D agent, ref Patrol patrol)
    {
        if (agent.Arrived || !agent.HasDestination)
        {
            patrol.ToB = !patrol.ToB;
            agent.Destination = patrol.ToB ? patrol.B : patrol.A;
            agent.HasDestination = true;
        }
    }
}

// In a plugin's Build:
Patrolling.AddWalk(schedule, world.Component<NavMeshAgent3D>(), world.Component<Patrol>());
```

| To | Do this |
| --- | --- |
| Send it to a point | Set `Destination` and turn on `HasDestination`. |
| Follow an entity | Set `Target`, such as `agent.Target = new EntityRef(player);`. Set it to `EntityRef.None` to stop. If the target is removed, the agent walks to its `Destination`, if any. |
| Stop it | Turn off `HasDestination` and clear `Target`. |
| Hold it | Turn on `Stopped`, and off again to walk on. |

If something pushes an agent away after it arrives, it walks back.

## Avoidance and priority

Agents on the same navmesh steer around each other and around moving [obstacles](obstacles.md). **None** walks through other agents, and each **Avoidance** level up to **High** steers better and costs more.

An agent with a higher **Priority** number steps aside more for one with a lower number. Two agents meeting in a narrow corridor both slow down and squeeze past.

A navmesh holds up to 512 walking agents.

## Move the entity yourself

With **Update Position** off, the agent only steers and follows wherever its entity goes. Move the entity yourself, such as with a [Rigidbody 3D](../physics-3d/bodies.md#rigidbody-3d), using the agent's `Velocity`:

```csharp
// In a static partial class, added in a plugin's Build with AddSteer, as any system is.
[AbyssSystem(Fixed = true)]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Steer(ref Rigidbody3D body, in NavMeshAgent3D agent)
{
    // Walk where the agent steers, and keep falling as physics says.
    body.LinearVelocity = agent.Velocity with { Y = body.LinearVelocity.Y };
}
```

To turn the entity yourself, such as for a character that faces where it aims, turn off **Update Rotation** too.

## Paths from code

The `Navigation3D` service finds paths. Get it with `context.Services.Get<Navigation3D>()` in a system, or `world.Navigation3D()` elsewhere. It works in the editor and during Play, once a navmesh is loaded. For 2D, `Navigation2D` does the same with `Vector2` points, such as `world.Navigation2D().FindPath(guard, player)`, which returns a `NavPath2D`.

```csharp
using Abyss.Navigation;

Navigation3D navigation = context.Services.Get<Navigation3D>();

NavPath3D path = navigation.FindPath(guard, player);    // two points in the world
if (path.Found)
{
    // path.Corners: where to walk, from the start; path.Partial where the end could not be reached
}

bool onFloor = navigation.ClosestPoint(clicked, out Vector3 floor);    // the navmesh nearest a click
bool blocked = navigation.Raycast(guard, player, out Vector3 wall);    // a straight walk, and where a wall stops it
NavPath3D wide = navigation.FindPath(from, to, agentType: 1);          // on the navmesh of the second agent type
```

| Method | Description |
| --- | --- |
| `FindPath(from, to, agentType, areaMask)` | A path's corners between two points, through the areas in `areaMask`. If the end is out of reach, `Partial` is true. Returns `NavPath3D.None` if either point is far from a navmesh. |
| `ClosestPoint(point, out closest, agentType)` | The closest point on the navmesh, if one is near. |
| `Raycast(from, to, out hit, agentType)` | Whether a straight walk is stopped by a wall or the navmesh edge, and where. |
| `PathOf(agent, corners)` | The corners of an agent's current path, during Play. |

`agentType` is the agent type's position in **Project Settings ▸ Navigation**, 0 for the first. You can leave it out. If several surfaces share an agent type, each call uses the first one the start point is on. You can call the service from parallel systems.

## In the Scene view

A selected agent is drawn at its agent type's size, as a cylinder or a circle in 2D, with the path it would take or is taking. The Navigation window's **Show Agents** draws every agent.

## See also

- [Navmeshes](navmeshes.md)
- [Links and areas](links-and-areas.md)
- [Obstacles](obstacles.md)
- Scripting API: [NavMeshAgent3D](../../api/abyss.navigation.navmeshagent3d.md), [Navigation3D](../../api/abyss.navigation.navigation3d.md), [NavPath3D](../../api/abyss.navigation.navpath3d.md), [NavMeshAgent2D](../../api/abyss.navigation.navmeshagent2d.md), [Navigation2D](../../api/abyss.navigation.navigation2d.md), [NavPath2D](../../api/abyss.navigation.navpath2d.md)
