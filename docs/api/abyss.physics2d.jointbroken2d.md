# JointBroken2D

Record struct in `Abyss.Physics2D`, from `Abyss.Physics2D`.

A joint that broke, held harder than its Break Force or Break Torque in a step, and taken off its entity: see [`Physics2D.JointsBroken`](abyss.physics2d.physics2d.md#jointsbroken).

```csharp
public readonly record struct JointBroken2D
```

## Constructors

### JointBroken2D

```csharp
public JointBroken2D(ulong Entity, Joint2DKind Joint, ulong ConnectedBody, float Force, float Torque)
```

A joint that broke, held harder than its Break Force or Break Torque in a step, and taken off its entity: see [`Physics2D.JointsBroken`](abyss.physics2d.physics2d.md#jointsbroken).

**Parameters**

- `Entity`: The entity the joint was on.
- `Joint`: Which joint it was.
- `ConnectedBody`: The other body it held, or 0 where it held a point in the world.
- `Force`: The force it held with as it broke, in newtons.
- `Torque`: The torque it held with as it broke, in newton meters.

## Properties

### Entity

```csharp
public ulong Entity { get; init; }
```

The entity the joint was on.

### Joint

```csharp
public Joint2DKind Joint { get; init; }
```

Which joint it was.

### ConnectedBody

```csharp
public ulong ConnectedBody { get; init; }
```

The other body it held, or 0 where it held a point in the world.

### Force

```csharp
public float Force { get; init; }
```

The force it held with as it broke, in newtons.

### Torque

```csharp
public float Torque { get; init; }
```

The torque it held with as it broke, in newton meters.
