# CommandOutcome

Record struct in `Abyss.Core`, from `Abyss.Core`.

What applying a command buffer did, each count of entities a command reached: ids no longer alive are skipped, not failed.

```csharp
public readonly record struct CommandOutcome
```

## Constructors

### CommandOutcome

```csharp
public CommandOutcome(int Spawned, int Despawned, int Added, int Removed)
```

What applying a command buffer did, each count of entities a command reached: ids no longer alive are skipped, not failed.

**Parameters**

- `Spawned`: Entities created.
- `Despawned`: Entities removed. Excludes ids that were already gone.
- `Added`: Live entities an add reached. Components they already carried were overwritten.
- `Removed`: Live entities a remove reached, whether or not they carried the components.

## Properties

### Spawned

```csharp
public int Spawned { get; init; }
```

Entities created.

### Despawned

```csharp
public int Despawned { get; init; }
```

Entities removed. Excludes ids that were already gone.

### Added

```csharp
public int Added { get; init; }
```

Live entities an add reached. Components they already carried were overwritten.

### Removed

```csharp
public int Removed { get; init; }
```

Live entities a remove reached, whether or not they carried the components.
