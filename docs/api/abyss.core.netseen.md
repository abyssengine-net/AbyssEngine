# NetSeen

Struct in `Abyss.Core`, from `Abyss.Core`.

Where a player saw one of the server's entities as they set their inputs for a step: what [`NetServer.SeenBy`](abyss.core.netserver.md#seenby) answers with, and a physics package checks a shot against.

```csharp
public readonly struct NetSeen
```

## Properties

### Entity

```csharp
public ulong Entity { get; }
```

The entity.

### Position

```csharp
public Vector3 Position { get; }
```

Where it was in the world, as the player saw it.

### Rotation

```csharp
public Quaternion Rotation { get; }
```

How it was turned in the world, as the player saw it.
