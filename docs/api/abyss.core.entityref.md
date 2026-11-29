# EntityRef

Record struct in `Abyss.Core`, from `Abyss.Core`.

An entity a component refers to (a joint's Connected Body, a door's switch, a follower's target): the engine's number for the entity, [`EntityRef.Entity`](abyss.core.entityref.md#entity), or [`EntityRef.None`](abyss.core.entityref.md#none).

```csharp
public readonly record struct EntityRef
```

## Remarks

In the Inspector it is a slot that takes an entity dragged from the Hierarchy or picked from a list. It is saved by the entity's scene id, not its number, which is valid only in the world it came from: a load sets the field to the entity it named, an instance's to that instance's part, and an entity outside what was saved is written as none, with a note.

It keeps referring to the same entity when the editor recreates entities with new numbers: Stop restoring what play removed, undo restoring what was deleted, and duplicating several entities, whose copies refer to each other where the originals did; see [`Repoint`](abyss.core.world.md#repoint).

## Constructors

### EntityRef

```csharp
public EntityRef(ulong Entity)
```

An entity a component refers to (a joint's Connected Body, a door's switch, a follower's target): the engine's number for the entity, [`EntityRef.Entity`](abyss.core.entityref.md#entity), or [`EntityRef.None`](abyss.core.entityref.md#none).

**Parameters**

- `Entity`: The entity's number, as [`Chunk.Entities`](abyss.core.chunk.md#entities) gives it; 0 for none.

In the Inspector it is a slot that takes an entity dragged from the Hierarchy or picked from a list. It is saved by the entity's scene id, not its number, which is valid only in the world it came from: a load sets the field to the entity it named, an instance's to that instance's part, and an entity outside what was saved is written as none, with a note.

It keeps referring to the same entity when the editor recreates entities with new numbers: Stop restoring what play removed, undo restoring what was deleted, and duplicating several entities, whose copies refer to each other where the originals did; see [`Repoint`](abyss.core.world.md#repoint).

## Properties

### Entity

```csharp
public ulong Entity { get; init; }
```

The entity's number, as [`Chunk.Entities`](abyss.core.chunk.md#entities) gives it; 0 for none.

### None

```csharp
public static EntityRef None { get; }
```

No entity.

### IsNone

```csharp
public bool IsNone { get; }
```

Whether it names no entity.
