# RagdollJoint3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

A limb held to what it hangs from, as a shoulder or a knee is: the body this is on and [`RagdollJoint3D.ConnectedBody`](abyss.physics3d.ragdolljoint3d.md#connectedbody), or a point in the world where that is none, held at one point, its [`RagdollJoint3D.Axis`](abyss.physics3d.ragdolljoint3d.md#axis) swinging no further from where it was than a cone and twisting about itself within a range.

```csharp
public struct RagdollJoint3D
```

## Remarks

The cone is about [`RagdollJoint3D.Axis`](abyss.physics3d.ragdolljoint3d.md#axis) as it was made: the axis swings up to [`RagdollJoint3D.SwingAngle`](abyss.physics3d.ragdolljoint3d.md#swingangle) toward [`RagdollJoint3D.SwingAxis`](abyss.physics3d.ragdolljoint3d.md#swingaxis) and away, and up to [`RagdollJoint3D.SwingAngleAcross`](abyss.physics3d.ragdolljoint3d.md#swingangleacross) square to that, an ellipse between; the limb twists about its axis from [`RagdollJoint3D.LowerTwist`](abyss.physics3d.ragdolljoint3d.md#lowertwist) to [`RagdollJoint3D.UpperTwist`](abyss.physics3d.ragdolljoint3d.md#uppertwist), from the twist it was made at. All in degrees.

Anchors and breaking as [`FixedJoint3D`](abyss.physics3d.fixedjoint3d.md)'s.

## Fields

### ConnectedBody

```csharp
public EntityRef ConnectedBody
```

The other body: an entity with a Rigidbody 3D, or under one; none for a point in the world.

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

Along the limb, in its entity's own units: what it twists about, the middle of the cone it swings in.

### SwingAxis

```csharp
public Vector3 SwingAxis
```

Across the limb, in its entity's own units: the way it swings as far as [`RagdollJoint3D.SwingAngle`](abyss.physics3d.ragdolljoint3d.md#swingangle).

### SwingAngle

```csharp
public float SwingAngle
```

How far its axis swings toward [`RagdollJoint3D.SwingAxis`](abyss.physics3d.ragdolljoint3d.md#swingaxis) and away, in degrees.

### SwingAngleAcross

```csharp
public float SwingAngleAcross
```

How far its axis swings square to [`RagdollJoint3D.SwingAxis`](abyss.physics3d.ragdolljoint3d.md#swingaxis), either way, in degrees.

### LowerTwist

```csharp
public float LowerTwist
```

The least it twists about its axis, in degrees from the twist it was made at.

### UpperTwist

```csharp
public float UpperTwist
```

The most it twists about its axis, in degrees from the twist it was made at.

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
