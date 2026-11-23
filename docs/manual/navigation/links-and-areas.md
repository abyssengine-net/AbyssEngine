# Links and areas

A link lets agents cross what the navmesh can't walk, such as a gap, a ledge or a ladder. An area is a kind of floor, such as a road or water, with a cost per meter to walk.

## Nav Mesh Link 3D

A Nav Mesh Link 3D connects its **Start** to its **End**. It bakes into the navmesh of each [surface](navmeshes.md#nav-mesh-surface-3d) that collects it, so bake again after you move a link.

| Property | Description |
| --- | --- |
| **Start** | Where it starts, in its entity's units. |
| **End** | Where it ends, in its entity's units. |
| **Width** | Its width in meters, so a crowd can cross together. 0 for one link. |
| **Both Ways** | Lets agents cross from end to start too. |
| **Area** | The [area](#areas) it counts as. |

Each end must be on or near the navmesh. To move the ends in the Scene view, click **Edit Link** in its section.

## Nav Mesh Link 2D

A Nav Mesh Link 2D does the same on a [2D navmesh](navmeshes.md#nav-mesh-surface-2d), such as across a river. Its ends are on the XY plane, and **Width** is in the game's units. A 2D agent crosses it in a straight line.

## Crossing a link

An agent crosses a link at its **Speed**. It jumps if the ends differ in height by more than its **Step Height**, or if there's no floor between them. While it crosses, `OnLink` is true and `LinkProgress` goes from 0 to 1, so an animator can play a jump.

### Cross a link from your own code

To move agents across a link yourself, such as up a ladder, turn off **Auto Traverse**. The agent stops near the link's start, with `OnLink` true and the ends in `LinkStart` and `LinkEnd`. Move the entity across, then set `OnLink` to false.

This system climbs an agent with no parent and a **Base Offset** of 0 to the link's end at 1.5 meters per second:

```csharp
// In a static partial class, added in a plugin's Build with AddClimb, as any system is.
[AbyssSystem]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Climb(ref NavMeshAgent3D agent, ref Transform transform, in SystemContext context)
{
    if (!agent.OnLink || agent.AutoTraverse)
    {
        return;
    }

    float climb = 1.5f * context.DeltaTime;
    Vector3 at = new(transform.TranslationX, transform.TranslationY, transform.TranslationZ);
    Vector3 left = agent.LinkEnd - at;
    Vector3 next = left.Length() <= climb ? agent.LinkEnd : at + (Vector3.Normalize(left) * climb);
    (transform.TranslationX, transform.TranslationY, transform.TranslationZ) = (next.X, next.Y, next.Z);
    if (next == agent.LinkEnd)
    {
        agent.OnLink = false;   // across: the agent walks on from here
    }
}
```

## Areas

**Edit ▸ Project Settings ▸ Navigation** lists the kinds of floor under **Areas**. **Walkable** costs 1 per meter, and **Not Walkable** is a wall. You can add up to sixteen more.

| Property | Description |
| --- | --- |
| **Name** | The name used in **Area** and **Area Mask**. |
| **Cost** | The cost per meter, compared with Walkable's 1. |
| **Color** | Its color on the navmesh in the Scene view. |

Every project starts with **Jump**, at a cost of 2, for links that are jumped. A path takes the cheapest way, so a road at 0.5 draws agents onto it. A floor gets its area from a [Nav Mesh Modifier 3D](navmeshes.md#nav-mesh-modifier-3d) or a [Nav Mesh Modifier Volume 3D](navmeshes.md#nav-mesh-modifier-volume-3d) when the navmesh is baked, and is Walkable otherwise.

## Area masks

An agent walks only the areas in its **Area Mask**, links included.

In code, a mask is an `int` with a bit per area. Bit 0 is Walkable, bit 1 your first area, and so on. −1 is every area.

```csharp
NavPath3D dry = navigation.FindPath(from, to, areaMask: 1);    // Walkable alone
agent.AreaMask = 1 | (1 << 2);                                 // Walkable and the project's second area
```

## See also

- [Navmeshes](navmeshes.md)
- [Agents](agents.md)
- Scripting API: [NavMeshLink3D](../../api/abyss.navigation.navmeshlink3d.md), [NavMeshLink2D](../../api/abyss.navigation.navmeshlink2d.md), [NavigationSettings](../../api/abyss.navigation.navigationsettings.md), [NavArea3D](../../api/abyss.navigation.navarea3d.md)
