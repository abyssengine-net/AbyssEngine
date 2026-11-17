# AudioSettings

Record struct in `Abyss.Core`, from `Abyss.Core`.

What a clip's import settings say of it as it is played.

```csharp
public readonly record struct AudioSettings
```

## Remarks

Laid out as `abyss_core::audio::AudioSettings` is, 16 bytes.

## Properties

### Default

```csharp
public static AudioSettings Default { get; }
```

The settings of a clip nothing says anything of: decoded whole as it loads.

### LoadType

```csharp
public AudioLoadType LoadType { get; init; }
```

How it is kept once loaded.
