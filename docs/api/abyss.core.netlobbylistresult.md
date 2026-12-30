# NetLobbyListResult

Record in `Abyss.Core`, from `Abyss.Core`.

What [`List`](abyss.core.netlobbies.md#list) found: the lobbies, or why there are none.

```csharp
public record NetLobbyListResult
```

## Constructors

### NetLobbyListResult

```csharp
public NetLobbyListResult(IReadOnlyList<NetLobby> Lobbies, NetLobbyFailure? Failure = null)
```

What [`List`](abyss.core.netlobbies.md#list) found: the lobbies, or why there are none.

**Parameters**

- `Lobbies`: The lobbies, those with room first, the fullest first; none where listing failed.
- `Failure`: Why they could not be listed; null where they were.

## Properties

### Lobbies

```csharp
public IReadOnlyList<NetLobby> Lobbies { get; init; }
```

The lobbies, those with room first, the fullest first; none where listing failed.

### Failure

```csharp
public NetLobbyFailure? Failure { get; init; }
```

Why they could not be listed; null where they were.
