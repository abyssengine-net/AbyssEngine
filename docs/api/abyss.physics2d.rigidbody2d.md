# Rigidbody2D

Struct in `Abyss.Physics2D`, from `Abyss.Physics2D`.

A body Physics 2D moves: by gravity, by what it meets and by what code does to it, its colliders - a [`BoxCollider2D`](abyss.physics2d.boxcollider2d.md) and the others on the same entity, and those on the entities under it that have no Rigidbody 2D nearer - what it meets with. Its place is the entity's Transform, across X and Y, turned about Z; its velocities are what the last step left, and setting them is what code moves it by.

```csharp
public struct Rigidbody2D
```

## Remarks

Forces, impulses and a move to a place are asked of [`Physics2D`](abyss.physics2d.physics2d.md), which applies them at the next step. An entity with colliders and no body at or above it is ground: it does not move. A child with a Rigidbody 2D of its own is a body of its own. In a networked game, a server sends it to the player predicting a character, whose game moves the character again from the server's velocity as it puts the character right.

## Fields

### Type

```csharp
public BodyType2D Type
```

How it moves.

### UseAutoMass

```csharp
public bool UseAutoMass
```

Whether its mass is worked out from its colliders, each its size times its Density, rather than [`Rigidbody2D.Mass`](abyss.physics2d.rigidbody2d.md#mass), which the step then says it was.

### Mass

```csharp
public float Mass
```

Its mass, in kilograms, whatever its colliders' sizes; what they make it where it uses auto mass.

### GravityScale

```csharp
public float GravityScale
```

How much of gravity pulls it: 1 all, 0 none, -1 upwards.

### LinearDamping

```csharp
public float LinearDamping
```

How quickly its moving slows of itself, as in air.

### AngularDamping

```csharp
public float AngularDamping
```

How quickly its turning slows of itself.

### FreezeRotation

```csharp
public bool FreezeRotation
```

Whether it never turns, as a character standing up does not.

### Interpolate

```csharp
public Interpolation2D Interpolate
```

Whether it is drawn between fixed steps.

### CollisionDetection

```csharp
public CollisionDetection2D CollisionDetection
```

How it is kept from passing through what it meets.

### LinearVelocity

```csharp
public Vector2 LinearVelocity
```

How fast it moves, in meters a second: what the last step left, and what code sets to move it.

### AngularVelocity

```csharp
public float AngularVelocity
```

How fast it turns, in degrees a second, anticlockwise.
