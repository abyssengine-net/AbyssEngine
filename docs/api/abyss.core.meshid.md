# MeshId

Record struct in `Abyss.Core`, from `Abyss.Core`.

The id of a mesh the engine created, which a caller holds instead of a handle.

```csharp
public readonly record struct MeshId
```

## Remarks

A Bevy `Handle<Mesh>` is reference-counted and unloads the asset when the last one drops, so the engine keeps the handle and returns a number that can go anywhere: a command buffer, a component, a save file. The world keeps the asset until [`World.Release`](abyss.core.world.md#release-4), and after that while anything else holds it (an entity drawn with it, a material using an image); then it goes and the id is refused as released. An id is never reused. `default` is no mesh: every id encodes its kind in its top byte, and no kind is zero.

## Constructors

### MeshId

```csharp
public MeshId(ulong Value)
```

The id of a mesh the engine created, which a caller holds instead of a handle.

**Parameters**

- `Value`: The engine's id: its kind in the top byte, its number within that kind below.

A Bevy `Handle<Mesh>` is reference-counted and unloads the asset when the last one drops, so the engine keeps the handle and returns a number that can go anywhere: a command buffer, a component, a save file. The world keeps the asset until [`World.Release`](abyss.core.world.md#release-4), and after that while anything else holds it (an entity drawn with it, a material using an image); then it goes and the id is refused as released. An id is never reused. `default` is no mesh: every id encodes its kind in its top byte, and no kind is zero.

## Properties

### Value

```csharp
public ulong Value { get; init; }
```

The engine's id: its kind in the top byte, its number within that kind below.

## Methods

### ToString

```csharp
public override string ToString()
```

The id as a person reads it: `mesh 3`.
