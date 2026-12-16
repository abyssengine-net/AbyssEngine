# CompiledShader

Record struct in `Abyss.Core`, from `Abyss.Core`.

What one variant of a shader compiled to.

```csharp
public readonly record struct CompiledShader
```

## Remarks

Laid out to match the engine's own `CompiledShader`, twelve bytes.

## Constructors

### CompiledShader

```csharp
public CompiledShader(uint Bytes, uint Packed, float Milliseconds)
```

What one variant of a shader compiled to.

**Parameters**

- `Bytes`: How long its SPIR-V is.
- `Packed`: How long it is packed with LZ4, as a pack of a game built for speed holds it.
- `Milliseconds`: How long composing, checking and writing it took.

Laid out to match the engine's own `CompiledShader`, twelve bytes.

## Properties

### Bytes

```csharp
public uint Bytes { get; init; }
```

How long its SPIR-V is.

### Packed

```csharp
public uint Packed { get; init; }
```

How long it is packed with LZ4, as a pack of a game built for speed holds it.

### Milliseconds

```csharp
public float Milliseconds { get; init; }
```

How long composing, checking and writing it took.
