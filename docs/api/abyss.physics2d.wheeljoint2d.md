# WheelJoint2D

Struct in `Abyss.Physics2D`, from `Abyss.Physics2D`.

A wheel on a body: [`WheelJoint2D.ConnectedBody`](abyss.physics2d.wheeljoint2d.md#connectedbody), the wheel, turning freely about [`WheelJoint2D.ConnectedAnchor`](abyss.physics2d.wheeljoint2d.md#connectedanchor) and held to the body this is on - the car - by a suspension along a line, a spring of [`WheelJoint2D.SuspensionFrequency`](abyss.physics2d.wheeljoint2d.md#suspensionfrequency) and [`WheelJoint2D.SuspensionDampingRatio`](abyss.physics2d.wheeljoint2d.md#suspensiondampingratio). Its motor turns the wheel.

```csharp
public struct WheelJoint2D
```

## Remarks

The suspension is at [`WheelJoint2D.SuspensionAngle`](abyss.physics2d.wheeljoint2d.md#suspensionangle) degrees in the world as the joint is made, 90 straight up, and turns with the car after. Anchors and breaking as [`HingeJoint2D`](abyss.physics2d.hingejoint2d.md)'s; with no wheel, it holds the car to the world.

## Fields

### ConnectedBody

```csharp
public EntityRef ConnectedBody
```

The wheel: an entity with a Rigidbody 2D, or under one; none for the world.

### EnableCollision

```csharp
public bool EnableCollision
```

Whether the two bodies still meet each other.

### AutoConfigureConnectedAnchor

```csharp
public bool AutoConfigureConnectedAnchor
```

Whether the connected anchor is made where the anchor is as the joint is made.

### Anchor

```csharp
public Vector2 Anchor
```

Where it holds this body, in its entity's own units.

### ConnectedAnchor

```csharp
public Vector2 ConnectedAnchor
```

Where it holds the wheel, in its entity's own units, or in the world's where there is none.

### SuspensionDampingRatio

```csharp
public float SuspensionDampingRatio
```

How the suspension's spring is slowed: 0 not at all, 1 at once.

### SuspensionFrequency

```csharp
public float SuspensionFrequency
```

How stiff the suspension's spring is, in times a second it bounces.

### SuspensionAngle

```csharp
public float SuspensionAngle
```

Which way the suspension moves, in degrees anticlockwise from the world's X as it is made.

### UseMotor

```csharp
public bool UseMotor
```

Whether the motor turns the wheel.

### MotorSpeed

```csharp
public float MotorSpeed
```

How fast the motor turns the wheel against the car, in degrees a second, anticlockwise.

### MaxMotorTorque

```csharp
public float MaxMotorTorque
```

The most torque the motor turns it with, in newton meters.

### BreakForce

```csharp
public float BreakForce
```

The force it breaks at, in newtons; infinity never.

### BreakTorque

```csharp
public float BreakTorque
```

The torque it breaks at, in newton meters; infinity never.
