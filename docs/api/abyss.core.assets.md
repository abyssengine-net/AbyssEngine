# Assets

Class in `Abyss.Core`, from `Abyss.Core`.

Values shared by every kind of asset id.

```csharp
public static class Assets
```

## Methods

### Describe

```csharp
public static string Describe(ulong id)
```

An id as a person reads it — `material 3` — rather than the number it is.

**Parameters**

- `id`: Any asset id.

## Constants

### None

```csharp
public const ulong None = 0
```

The id that means "no asset", for a field that may be empty.

Zero, as no kind is zero, so a zeroed [`MaterialSpec`](abyss.core.materialspec.md) names no textures rather than the first image made.

### LargestImage

```csharp
public const int LargestImage = 8192
```

The widest and tallest image [`CreateImage`](abyss.core.world.md#createimage) makes: WebGPU's guaranteed limit, which every GPU the engine runs on draws.
