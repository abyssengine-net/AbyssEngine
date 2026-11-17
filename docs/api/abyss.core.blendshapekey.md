# BlendShapeKey

Record struct in `Abyss.Core`, from `Abyss.Core`.

A blend shape of a model, as the build writes a key of each from the model's sidecar beside its clips' and meshes' keys: `Addresses.Face.BlendShapes.Smile`, which sets its weight through [`World.BlendShapes`](abyss.core.world.md#blendshapes). A shape renamed or taken out of the model is then a build error where its key is used, rather than a weight that sets nothing.

```csharp
public readonly record struct BlendShapeKey
```

## Constructors

### BlendShapeKey

```csharp
public BlendShapeKey(string Name, int Index, string Model)
```

A blend shape of a model, as the build writes a key of each from the model's sidecar beside its clips' and meshes' keys: `Addresses.Face.BlendShapes.Smile`, which sets its weight through [`World.BlendShapes`](abyss.core.world.md#blendshapes). A shape renamed or taken out of the model is then a build error where its key is used, rather than a weight that sets nothing.

**Parameters**

- `Name`: What the model calls it.
- `Index`: Its place among its mesh's shapes, which a weight is set at with nothing looked up; -1 where the model's meshes have it in different places, and it is found by its name.
- `Model`: The identity of the model it is a shape of, thirty-two hexadecimal digits. On another model's meshes the key finds a shape by its name, never another shape at its place.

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

Its place among its mesh's shapes, which a weight is set at with nothing looked up; -1 where the model's meshes have it in different places, and it is found by its name.

### Model

```csharp
public string Model { get; init; }
```

The identity of the model it is a shape of, thirty-two hexadecimal digits. On another model's meshes the key finds a shape by its name, never another shape at its place.
