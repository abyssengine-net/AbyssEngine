# WorldSnapshot

Class in `Abyss.Core`, from `Abyss.Core`.

What a world's entities held at one moment, to restore onto the same entities.

```csharp
public sealed class WorldSnapshot : IDisposable
```

## Remarks

It restores onto the same entities, not by saving and reloading a scene, since a selection, the hierarchy's folded rows and the undo history refer to entity ids.

Every copyable value is kept: through Bevy's reflection for Bevy's and plugins' components, and as bytes for C\# ones; what cannot be copied is listed in [`WorldSnapshot.Unkept`](abyss.core.worldsnapshot.md#unkept). Restoring despawns what appeared since, recreates what was removed under new ids ([`SnapshotRestore.Respawned`](abyss.core.snapshotrestore.md#respawned)), and rebuilds the hierarchy's order if anything moved. See `abyss_core::snapshot`. The game's resources (a score, a level) are restored the same way: changes written back, new ones removed, removed ones restored. Only the game's; see [`WorldSnapshot.Resources`](abyss.core.worldsnapshot.md#resources).

## Properties

### Entities

```csharp
public int Entities { get; }
```

How many entities it holds.

### Resources

```csharp
public int Resources { get; }
```

How many of the game's resources it holds the values of: every resource declared from C\#, and a Rust one whose type comes from a crate that names one of the game's plugins. The engine's and Bevy's are left as they are. See `abyss_core::snapshot`, *A game's resources*.

### Unkept

```csharp
public IReadOnlyList<string> Unkept { get; }
```

The components on its entities whose values it could not keep, by name, once each: a value that owns something and cannot be reflected. Putting it back leaves what they hold alone.

## Methods

### Restore

```csharp
public SnapshotRestore Restore()
```

Puts every entity back as it was; see the class remarks. May be done more than once.

**Exceptions**

- `ObjectDisposedException`: It, or its world, has been disposed.

### Changed

```csharp
public string? Changed()
```

The first thing the world holds otherwise than this kept it, in a few words - "Transform on 5v1" - or null where it holds the same: the same entities, each with the same components and values, in the same hierarchy in the same order, and the game's resources the same. What an editor asks after a command it ran, to tell whether it changed anything.

**Exceptions**

- `ObjectDisposedException`: It, or its world, has been disposed.

Values compared as Bevy's reflection compares them, a C\# component's by its bytes; what it could not keep ([`WorldSnapshot.Unkept`](abyss.core.worldsnapshot.md#unkept)) is not asked about. About as long as taking it.

### Dispose

```csharp
public void Dispose()
```
