# DrawnVariant

Record in `Abyss.Core`, from `Abyss.Core`.

One variant drawing asked a shader for.

```csharp
public record DrawnVariant
```

## Constructors

### DrawnVariant

```csharp
public DrawnVariant(string Shader, string Variant)
```

One variant drawing asked a shader for.

**Parameters**

- `Shader`: The shader, by its path in the `shaders` folder.
- `Variant`: Its switches, as the engine writes them: `MULTISAMPLED VERTEX_UVS MATERIAL_BIND_GROUP=3u`.

## Properties

### Shader

```csharp
public string Shader { get; init; }
```

The shader, by its path in the `shaders` folder.

### Variant

```csharp
public string Variant { get; init; }
```

Its switches, as the engine writes them: `MULTISAMPLED VERTEX_UVS MATERIAL_BIND_GROUP=3u`.
