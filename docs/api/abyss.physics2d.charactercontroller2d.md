# CharacterController2D

Struct in `Abyss.Physics2D`, from `Abyss.Physics2D`.

A character that moves as told instead of being pushed like a body: the Rigidbody 2D on its entity, moved as Kinematic whatever its Type, with its Capsule Collider 2D as its shape. Its Rigidbody 2D's LinearVelocity is where it goes (what code sets to walk and jump, what the last step left, minus what went into walls or ceilings and, on the ground, its downward speed), and its Gravity Scale how hard it falls, 0 for a top-down game.

```csharp
public struct CharacterController2D
```

## Remarks

Each fixed step it slides along what it meets instead of into it: up slopes no steeper than [`CharacterController2D.SlopeLimit`](abyss.physics2d.charactercontroller2d.md#slopelimit), which it stands on without sliding; down steeper ones; up ledges no higher than [`CharacterController2D.StepOffset`](abyss.physics2d.charactercontroller2d.md#stepoffset); and down slopes and off steps while kept on the ground within [`CharacterController2D.SnapToGround`](abyss.physics2d.charactercontroller2d.md#snaptoground). On a moving body (a platform, an elevator) it is carried, and keeps the body's velocity when it jumps or walks off. A dynamic body in its way is pushed according to the two masses, its own being its Rigidbody 2D's Mass, and what it stands on bears its weight. Other bodies treat it as a Kinematic body: what falls on it rests on it, and triggers and queries find it.

The last step's results ([`CharacterController2D.IsGrounded`](abyss.physics2d.charactercontroller2d.md#isgrounded), [`CharacterController2D.Ground`](abyss.physics2d.charactercontroller2d.md#ground), [`CharacterController2D.OnWall`](abyss.physics2d.charactercontroller2d.md#onwall), [`CharacterController2D.OnCeiling`](abyss.physics2d.charactercontroller2d.md#onceiling)) are what a system reads to decide the character's next move, such as jumping only from the ground.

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

The highest ledge it steps up onto as it walks, in meters.

### SnapToGround

```csharp
public float SnapToGround
```

How far below it ground is looked for as it walks down a slope or off a step, in meters, to stay on it.

### IsGrounded

```csharp
public bool IsGrounded
```

Whether it stood on ground after the last step: something no steeper than [`CharacterController2D.SlopeLimit`](abyss.physics2d.charactercontroller2d.md#slopelimit) under it.

### GroundNormal

```csharp
public Vector2 GroundNormal
```

The normal of the ground it stood on, a unit long; zero off the ground.

### Ground

```csharp
public EntityRef Ground
```

The body it stood on - the entity with its Rigidbody 2D, or ground - or none.

### OnWall

```csharp
public bool OnWall
```

Whether something steeper than [`CharacterController2D.SlopeLimit`](abyss.physics2d.charactercontroller2d.md#slopelimit) was beside it after the last step.

### OnCeiling

```csharp
public bool OnCeiling
```

Whether something was over it after the last step, facing down within [`CharacterController2D.SlopeLimit`](abyss.physics2d.charactercontroller2d.md#slopelimit).
