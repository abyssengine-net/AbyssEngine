# Links and areas

A link lets agents cross what the navmesh can't walk, such as a gap, a ledge or a ladder. An area is a kind of floor, such as a road or water, with a cost per meter to walk.

## Nav Mesh Link 3D

A Nav Mesh Link 3D connects its **Start** to its **End**. It bakes into the navmesh of each [surface](navmeshes.md#nav-mesh-surface-3d) that collects its entity, so paths can cross it. Bake again after you place or move a link.

| Property | Description |
| --- | --- |
| **Start** | Where it starts, in its entity's units, on or near the navmesh. Default 1 meter behind the entity. |
| **End** | Where it ends, in its entity's units. Default 1 meter in front of the entity. |
| **Width** | Its width in meters. A wide link becomes several, an agent's width apart, so a crowd can cross together. 0 for one link. |
| **Both Ways** | Lets agents cross from end to start too. On by default. |
| **Area** | The [area](#areas) it counts as, which sets its cost and who may cross. Default **Walkable**. **Not Walkable** leaves it out of the bake. |

Each end must be on the navmesh, or within the agent's radius of it sideways and its step height up or down. Otherwise the link connects to nothing.

Click **Edit Link** in its section to get Move handles on **Start** and **End** in the Scene view. A selected link is drawn from start to end, arched where the ends differ in height, with rings at the ends and an arrowhead if it's one-way. It's light cyan for Walkable, or its area's color. The Navigation window's **Show Nav Mesh** draws every link.

## Nav Mesh Link 2D

A Nav Mesh Link 2D does the same on a [2D navmesh](navmeshes.md#nav-mesh-surface-2d), such as across a river. Its ends are on the XY plane, by default 1 unit left and right of its entity, and **Width** is in the game's units. **Edit Link** gives its ends dots to drag. A 2D agent crosses it in a straight line.

## Crossing a link

An agent walks to a link's start, then crosses at its **Speed**:

- **As a jump** if the ends differ in height by more than its **Step Height**, or there's no floor between them. The arc rises above the higher end by a quarter of the distance across, between 0.25 and 1.5 meters.
- **As a straight walk** otherwise.

While it crosses, `OnLink` is true and `LinkProgress` goes from 0 to 1, so an animator can play a jump.

### Cross a link from your own code

To move agents across a link yourself, such as up a ladder, turn off **Auto Traverse**. The agent stops a step or two from the link's start, with `OnLink` true and the ends in `LinkStart` and `LinkEnd`. Move the entity across, then set `OnLink` to false, and the agent walks on from there.

This system climbs the agent to the link's end at 1.5 meters per second, for an agent with no parent and a **Base Offset** of 0:

```csharp
// In a plugin's Build:
ComponentType<NavMeshAgent3D> agents = world.Component<NavMeshAgent3D>();
schedule.Add("Climb ladders", [agents.Write(), world.Transform().Write()], context =>
{
    float climb = 1.5f * context.DeltaTime;
    foreach (Chunk chunk in context.Chunks)
    {
        Span<NavMeshAgent3D> walkers = chunk.GetSpan<NavMeshAgent3D>(0);
        Span<Transform> transforms = chunk.GetSpan<Transform>(1);
        for (int row = 0; row < walkers.Length; row++)
        {
            ref NavMeshAgent3D agent = ref walkers[row];
            if (!agent.OnLink || agent.AutoTraverse)
            {
                continue;
            }

            ref Transform transform = ref transforms[row];
            Vector3 at = new(transform.TranslationX, transform.TranslationY, transform.TranslationZ);
            Vector3 left = agent.LinkEnd - at;
            Vector3 next = left.Length() <= climb ? agent.LinkEnd : at + (Vector3.Normalize(left) * climb);
            (transform.TranslationX, transform.TranslationY, transform.TranslationZ) = (next.X, next.Y, next.Z);
            if (next == agent.LinkEnd)
            {
                agent.OnLink = false;   // across: the agent walks on from here
            }
        }
    }
});
```

## Areas

**Edit ▸ Project Settings ▸ Navigation** lists the kinds of floor under **Areas**. **Walkable** is any floor flat enough, at a cost of 1 per meter. **Not Walkable** is a wall. You can add up to sixteen more:

| Property | Description |
| --- | --- |
| **Name** | The name used in **Area** and **Area Mask**. |
| **Cost** | The cost per meter, compared with Walkable's 1. |
| **Color** | Its color on the navmesh in the Scene view. |

Every project starts with **Jump**, at a cost of 2, drawn orange, for links that are jumped.

A path takes the cheapest way. Water at a cost of 3 is crossed only where going around is more than three times as long, and a road at 0.5 draws agents onto it. Cost changes apply right away. Changing which floor is which area needs a new bake.

## Give a floor an area

A floor gets its area when the navmesh is baked:

- A [Nav Mesh Modifier 3D](navmeshes.md#nav-mesh-modifier-3d) sets it for its entity's meshes and colliders, and those under it.
- A [Nav Mesh Modifier Volume 3D](navmeshes.md#nav-mesh-modifier-volume-3d) sets it for the floor inside its box.
- A link uses its own **Area**.

Everything else is Walkable. Where one of your areas overlaps Walkable floor, your area wins.

## Area masks

An agent walks only the areas in its **Area Mask**, **Everything** by default. The mask lists Walkable and your areas, with **Nothing** and **Everything** at the top. An agent whose mask leaves out Water walks around the pond. The mask applies to links too.

In code, a mask is an `int` with a bit per area: bit 0 for Walkable, bit 1 for your first area, and so on. −1 is every area.

```csharp
NavPath3D dry = navigation.FindPath(from, to, areaMask: 1);    // Walkable alone
agent.AreaMask = 1 | (1 << 2);                                 // Walkable and the project's second area
```

## Notes

- A mask covers sixteen areas, Walkable and your first fifteen. Your sixteenth area is walked or not as Walkable is, though it keeps its own cost.

## See also

- [Navmeshes](navmeshes.md)
- [Agents](agents.md)
- Scripting API: [NavMeshLink3D](../../api/abyss.navigation.navmeshlink3d.md), [NavMeshLink2D](../../api/abyss.navigation.navmeshlink2d.md), [NavigationSettings](../../api/abyss.navigation.navigationsettings.md), [NavArea3D](../../api/abyss.navigation.navarea3d.md)
