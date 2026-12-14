# CharacterController3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

A character that moves as told instead of being pushed like a body: the Rigidbody 3D on its entity, moved as Kinematic whatever its Type, with its Capsule Collider 3D as its upright shape, its Cylinder Collider 3D, upright and flat underneath, or its Box Collider 3D, axis-aligned and flat underneath (a cylinder or a box stands on an edge while any part is over it, where a capsule's round foot rolls off edges and up them, which a first-person or a block game does not want; a box meets walls flat). Its Rigidbody 3D's LinearVelocity is where it goes (what code sets to walk and jump, what the last step left, minus what went into walls or ceilings and, on the ground, its downward speed), and its Gravity Scale how hard it falls.

```csharp
public struct CharacterController3D
```

## Remarks

Each fixed step Jolt's character moves it along what it meets instead of into it: up slopes no steeper than [`CharacterController3D.SlopeLimit`](abyss.physics3d.charactercontroller3d.md#slopelimit), which it stands on without sliding; not up steeper ones; up steps no higher than [`CharacterController3D.StepOffset`](abyss.physics3d.charactercontroller3d.md#stepoffset); and down slopes and off steps while kept on the ground within [`CharacterController3D.SnapToGround`](abyss.physics3d.charactercontroller3d.md#snaptoground). It steps and is kept to the ground only walking: in the air a ledge's face is a wall, so a jump lands on a ledge only by clearing it. On a moving body (a platform, an elevator) it is carried, and keeps the body's velocity when it jumps or walks off. A dynamic body in its way is pushed according to its Rigidbody 3D's Mass, by at most [`CharacterController3D.MaxStrength`](abyss.physics3d.charactercontroller3d.md#maxstrength), and what it stands on bears its weight. The world treats it as a Kinematic body: what falls on it rests on it, and triggers, queries and other characters find it.

The last step's results ([`CharacterController3D.IsGrounded`](abyss.physics3d.charactercontroller3d.md#isgrounded), [`CharacterController3D.Ground`](abyss.physics3d.charactercontroller3d.md#ground), [`CharacterController3D.OnWall`](abyss.physics3d.charactercontroller3d.md#onwall), [`CharacterController3D.OnCeiling`](abyss.physics3d.charactercontroller3d.md#onceiling)) are what a system reads to decide the character's next move, such as jumping only from the ground. Up is opposite to the gravity in Physics 3D's settings.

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

The highest step it walks up onto from the ground, in meters; in the air it climbs nothing.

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
public EntityRef Ground
```

The body it stood on - the entity with its Rigidbody 3D, or ground - or none.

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
