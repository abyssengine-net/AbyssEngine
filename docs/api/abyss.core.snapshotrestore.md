# SnapshotRestore

Record in `Abyss.Core`, from `Abyss.Core`.

What putting a [`WorldSnapshot`](abyss.core.worldsnapshot.md) back did.

```csharp
public record SnapshotRestore
```

## Constructors

### SnapshotRestore

```csharp
public SnapshotRestore(IReadOnlyList<(ulong Was, ulong Is)> Respawned, int Despawned)
```

What putting a [`WorldSnapshot`](abyss.core.worldsnapshot.md) back did.

**Parameters**

- `Respawned`: Entities that had gone and are back, as their old id and their new one: Bevy gives an id out once, so something that pointed at the old one — a selection — has to be pointed at the new.
- `Despawned`: How many entities that appeared since were taken away.

## Properties

### Respawned

```csharp
public IReadOnlyList<(ulong Was, ulong Is)> Respawned { get; init; }
```

Entities that had gone and are back, as their old id and their new one: Bevy gives an id out once, so something that pointed at the old one — a selection — has to be pointed at the new.

### Despawned

```csharp
public int Despawned { get; init; }
```

How many entities that appeared since were taken away.
