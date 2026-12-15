# ColliderCast

Struct in `Abyss.Core`, from `Abyss.Core`.

One move a provider of colliders is asked about, in the world: a ball swept from one place to another; see [`Register`](abyss.core.worldcolliders.md#register).

```csharp
public struct ColliderCast
```

## Fields

### From

```csharp
public Vector3 From
```

Where the ball's middle starts.

### To

```csharp
public Vector3 To
```

Where it would end.

### Radius

```csharp
public float Radius
```

How far from its middle it meets a collider: for a particle, half its size times Radius Scale; 0 for a ray.
