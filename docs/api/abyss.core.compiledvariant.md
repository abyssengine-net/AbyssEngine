# CompiledVariant

Record in `Abyss.Core`, from `Abyss.Core`.

One compiled variant of a shader, as the world is given it.

```csharp
public record CompiledVariant
```

## Constructors

### CompiledVariant

```csharp
public CompiledVariant(string Variant, string Artifact)
```

One compiled variant of a shader, as the world is given it.

**Parameters**

- `Variant`: Its switches, as the engine writes them.
- `Artifact`: Its SPIR-V file, its whole path.

## Properties

### Variant

```csharp
public string Variant { get; init; }
```

Its switches, as the engine writes them.

### Artifact

```csharp
public string Artifact { get; init; }
```

Its SPIR-V file, its whole path.
