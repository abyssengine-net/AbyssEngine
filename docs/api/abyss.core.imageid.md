# ImageId

Record struct in `Abyss.Core`, from `Abyss.Core`.

The id of an image the engine loaded or made. See [`MeshId`](abyss.core.meshid.md).

```csharp
public readonly record struct ImageId
```

## Remarks

One read from disk exists before the file is read: [`World.StateOf`](abyss.core.world.md#stateof-2) says whether anything is in it yet. One made from pixels, with [`CreateImage`](abyss.core.world.md#createimage), is there at once.

## Constructors

### ImageId

```csharp
public ImageId(ulong Value)
```

The id of an image the engine loaded or made. See [`MeshId`](abyss.core.meshid.md).

**Parameters**

- `Value`: The engine's id.

One read from disk exists before the file is read: [`World.StateOf`](abyss.core.world.md#stateof-2) says whether anything is in it yet. One made from pixels, with [`CreateImage`](abyss.core.world.md#createimage), is there at once.

## Properties

### Value

```csharp
public ulong Value { get; init; }
```

The engine's id.

## Methods

### ToString

```csharp
public override string ToString()
```

The id as a person reads it: `image 3`.
