# ClipId

Record struct in `Abyss.Core`, from `Abyss.Core`.

The id of a model's clip the engine loaded. See [`MeshId`](abyss.core.meshid.md).

```csharp
public readonly record struct ClipId
```

## Remarks

A clip is a piece of its model, named after the model's path, as a mesh is: `models/fox.gltf#Walk`. It is played on an entity with an animator - a model's prefab has one at its root wherever the model has clips or a skin - by [`World.Play`](abyss.core.world.md#play) or [`CommandBuffer.Play`](abyss.core.commandbuffer.md#play).

## Constructors

### ClipId

```csharp
public ClipId(ulong Value)
```

The id of a model's clip the engine loaded. See [`MeshId`](abyss.core.meshid.md).

**Parameters**

- `Value`: The engine's id.

A clip is a piece of its model, named after the model's path, as a mesh is: `models/fox.gltf#Walk`. It is played on an entity with an animator - a model's prefab has one at its root wherever the model has clips or a skin - by [`World.Play`](abyss.core.world.md#play) or [`CommandBuffer.Play`](abyss.core.commandbuffer.md#play).

## Properties

### Value

```csharp
public ulong Value { get; init; }
```

The engine's id.

### None

```csharp
public static ClipId None { get; }
```

No clip.

### IsNone

```csharp
public bool IsNone { get; }
```

Whether this names no clip.

## Methods

### ToString

```csharp
public override string ToString()
```

The id as a person reads it: `clip 3`.
