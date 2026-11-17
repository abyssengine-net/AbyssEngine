# BallJoint3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

Two bodies held at one point and turning about it every way, as a ball in its socket or a lamp on its chain: the body this is on and [`BallJoint3D.ConnectedBody`](abyss.physics3d.balljoint3d.md#connectedbody), or a point in the world where that is none. A [`RagdollJoint3D`](abyss.physics3d.ragdolljoint3d.md) is one with limits.

```csharp
public struct BallJoint3D
```

## Remarks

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
