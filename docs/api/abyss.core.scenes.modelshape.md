# ModelShape

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

One blend shape of a model's mesh.

```csharp
public record ModelShape
```

## Constructors

### ModelShape

```csharp
public ModelShape(string Name, float Weight)
```

One blend shape of a model's mesh.

**Parameters**

- `Name`: What it is called: the file's name for it, or `Shape0` and on.
- `Weight`: The weight the file starts it at: 0 the mesh as it is, 1 the shape whole.

## Properties

### Name

```csharp
public string Name { get; init; }
```

What it is called: the file's name for it, or `Shape0` and on.

### Weight

```csharp
public float Weight { get; init; }
```

The weight the file starts it at: 0 the mesh as it is, 1 the shape whole.
