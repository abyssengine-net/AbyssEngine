# Lists

A list is a component that holds any number of items, such as a path's points, an inventory's stacks or a spawner's waves.

## Declaring a list

Mark a `partial` struct `[AbyssList]`. The struct is one item, and an entity with the list holds any number of them:

```csharp
using System.Numerics;
using Abyss.Core;

[AbyssList]
public partial struct Waypoint
{
    public Vector3 Position;

    [Tooltip("How long to wait here, in seconds.")]
    public float Wait = 0.5f;
}
```

An item's fields can be anything a component's can (see [Declaring a component](../concepts/csharp.md#declaring-a-component)), and the same attributes shape how the Inspector shows them. A field's initializer is a new item's starting value. `[AbyssList]` takes the same `Name` and `Page` settings as `[AbyssComponent]`.

A list is a component of its own, so put an entity's other values in a component beside it. The engine frees the items with the list or the entity, and copies them when the entity is copied. `world.List<Waypoint>()` gives the list's `ListType<Waypoint>`.

A list's items live outside the entity's row, so a system jumps elsewhere in memory for each entity. When the items have a maximum count, a `FixedList8<T>` to `FixedList128<T>` field in a component is faster, because it keeps them in the row.

## Reaching a list

You reach an entity's items through a `DynamicList<T>`, a view of them in place:

| Member | Description |
| --- | --- |
| `Count`, `Capacity` | How many items it holds, and how many it has room for. |
| `this[index]` | The item at `index`, to read or write in place: `path[0].Wait = 1f`. |
| `Add(item)`, `AddRange(items)` | Adds at the end. |
| `Insert(index, item)` | Inserts an item at `index`, moving the rest along. |
| `RemoveAt(index)` | Removes an item, moving the rest back. |
| `RemoveAtSwapBack(index)` | Removes an item and moves the last into its place, for a list whose order doesn't matter. |
| `Clear()` | Removes every item. |
| `EnsureCapacity(count)` | Makes room for `count` items. |
| `AsSpan()`, `ToArray()` | The items as a span, or a copy of them. |

`foreach (ref Waypoint point in path)` walks the items, so you can write each in place.

A view is a `ref struct`, so you can't keep one in a field or a component. After a structural change, such as a spawn, a despawn or a component added or removed, the view throws, and you reach the list again. A span from `AsSpan` is valid until the list next grows, as with a `List<T>`.

## In a system

A system method takes a list like a component, one entity's at a time:

```csharp
public static partial class Walking
{
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Walk(ref Transform transform, ref Walker walker, DynamicList<Waypoint> path, in SystemContext context)
    {
        if (path.Count == 0)
        {
            return;
        }

        Vector3 to = path[walker.At].Position;
        // ...
    }
}

// In a plugin's Build:
Walking.AddWalk(schedule, world.Transform(), world.Component<Walker>(), world.List<Waypoint>());
```

| Parameter | Description |
| :--- | :--- |
| `DynamicList<T>` / `ReadOnlyDynamicList<T>` | Writes or reads list `T`, one entity at a time. |
| `ListColumn<T>` / `ReadOnlyListColumn<T>` | Writes or reads list `T`, a chunk at a time. `column[row]` is one row's. |

By hand, a list's term is `list.Write()` or `list.Read()`, and `chunk.GetLists<T>(column)` or `chunk.GetReadOnlyLists<T>(column)` gives its column.

A list grows only its own entity's items, so a system with `Parallel = true` can add to each row's list from any thread.

## Outside a system

Between frames, or in an editor tool, `world.ListOf<Waypoint>(entity)` gives an entity's list as a view, and marks it changed. `world.SetList(entity, path, items)` replaces all its items. For code without the item type, `world.ListCount`, `world.ReadList`, `world.WriteList` and `world.ResizeList` read and write a list's items as bytes, by component id.

## Spawning an entity with a list

An entity spawned with a list, through a command buffer or `world.Spawn`, starts with an empty one. A command buffer can fill it in the same frame:

```csharp
SpawnBatch spawned = commands.Spawn(world.CreateArchetype(path.Id, walker.Id), 1);
commands.SetList(spawned.Entities[0], path, [new Waypoint { Position = start }, new Waypoint { Position = end }]);
```

`AddComponents` gives an empty list to entities that lack one, and leaves existing items alone.

## In the editor, scenes and Play

The Inspector shows a list as **Items**, with its size, **+** to add a copy of the last item, **-** to remove the last, and **Element 0**, **Element 1** and so on. In an empty list, **+** adds an item with its starting values. Each change is one undo.

A scene writes a list as `Count` and each item's fields under its index, such as `[0].Position.X`, leaving out fields still at their starting value:

```json
"Waypoint": { "Count": 2, "[0].Position.X": 4, "[1].Position.Z": -3, "[1].Wait": 2 }
```

A prefab instance writes only the item fields it changed, and you revert or apply each one in the Inspector as with a component field. An item's `EntityRef` names an entity in the scene, as a component's does.

Stop puts each list back as it was at Play, and Duplicate and Paste give the copy its own list. When you change the item type and rebuild, each item keeps its field values by name, and `[FormerlySerializedAs]` finds a renamed field. A list whose code is gone keeps its items until the code is back.

## In the Scripting API

- [AbyssListAttribute](../../api/abyss.core.abysslistattribute.md): declares a list's item.
- [ListType&lt;T&gt;](../../api/abyss.core.listtype-1.md): a registered list, with its query terms.
- [DynamicList&lt;T&gt;](../../api/abyss.core.dynamiclist-1.md) and [ReadOnlyDynamicList&lt;T&gt;](../../api/abyss.core.readonlydynamiclist-1.md): one entity's list.
- [ListColumn&lt;T&gt;](../../api/abyss.core.listcolumn-1.md) and [ReadOnlyListColumn&lt;T&gt;](../../api/abyss.core.readonlylistcolumn-1.md): a chunk's lists.
- [ListLayout](../../api/abyss.core.listlayout.md): what one item of a list is.

## See also

- [C# in a game](../concepts/csharp.md)
- [Texts](texts.md)
- [The Inspector](../editor/inspector.md)
