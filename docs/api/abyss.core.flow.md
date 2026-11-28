# Flow

Class in `Abyss.Core`, from `Abyss.Core`.

A sequence of a game's that goes on over frames - waves of enemies, a level coming in, a door opening - written as one async method: what [`AddFlow`](abyss.core.schedule.md#addflow) runs once the game has started. See [`GameCode`](abyss.core.gamecode.md).

```csharp
public sealed class Flow : GameCode
```

## Properties

### Name

```csharp
public string Name { get; }
```

What it is called, which what it says in the log is said under.
