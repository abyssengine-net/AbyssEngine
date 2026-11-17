# CurveKey

Record struct in `Abyss.Core`, from `Abyss.Core`.

One key of a clip's curve: a time on the clip, in seconds, the field's value there, and how the curve goes on to the next.

```csharp
public readonly record struct CurveKey
```

## Constructors

### CurveKey

```csharp
public CurveKey(float Time, float Value)
```

One key of a clip's curve: a time on the clip, in seconds, the field's value there, and how the curve goes on to the next.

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
