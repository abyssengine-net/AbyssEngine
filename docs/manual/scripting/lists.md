# Lists

A list is a component that holds any number of items, such as a path's points, an inventory's stacks or a spawner's waves.

## Declaring a list

Mark a `partial` struct `[AbyssList]`. The struct is one item, and an entity with the list holds any number of them:

```csharp
[AbyssList]
public partial struct Waypoint
{
    public Vector3 Position;
    public float Wait = 0.5f;
}
```

An item's fields can be anything a component's can (see [Declaring a component](../concepts/csharp.md#declaring-a-component)), and a field's initializer is a new item's starting value. `[AbyssList]` takes the same `Name` and `Page` settings as `[AbyssComponent]`. `world.List<Waypoint>()` gives the list's `ListType<Waypoint>`.

A list is a component of its own, so put an entity's other values in a component beside it. When the items have a maximum count, a `FixedList8<T>` to `FixedList128<T>` field in a component is faster.

## Reaching a list

You reach an entity's items through a `DynamicList<T>`, a view of them in place:

| Member | Description |
| --- | --- |
| `Count`, `Capacity` | How many items it holds, and how many it has room for. |
| `this[index]` | The item at `index`, to read or write in place, as in `path[0].Wait = 1f`. |
| `Add`, `AddRange`, `Insert` | Add items at the end, or at an index. |
| `RemoveAt`, `RemoveAtSwapBack`, `Clear` | Remove an item and move the rest back, remove one and move the last into its place, or remove every item. |
| `EnsureCapacity(count)` | Makes room for `count` items. |
| `AsSpan()`, `ToArray()` | The items as a span, or a copy of them. |

`foreach (ref Waypoint point in path)` walks the items, so you can write each in place. You can't keep a view in a field or a component. After a spawn, a despawn or a component added or removed, the view throws, and you reach the list again. A span from `AsSpan` is valid until the list next grows.

## In a system

A system method takes a list like a component, one entity's at a time:

```csharp
[AbyssSystem]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Walk(ref Walker walker, DynamicList<Waypoint> path)
{
    Vector3 to = path[walker.At].Position;
}

// In a plugin's Build:
Walking.AddWalk(schedule, world.Component<Walker>(), world.List<Waypoint>());
```

`ReadOnlyDynamicList<T>` reads the list instead, and `ListColumn<T>` and `ReadOnlyListColumn<T>` take a chunk's lists. By hand, the term is `list.Write()` or `list.Read()`, and `chunk.GetLists<T>(column)` gives the column. A system with `Parallel = true` can add to each row's list from any thread.

## Outside a system

Between frames, `world.ListOf<Waypoint>(entity)` gives an entity's list, and `world.SetList(entity, path, items)` replaces its items. An entity spawned with a list starts with an empty one, which a command buffer can fill in the same frame with `commands.SetList(entity, path, items)`.

## In scenes

A scene writes a list as `Count` and each item's fields under its index, leaving out fields at their starting value:

```json
"Waypoint": { "Count": 2, "[0].Position.X": 4, "[1].Position.Z": -3, "[1].Wait": 2 }
```

A prefab instance writes only the item fields it changed. When you change the item type and rebuild, each item keeps its field values by name, and `[FormerlySerializedAs]` finds a renamed field.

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
