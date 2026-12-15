# LookAngles

Record struct in `Abyss.Core`, from `Abyss.Core`.

Which way a view looks, in degrees, as a Look Control holds it.

```csharp
public readonly record struct LookAngles
```

## Constructors

### LookAngles

```csharp
public LookAngles(float Yaw, float Pitch)
```

Which way a view looks, in degrees, as a Look Control holds it.

**Parameters**

- `Yaw`: Which way it faces about the up axis: 0 along -Z, more to the left.
- `Pitch`: How far up it looks: 0 level, more up.

## Properties

### Yaw

```csharp
public float Yaw { get; init; }
```

Which way it faces about the up axis: 0 along -Z, more to the left.

### Pitch

```csharp
public float Pitch { get; init; }
```

How far up it looks: 0 level, more up.

### Forward

```csharp
public Vector3 Forward { get; }
```

The way it faces along the ground, a unit long: where a player walking forward goes.

### Right

```csharp
public Vector3 Right { get; }
```

The way to its right along the ground, a unit long.

### Facing

```csharp
public Quaternion Facing { get; }
```

The turn of something facing this way about the up axis alone: a player's body turned with its view.
