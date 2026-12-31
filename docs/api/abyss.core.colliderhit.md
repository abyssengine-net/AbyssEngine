# ColliderHit

Struct in `Abyss.Core`, from `Abyss.Core`.

What a provider of colliders says a move met first; see [`Register`](abyss.core.worldcolliders.md#register).

```csharp
public struct ColliderHit
```

## Fields

### Fraction

```csharp
public float Fraction
```

How far along the move it met it, from 0, where it started, to 1, where it would end.

### Point

```csharp
public Vector3 Point
```

Where the ball's middle was as it met it, in the world, left just clear of the surface.

### Normal

```csharp
public Vector3 Normal
```

The way the surface faces there, of length one.

### Met

```csharp
public bool Met
```

Whether it met something.

One byte, as C's `bool` is in a provider's own mirror of this struct, then three of padding.

### Entity

```csharp
public ulong Entity
```

The entity it met; 0 for none known.
