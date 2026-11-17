# ImportTarget

Record struct in `Abyss.Core`, from `Abyss.Core`.

What a texture is imported for: its platform's GPUs, and the format its platform's tab names.

```csharp
public readonly record struct ImportTarget
```

## Remarks

Laid out to match the engine's own `ImportTarget`, two `uint`s.

## Constructors

### ImportTarget

```csharp
public ImportTarget(ImportGpu Gpu, ImportFormat Format)
```

What a texture is imported for: its platform's GPUs, and the format its platform's tab names.

**Parameters**

- `Gpu`: The GPUs it is imported for.
- `Format`: The block its platform's tab names; a phone's only.

Laid out to match the engine's own `ImportTarget`, two `uint`s.

## Properties

### Gpu

```csharp
public ImportGpu Gpu { get; init; }
```

The GPUs it is imported for.

### Format

```csharp
public ImportFormat Format { get; init; }
```

The block its platform's tab names; a phone's only.

### Desktop

```csharp
public static ImportTarget Desktop { get; }
```

A desktop's, the format its Compression picks: every texture the editor draws is imported for it.

### IsDesktop

```csharp
public bool IsDesktop { get; }
```

Whether it is a desktop's, which the editor's own imports are.
