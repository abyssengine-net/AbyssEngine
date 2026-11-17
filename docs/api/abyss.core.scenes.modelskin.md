# ModelSkin

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

One skin of a model, as its import lists it.

```csharp
public record ModelSkin
```

## Constructors

### ModelSkin

```csharp
public ModelSkin(int Joints, IReadOnlyList<string> Meshes)
```

One skin of a model, as its import lists it.

**Parameters**

- `Joints`: How many joints it has.
- `Meshes`: The meshes drawn with it, by their labels: `Mesh0/Primitive0`.

## Properties

### Joints

```csharp
public int Joints { get; init; }
```

How many joints it has.

### Meshes

```csharp
public IReadOnlyList<string> Meshes { get; init; }
```

The meshes drawn with it, by their labels: `Mesh0/Primitive0`.
