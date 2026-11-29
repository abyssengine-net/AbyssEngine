# RagdollJoint3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

A limb held to what it hangs from, like a shoulder or knee: the body this is on and [`RagdollJoint3D.ConnectedBody`](abyss.physics3d.ragdolljoint3d.md#connectedbody), or a point in the world without one, held at one point, its [`RagdollJoint3D.Axis`](abyss.physics3d.ragdolljoint3d.md#axis) swinging within a cone and twisting about itself within a range.

```csharp
public struct RagdollJoint3D
```

## Remarks

The cone is around [`RagdollJoint3D.Axis`](abyss.physics3d.ragdolljoint3d.md#axis) as it was at creation: the axis swings up to [`RagdollJoint3D.SwingAngle`](abyss.physics3d.ragdolljoint3d.md#swingangle) toward and away from [`RagdollJoint3D.SwingAxis`](abyss.physics3d.ragdolljoint3d.md#swingaxis), and up to [`RagdollJoint3D.SwingAngleAcross`](abyss.physics3d.ragdolljoint3d.md#swingangleacross) perpendicular to it, with an ellipse between; the limb twists about its axis from [`RagdollJoint3D.LowerTwist`](abyss.physics3d.ragdolljoint3d.md#lowertwist) to [`RagdollJoint3D.UpperTwist`](abyss.physics3d.ragdolljoint3d.md#uppertwist), relative to its twist at creation. All in degrees. Anchors and breaking work as for [`FixedJoint3D`](abyss.physics3d.fixedjoint3d.md).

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
