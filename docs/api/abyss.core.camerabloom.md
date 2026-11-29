# CameraBloom

Record struct in `Abyss.Core`, from `Abyss.Core`.

A camera's bloom: bright areas spread a glow, as light does in an eye or a lens. The camera draws in HDR, so things brighter than white (a sun drawn at ten times white, a torch flame) glow, and with a [`CameraBloom.Threshold`](abyss.core.camerabloom.md#threshold) of 1 only they do. Bevy's `Bloom`, field for field; [`CameraBloom.Natural`](abyss.core.camerabloom.md#natural) is its default.

```csharp
public readonly record struct CameraBloom
```

## Remarks

Laid out as `abyss_core::post::CameraBloom`, 40 bytes.

## Constructors

### CameraBloom

```csharp
public CameraBloom(float Intensity, float LowFrequencyBoost, float LowFrequencyBoostCurvature, float HighPassFrequency, float Threshold, float ThresholdSoftness, BloomComposite Composite, uint MaxMipDimension, Vector2 Scale)
```

A camera's bloom: bright areas spread a glow, as light does in an eye or a lens. The camera draws in HDR, so things brighter than white (a sun drawn at ten times white, a torch flame) glow, and with a [`CameraBloom.Threshold`](abyss.core.camerabloom.md#threshold) of 1 only they do. Bevy's `Bloom`, field for field; [`CameraBloom.Natural`](abyss.core.camerabloom.md#natural) is its default.

**Parameters**

- `Intensity`: How strong the glow is, zero or more: 0.15 natural, 0.05 old-school.
- `LowFrequencyBoost`: How much the widest spread is boosted, zero or more.
- `LowFrequencyBoostCurvature`: How quickly that boost falls off toward the narrowest spread, 0 to 1.
- `HighPassFrequency`: How much of the narrowest spread is kept, 0 to 1.
- `Threshold`: How bright a pixel must be to glow, zero or more; 0 for every pixel.
- `ThresholdSoftness`: How softly pixels near the threshold start to glow, 0 to 1.
- `Composite`: How the glow is combined with the image.
- `MaxMipDimension`: The largest of the images the glow is spread over, in pixels: larger is finer and costlier.
- `Scale`: How far it spreads horizontally and vertically, each above zero; 1 and 1 is round, wider for a lens streak.

Laid out as `abyss_core::post::CameraBloom`, 40 bytes.

## Properties

### Intensity

```csharp
public float Intensity { get; init; }
```

How strong the glow is, zero or more: 0.15 natural, 0.05 old-school.

### LowFrequencyBoost

```csharp
public float LowFrequencyBoost { get; init; }
```

How much the widest spread is boosted, zero or more.

### LowFrequencyBoostCurvature

```csharp
public float LowFrequencyBoostCurvature { get; init; }
```

How quickly that boost falls off toward the narrowest spread, 0 to 1.

### HighPassFrequency

```csharp
public float HighPassFrequency { get; init; }
```

How much of the narrowest spread is kept, 0 to 1.

### Threshold

```csharp
public float Threshold { get; init; }
```

How bright a pixel must be to glow, zero or more; 0 for every pixel.

### ThresholdSoftness

```csharp
public float ThresholdSoftness { get; init; }
```

How softly pixels near the threshold start to glow, 0 to 1.

### Composite

```csharp
public BloomComposite Composite { get; init; }
```

How the glow is combined with the image.

### MaxMipDimension

```csharp
public uint MaxMipDimension { get; init; }
```

The largest of the images the glow is spread over, in pixels: larger is finer and costlier.

### Scale

```csharp
public Vector2 Scale { get; init; }
```

How far it spreads horizontally and vertically, each above zero; 1 and 1 is round, wider for a lens streak.

### Natural

```csharp
public static CameraBloom Natural { get; }
```

Bevy's default: every pixel spreading a little, mixed in, as an eye sees.

### OldSchool

```csharp
public static CameraBloom OldSchool { get; }
```

Bevy's old-school bloom: only what is bright, added on top.

### Anamorphic

```csharp
public static CameraBloom Anamorphic { get; }
```

Bevy's anamorphic bloom: [`CameraBloom.Natural`](abyss.core.camerabloom.md#natural) stretched four times across, a lens's streak.

### ScreenBlur

```csharp
public static CameraBloom ScreenBlur { get; }
```

Bevy's screen blur: the whole picture blurred, as for a menu over the game.
