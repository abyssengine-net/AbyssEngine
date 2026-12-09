# VideoSound

Record struct in `Abyss.Core`, from `Abyss.Core`.

A sound played along with a video, from [`WorldVideos.AddSound`](abyss.core.worldvideos.md#addsound).

```csharp
public readonly record struct VideoSound
```

## Constructors

### VideoSound

```csharp
public VideoSound(ulong Id)
```

A sound played along with a video, from [`WorldVideos.AddSound`](abyss.core.worldvideos.md#addsound).

**Parameters**

- `Id`: The engine's number for it.

## Properties

### Id

```csharp
public ulong Id { get; init; }
```

The engine's number for it.
