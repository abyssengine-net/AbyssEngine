# CameraSky

Record struct in `Abyss.Core`, from `Abyss.Core`.

A sky drawn behind everything a camera sees, where its clear color would show: a color straight up, one at the horizon and one straight down, blended by view height, plus a glow toward each directional light.

```csharp
public readonly record struct CameraSky
```

## Remarks

Colors are sRGB and drawn as given, so a fog in the horizon's color fades the distance into the sky; the glow is the fog's ([`CameraFog.SunColor`](abyss.core.camerafog.md#suncolor)), so a sky and a fog with the same glow match. It is tone-mapped as the camera tone-maps its materials, whatever its Tonemapping. Under a sun going through the air ([`LightSun.ThroughTheAir`](abyss.core.lightsun.md#throughtheair)) the colors darken as it sets, never below themselves times [`CameraSky.Night`](abyss.core.camerasky.md#night), and the stars come out as it gets dark. Laid out as `abyss_core::sky::CameraSky`, 92 bytes.

## Constructors

### CameraSky

```csharp
public CameraSky(Color Top, Color Horizon, Color Bottom, Color SunColor, float SunExponent, float HorizonReach, Color Night, float Stars)
```

A sky drawn behind everything a camera sees, where its clear color would show: a color straight up, one at the horizon and one straight down, blended by view height, plus a glow toward each directional light.

**Parameters**

- `Top`: The color straight up.
- `Horizon`: The color at the horizon.
- `Bottom`: The color straight down.
- `SunColor`: The glow's color when looking toward a directional light, alpha its strength; transparent for none.
- `SunExponent`: How tight the glow is: higher is smaller; 1 or more.
- `HorizonReach`: How far above and below the horizon its color reaches, in degrees from 1 to 90; beyond it the sky is the top or bottom color.
- `Night`: How much of the three colors is left at night, when no sunlight reaches the air, sRGB; black for a black night.
- `Stars`: How bright the stars are where no sunlight reaches the air, as the colors are drawn; 0 draws none.

Colors are sRGB and drawn as given, so a fog in the horizon's color fades the distance into the sky; the glow is the fog's ([`CameraFog.SunColor`](abyss.core.camerafog.md#suncolor)), so a sky and a fog with the same glow match. It is tone-mapped as the camera tone-maps its materials, whatever its Tonemapping. Under a sun going through the air ([`LightSun.ThroughTheAir`](abyss.core.lightsun.md#throughtheair)) the colors darken as it sets, never below themselves times [`CameraSky.Night`](abyss.core.camerasky.md#night), and the stars come out as it gets dark. Laid out as `abyss_core::sky::CameraSky`, 92 bytes.

## Properties

### Top

```csharp
public Color Top { get; init; }
```

The color straight up.

### Horizon

```csharp
public Color Horizon { get; init; }
```

The color at the horizon.

### Bottom

```csharp
public Color Bottom { get; init; }
```

The color straight down.

### SunColor

```csharp
public Color SunColor { get; init; }
```

The glow's color when looking toward a directional light, alpha its strength; transparent for none.

### SunExponent

```csharp
public float SunExponent { get; init; }
```

How tight the glow is: higher is smaller; 1 or more.

### HorizonReach

```csharp
public float HorizonReach { get; init; }
```

How far above and below the horizon its color reaches, in degrees from 1 to 90; beyond it the sky is the top or bottom color.

### Night

```csharp
public Color Night { get; init; }
```

How much of the three colors is left at night, when no sunlight reaches the air, sRGB; black for a black night.

### Stars

```csharp
public float Stars { get; init; }
```

How bright the stars are where no sunlight reaches the air, as the colors are drawn; 0 draws none.

### DefaultNight

```csharp
public static Color DefaultNight { get; }
```

How much of a sky's colors is left at night at first, sRGB: with the default colors, a navy top and a blue-grey horizon.

## Methods

### Gradient

```csharp
public static CameraSky Gradient(Color top, Color horizon, Color bottom, float reach = 45)
```

A sky from `top` through `horizon` to `bottom`, the horizon's color reaching `reach` degrees, no glow, the [`CameraSky.DefaultNight`](abyss.core.camerasky.md#defaultnight) and stars of brightness 1.

**Parameters**

- `top`
- `horizon`
- `bottom`
- `reach`
