# HingeJoint2D

Struct in `Abyss.Physics2D`, from `Abyss.Physics2D`.

Two bodies held turning about one point, as a door on its hinge or a wheel on its axle: the body this is on — the nearest Rigidbody 2D at or above its entity — and [`HingeJoint2D.ConnectedBody`](abyss.physics2d.hingejoint2d.md#connectedbody), or a point in the world where that is none. Its motor turns it; its limits stop it turning past two angles.

```csharp
public struct HingeJoint2D
```

## Remarks

**Where the two are held** is [`HingeJoint2D.Anchor`](abyss.physics2d.hingejoint2d.md#anchor) on this body, in its entity's own units, and [`HingeJoint2D.ConnectedAnchor`](abyss.physics2d.hingejoint2d.md#connectedanchor) on the other, in that entity's, or in the world's where there is none; with [`HingeJoint2D.AutoConfigureConnectedAnchor`](abyss.physics2d.hingejoint2d.md#autoconfigureconnectedanchor) the joint is made with the connected anchor where the anchor is, and says where that was.

Its angle is this body's turn from the connected one's, from the angle they were at as it was made; [`HingeJoint2D.LowerAngle`](abyss.physics2d.hingejoint2d.md#lowerangle) and [`HingeJoint2D.UpperAngle`](abyss.physics2d.hingejoint2d.md#upperangle) are from there, in degrees, each within 178 either way, as Box2D measures a hinge's angle no further than a half turn. It breaks — taken off its entity, and said in [`Physics2D.JointsBroken`](abyss.physics2d.physics2d.md#jointsbroken) — when it holds harder than [`HingeJoint2D.BreakForce`](abyss.physics2d.hingejoint2d.md#breakforce) or [`HingeJoint2D.BreakTorque`](abyss.physics2d.hingejoint2d.md#breaktorque).

## Fields

### ConnectedBody

```csharp
public EntityRef ConnectedBody
```

The other body: an entity with a Rigidbody 2D, or under one; none for a point in the world.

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

Where it holds the other, in its entity's own units, or in the world's where there is none.

### UseMotor

```csharp
public bool UseMotor
```

Whether the motor turns it.

### MotorSpeed

```csharp
public float MotorSpeed
```

How fast the motor turns this body against the other, in degrees a second, anticlockwise.

### MaxMotorTorque

```csharp
public float MaxMotorTorque
```

The most torque the motor turns it with, in newton meters.

### UseLimits

```csharp
public bool UseLimits
```

Whether it stops turning at [`HingeJoint2D.LowerAngle`](abyss.physics2d.hingejoint2d.md#lowerangle) and [`HingeJoint2D.UpperAngle`](abyss.physics2d.hingejoint2d.md#upperangle).

### LowerAngle

```csharp
public float LowerAngle
```

The least it turns, in degrees from where it was made: no further than a half turn either way, as Box2D measures a hinge's angle.

### UpperAngle

```csharp
public float UpperAngle
```

The most it turns, in degrees from where it was made: no further than a half turn either way.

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
