# PlatformEffector2D

Struct in `Abyss.Physics2D`, from `Abyss.Physics2D`.

A one-way platform: the colliders on its entity are met only from along its up direction, so what lands from above rests on it, and what comes from below or the side passes through, for bodies and characters alike.

```csharp
public struct PlatformEffector2D
```

## Remarks

Its up is its entity's, as its GlobalTransform rotates it, plus [`PlatformEffector2D.RotationalOffset`](abyss.physics2d.platformeffector2d.md#rotationaloffset) degrees; [`PlatformEffector2D.SurfaceArc`](abyss.physics2d.platformeffector2d.md#surfacearc) is how wide the solid side is around that direction (180 is the whole top, with a side perpendicular to up passing through like the bottom). Anything deep inside it passes on whichever way it moves, so a body jumping up through it is not caught halfway and lands on it once above. To drop down through one, have the body and the platform ignore each other for a while: [`Physics2D.IgnoreCollision`](abyss.physics2d.physics2d.md#ignorecollision).

## Fields

### UseOneWay

```csharp
public bool UseOneWay
```

Whether it is met from along its up alone.

### SurfaceArc

```csharp
public float SurfaceArc
```

How wide the way it is met from is, in degrees about its up.

### RotationalOffset

```csharp
public float RotationalOffset
```

How far its up is turned from its entity's, in degrees anticlockwise.
