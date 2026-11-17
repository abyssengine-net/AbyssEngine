# EntityRow

Struct in `Abyss.Core`, from `Abyss.Core`.

One entity, as a list of them crosses from the engine.

```csharp
public struct EntityRow
```

## Remarks

The index is carried rather than unpacked from [`EntityRow.Id`](abyss.core.entityrow.md#id), as Bevy does not promise how an id's bits are laid out. The parent, flags and archetype are here so a panel showing a tree gets every row's in one crossing.

## Fields

### Id

```csharp
public ulong Id
```

The opaque id, which is what every call that takes an entity wants.

### Parent

```csharp
public ulong Parent
```

The opaque id of this entity's parent, or zero, never a valid entity, when it has none.

### Scene

```csharp
public SceneId Scene
```

The scene this entity is in, or [`SceneId.None`](abyss.core.sceneid.md#none) when it is in none.

### Index

```csharp
public uint Index
```

The index: short, stable while the entity lives, and worth showing a person.

### Generation

```csharp
public uint Generation
```

How many times this index has been reused.

### Flags

```csharp
public EntityKind Flags
```

What sort of entity this is.

### Archetype

```csharp
public uint Archetype
```

Which set of components this entity carries: the same number for every entity carrying the same ones, never changing while the world lives, so [`World.ArchetypeComponents`](abyss.core.world.md#archetypecomponents) is asked once a number. Meaningless in another world, and never written to a file.

### Order

```csharp
public uint Order
```

Where it comes among its siblings, from zero: its place in its parent's children, or among the entities with no parent; `uint.MaxValue` for the engine's own with none, which have no order. See [`World.Place`](abyss.core.world.md#place).
