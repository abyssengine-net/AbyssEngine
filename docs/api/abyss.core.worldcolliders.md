# WorldColliders

Struct in `Abyss.Core`, from `Abyss.Core`.

The physics packages' colliders, as the engine casts balls against them: what a particle emitter's Collision module meets in World mode, and what a Third Person shot keeps out of.

```csharp
public readonly struct WorldColliders
```

## Remarks

A physics package registers itself as a provider, with a native function the engine calls with a batch of moves; the engine itself knows no package. A ball that begins inside a collider and goes on out of it meets nothing as it leaves, so a camera cast from inside its player is not stopped by the player.

## Constructors

### WorldColliders

```csharp
public WorldColliders(World world)
```

The physics packages' colliders, as the engine casts balls against them: what a particle emitter's Collision module meets in World mode, and what a Third Person shot keeps out of.

**Parameters**

- `world`: The world they are in.

A physics package registers itself as a provider, with a native function the engine calls with a batch of moves; the engine itself knows no package. A ball that begins inside a collider and goes on out of it meets nothing as it leaves, so a camera cast from inside its player is not stopped by the player.

## Properties

### Providers

```csharp
public IReadOnlyList<ColliderProvider> Providers { get; }
```

The providers of colliders registered, in the order they were.

## Methods

### Register

```csharp
public void Register(string id, string name, bool flat, delegate* unmanaged[Cdecl]<nint, ColliderCast*, uint, uint, ColliderHit*, int> cast, nint context)
```

Registers a physics package's colliders, in place of a provider with the same id: particle emitters in World mode naming `id`, or on Auto suiting it (2D for one drawn flat, 3D for one that is not), and cameras, which use the first 3D one, cast against them. `cast` is called on the engine's thread with `context`, the moves and as many hits to write, and the layers they meet, one bit a layer; it returns 0, or a negative number where it could not cast. Native to native, or an `UnmanagedCallersOnly` method's address.

**Parameters**

- `id`: Its stable id: its package's, `abyss.physics2d`.
- `name`: What it is shown as: `Physics 2D`.
- `flat`: Whether it is 2D, reading X and Y alone.
- `cast`: Its function: `int (nint context, ColliderCast* casts, uint count, uint layers, ColliderHit* hits)`, called with the C convention.
- `context`: What its function is handed back each call.

**Exceptions**

- `AbyssException`: Another version of the contract, or no id.

### Unregister

```csharp
public bool Unregister(string id)
```

Unregisters the provider of colliders `id`, whose function is called no more: whether there was one.

**Parameters**

- `id`

None once the frame loop has ended, which took the world and every provider with it: a package's plugin stopped as the editor closes lets go of its own after that, and is told there was nothing to unregister rather than that the world is gone; see [`World.LoopEnded`](abyss.core.world.md#loopended).

## Constants

### Version

```csharp
public const uint Version = 1
```

The version of the colliders' contract this binding was written against: [`ColliderCast`](abyss.core.collidercast.md), [`ColliderHit`](abyss.core.colliderhit.md) and the function [`Register`](abyss.core.worldcolliders.md#register) takes. A provider registers with it.
