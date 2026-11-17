# BakeWanted

Record in `Abyss.Core`, from `Abyss.Core`.

A model a plugin asked to be baked as the editor added something made of it: the model's path and the baker's name.

```csharp
public record BakeWanted
```

## Constructors

### BakeWanted

```csharp
public BakeWanted(string Model, string Baker)
```

A model a plugin asked to be baked as the editor added something made of it: the model's path and the baker's name.

**Parameters**

- `Model`
- `Baker`

## Properties

### Model

```csharp
public string Model { get; init; }
```

### Baker

```csharp
public string Baker { get; init; }
```
