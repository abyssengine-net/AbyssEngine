# HingeJoint3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

Two bodies held turning about one line, as a door on its hinges or a wheel on its axle: the body this is on and [`HingeJoint3D.ConnectedBody`](abyss.physics3d.hingejoint3d.md#connectedbody), or the world where that is none. Its motor turns it, to a speed or to an angle; its limits stop it turning past two angles.

```csharp
public struct HingeJoint3D
```

## Remarks

The line is through [`HingeJoint3D.Anchor`](abyss.physics3d.hingejoint3d.md#anchor), along [`HingeJoint3D.Axis`](abyss.physics3d.hingejoint3d.md#axis) in its entity's own units, and turns with it. Its angle is this body's turn about it from the connected one's, from the angle they were at as it was made, anticlockwise looking down the axis: [`HingeJoint3D.LowerAngle`](abyss.physics3d.hingejoint3d.md#lowerangle) no more than nothing, [`HingeJoint3D.UpperAngle`](abyss.physics3d.hingejoint3d.md#upperangle) no less, each within a half turn.

Anchors and breaking as [`FixedJoint3D`](abyss.physics3d.fixedjoint3d.md)'s.

## Fields

### ConnectedBody

```csharp
public EntityRef ConnectedBody
```

The other body: an entity with a Rigidbody 3D, or under one; none for the world.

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
public Vector3 Anchor
```

Where it holds this body, in its entity's own units.

### ConnectedAnchor

```csharp
public Vector3 ConnectedAnchor
```

Where it holds the other, in its entity's own units, or in the world's where there is none.

### Axis

```csharp
public Vector3 Axis
```

What it turns about, in its entity's own units: up, for a door.

### Motor

```csharp
public JointMotor3D Motor
```

What the motor does: nothing, drive it at a speed, or to an angle.

### MotorSpeed

```csharp
public float MotorSpeed
```

How fast the motor turns it, in degrees a second, anticlockwise looking down the axis.

### TargetAngle

```csharp
public float TargetAngle
```

The angle the motor turns it to, in degrees from where it was made, within its limits.

### MotorFrequency

```csharp
public float MotorFrequency
```

How stiffly the motor holds it at its target, in times a second it would bounce there.

### MotorDampingRatio

```csharp
public float MotorDampingRatio
```

How the motor's spring is slowed at its target: 0 not at all, 1 at once.

### MaxMotorTorque

```csharp
public float MaxMotorTorque
```

The most torque the motor turns it with, in newton meters.

### UseLimits

```csharp
public bool UseLimits
```

Whether it stops turning at [`HingeJoint3D.LowerAngle`](abyss.physics3d.hingejoint3d.md#lowerangle) and [`HingeJoint3D.UpperAngle`](abyss.physics3d.hingejoint3d.md#upperangle).

### LowerAngle

```csharp
public float LowerAngle
```

The least it turns, in degrees from where it was made: from a half turn back to nothing.

### UpperAngle

```csharp
public float UpperAngle
```

The most it turns, in degrees from where it was made: from nothing to a half turn.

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
