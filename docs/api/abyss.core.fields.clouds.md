# Fields.Clouds

Class in `Abyss.Core`, inside [Fields](abyss.core.fields.md), from `Abyss.Core`.

A camera's clouds.

```csharp
public static class Fields.Clouds
```

## Properties

### Coverage

```csharp
public static Field<float> Coverage { get; }
```

How much of the sky is cloud, from 0 (clear) to 1 (overcast).

### Density

```csharp
public static Field<float> Density { get; }
```

How thick each cloud is.

### CloudType

```csharp
public static Field<float> CloudType { get; }
```

What the clouds are like, from 0 (flat sheets) to 1 (towering heaps).

### Wind

```csharp
public static Field<Vector2> Wind { get; }
```

Where the wind blows them, in meters a second along X and Z.

### Color

```csharp
public static Field<Color> Color { get; }
```

Their color; its alpha is not used.
