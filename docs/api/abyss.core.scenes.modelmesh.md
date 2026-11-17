# ModelMesh

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

One mesh of a model: a primitive or several, each drawn with a material of its own.

```csharp
public record ModelMesh
```

## Constructors

### ModelMesh

```csharp
public ModelMesh(string? Name, IReadOnlyList<ModelPrimitive> Primitives)
```

One mesh of a model: a primitive or several, each drawn with a material of its own.

**Parameters**

- `Name`: What the file calls it.
- `Primitives`: Its primitives, in its order.

## Properties

### Name

```csharp
public string? Name { get; init; }
```

What the file calls it.

### Primitives

```csharp
public IReadOnlyList<ModelPrimitive> Primitives { get; init; }
```

Its primitives, in its order.

### Shapes

```csharp
public IReadOnlyList<ModelShape> Shapes { get; init; }
```

Its blend shapes, glTF's morph targets, which every primitive of it shares, in their order; none where it has none.
