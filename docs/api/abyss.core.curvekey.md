# CurveKey

Record struct in `Abyss.Core`, from `Abyss.Core`.

One key of a clip's curve: a time on the clip, in seconds, the field's value there, how the curve goes on to the next, and the slopes it comes in and goes out at where they are set.

```csharp
public readonly record struct CurveKey
```

## Constructors

### CurveKey

```csharp
public CurveKey(float Time, float Value)
```

One key of a clip's curve: a time on the clip, in seconds, the field's value there, how the curve goes on to the next, and the slopes it comes in and goes out at where they are set.

**Parameters**

- `Time`: Seconds from the clip's start.
- `Value`: The value.

## Properties

### Time

```csharp
public float Time { get; init; }
```

Seconds from the clip's start.

### Value

```csharp
public float Value { get; init; }
```

The value.

### Ease

```csharp
public KeyEase Ease { get; init; }
```

How the curve goes on from it to the next key; as the curve says where it says nothing.

### In

```csharp
public float? In { get; init; }
```

The slope the curve comes into it at, in the value's units a second; null for the curve's own, the slope between the keys either side ([`ClipCurve.AutoSlope`](abyss.core.clipcurve.md#autoslope)).

### Out

```csharp
public float? Out { get; init; }
```

The slope the curve leaves it at, as [`CurveKey.In`](abyss.core.curvekey.md#in).

### Broken

```csharp
public bool Broken { get; init; }
```

Whether an editor moves its two slopes apart, rather than together as one through it.
