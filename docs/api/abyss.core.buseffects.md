# BusEffects

Class in `Abyss.Core`, from `Abyss.Core`.

The kinds of effect a bus runs and their settings: the engine's own table (`abyss_core::audio::effect`), read once, so the editor shows and checks what the engine plays.

```csharp
public static class BusEffects
```

## Properties

### All

```csharp
public static IReadOnlyList<BusEffectType> All { get; }
```

Every kind, in the order the editor lists them.

## Methods

### Of

```csharp
public static BusEffectType Of(BusEffectKind kind)
```

The kind `kind`.

**Parameters**

- `kind`

### Keyed

```csharp
public static BusEffectType? Keyed(string key)
```

The kind `settings/audio.json` calls `key`, or null.

**Parameters**

- `key`
