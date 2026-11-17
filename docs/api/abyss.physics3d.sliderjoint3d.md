# SliderJoint3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

Two bodies held sliding along one line, as a drawer or a lift, kept at the turn they were made at: the body this is on and [`SliderJoint3D.ConnectedBody`](abyss.physics3d.sliderjoint3d.md#connectedbody), or the world where that is none. Its motor drives it along, to a speed or to a place; its limits stop it past two places.

```csharp
public struct SliderJoint3D
```

## Remarks

The line is through [`SliderJoint3D.Anchor`](abyss.physics3d.sliderjoint3d.md#anchor), along [`SliderJoint3D.Axis`](abyss.physics3d.sliderjoint3d.md#axis) in its entity's own units. Its translation is how far this body has slid along it from where it was made: [`SliderJoint3D.LowerTranslation`](abyss.physics3d.sliderjoint3d.md#lowertranslation) no more than nothing, [`SliderJoint3D.UpperTranslation`](abyss.physics3d.sliderjoint3d.md#uppertranslation) no less. Anchors and breaking as [`FixedJoint3D`](abyss.physics3d.fixedjoint3d.md)'s.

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

Which way it slides, in its entity's own units.

### Motor

```csharp
public JointMotor3D Motor
```

What the motor does: nothing, drive it at a speed, or to a place.

### MotorSpeed

```csharp
public float MotorSpeed
```

How fast the motor drives it along its axis, in meters a second.

### TargetPosition

```csharp
public float TargetPosition
```

Where the motor drives it to, in meters along its axis from where it was made, within its limits.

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

### MaxMotorForce

```csharp
public float MaxMotorForce
```

The most force the motor drives it with, in newtons.

### UseLimits

```csharp
public bool UseLimits
```

Whether it stops at [`SliderJoint3D.LowerTranslation`](abyss.physics3d.sliderjoint3d.md#lowertranslation) and [`SliderJoint3D.UpperTranslation`](abyss.physics3d.sliderjoint3d.md#uppertranslation).

### LowerTranslation

```csharp
public float LowerTranslation
```

The least it slides, in meters from where it was made: nothing or less.

### UpperTranslation

```csharp
public float UpperTranslation
```

The most it slides, in meters from where it was made: nothing or more.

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
