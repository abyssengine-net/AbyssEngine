# PrefabId

Record struct in `Abyss.Core`, from `Abyss.Core`.

A prefab a game loaded to make instances of: a hand-made `.prefab` or a model's, by the path it was loaded by. See [`World.LoadPrefab`](abyss.core.world.md#loadprefab).

```csharp
public readonly record struct PrefabId
```

## Remarks

**A number, as a mesh's id is**, so a component or a resource can keep it: its kind in the top byte, its number among prefabs below, and zero for none. Loading the same prefab again gives the same id, held once more; each load is given back with [`World.Release`](abyss.core.world.md#release-2).

## Constructors

### PrefabId

```csharp
public PrefabId(ulong Value)
```

A prefab a game loaded to make instances of: a hand-made `.prefab` or a model's, by the path it was loaded by. See [`World.LoadPrefab`](abyss.core.world.md#loadprefab).

**Parameters**

- `Value`: The id: its kind in the top byte, its number among prefabs below.

**A number, as a mesh's id is**, so a component or a resource can keep it: its kind in the top byte, its number among prefabs below, and zero for none. Loading the same prefab again gives the same id, held once more; each load is given back with [`World.Release`](abyss.core.world.md#release-2).

## Properties

### Value

```csharp
public ulong Value { get; init; }
```

The id: its kind in the top byte, its number among prefabs below.

### None

```csharp
public static PrefabId None { get; }
```

No prefab.

### IsNone

```csharp
public bool IsNone { get; }
```

Whether this names no prefab.

## Methods

### ToString

```csharp
public override string ToString()
```

The id as a person reads it: `prefab 3`.
