# BlendShapeName

Record in `Abyss.Core`, from `Abyss.Core`.

One of a model's blend shapes, as the model's sidecar keeps it for the key the build writes of it: `Addresses.Face.BlendShapes.Smile`.

```csharp
public record BlendShapeName
```

## Constructors

### BlendShapeName

```csharp
public BlendShapeName(string Name, int Index)
```

One of a model's blend shapes, as the model's sidecar keeps it for the key the build writes of it: `Addresses.Face.BlendShapes.Smile`.

**Parameters**

- `Name`: What the model calls it.
- `Index`: Its place among its mesh's shapes, the same in every mesh of the model that has it; -1 where two meshes have it in different places, and a weight is set by its name.

## Properties

### Name

```csharp
public string Name { get; init; }
```

What the model calls it.

### Index

```csharp
public int Index { get; init; }
```

Its place among its mesh's shapes, the same in every mesh of the model that has it; -1 where two meshes have it in different places, and a weight is set by its name.

## Methods

### Of

```csharp
public static IReadOnlyList<BlendShapeName> Of(ModelDescription described)
```

Every blend shape of a model's meshes, each once, in the order they come.

**Parameters**

- `described`
