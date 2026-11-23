# Agents

An agent walks the navmesh to where you send it. It follows a path around walls, steers around other agents and slows as it arrives.

## Nav Mesh Agent 3D

A Nav Mesh Agent 3D walks its entity on the navmesh of its agent type during Play. It needs a [baked navmesh](navmeshes.md) of its type within a couple of meters of its entity. A navmesh holds up to 512 walking agents.

| Property | Description |
| --- | --- |
| **Agent Type** | Sets its size and the navmesh it walks. |
| **Speed** | Walking speed, in meters per second. |
| **Angular Speed** | Turning speed, in degrees per second. |
| **Acceleration** | How fast it speeds up and slows down, in meters per second squared. |
| **Stopping Distance** | How close to its destination it stops, in meters. |
| **Auto Braking** | Slows it down as it arrives. |
| **Base Offset** | The height of the entity's center above the navmesh, in meters. |
| **Avoidance** | How well it steers around other agents and moving [obstacles](obstacles.md). |
| **Priority** | From 0 to 99. A higher number steps aside more for a lower one. |
| **Update Position** | Moves its entity. Off, it only steers (see [Move the entity yourself](#move-the-entity-yourself)). |
| **Update Rotation** | Turns its entity's +Z toward where it walks. |
| **Destination** | Where it walks, while **Has Destination** is on and **Target** is empty. |
| **Has Destination** | Sends it to **Destination**. |
| **Target** | An entity it follows. While set, **Destination** is ignored. |
| **Stopped** | Holds it in place. |
| **Area Mask** | The [areas](links-and-areas.md#area-masks) its path may cross. |
| **Auto Traverse** | Crosses [links](links-and-areas.md#crossing-a-link) by itself. |

Each frame, the agent writes its `Velocity`, the `RemainingDistance` along its path, and whether it `Arrived` within **Stopping Distance**. `OnNavMesh` tells whether it stands on a navmesh of its type. While it crosses a link, `OnLink` is true, `LinkProgress` goes from 0 to 1, and `LinkStart` and `LinkEnd` hold the ends. These fields show only in the Inspector's **Debug** view.

## Nav Mesh Agent 2D

A Nav Mesh Agent 2D walks the navmesh of a [Nav Mesh Surface 2D](navmeshes.md#nav-mesh-surface-2d), across X and Y. It has the properties of the 3D agent, with its points on the XY plane and no **Base Offset**. Its **Update Rotation** is off by default and turns the entity's +Y toward where it walks.

## Send an agent from code

To send an agent, set its fields from a system. This patrol walks each agent between two points. For 2D, use `Vector2` points and `NavMeshAgent2D`.

```csharp
using System.Numerics;
using System.Runtime.CompilerServices;
using Abyss.Core;
using Abyss.Navigation;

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

To follow an entity, set `Target`, such as `agent.Target = new EntityRef(player);`. To stop, turn off `HasDestination` and set `Target` to `EntityRef.None`. To hold an agent in place, turn on `Stopped`.

## Move the entity yourself

With **Update Position** off, the agent only steers. Move the entity yourself, such as with a [Rigidbody 3D](../physics-3d/bodies.md#rigidbody-3d), using the agent's `Velocity`. To turn the entity yourself too, turn off **Update Rotation**.

```csharp
[AbyssSystem(Fixed = true)]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Steer(ref Rigidbody3D body, in NavMeshAgent3D agent)
{
    // Walk where the agent steers, and keep falling as physics says.
    body.LinearVelocity = agent.Velocity with { Y = body.LinearVelocity.Y };
}
```

## Paths from code

The `Navigation3D` service finds paths. Get it with `context.Services.Get<Navigation3D>()` in a system, or `world.Navigation3D()` elsewhere. For 2D, `Navigation2D` does the same with `Vector2` points.

```csharp
Navigation3D navigation = context.Services.Get<Navigation3D>();
NavPath3D path = navigation.FindPath(guard, player);    // two points in the world
if (path.Found)
{
    // path.Corners: where to walk, from the start; path.Partial where the end could not be reached
}
```

| Method | Description |
| --- | --- |
| `FindPath(from, to, agentType, areaMask)` | A path's corners between two points. If the end is out of reach, `Partial` is true. |
| `ClosestPoint(point, out closest, agentType)` | The closest point on the navmesh, if one is near. |
| `Raycast(from, to, out hit, agentType)` | Whether a straight walk is stopped by a wall or the navmesh edge, and where. |
| `PathOf(agent, corners)` | The corners of an agent's current path, during Play. |

`agentType` is the agent type's position in **Project Settings ▸ Navigation**, 0 for the first. You can leave it out.

## See also

- [Navmeshes](navmeshes.md)
- [Links and areas](links-and-areas.md)
- [Obstacles](obstacles.md)
- Scripting API: [NavMeshAgent3D](../../api/abyss.navigation.navmeshagent3d.md), [Navigation3D](../../api/abyss.navigation.navigation3d.md), [NavPath3D](../../api/abyss.navigation.navpath3d.md), [NavMeshAgent2D](../../api/abyss.navigation.navmeshagent2d.md), [Navigation2D](../../api/abyss.navigation.navigation2d.md), [NavPath2D](../../api/abyss.navigation.navpath2d.md)
