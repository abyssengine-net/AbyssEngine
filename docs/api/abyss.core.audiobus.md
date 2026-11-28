# AudioBus

Record in `Abyss.Core`, from `Abyss.Core`.

One bus of a game's mix, as `settings/audio.json` holds it.

```csharp
public record AudioBus
```

## Constructors

### AudioBus

```csharp
public AudioBus(ulong Id, string Name)
```

One bus of a game's mix, as `settings/audio.json` holds it.

**Parameters**

- `Id`: Its identity, which stays with it as it is renamed: [`AudioMix.Master`](abyss.core.audiomix.md#master) for Master.
- `Name`: What it is called, which a game's code names it by.

## Properties

### Id

```csharp
public ulong Id { get; init; }
```

Its identity, which stays with it as it is renamed: [`AudioMix.Master`](abyss.core.audiomix.md#master) for Master.

### Name

```csharp
public string Name { get; init; }
```

What it is called, which a game's code names it by.

### Volume

```csharp
public float Volume { get; init; }
```

Its fader, in decibels, from [`AudioMix.LeastVolume`](abyss.core.audiomix.md#leastvolume) to [`AudioMix.MostVolume`](abyss.core.audiomix.md#mostvolume).

### Mute

```csharp
public bool Mute { get; init; }
```

Whether it is muted.

### Solo

```csharp
public bool Solo { get; init; }
```

Whether it is soloed: while any bus is, only those on a soloed bus's way to the speakers are heard.

### Send

```csharp
public ulong Send { get; init; }
```

The bus it sends to, one before it; Master's is never read, it sending to the speakers.

### Bypass

```csharp
public bool Bypass { get; init; }
```

Whether its effects are bypassed: each turned dry.

### Effects

```csharp
public IReadOnlyList<BusEffect> Effects { get; init; }
```

Its effects, in the order they run before its fader.

### FollowsTimeScale

```csharp
public bool FollowsTimeScale { get; init; }
```

Whether its sounds, and those of every bus that sends to it, follow the game's time scale: played at their pitch times the scale, held while it is zero. Off, they play at their own speed whatever the game's time does - music, and an interface's sounds.

## Methods

### Equals

```csharp
public bool Equals(AudioBus? other)
```

Whether two are the same bus, as it is now: every setting, and each effect.

**Parameters**

- `other`

### GetHashCode

```csharp
public override int GetHashCode()
```
