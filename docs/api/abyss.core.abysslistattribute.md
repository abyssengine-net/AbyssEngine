# AbyssListAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a plain-data struct as the item type of a list component: an entity with it holds a list of them that grows and shrinks as needed.

```csharp
public sealed class AbyssListAttribute : Attribute
```

## Remarks

The list is the component. A component is plain data the engine copies as bytes (spawns, command buffers, scenes and Play's snapshot all do), so a list cannot be one of its fields: every copy would share it. Instead the engine keeps each entity's items, frees them with the component and copies them when the entity is copied. Code reaches them through a [`DynamicList<T>`](abyss.core.dynamiclist-1.md), a view it must not keep: in a system from its chunk ([`Chunk.GetLists`](abyss.core.chunk.md#getlistst)), elsewhere through [`World.ListOf`](abyss.core.world.md#listoft).

The item is described like a component: the Inspector shows its fields as list elements, and scenes save them. For a short list of known size, a [`FixedList8<T>`](abyss.core.fixedlist8-1.md) field in a component is plain data and needs none of this.

```csharp
[AbyssList]
public partial struct Waypoint
{
    public Vector3 Position;
    public float Wait;
}

ListType<Waypoint> path = Waypoint.Register(world);
world.ListOf<Waypoint>(entity).Add(new Waypoint { Position = target });
```

## Properties

### Name

```csharp
public string? Name { get; set; }
```

The name the engine knows the list by; defaults to the type's.

### Page

```csharp
public string? Page { get; set; }
```

The page that documents the list, which the **?** on its header in the editor's Inspector opens: a whole address, or a page of the Abyss Manual by its path there. See [`AbyssComponentAttribute.Page`](abyss.core.abysscomponentattribute.md#page).
