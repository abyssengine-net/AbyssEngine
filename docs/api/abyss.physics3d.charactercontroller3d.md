# CharacterController3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

A character, moved as it is told rather than pushed about as a body is: the Rigidbody 3D on its entity, moved as a Kinematic one whatever its Type, and its Capsule Collider 3D the shape it moves as, standing up — or its Box Collider 3D, square to the world, flat underneath: a box stands on an edge as long as any of it is over it and meets a wall flat, where a capsule rolls off an edge and, within its step, up one, which a block game does not want. Its Rigidbody 3D's LinearVelocity is where it goes — what code sets to walk it and to jump, what the last step left, less what went into a wall or a ceiling and, on the ground, its speed down — and its Gravity Scale how hard it falls.

```csharp
public struct CharacterController3D
```

## Remarks

Each fixed step Jolt's character moves it along what it meets instead of into it: up a slope no steeper than [`CharacterController3D.SlopeLimit`](abyss.physics3d.charactercontroller3d.md#slopelimit), which it stands on without sliding down; not up one steeper; up a step no higher than [`CharacterController3D.StepOffset`](abyss.physics3d.charactercontroller3d.md#stepoffset); and down a slope or off a step kept to the ground within [`CharacterController3D.SnapToGround`](abyss.physics3d.charactercontroller3d.md#snaptoground). Standing on a body that moves — a platform, an elevator — it is carried with it, and keeps the body's velocity as it jumps or walks off. A dynamic body in its way is pushed as its Rigidbody 3D's Mass says, by no more than [`CharacterController3D.MaxStrength`](abyss.physics3d.charactercontroller3d.md#maxstrength), and what it stands on bears its weight. The world meets it as a Kinematic body: what falls on it rests on it, and triggers, queries and other characters find it.

What the last step left — [`CharacterController3D.IsGrounded`](abyss.physics3d.charactercontroller3d.md#isgrounded), [`CharacterController3D.Ground`](abyss.physics3d.charactercontroller3d.md#ground), [`CharacterController3D.OnWall`](abyss.physics3d.charactercontroller3d.md#onwall), [`CharacterController3D.OnCeiling`](abyss.physics3d.charactercontroller3d.md#onceiling) — is what a system reads to decide what the character does next: a jump only from the ground, say. Up is against the gravity Physics 3D's settings say.

## Fields

### SlopeLimit

```csharp
public float SlopeLimit
```

The steepest slope it stands on and walks up, in degrees from level; steeper is a wall.

### StepOffset

```csharp
public float StepOffset
```

The highest step it walks up onto, in meters.

### SnapToGround

```csharp
public float SnapToGround
```

How far below it ground is looked for as it walks down a slope or off a step, in meters, to stay on it.

### MaxStrength

```csharp
public float MaxStrength
```

The most it pushes a dynamic body in its way with, in newtons.

### IsGrounded

```csharp
public bool IsGrounded
```

Whether it stood on ground after the last step: something no steeper than [`CharacterController3D.SlopeLimit`](abyss.physics3d.charactercontroller3d.md#slopelimit) under it.

### GroundNormal

```csharp
public Vector3 GroundNormal
```

The normal of the ground it stood on, a unit long; zero off the ground.

### Ground

```csharp
public ulong Ground
```

The body it stood on — the entity with its Rigidbody 3D, or ground — or 0.

### OnWall

```csharp
public bool OnWall
```

Whether something steeper than [`CharacterController3D.SlopeLimit`](abyss.physics3d.charactercontroller3d.md#slopelimit) was beside it after the last step.

### OnCeiling

```csharp
public bool OnCeiling
```

Whether something was over it after the last step, facing down as steeply as a wall stands.
