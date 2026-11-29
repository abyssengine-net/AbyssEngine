# FixedJoint3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

Two bodies held together in their relative placement at creation, as if welded: the body this is on (the nearest Rigidbody 3D at or above its entity) and [`FixedJoint3D.ConnectedBody`](abyss.physics3d.fixedjoint3d.md#connectedbody), or the world when there is none.

```csharp
public struct FixedJoint3D
```

## Remarks

The bodies are held at [`FixedJoint3D.Anchor`](abyss.physics3d.fixedjoint3d.md#anchor) on this body, in its entity's local units, and [`FixedJoint3D.ConnectedAnchor`](abyss.physics3d.fixedjoint3d.md#connectedanchor) on the other, in that entity's units, or in world units without one; with [`FixedJoint3D.AutoConfigureConnectedAnchor`](abyss.physics3d.fixedjoint3d.md#autoconfigureconnectedanchor) the connected anchor is placed at the anchor when the joint is made, and reports where that was. It breaks (removed from its entity and reported in [`Physics3D.JointsBroken`](abyss.physics3d.physics3d.md#jointsbroken)) when it holds harder than [`FixedJoint3D.BreakForce`](abyss.physics3d.fixedjoint3d.md#breakforce) or [`FixedJoint3D.BreakTorque`](abyss.physics3d.fixedjoint3d.md#breaktorque).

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
