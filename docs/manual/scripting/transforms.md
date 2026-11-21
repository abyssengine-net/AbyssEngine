# Transforms and parents

An entity's `Transform` holds its position, rotation and scale, relative to its parent. This page covers the Transform in the Inspector and in code, world positions, and parents and children.

## Transform

The **Transform** section of the Inspector has three rows:

| Property | Description |
| --- | --- |
| **Position** | X, Y and Z, relative to the parent, or to the world if there's no parent. |
| **Rotation** | Three angles in degrees, about X, Y and Z. |
| **Scale** | The size along each of the entity's own axes. 1 is its natural size. |

The rotation applies about Z first, then X, then Y, each about the world's axes. The engine stores it as a quaternion, so the angles you read back can differ from the ones you typed and still mean the same rotation. The Inspector's **Debug** view shows the quaternion. The Scene view's Move, Rotate and Scale tools also change the Transform (see [The Scene view](../editor/scene-view.md)).

A Transform is Bevy's own `Transform`, and it's optional. An entity that only holds game state doesn't need one, and **Remove Component** removes it. Components that need one, such as a mesh or a light, bring one when you add them. **Add Component** gives a Transform at the origin, unrotated, at scale 1.

## A Transform in code

In C#, `Transform` is a struct laid out like Bevy's. `world.Transform()` gives its component type.

| Member | Description |
| --- | --- |
| `Rotation` | The rotation as a quaternion, a `Vector128<float>` of x, y, z and w. |
| `RotationX`, `RotationY`, `RotationZ`, `RotationW` | The quaternion's parts, to read or set one at a time. |
| `TranslationX`, `TranslationY`, `TranslationZ` | The position, relative to the parent. |
| `ScaleX`, `ScaleY`, `ScaleZ` | The scale along each axis. |
| `Transform.Identity` | At the origin, unrotated, at scale 1. |

A zeroed `Transform` has no size and no rotation, and commands spawn components zeroed. Fill a spawn batch's transforms with `Transform.Identity`, as [Spawning entities](systems.md#spawning-entities) shows.

Build rotations with `System.Numerics.Quaternion` and store them with `Vector128.Create`. `Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll)`, in radians, turns in the same order as the Inspector's angles, with Y as yaw, X as pitch and Z as roll.

```csharp
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using Abyss.Core;

public static partial class Spinning
{
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Spin(ref Transform transform, ref Spinner spinner, in SystemContext context)
    {
        spinner.Angle += spinner.Speed * context.DeltaTime;
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, spinner.Angle);
        transform.Rotation = Vector128.Create(turn.X, turn.Y, turn.Z, turn.W);
    }
}

// In a plugin's Build:
Spinning.AddSpin(schedule, world.Transform(), world.Component<Spinner>());
```

