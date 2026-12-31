# Shaders.Standard

Class in `Abyss.Core`, inside [Shaders](abyss.core.shaders.md), from `Abyss.Core`.

The values of Bevy's own surface, the standard material: set, read and tweened by these keys as a game's shader's are - `world.Tween(coin, Shaders.Standard.Color, to: clear, seconds: 0.3f)`. What they hold is the material as it is drawn; its [`MaterialSpec`](abyss.core.materialspec.md), which a file saves, stays what was asked for.

```csharp
public static class Shaders.Standard
```

## Properties

### Color

```csharp
public static ShaderParameter<Color> Color { get; }
```

Its color, alpha last.

### Emissive

```csharp
public static ShaderParameter<Color> Emissive { get; }
```

The light it gives, past 1 for a light brighter than white; its alpha is kept and not used.

### Metallic

```csharp
public static ShaderParameter<float> Metallic { get; }
```

How metal it is, from 0 to 1.

### Roughness

```csharp
public static ShaderParameter<float> Roughness { get; }
```

How rough it is, from 0 to 1.

### Reflectance

```csharp
public static ShaderParameter<float> Reflectance { get; }
```

How much light it reflects head on, from 0 to 1.

### AlphaCutoff

```csharp
public static ShaderParameter<float> AlphaCutoff { get; }
```

Where a cut-out material cuts, from 0 to 1: a material whose Transparency is Mask; nothing for any other.

### Tiling

```csharp
public static ShaderParameter<Vector2> Tiling { get; }
```

How many times its textures repeat across it, each way.

### Offset

```csharp
public static ShaderParameter<Vector2> Offset { get; }
```

How far its textures are moved across it, each way.
