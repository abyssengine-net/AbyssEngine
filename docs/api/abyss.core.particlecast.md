# ParticleCast

Struct in `Abyss.Core`, from `Abyss.Core`.

One particle's move this frame, in the world, as a provider of particle colliders is asked about it; see [`RegisterColliders`](abyss.core.worldparticles.md#registercolliders).

```csharp
public struct ParticleCast
```

## Fields

### From

```csharp
public Vector3 From
```

Where it was.

### To

```csharp
public Vector3 To
```

Where it went.

### Radius

```csharp
public float Radius
```

How far from its middle it meets a collider: half its size, times Radius Scale.