To read a rotation back as a quaternion, use `new Quaternion(t.RotationX, t.RotationY, t.RotationZ, t.RotationW)`. A system that writes `Transform` tells Bevy the entity moved, as long as `markChanged` is on (see [Reacting to changes](systems.md#reacting-to-changes)).

Between frames, such as in a flow, use `world.ReadTransform(entity)`, which returns null if there's none, and `world.WriteTransform(entity, transform)`.

## World positions

Each entity with a Transform also has a `GlobalTransform`, its place in the world. Bevy's transform propagation works it out in `PostUpdate`, after your frame's systems have run and their commands have applied. Read it, but don't write it. `GlobalTransform` is a matrix:

| Member | Description |
| --- | --- |
| `TranslationX`, `TranslationY`, `TranslationZ` | The world position. |
| `Translation` | The same, as a `Vector128<float>` whose fourth lane is unused. |
| `AxisX`, `AxisY`, `AxisZ` | The matrix's axes, rotation and scale combined, each with an unused fourth lane. |

There's no world rotation to read. It's held in the axes.

```csharp
ComponentType<GlobalTransform> global = world.GlobalTransform();
ComponentType<Diver> diver = world.Component<Diver>();

schedule.Add("Surface", [global.Read(), diver.Write()], static context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        ReadOnlySpan<GlobalTransform> places = chunk.GetReadOnlySpan<GlobalTransform>(0);
        Span<Diver> divers = chunk.GetSpan<Diver>(1);
        for (int row = 0; row < chunk.Count; row++)
        {
            divers[row].Underwater = places[row].TranslationY < 0f;
        }
    }
});
```

### The same frame's positions

Propagation runs after your systems, so a system that reads `GlobalTransform` sees positions from the end of the last frame. That's usually what you want. When a system needs positions another system set this frame, add the engine's `ResolveTransforms` between them:

```csharp
Following.AddLead(schedule, world.Transform(), world.Component<Leader>());   // writes Transform
schedule.AddHosted(EngineSystems.ResolveTransforms);                         // works out GlobalTransform now
Following.AddAim(schedule, world.GlobalTransform(), world.Component<Turret>());   // reads it
```

It runs after every system added before it, and before every system added after it. It recomputes every entity, moved or not, so it costs the whole hierarchy each time (see [Performance](performance.md#transforms)).

## Parents and children

An entity's parent is Bevy's `ChildOf` component on it, and its children are what the Hierarchy shows under it. Moving, rotating or scaling a parent carries everything under it along.

### Setting a parent in code

A system sets parents with commands, and declares `.AndReparent`:

```csharp
context.Commands.SetParent(sword, hand);
context.Commands.ClearParent(arrow);
```

`SetParent(children, parents)` and `ClearParent(children)` take spans to change many in one command. The child keeps its Transform values, which are now relative to the new parent, so it moves in the world unless you also set its Transform. A pair whose parent is gone by the time the command applies is skipped. Dragging in the Hierarchy works differently, and keeps the entity where it is in the world (see [Arrange by dragging](../editor/hierarchy.md#arrange-by-dragging)).

`Instantiate(prefab, position, rotation, parent: hand)` places an instance under a parent, with its position and rotation relative to it.

### Reading parents

Between frames, `world.ParentOf(entity)` returns the parent, or null. A system reads `ChildOf` as a column of `ulong` parent entities:

```csharp
ComponentLayout childOf = world.LayoutOf("ChildOf");

schedule.Add("Parents", [childOf.Read(), tether.Read()], static context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        ReadOnlySpan<ulong> parents = chunk.GetReadOnlySpan<ulong>(0);
        // parents[row] is the entity above row
    }
});
```

Parents change only through commands, so the layout of `ChildOf` refuses `Write()`.

### Reading children

Between frames, `world.ChildrenOf(entity)` returns the entities under it, in Hierarchy order, or none. A system takes each entity's children as a `ChildrenView`, passed `world.Children()`:

```csharp
public static partial class Squads
{
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Count(ref Squad squad, ChildrenView children)
    {
        squad.Members = children.Count;
        foreach (ulong member in children)
        {
            // ...
        }
    }
}

// In a plugin's Build:
Squads.AddCount(schedule, world.Component<Squad>(), world.Children());
```

A view has `Count`, an indexer, `AsSpan()` and `foreach`, and works in a parallel system too. `ChildrenColumn` holds a chunk's views, with `column[row]` for one row. By hand, get one with `chunk.GetChildren(column)` and the term `world.Children().Read()`. An entity with no children has no `Children` component, so a system that takes children sees only entities that have some. Children are read-only.

### Names

An entity's name is Bevy's `Name` component, which the Hierarchy shows. Between frames, `world.EntityName(entity)` reads it, or returns null, and `world.SetEntityName(entity, name)` sets it. A system takes each entity's name as a `NameView`, passed `world.Name()`:

```csharp
[AbyssSystem]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Rally(ref Squad squad, NameView name)
{
    squad.IsCaptain = name.Is("Captain");
}

// In a plugin's Build:
AddRally(schedule, world.Component<Squad>(), world.Name());
```

`Is` compares the name with a string, or with UTF-8 such as `"Captain"u8`, without making a string. `Utf8` is the name's bytes, and `ToString()` makes a string. `NameColumn` holds a chunk's names. By hand, get one with `chunk.GetNames(column)` and the term `world.Name().Read()`. A system that takes names sees only named entities.

A system names an entity with `context.Commands.SetName(entity, name)`, and an empty name removes it. Declare `.AndSetName`, because adding or removing a name moves the entity to another archetype.

### What a parent passes down

- **Transform.** A child's world position is its own Transform on top of its parent's.
- **Scene.** A child is in its parent's scene. An entity put under another moves to that one's scene, and stays in it when taken out. See [Entities and scenes in code](../concepts/scenes-and-prefabs.md#entities-and-scenes-in-code).
- **Switched off.** The checkbox in the Inspector header, or `world.SetActive(entity, false)`, switches off the entity and everything under it. No query sees them, so no system updates them and nothing draws them. `world.IsActiveInHierarchy(entity)` says whether the entity and everything above it are on.
- **Hidden.** The eye in the Inspector header, or `world.SetVisibility(entity, EntityVisibility.Hidden)`, stops the entity being drawn, along with everything under it that's set to inherit. Systems still see and update hidden entities.
- **Despawned.** Despawning a parent despawns everything under it.

## In the Scripting API

- [Transform](../../api/abyss.core.transform.md) and [GlobalTransform](../../api/abyss.core.globaltransform.md): an entity's place relative to its parent, and in the world.
- [EngineSystems](../../api/abyss.core.enginesystems.md): `ResolveTransforms`.
- [CommandBuffer](../../api/abyss.core.commandbuffer.md): `SetParent`, `ClearParent` and `SetName`.
- [World](../../api/abyss.core.world.md): `ReadTransform`, `WriteTransform`, `ParentOf`, `ChildrenOf`, `Children`, `Name`, `EntityName`, `SetActive` and `SetVisibility`.
- [ChildrenView](../../api/abyss.core.childrenview.md) and [ChildrenColumn](../../api/abyss.core.childrencolumn.md): an entity's children in a system.
- [NameView](../../api/abyss.core.nameview.md) and [NameColumn](../../api/abyss.core.namecolumn.md): an entity's name in a system.

## See also

- [Systems and schedules](systems.md)
- [The Hierarchy](../editor/hierarchy.md)
- [Scenes and prefabs](../concepts/scenes-and-prefabs.md)
