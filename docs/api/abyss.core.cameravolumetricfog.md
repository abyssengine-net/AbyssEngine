# CameraVolumetricFog

Record struct in `Abyss.Core`, from `Abyss.Core`.

Fog a 3D camera draws by marching rays through the air: it shows inside each [`FogVolume`](abyss.core.fogvolume.md) it sees, lit by the light all round and by each volumetric light, in shafts where it casts shadows. Colors are sRGB with alpha.

```csharp
public readonly record struct CameraVolumetricFog
```

## Remarks

Laid out as `abyss_core::volumetric::CameraVolumetricFog` is, 28 bytes.

## Constructors

### CameraVolumetricFog

```csharp
public CameraVolumetricFog(Vector4 AmbientColor, float AmbientIntensity, float Jitter, uint StepCount)
```

Fog a 3D camera draws by marching rays through the air: it shows inside each [`FogVolume`](abyss.core.fogvolume.md) it sees, lit by the light all round and by each volumetric light, in shafts where it casts shadows. Colors are sRGB with alpha.

**Parameters**

- `AmbientColor`: The color of the light the fog is lit by all round.
- `AmbientIntensity`: How bright that light is; 0 where a skybox lights the scene alone.
- `Jitter`: How far each ray starts off from where it would, at random, in meters; bands the fog less under temporal antialiasing.
- `StepCount`: How many steps each ray takes, from 1 to [`CameraVolumetricFog.MostSteps`](abyss.core.cameravolumetricfog.md#moststeps): more is smoother and slower.

Laid out as `abyss_core::volumetric::CameraVolumetricFog` is, 28 bytes.

## Properties

### AmbientColor

```csharp
public Vector4 AmbientColor { get; init; }
```

The color of the light the fog is lit by all round.

### AmbientIntensity

```csharp
public float AmbientIntensity { get; init; }
```

How bright that light is; 0 where a skybox lights the scene alone.

### Jitter

```csharp
public float Jitter { get; init; }
```

How far each ray starts off from where it would, at random, in meters; bands the fog less under temporal antialiasing.

### StepCount

```csharp
public uint StepCount { get; init; }
```

How many steps each ray takes, from 1 to [`CameraVolumetricFog.MostSteps`](abyss.core.cameravolumetricfog.md#moststeps): more is smoother and slower.

### Default

```csharp
public static CameraVolumetricFog Default { get; }
```

Bevy's own: white light all round at 0.1, no jitter, 64 steps.

## Constants

### MostSteps

```csharp
public const uint MostSteps = 1024
```

The most steps a ray may take.
