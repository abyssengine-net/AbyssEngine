# BusLevel

Record struct in `Abyss.Core`, from `Abyss.Core`.

How loud a bus of the mix has been since it was last asked: what the Audio tab's meters show.

```csharp
public readonly record struct BusLevel
```

## Constructors

### BusLevel

```csharp
public BusLevel(ulong Bus, float Left, float Right)
```

How loud a bus of the mix has been since it was last asked: what the Audio tab's meters show.

**Parameters**

- `Bus`: The bus, by its identity.
- `Left`: The loudest sample of its left channel as it leaves its fader, from zero; one is full scale.
- `Right`: Its right channel's.

## Properties

### Bus

```csharp
public ulong Bus { get; init; }
```

The bus, by its identity.

### Left

```csharp
public float Left { get; init; }
```

The loudest sample of its left channel as it leaves its fader, from zero; one is full scale.

### Right

```csharp
public float Right { get; init; }
```

Its right channel's.
