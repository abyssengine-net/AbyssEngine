# OrientationKey

Record struct in `Abyss.Core`, from `Abyss.Core`.

One key of a clip's orientations: a time on the clip, in seconds, the whole rotation there, and how it goes on to the next.

```csharp
public readonly record struct OrientationKey
```

## Constructors

### OrientationKey

```csharp
public OrientationKey(float Time, Quaternion Rotation)
```

One key of a clip's orientations: a time on the clip, in seconds, the whole rotation there, and how it goes on to the next.

**Parameters**

- `Time`: Seconds from the clip's start.
- `Rotation`: The rotation, of unit length.

## Properties

### Time

```csharp
public float Time { get; init; }
```

Seconds from the clip's start.

### Rotation

```csharp
public Quaternion Rotation { get; init; }
```

The rotation, of unit length.

### Ease

```csharp
public KeyEase Ease { get; init; }
```

How it goes on from it to the next key; as its track says where it says nothing.
