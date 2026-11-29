# CameraFog

Record struct in `Abyss.Core`, from `Abyss.Core`.

How far a camera sees through the air: the color it fades to, how fast, and the glow toward the sun. `CameraFog.Linear(sky, 96f, 128f)` hides the edge of a world drawn to 128 meters in the sky's color.

```csharp
public readonly record struct CameraFog
```

## Remarks

Colors are sRGB with alpha, alpha being how much fog there is at its thickest. Materials are fogged but the sky behind them is not, so a fog in the sky's color blends the two. A camera's [`CameraSky`](abyss.core.camerasky.md) is tone-mapped like its materials, so a fog in the horizon's color matches the sky whatever the camera's Tonemapping. The window's clear color is tone-mapped only by an HDR camera, so a fog in the clear color looks darker on a camera that is not HDR and tone-maps (as Bevy's cameras start out doing), unless its Tonemapping is None. Laid out as `abyss_core::render::CameraFog`, 52 bytes.

## Constructors

### CameraFog

```csharp
public CameraFog(Vector4 Color, Vector4 SunColor, float SunExponent, FogFalloff Falloff, float Start, float End, float Density)
```

How far a camera sees through the air: the color it fades to, how fast, and the glow toward the sun. `CameraFog.Linear(sky, 96f, 128f)` hides the edge of a world drawn to 128 meters in the sky's color.

**Parameters**

- `Color`: The color it fades to.
- `SunColor`: The glow's color when looking toward a directional light; transparent for none.
- `SunExponent`: How tight the glow is: higher is smaller.
- `Falloff`: How it thickens.
- `Start`: Where a linear fog starts, in meters from the camera.
- `End`: Where a linear fog is complete.
- `Density`: How fast an exponential fog thickens.

Colors are sRGB with alpha, alpha being how much fog there is at its thickest. Materials are fogged but the sky behind them is not, so a fog in the sky's color blends the two. A camera's [`CameraSky`](abyss.core.camerasky.md) is tone-mapped like its materials, so a fog in the horizon's color matches the sky whatever the camera's Tonemapping. The window's clear color is tone-mapped only by an HDR camera, so a fog in the clear color looks darker on a camera that is not HDR and tone-maps (as Bevy's cameras start out doing), unless its Tonemapping is None. Laid out as `abyss_core::render::CameraFog`, 52 bytes.

## Properties

### Color

```csharp
public Vector4 Color { get; init; }
```

The color it fades to.

### SunColor

```csharp
public Vector4 SunColor { get; init; }
```

The glow's color when looking toward a directional light; transparent for none.

### SunExponent

```csharp
public float SunExponent { get; init; }
```

How tight the glow is: higher is smaller.

### Falloff

```csharp
public FogFalloff Falloff { get; init; }
```

How it thickens.

### Start

```csharp
public float Start { get; init; }
```

Where a linear fog starts, in meters from the camera.

### End

```csharp
public float End { get; init; }
```

Where a linear fog is complete.

### Density

```csharp
public float Density { get; init; }
```

How fast an exponential fog thickens.

## Methods

### Linear

```csharp
public static CameraFog Linear(Vector4 color, float start, float end)
```

A fog of `color` from `start` meters to whole at `end`, no glow.

**Parameters**

- `color`
- `start`
- `end`

### Exponential

```csharp
public static CameraFog Exponential(Vector4 color, float density, bool squared = false)
```

A fog of `color` thickening by `density`, squared for mist that is clear near, no glow.

**Parameters**

- `color`
- `density`
- `squared`
