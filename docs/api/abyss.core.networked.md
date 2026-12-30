# Networked

Struct in `Abyss.Core`, from `Abyss.Core`.

The engine's mark of an entity a server copies to its players. On a prefab's top entity, every instance of it the server builds while it plays is built on each player's too; on an entity placed in a scene, each player's entity at the same place follows the server's. Each is kept as the server has it - its Transform, this, and each component marked [`ReplicatedAttribute`](abyss.core.replicatedattribute.md) - until the server despawns it. From [`World.Networked`](abyss.core.world.md#networked).

```csharp
public struct Networked
```

## Remarks

On an entity under a prefab's top, such as a tank's turret, it makes that part copied too, with its own [`Networked.Owner`](abyss.core.networked.md#owner) and [`Networked.Movement`](abyss.core.networked.md#movement); the rest of the instance is the prefab's on every side. A player's copies are despawned as its connection ends. Layout must match `abyss_core::net::replication::Networked`.

## Fields

### Id

```csharp
public ulong Id
```

The server's number for it, the same in every copy of the game; 0 until the server first sends it.

### Owner

```csharp
public NetPlayer Owner
```

The player it belongs to, as the server gave it ([`NetServer.SetOwner`](abyss.core.netserver.md#setowner)); none for nobody's.

### Movement

```csharp
public NetMovement Movement
```

Who moves it, and so whose Transform of it every copy follows. Set on the prefab, in the Inspector.
